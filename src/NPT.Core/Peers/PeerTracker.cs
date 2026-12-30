using NPT.Core.Ipc;

namespace NPT.Core.Peers;

/// <summary>某一次探測的結果。Connected = false 表示目前沒有 P2P 連線。</summary>
public readonly record struct ProbeResult(
    bool Connected,
    PeerApiKind Api,
    double? PingMs = null,
    double? Quality = null,
    bool? Relayed = null);

/// <summary>向 Steam 查詢隊友的連線資訊。Worker 中以 Steamworks 實作，測試中以假物件替代。</summary>
public interface IPeerProbe
{
    ProbeResult Probe(ulong steamId64);
    string GetName(ulong steamId64);
    /// <summary>隊友被移除時呼叫（例如讓 ETW 停止追蹤該端點）。</summary>
    void Forget(ulong steamId64);
}

/// <summary>
/// 依 IPC 日誌事件維護隊友清單，並定期探測連線狀態。
/// 從未建立連線、或斷線超過時限的隊友會被自動移除。
/// </summary>
public sealed class PeerTracker
{
    private sealed class Entry
    {
        public required ulong SteamId64;
        public required DateTime FirstSeenUtc;
        public DateTime? LastConnectedUtc;
        public ProbeResult Last;
        public PeerSource Sources;
    }

    private readonly Dictionary<ulong, Entry> _peers = new();
    private readonly TimeSpan _pendingTimeout;
    private readonly TimeSpan _disconnectTimeout;

    public PeerTracker(TimeSpan? pendingTimeout = null, TimeSpan? disconnectTimeout = null)
    {
        // 「最近一起玩的玩家」可能在 P2P 連線建立前就更新，所以多等一點。
        _pendingTimeout = pendingTimeout ?? TimeSpan.FromSeconds(45);
        _disconnectTimeout = disconnectTimeout ?? TimeSpan.FromSeconds(5);
    }

    public int Count => _peers.Count;

    /// <returns>true 表示這是新加入的隊友。</returns>
    public bool Apply(IpcEvent evt, DateTime nowUtc, IPeerProbe probe, PeerSource source = PeerSource.IpcLog)
    {
        switch (evt.Kind)
        {
            case IpcEventKind.BeginAuthSession:
                if (_peers.TryGetValue(evt.SteamId64, out var existing))
                {
                    existing.Sources |= source;
                    return false;
                }
                _peers[evt.SteamId64] = new Entry { SteamId64 = evt.SteamId64, FirstSeenUtc = nowUtc, Sources = source };
                return true;

            case IpcEventKind.EndAuthSession:
                if (_peers.Remove(evt.SteamId64)) probe.Forget(evt.SteamId64);
                break;

            case IpcEventKind.LeaveLobby:
                foreach (var id in _peers.Keys) probe.Forget(id);
                _peers.Clear();
                break;
        }
        return false;
    }

    /// <summary>探測所有隊友、移除逾時者，並回傳依加入順序排列的快照。</summary>
    public IReadOnlyList<PeerSnapshot> Tick(DateTime nowUtc, IPeerProbe probe)
    {
        foreach (var e in _peers.Values.ToList())
        {
            e.Last = probe.Probe(e.SteamId64);
            if (e.Last.Connected)
            {
                e.LastConnectedUtc = nowUtc;
                continue;
            }

            bool expired = e.LastConnectedUtc is { } last
                ? nowUtc - last > _disconnectTimeout
                : nowUtc - e.FirstSeenUtc > _pendingTimeout;

            if (expired)
            {
                _peers.Remove(e.SteamId64);
                probe.Forget(e.SteamId64);
            }
        }

        return _peers.Values
            .OrderBy(e => e.FirstSeenUtc)
            .Select(e => new PeerSnapshot
            {
                SteamId64 = e.SteamId64,
                Name = probe.GetName(e.SteamId64),
                FirstSeenUtc = e.FirstSeenUtc,
                Connected = e.Last.Connected,
                Api = e.Last.Api,
                DetectedBy = e.Sources,
                PingMs = e.Last.PingMs,
                Quality = e.Last.Quality,
                Relayed = e.Last.Relayed,
            })
            .ToList();
    }
}
