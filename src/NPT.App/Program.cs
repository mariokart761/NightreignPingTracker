using System;
using System.Linq;
using NPT.Core;
using NPT.SteamWorker;

namespace NPT.App;

/// <summary>
/// 進入點。<c>NightreignPingTracker.exe --worker ...</c> 執行 Steam API 子程序（不載入 WPF），
/// 否則啟動系統匣主程式。合成一個 exe，打包成單一檔案時才不需要另一個執行檔。
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == WorkerProtocol.ArgWorkerMode)
            return WorkerEntry.Main(args.Skip(1).ToArray());

        // 必須在 App 取得單一執行個體的 Mutex 之前，否則提權後的新程序會以為已經在執行。
        if (Elevation.ShouldRelaunch(args, AppSettings.Load().RunElevated,
                Environment.IsPrivilegedProcess, SingleInstance.IsRunning())
            && Elevation.TryRelaunch())
            return 0;

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
