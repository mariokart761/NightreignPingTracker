using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace NPT.App;

/// <summary>v0.1.0 曾提供「登入 Windows 時自動啟動」。功能已移除，這裡只清掉舊版留下的登錄值。</summary>
internal static class LegacyAutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "NightreignPingTracker";

    public static void RemoveEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            // 清不掉不影響使用，下次啟動再試。
        }
    }
}
