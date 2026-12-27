using System;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;
using NPT.Core;

namespace NPT.App;

/// <summary>每秒檢查 nightreign.exe 是否在執行，並回報它的主視窗。</summary>
public sealed class GameWatcher : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Process? _game;

    public event Action<Process, IntPtr>? GameStarted;
    public event Action? GameExited;

    public Process? Game => _game;
    public IntPtr WindowHandle { get; private set; }

    public GameWatcher()
    {
        _timer.Tick += (_, _) => Poll();
    }

    public void Start()
    {
        Poll();
        _timer.Start();
    }

    private void Poll()
    {
        if (_game is not null)
        {
            if (_game.HasExited || !Native.IsWindow(WindowHandle))
            {
                _game.Dispose();
                _game = null;
                WindowHandle = IntPtr.Zero;
                GameExited?.Invoke();
            }
            return;
        }

        var candidate = Process.GetProcessesByName(GameConstants.ProcessName).FirstOrDefault();
        if (candidate is null) return;

        candidate.Refresh();
        // 等遊戲建立主視窗後才算啟動完成（此時遊戲也已初始化 Steam）。
        if (candidate.MainWindowHandle == IntPtr.Zero)
        {
            candidate.Dispose();
            return;
        }

        _game = candidate;
        WindowHandle = candidate.MainWindowHandle;
        GameStarted?.Invoke(candidate, WindowHandle);
    }

    public void Dispose()
    {
        _timer.Stop();
        _game?.Dispose();
    }
}
