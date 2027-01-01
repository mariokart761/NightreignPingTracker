using System;
using System.Threading;

namespace NPT.App;

internal static class SingleInstance
{
    private const string MutexName = "NightreignPingTracker.SingleInstance";

    /// <returns>取得的 Mutex；null 表示已經有另一個執行個體。</returns>
    public static Mutex? TryAcquire()
    {
        try
        {
            var mutex = new Mutex(true, MutexName, out bool isNew);
            if (isNew) return mutex;
            mutex.Dispose();
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null; // 另一個執行個體以系統管理員執行，一般權限無法開啟它的 Mutex
        }
    }

    public static bool IsRunning()
    {
        try
        {
            if (!Mutex.TryOpenExisting(MutexName, out var existing)) return false;
            existing.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }
}
