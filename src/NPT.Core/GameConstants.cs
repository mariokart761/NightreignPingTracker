namespace NPT.Core;

/// <summary>黑夜君臨與 Steam 相關的固定值。</summary>
public static class GameConstants
{
    /// <summary>ELDEN RING NIGHTREIGN 的 Steam AppId。</summary>
    public const uint SteamAppId = 2622380;

    /// <summary>遊戲進程名稱（不含 .exe），供 Process.GetProcessesByName 使用。</summary>
    public const string ProcessName = "nightreign";

    /// <summary>IPC 日誌中遊戲進程的前綴，例如 "nightreign.exe:524294 &gt; ..."。</summary>
    public const string IpcProcessTag = "nightreign.exe:";

    /// <summary>
    /// 需要在 Steam 主控台輸入一次的指令（每次 Steam 重新啟動後失效）。
    /// SendClanChatMessage 用於 Worker 自我檢測，以及強迫 Steam 將日誌寫入磁碟。
    /// </summary>
    public const string LogIpcCommand =
        "log_ipc \"BeginAuthSession,EndAuthSession,LeaveLobby,SendClanChatMessage\"";

    /// <summary>App 與 Worker 之間 Named Pipe 的名稱前綴。</summary>
    public const string PipeNamePrefix = "NightreignPingTracker.";
}
