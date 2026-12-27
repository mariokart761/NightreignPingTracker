namespace NPT.Core.Ipc;

/// <summary>
/// 判斷 Steam 的 log_ipc 是否已啟用：Worker 定期呼叫 SendClanChatMessage，
/// 若在時限內於日誌中看到自己的呼叫（或任何遊戲的驗證事件），即視為已啟用。
/// </summary>
public sealed class LogIpcSelfTest
{
    private readonly TimeSpan _timeout;
    private readonly DateTime _startedUtc;
    private DateTime? _lastEchoUtc;

    public LogIpcSelfTest(DateTime nowUtc, TimeSpan? timeout = null)
    {
        _startedUtc = nowUtc;
        _timeout = timeout ?? TimeSpan.FromSeconds(20);
    }

    public void OnEvent(IpcEvent evt, DateTime nowUtc) => _lastEchoUtc = nowUtc;

    public LogIpcState GetState(DateTime nowUtc)
    {
        if (_lastEchoUtc is { } echo)
        {
            // 曾經生效，但很久沒看到回音：可能 Steam 已重新啟動。
            return nowUtc - echo > _timeout * 3 ? LogIpcState.Inactive : LogIpcState.Active;
        }
        return nowUtc - _startedUtc > _timeout ? LogIpcState.Inactive : LogIpcState.Checking;
    }
}
