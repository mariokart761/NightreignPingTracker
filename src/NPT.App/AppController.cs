using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;
using NPT.App.Overlay;
using NPT.Core;
using Forms = System.Windows.Forms;

namespace NPT.App;

/// <summary>
/// 串起所有元件：系統匣 ↔ 遊戲偵測 ↔ Worker 子程序 ↔ 懸浮窗 ↔ 熱鍵。
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly GameWatcher _watcher = new();
    private readonly WorkerHost _worker = new();
    private readonly OverlayWindow _overlay;
    private readonly HotkeyManager _hotkeys = new();
    private readonly Forms.NotifyIcon _tray;
    private readonly Forms.ToolStripMenuItem _statusItem = new("尚未偵測到遊戲") { Enabled = false };
    private readonly Forms.ToolStripMenuItem _overlayItem = new("顯示懸浮 ping (Ctrl+Shift+P)") { CheckOnClick = true };
    private readonly Forms.ToolStripMenuItem _elevateItem = new("以系統管理員啟用 ETW 量測（舊版 API 用）") { Visible = false };

    private bool _logIpcPrompted;
    private bool _elevationPrompted;
    private int _restartAttempts;
    private Action? _balloonAction;

    public AppController()
    {
        _overlay = new OverlayWindow(_settings);

        _overlayItem.Checked = _settings.OverlayEnabled;
        _overlayItem.CheckedChanged += (_, _) => SetOverlayEnabled(_overlayItem.Checked);
        _elevateItem.Click += (_, _) => RestartWorker(elevated: true);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_overlayItem);
        menu.Items.Add("校準標記位置 (Ctrl+Shift+O)", null, (_, _) => ToggleCalibration());
        menu.Items.Add("交換隊友順序 (Ctrl+Shift+S)", null, (_, _) => SwapSlots());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("開啟 Steam 主控台並複製 log_ipc 指令", null, (_, _) => PromptLogIpc(force: true));
        menu.Items.Add(_elevateItem);
        menu.Items.Add("開啟設定與記錄資料夾", null, (_, _) => OpenDataFolder());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("結束", null, (_, _) => System.Windows.Application.Current.Shutdown());

        _tray = new Forms.NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Nightreign Ping Tracker",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.BalloonTipClicked += (_, _) => { _balloonAction?.Invoke(); _balloonAction = null; };

        _hotkeys.Register(ModifierKeys.Control | ModifierKeys.Shift, Key.P, () => _overlayItem.Checked = !_overlayItem.Checked);
        _hotkeys.Register(ModifierKeys.Control | ModifierKeys.Shift, Key.O, ToggleCalibration);
        _hotkeys.Register(ModifierKeys.Control | ModifierKeys.Shift, Key.S, SwapSlots);

        _watcher.GameStarted += OnGameStarted;
        _watcher.GameExited += OnGameExited;
        _worker.ReportReceived += OnReport;
        _worker.WorkerExited += OnWorkerExited;
    }

    public void Start()
    {
        _watcher.Start();
        Balloon("Nightreign Ping Tracker 已在背景執行", "啟動黑夜君臨後會自動開始監控。");
    }

    // ---- 遊戲與 Worker 生命週期 ----

    private void OnGameStarted(Process game, IntPtr hwnd)
    {
        _statusItem.Text = "偵測到遊戲，啟動監控…";
        _logIpcPrompted = false;
        _elevationPrompted = false;
        _restartAttempts = 0;
        _overlay.AttachTo(hwnd);
        _worker.Start(game.Id, elevated: false);
    }

    private void OnGameExited()
    {
        _worker.Stop();
        _overlay.Detach();
        _elevateItem.Visible = false;
        _statusItem.Text = "尚未偵測到遊戲";
    }

    private void RestartWorker(bool elevated)
    {
        if (_watcher.Game is not { } game) return;
        if (!_worker.Start(game.Id, elevated) && elevated)
            _worker.Start(game.Id, elevated: false); // UAC 被取消：退回一般模式
    }

    private void OnWorkerExited(bool stoppedByUs)
    {
        if (stoppedByUs || _watcher.Game is null) return;
        // Worker 異常結束，但遊戲還在：稍後重試幾次。
        if (_restartAttempts++ >= 3)
        {
            _statusItem.Text = "監控程序異常結束，請查看記錄檔";
            return;
        }
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            if (_watcher.Game is not null && !_worker.IsRunning) RestartWorker(_worker.IsElevated);
        };
        t.Start();
    }

    private void OnReport(WorkerReport report)
    {
        var st = report.Status;
        _overlay.UpdatePeers(report.Peers);

        if (st.Error is not null)
            _statusItem.Text = st.Error;
        else if (st.LogIpc == LogIpcState.Inactive)
            _statusItem.Text = "需要在 Steam 主控台輸入 log_ipc 指令";
        else
            _statusItem.Text = report.Peers.Count == 0
                ? "監控中：尚無隊友"
                : "監控中：" + string.Join("、", report.Peers.Select(p => $"{p.Name} {(p.PingMs is { } ms ? $"{ms:0}ms" : "--")}"));

        if (st.LogIpc == LogIpcState.Inactive && !_logIpcPrompted)
        {
            _logIpcPrompted = true;
            PromptLogIpc(force: false);
        }
        if (st.LogIpc == LogIpcState.Active) _logIpcPrompted = false;

        _elevateItem.Visible = st.NeedsElevation;
        if (st.NeedsElevation && !_elevationPrompted)
        {
            _elevationPrompted = true;
            Balloon("此連線使用舊版 Steam API", "需要系統管理員權限才能量測 ping。點這裡以系統管理員重新啟動監控。",
                () => RestartWorker(elevated: true));
        }
    }

    // ---- 使用者動作 ----

    /// <summary>開啟 Steam 主控台並把指令放進剪貼簿，使用者只要 Ctrl+V、Enter。</summary>
    private void PromptLogIpc(bool force)
    {
        try { System.Windows.Clipboard.SetText(GameConstants.LogIpcCommand); }
        catch (System.Runtime.InteropServices.COMException) { }

        Process.Start(new ProcessStartInfo("steam://open/console") { UseShellExecute = true });
        Balloon(force ? "已複製 log_ipc 指令" : "需要啟用 Steam 的 log_ipc（每次 Steam 重新啟動後一次）",
            "Steam 主控台已開啟，指令已複製到剪貼簿：在主控台按 Ctrl+V 再按 Enter 即可（紅字錯誤可忽略）。");
    }

    private void SetOverlayEnabled(bool on)
    {
        _settings.OverlayEnabled = on;
        _settings.Save();
        _overlay.Refresh();
    }

    private void ToggleCalibration()
    {
        if (_watcher.Game is null && !_overlay.Calibrating)
        {
            Balloon("無法校準", "請先啟動遊戲（無邊框視窗或視窗模式）。");
            return;
        }
        _overlay.SetCalibrating(!_overlay.Calibrating);
    }

    private void SwapSlots()
    {
        _settings.SwapSlots = !_settings.SwapSlots;
        _settings.Save();
        _overlay.Refresh();
    }

    private static void OpenDataFolder()
    {
        Directory.CreateDirectory(AppSettings.Directory);
        Process.Start(new ProcessStartInfo(AppSettings.Directory) { UseShellExecute = true });
    }

    private void Balloon(string title, string text, Action? onClick = null)
    {
        _balloonAction = onClick;
        _tray.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        _worker.Dispose();
        _watcher.Dispose();
        _hotkeys.Dispose();
        _overlay.Close();
        _tray.Visible = false;
        _tray.Dispose();
    }
}
