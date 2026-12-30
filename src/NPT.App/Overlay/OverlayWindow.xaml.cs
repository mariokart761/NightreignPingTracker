using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using NPT.Core;

namespace NPT.App.Overlay;

/// <summary>
/// 覆蓋整個遊戲客戶區的透明、置頂、滑鼠穿透視窗，右上角放一個隊友 ping 面板。
/// 面板位置以「距離右緣 / 上緣，遊戲高度的倍數」存放，視窗大小改變時重新排版。
/// 校準模式下取消穿透，可以拖曳面板。
/// </summary>
public partial class OverlayWindow : Window
{
    /// <summary>黑夜君臨一隊三人：最多兩位隊友。</summary>
    private const int MaxPeers = 2;

    private readonly AppSettings _settings;
    private readonly PeerPanel _panel = new();
    private readonly DispatcherTimer _followTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private IReadOnlyList<PeerSnapshot> _peers = Array.Empty<PeerSnapshot>();
    private IntPtr _gameHwnd;
    private IntPtr _selfHwnd;
    private Native.RECT _lastRect;

    private bool _dragging;
    private Point _dragOffset;

    public bool Calibrating { get; private set; }

    /// <summary>使用者拖曳面板後，新位置已寫入設定。</summary>
    public event Action? PanelMoved;

    public OverlayWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        _panel.MouseLeftButtonDown += Panel_MouseDown;
        _panel.MouseMove += Panel_MouseMove;
        _panel.MouseLeftButtonUp += Panel_MouseUp;
        _panel.SizeChanged += (_, _) => LayoutPanel();
        PanelCanvas.Children.Add(_panel);

        SourceInitialized += (_, _) =>
        {
            _selfHwnd = new WindowInteropHelper(this).Handle;
            ApplyClickThrough(true);
        };
        SizeChanged += (_, _) => Render();
        _followTimer.Tick += (_, _) => Follow();
    }

    public void AttachTo(IntPtr gameHwnd)
    {
        _gameHwnd = gameHwnd;
        _lastRect = default;
        _followTimer.Start();
        Follow();
    }

    public void Detach()
    {
        _followTimer.Stop();
        _gameHwnd = IntPtr.Zero;
        if (Calibrating) SetCalibrating(false);
        UpdatePeers(Array.Empty<PeerSnapshot>());
        Hide();
    }

    public void UpdatePeers(IReadOnlyList<PeerSnapshot> peers)
    {
        _peers = peers;
        Render();
    }

    public void SetCalibrating(bool on)
    {
        Calibrating = on;
        CalibrationShade.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ApplyClickThrough(!on);
        if (!on) _settings.Save();
        Render();
        Follow();
    }

    /// <summary>設定改變後重新繪製。</summary>
    public void Refresh()
    {
        Render();
        Follow();
    }

    private double ScaledFontSize => _settings.FontSize * Math.Max(ActualHeight, 1) / 1080d;

    private void Render()
    {
        // 只顯示已建立 P2P 連線的隊友（尚未連上的可能是上一場殘留的紀錄），依加入順序。
        var connected = _peers.Where(p => p.Connected).Take(MaxPeers).ToList();
        _panel.Show(connected, _settings, Calibrating, ScaledFontSize);
        LayoutPanel();
    }

    /// <summary>依「距離右緣 / 上緣」放置面板；面板寬度改變時向左延伸，右緣保持不動。</summary>
    private void LayoutPanel()
    {
        double h = ActualHeight, w = ActualWidth;
        if (h <= 0 || _dragging) return;
        Canvas.SetLeft(_panel, w - _settings.PanelRight * h - _panel.ActualWidth);
        Canvas.SetTop(_panel, _settings.PanelTop * h);
    }

    /// <summary>跟隨遊戲視窗的位置與大小，並決定是否顯示。</summary>
    private void Follow()
    {
        bool gameOk = _gameHwnd != IntPtr.Zero && Native.IsWindow(_gameHwnd) && !Native.IsIconic(_gameHwnd);
        IntPtr fg = Native.GetForegroundWindow();
        bool focused = fg == _gameHwnd || (fg == _selfHwnd && _selfHwnd != IntPtr.Zero);
        bool shouldShow = gameOk && (Calibrating || (_settings.OverlayEnabled && focused));

        if (!shouldShow)
        {
            if (IsVisible) Hide();
            return;
        }

        if (!Native.TryGetClientScreenRect(_gameHwnd, out var r)) return;
        if (!IsVisible)
        {
            Show();
            _lastRect = default;
        }

        bool moved = r.Left != _lastRect.Left || r.Top != _lastRect.Top
                     || r.Right != _lastRect.Right || r.Bottom != _lastRect.Bottom;
        // 每次都重設 TOPMOST：遊戲取得焦點時可能把自己放到最上層。
        Native.SetWindowPos(_selfHwnd, Native.HWND_TOPMOST, r.Left, r.Top,
            r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        if (moved)
        {
            _lastRect = r;
            Render();
        }
    }

    private void ApplyClickThrough(bool clickThrough)
    {
        if (_selfHwnd == IntPtr.Zero) return;
        long ex = Native.GetWindowLongPtr(_selfHwnd, Native.GWL_EXSTYLE).ToInt64();
        ex |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW;
        if (clickThrough) ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE;
        else ex &= ~(long)(Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE);
        Native.SetWindowLongPtr(_selfHwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
    }

    // ---- 校準模式拖曳 ----

    private void Panel_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Calibrating) return;
        _dragging = true;
        _dragOffset = e.GetPosition(_panel);
        _panel.CaptureMouse();
        e.Handled = true;
    }

    private void Panel_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var p = e.GetPosition(PanelCanvas);
        Canvas.SetLeft(_panel, p.X - _dragOffset.X);
        Canvas.SetTop(_panel, p.Y - _dragOffset.Y);
    }

    private void Panel_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        double h = ActualHeight, w = ActualWidth;
        _settings.PanelRight = (w - (Canvas.GetLeft(_panel) + _panel.ActualWidth)) / h;
        _settings.PanelTop = Canvas.GetTop(_panel) / h;
        _panel.ReleaseMouseCapture();
        _dragging = false;
        LayoutPanel();
        PanelMoved?.Invoke();
    }

    protected override void OnClosed(EventArgs e)
    {
        _followTimer.Stop();
        base.OnClosed(e);
    }
}
