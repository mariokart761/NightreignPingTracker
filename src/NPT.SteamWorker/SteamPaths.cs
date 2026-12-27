using Microsoft.Win32;

namespace NPT.SteamWorker;

internal static class SteamPaths
{
    /// <summary>從登錄檔取得 Steam 安裝路徑，找不到時退回預設路徑。</summary>
    public static string GetSteamRoot()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        if (key?.GetValue("SteamPath") is string p && Directory.Exists(p))
            return Path.GetFullPath(p);

        return @"C:\Program Files (x86)\Steam";
    }

    public static string IpcLogPath => Path.Combine(GetSteamRoot(), "logs", "ipc_SteamClient.log");
}
