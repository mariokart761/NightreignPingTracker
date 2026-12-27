using NPT.Core;
using NPT.Core.Ipc;
using NPT.Core.Peers;

namespace NPT.Core.Tests;

public class PeerTrackerTests
{
    private sealed class FakeProbe : IPeerProbe
    {
        public readonly Dictionary<ulong, ProbeResult> Results = new();
        public readonly List<ulong> Forgotten = new();
        public ProbeResult Probe(ulong id) => Results.GetValueOrDefault(id, new ProbeResult(false, PeerApiKind.Unknown));
        public string GetName(ulong id) => $"P{id}";
        public void Forget(ulong id) => Forgotten.Add(id);
    }

    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static IpcEvent Begin(ulong id) => new(IpcEventKind.BeginAuthSession, id);

    [Fact]
    public void ConnectedPeersAreReportedInJoinOrder()
    {
        var probe = new FakeProbe();
        var t = new PeerTracker();
        t.Apply(Begin(2), T0, probe);
        t.Apply(Begin(1), T0.AddSeconds(1), probe);
        probe.Results[1] = new ProbeResult(true, PeerApiKind.NetworkingMessages, 40, 1);
        probe.Results[2] = new ProbeResult(true, PeerApiKind.NetworkingMessages, 90, 0.95);

        var snap = t.Tick(T0.AddSeconds(2), probe);

        Assert.Equal(new ulong[] { 2, 1 }, snap.Select(p => p.SteamId64));
        Assert.Equal(90, snap[0].PingMs);
    }

    [Fact]
    public void DuplicateBeginKeepsOriginalJoinTime()
    {
        var probe = new FakeProbe();
        var t = new PeerTracker();
        t.Apply(Begin(1), T0, probe);
        t.Apply(Begin(1), T0.AddSeconds(5), probe);
        probe.Results[1] = new ProbeResult(true, PeerApiKind.NetworkingMessages);
        Assert.Equal(T0, t.Tick(T0.AddSeconds(6), probe).Single().FirstSeenUtc);
    }

    [Fact]
    public void NeverConnectedPeerExpiresAfterPendingTimeout()
    {
        var probe = new FakeProbe();
        var t = new PeerTracker(pendingTimeout: TimeSpan.FromSeconds(15));
        t.Apply(Begin(1), T0, probe);

        Assert.Single(t.Tick(T0.AddSeconds(10), probe));
        Assert.Empty(t.Tick(T0.AddSeconds(16), probe));
        Assert.Contains(1ul, probe.Forgotten);
    }

    [Fact]
    public void DisconnectedPeerExpiresAfterDisconnectTimeout()
    {
        var probe = new FakeProbe();
        var t = new PeerTracker(disconnectTimeout: TimeSpan.FromSeconds(5));
        t.Apply(Begin(1), T0, probe);
        probe.Results[1] = new ProbeResult(true, PeerApiKind.NetworkingMessages);
        t.Tick(T0.AddSeconds(1), probe);

        probe.Results.Remove(1);
        Assert.Single(t.Tick(T0.AddSeconds(4), probe));
        Assert.Empty(t.Tick(T0.AddSeconds(7), probe));
    }

    [Fact]
    public void EndAuthAndLeaveLobbyRemovePeers()
    {
        var probe = new FakeProbe();
        var t = new PeerTracker();
        t.Apply(Begin(1), T0, probe);
        t.Apply(Begin(2), T0, probe);
        t.Apply(new IpcEvent(IpcEventKind.EndAuthSession, 1), T0, probe);
        Assert.Equal(1, t.Count);
        t.Apply(new IpcEvent(IpcEventKind.LeaveLobby, 0), T0, probe);
        Assert.Equal(0, t.Count);
    }
}
