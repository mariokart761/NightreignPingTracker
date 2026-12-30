using System.Text.Json;
using System.Text.Json.Serialization;

namespace NPT.Core;

/// <summary>App ↔ Worker 的通訊格式：每行一筆 JSON 編碼的 <see cref="WorkerReport"/>。</summary>
public static class WorkerProtocol
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize(WorkerReport report) => JsonSerializer.Serialize(report, JsonOptions);

    public static WorkerReport? Deserialize(string line) =>
        JsonSerializer.Deserialize<WorkerReport>(line, JsonOptions);

    /// <summary>Worker 命令列參數。第一個參數為 --worker 時，主程式以 Worker 模式執行。</summary>
    public const string ArgWorkerMode = "--worker";
    public const string ArgPipe = "--pipe";
    public const string ArgGamePid = "--game-pid";
    public const string ArgParentPid = "--parent-pid";
}

public enum PingGrade { Unknown, Good, Playable, Risky, Unplayable }

public static class PingGrading
{
    /// <summary>門檻（毫秒）：0–80 良好、80–120 可玩、120–250 有風險、250 以上難以遊玩。</summary>
    public static PingGrade Grade(double? pingMs, double good = 80, double playable = 120, double risky = 250) =>
        pingMs switch
        {
            null or < 0 => PingGrade.Unknown,
            var p when p < good => PingGrade.Good,
            var p when p < playable => PingGrade.Playable,
            var p when p < risky => PingGrade.Risky,
            _ => PingGrade.Unplayable,
        };
}
