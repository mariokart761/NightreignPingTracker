namespace NPT.Core.Peers;

/// <summary>Steam「最近一起玩的玩家」中的一筆（ISteamFriends::GetCoplayFriend 系列）。</summary>
public readonly record struct CoplayEntry(ulong SteamId64, long CoplayUnixTime, uint AppId);

/// <summary>
/// 由「最近一起玩的玩家」偵測隊友：遊戲呼叫 SetPlayedWith 時，Steam 會更新該玩家的時間。
/// 每次輪詢時，回傳「新出現或時間更新」且屬於本遊戲的玩家，
/// 不需要使用者在 Steam 主控台輸入 log_ipc。
/// </summary>
public sealed class CoplayTracker
{
    private readonly uint _appId;
    private readonly TimeSpan _initialWindow;
    private readonly Dictionary<ulong, long> _lastSeen = new();
    private bool _initialized;

    /// <param name="initialWindow">第一次輪詢時，多久以內的紀錄視為「目前對局」（工具比對局晚啟動的情況）。</param>
    public CoplayTracker(uint appId, TimeSpan? initialWindow = null)
    {
        _appId = appId;
        _initialWindow = initialWindow ?? TimeSpan.FromMinutes(10);
    }

    public IReadOnlyList<ulong> Poll(IEnumerable<CoplayEntry> entries, DateTime nowUtc)
    {
        var detected = new List<ulong>();
        long initialCutoff = new DateTimeOffset(nowUtc - _initialWindow).ToUnixTimeSeconds();

        foreach (var e in entries)
        {
            if (e.AppId != _appId || e.SteamId64 == 0) continue;

            bool known = _lastSeen.TryGetValue(e.SteamId64, out long last);
            _lastSeen[e.SteamId64] = e.CoplayUnixTime;

            if (!_initialized)
            {
                if (e.CoplayUnixTime >= initialCutoff) detected.Add(e.SteamId64);
            }
            else if (!known || e.CoplayUnixTime > last)
            {
                detected.Add(e.SteamId64);
            }
        }

        _initialized = true;
        return detected;
    }
}
