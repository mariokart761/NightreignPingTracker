using NPT.Core;
using NPT.Core.Ipc;

namespace NPT.Core.Tests;

public class IpcLogParserTests
{
    private const string Game = GameConstants.IpcProcessTag;
    private const string Self = "NPT.SteamWorker.exe:";
    private const ulong Base = 0x0110_0001_0000_0000;

    // 格式取自實際的 ipc_SteamClient.log（SteamID 已替換）。
    private const string BeginLine =
        "04099368 nightreign.exe:524294 > IClientUser::BeginAuthSession( 252, [U:1:12345], 252 bytes [14 00 00 00 9c dd ... 41 e6 8b], ) = 0,";

    [Fact]
    public void ParsesBeginAuthSession()
    {
        Assert.True(IpcLogParser.TryParse(BeginLine, Game, Self, out var e));
        Assert.Equal(IpcEventKind.BeginAuthSession, e.Kind);
        Assert.Equal(Base + 12345, e.SteamId64);
    }

    [Fact]
    public void ParsesEndAuthSession()
    {
        const string line = "04099999 nightreign.exe:524294 > IClientUser::EndAuthSession( [U:1:777], ) = ,";
        Assert.True(IpcLogParser.TryParse(line, Game, Self, out var e));
        Assert.Equal(IpcEventKind.EndAuthSession, e.Kind);
        Assert.Equal(Base + 777, e.SteamId64);
    }

    [Fact]
    public void ParsesLeaveLobby()
    {
        const string line = "05000000 nightreign.exe:524294 > IClientMatchmaking::LeaveLobby( [L:1:123456789], ) = ,";
        Assert.True(IpcLogParser.TryParse(line, Game, Self, out var e));
        Assert.Equal(IpcEventKind.LeaveLobby, e.Kind);
    }

    [Fact]
    public void RecognisesSelfTestEcho()
    {
        const string line = "05000001 NPT.SteamWorker.exe:1234 > IClientFriends::SendClanChatMessage( [g:1:0], \"\", ) = 0,";
        Assert.True(IpcLogParser.TryParse(line, Game, Self, out var e));
        Assert.Equal(IpcEventKind.SelfTestEcho, e.Kind);
    }

    [Theory]
    [InlineData("04099368 eldenring.exe:1 > IClientUser::BeginAuthSession( 252, [U:1:12345], ) = 0,")]
    [InlineData("04099368 nightreign.exe:1 > IClientUser::GetSteamID( ) = [U:1:12345],")]
    [InlineData("04099368 nightreign.exe:1 > IClientUser::BeginAuthSession( 252, [G:1:12345], ) = 0,")]
    [InlineData("")]
    public void IgnoresUnrelatedLines(string line)
    {
        Assert.False(IpcLogParser.TryParse(line, Game, Self, out _));
    }
}
