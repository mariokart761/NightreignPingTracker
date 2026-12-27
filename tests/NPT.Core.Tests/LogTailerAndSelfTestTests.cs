using NPT.Core;
using NPT.Core.Ipc;

namespace NPT.Core.Tests;

public class LogTailerTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"npt-tail-{Guid.NewGuid():N}.log");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void ReadsOnlyCompleteNewLines()
    {
        File.WriteAllText(_path, "a\nb\n");
        var t = new LogTailer(_path);
        Assert.Equal(new[] { "a", "b" }, t.ReadNewLines());

        File.AppendAllText(_path, "c\r\npart");
        Assert.Equal(new[] { "c" }, t.ReadNewLines());

        File.AppendAllText(_path, "ial\n");
        Assert.Equal(new[] { "partial" }, t.ReadNewLines());
        Assert.Empty(t.ReadNewLines());
    }

    [Fact]
    public void BacklogSkipsFirstPartialLine()
    {
        File.WriteAllText(_path, "0123456789\nkeep\n");
        var t = new LogTailer(_path);
        Assert.Equal(new[] { "keep" }, t.ReadNewLines(backlogBytes: 8));
    }

    [Fact]
    public void RestartsFromBeginningWhenTruncated()
    {
        File.WriteAllText(_path, "old line one\nold line two\n");
        var t = new LogTailer(_path);
        t.ReadNewLines();
        File.WriteAllText(_path, "new\n");
        Assert.Equal(new[] { "new" }, t.ReadNewLines());
    }
}

public class LogIpcSelfTestTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void BecomesInactiveWithoutEcho()
    {
        var s = new LogIpcSelfTest(T0, TimeSpan.FromSeconds(20));
        Assert.Equal(LogIpcState.Checking, s.GetState(T0.AddSeconds(10)));
        Assert.Equal(LogIpcState.Inactive, s.GetState(T0.AddSeconds(21)));
    }

    [Fact]
    public void BecomesActiveOnEcho()
    {
        var s = new LogIpcSelfTest(T0, TimeSpan.FromSeconds(20));
        s.OnEvent(new IpcEvent(IpcEventKind.SelfTestEcho, 0), T0.AddSeconds(30));
        Assert.Equal(LogIpcState.Active, s.GetState(T0.AddSeconds(31)));
    }

    [Theory]
    [InlineData(null, PingGrade.Unknown)]
    [InlineData(-1d, PingGrade.Unknown)]
    [InlineData(30d, PingGrade.Good)]
    [InlineData(80d, PingGrade.Playable)]
    [InlineData(200d, PingGrade.Risky)]
    [InlineData(400d, PingGrade.Unplayable)]
    public void PingGradingUsesThresholds(double? ping, PingGrade expected) =>
        Assert.Equal(expected, PingGrading.Grade(ping));
}
