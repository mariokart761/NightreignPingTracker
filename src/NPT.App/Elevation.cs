using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace NPT.App;

/// <summary>「啟動時要求系統管理員權限」：主程式以 runas 重新啟動自己，之後的 Worker 會繼承權限。</summary>
internal static class Elevation
{
    /// <summary>標記已經嘗試過提權，避免 UAC 關閉等情況下無限重新啟動。</summary>
    private const string ArgRelaunched = "--elevation-attempted";

    public static bool ShouldRelaunch(string[] args, bool enabled, bool isElevated, bool alreadyRunning) =>
        enabled && !isElevated && !alreadyRunning && !args.Contains(ArgRelaunched);

    /// <returns>false 表示使用者在 UAC 按了「否」或無法啟動，應以一般權限繼續執行。</returns>
    public static bool TryRelaunch()
    {
        if (Environment.ProcessPath is not { } exe) return false;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, ArgRelaunched)
            {
                UseShellExecute = true, // runas 需要 ShellExecute
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
            });
            return p is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
