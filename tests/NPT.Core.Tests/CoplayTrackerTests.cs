using NPT.Core;
using NPT.Core.Ipc;
using NPT.Core.Peers;

namespace NPT.Core.Tests;

public class CoplayTrackerTests
{
    private const uint Nightreign = GameConstants.SteamAppId;
    private static readonly DateTime Now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
    private static long Unix(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();

    [Fact]
    public void FirstPollReturnsOnlyRecentEntriesOfThisGame()
    {
        var t = new CoplayTracker(Nightreign, TimeSpan.FromMinutes(10));
        var result = t.Poll(new[]
        {
            new CoplayEntry(1, Unix(Now.AddMinutes(-2)), Nightreign),   // 目前對局
            new CoplayEntry(2, Unix(Now.AddHours(-2)), Nightreign),     // 兩小時前
            new CoplayEntry(3, Unix(Now.AddMinutes(-1)), 1245620),      // 其他遊戲
        }, Now);

        Assert.Equal(new ulong[] { 1 }, result);
    }

    [Fact]
    public void LaterPollsReturnNewOrUpdatedEntries()
    {
        var t = new CoplayTracker(Nightreign);
        var old = new CoplayEntry(2, Unix(Now.AddHours(-2)), Nightreign);
        t.Poll(new[] { old }, Now);

        // 沒有變化：不回傳。
        Assert.Empty(t.Poll(new[] { old }, Now.AddSeconds(2)));

        // 同一位玩家再次一起玩（時間更新），加上一位新玩家。
        var result = t.Poll(new[]
        {
            old with { CoplayUnixTime = Unix(Now.AddSeconds(3)) },
            new CoplayEntry(5, Unix(Now.AddSeconds(3)), Nightreign),
        }, Now.AddSeconds(4));

        Assert.Equal(new ulong[] { 2, 5 }, result);
    }

    [Fact]
    public void PeerTrackerRecordsAllSources()
    {
        var probe = new NullProbe();
        var tracker = new PeerTracker();
        var begin = new IpcEvent(IpcEventKind.BeginAuthSession, 9);

        Assert.True(tracker.Apply(begin, Now, probe, PeerSource.Coplay));
        Assert.False(tracker.Apply(begin, Now, probe, PeerSource.IpcLog));

        var snap = tracker.Tick(Now, probe).Single();
        Assert.Equal(PeerSource.Coplay | PeerSource.IpcLog, snap.DetectedBy);
    }

    private sealed class NullProbe : IPeerProbe
    {
        public ProbeResult Probe(ulong id) => new(true, PeerApiKind.NetworkingMessages);
        public string GetName(ulong id) => "";
        public void Forget(ulong id) { }
    }
}
