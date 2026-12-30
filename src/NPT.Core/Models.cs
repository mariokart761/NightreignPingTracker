namespace NPT.Core;

public enum PeerApiKind
{
    Unknown,
    /// <summary>ISteamNetworkingMessages：Steam 直接提供 ping 與品質，不需系統管理員。</summary>
    NetworkingMessages,
    /// <summary>舊版 ISteamNetworking：ping 需要用 ETW 監看 STUN 封包（需系統管理員）。</summary>
    LegacyNetworking,
}

/// <summary>隊友是由哪個來源偵測到的（可複選）。</summary>
[Flags]
public enum PeerSource
{
    None = 0,
    /// <summary>Steam IPC 日誌的 BeginAuthSession（需要 log_ipc）。</summary>
    IpcLog = 1,
    /// <summary>Steam「最近一起玩的玩家」（不需要 log_ipc）。</summary>
    Coplay = 2,
}

/// <summary>一位隊友在某一時刻的連線狀態。</summary>
public sealed record PeerSnapshot
{
    public required ulong SteamId64 { get; init; }
    public required string Name { get; init; }
    /// <summary>毫秒；量測不到時為 null。</summary>
    public double? PingMs { get; init; }
    /// <summary>0（極差）～1（完美）；量測不到時為 null。</summary>
    public double? Quality { get; init; }
    public bool Connected { get; init; }
    public bool? Relayed { get; init; }
    public PeerApiKind Api { get; init; }
    public PeerSource DetectedBy { get; init; }
    /// <summary>首次偵測到的時間，用來決定在畫面上的槽位順序。</summary>
    public required DateTime FirstSeenUtc { get; init; }
}

public enum LogIpcState
{
    /// <summary>正在等待自我檢測結果。</summary>
    Checking,
    Active,
    /// <summary>沒有看到自我檢測回音：需要在 Steam 主控台輸入 log_ipc 指令。</summary>
    Inactive,
}

public sealed record WorkerStatus
{
    public bool SteamApiReady { get; init; }
    public LogIpcState LogIpc { get; init; } = LogIpcState.Checking;
    /// <summary>偵測到舊版 API 隊友，但沒有系統管理員權限無法啟動 ETW。</summary>
    public bool NeedsElevation { get; init; }
    public bool IsElevated { get; init; }
    public string? Error { get; init; }
}

/// <summary>Worker 每秒經由 Named Pipe 送給 App 的一筆報告（一行 JSON）。</summary>
public sealed record WorkerReport
{
    public required DateTime TimestampUtc { get; init; }
    public required WorkerStatus Status { get; init; }
    public required IReadOnlyList<PeerSnapshot> Peers { get; init; }
}
