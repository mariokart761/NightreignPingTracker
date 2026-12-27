namespace NPT.SteamWorker;

/// <summary>寫到 %LocalAppData%\NightreignPingTracker\logs\worker-yyyyMMdd.log 的簡易日誌。</summary>
internal static class Log
{
    private static readonly object Gate = new();
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NightreignPingTracker", "logs");

    public static void Info(string message)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.AppendAllText(
                    Path.Combine(Dir, $"worker-{DateTime.Now:yyyyMMdd}.log"),
                    $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
            catch (IOException) { }
        }
    }

    public static void Error(string message, Exception ex) => Info($"ERROR {message}: {ex}");
}
