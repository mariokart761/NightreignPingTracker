using System.Text.RegularExpressions;

namespace NPT.Core.Ipc;

public enum IpcEventKind
{
    BeginAuthSession,
    EndAuthSession,
    LeaveLobby,
    /// <summary>Worker 自己送出的 SendClanChatMessage，用來確認 log_ipc 已啟用。</summary>
    SelfTestEcho,
}

public readonly record struct IpcEvent(IpcEventKind Kind, ulong SteamId64);

/// <summary>
/// 解析 Steam 的 logs\ipc_SteamClient.log。行格式範例：
/// <c>04099368 nightreign.exe:524294 &gt; IClientUser::BeginAuthSession( 252, [U:1:12345], 252 bytes [...], ) = 0,</c>
/// </summary>
public static partial class IpcLogParser
{
    private const ulong SteamId64IndividualBase = 0x0110_0001_0000_0000;

    [GeneratedRegex(@"\[U:1:(?<id>\d+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex SteamId3Regex();

    /// <param name="line">日誌中的一行。</param>
    /// <param name="gameTag">遊戲進程前綴，例如 "nightreign.exe:"。</param>
    /// <param name="selfTag">Worker 自己的進程前綴，例如 "NPT.SteamWorker.exe:"；用於辨識自我檢測回音。</param>
    public static bool TryParse(string line, string gameTag, string? selfTag, out IpcEvent evt)
    {
        evt = default;
        if (string.IsNullOrEmpty(line)) return false;

        if (selfTag is not null
            && line.Contains(selfTag, StringComparison.OrdinalIgnoreCase)
            && line.Contains("SendClanChatMessage", StringComparison.Ordinal))
        {
            evt = new IpcEvent(IpcEventKind.SelfTestEcho, 0);
            return true;
        }

        if (!line.Contains(gameTag, StringComparison.OrdinalIgnoreCase)) return false;

        IpcEventKind kind;
        if (line.Contains("::BeginAuthSession(", StringComparison.Ordinal)) kind = IpcEventKind.BeginAuthSession;
        else if (line.Contains("::EndAuthSession(", StringComparison.Ordinal)) kind = IpcEventKind.EndAuthSession;
        else if (line.Contains("::LeaveLobby(", StringComparison.Ordinal))
        {
            evt = new IpcEvent(IpcEventKind.LeaveLobby, 0);
            return true;
        }
        else return false;

        var m = SteamId3Regex().Match(line);
        if (!m.Success || !uint.TryParse(m.Groups["id"].ValueSpan, out uint accountId) || accountId == 0)
            return false;

        evt = new IpcEvent(kind, SteamId64IndividualBase + accountId);
        return true;
    }
}
