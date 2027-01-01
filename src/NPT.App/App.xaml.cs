using System.Threading;
using System.Windows;

namespace NPT.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = SingleInstance.TryAcquire();
        if (_singleInstance is null)
        {
            MessageBox.Show("Nightreign Ping Tracker 已經在執行（請看系統匣）。", "Nightreign Ping Tracker");
            Shutdown();
            return;
        }

        LegacyAutoStart.RemoveEntry();
        _controller = new AppController();
        _controller.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
