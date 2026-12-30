using System.Diagnostics;
using System.IO.Pipes;
using NPT.Core;
using NPT.Core.Ipc;
using NPT.Core.Peers;
using Steamworks;

namespace NPT.SteamWorker;

/// <summary>
/// Steam API 子程序。以遊戲的 AppId 初始化 Steam API 來查詢隊友連線，
/// 遊戲（或 App）一結束就跟著結束，Steam 才不會一直以為遊戲還在執行。
///
/// 用法：NightreignPingTracker.exe --worker [--pipe 名稱] [--game-pid PID] [--parent-pid PID]
/// 沒有 --pipe 時為除錯模式，報告只寫進日誌檔。
/// </summary>
public static class WorkerEntry
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);

    /// <param name="args">不含 --worker 本身的參數。</param>
    public static int Main(string[] args)
    {
        try
        {
            return Run(ParseArgs(args));
        }
        catch (Exception ex)
        {
            Log.Error("Worker crashed", ex);
            return 1;
        }
    }

    private static int Run(Dictionary<string, string> opts)
    {
        Log.Info($"Worker start, elevated={EtwPingMonitor.IsElevated}, args={string.Join(' ', opts.Select(kv => kv.Key + "=" + kv.Value))}");

        Process? game = FindProcess(opts.GetValueOrDefault(WorkerProtocol.ArgGamePid))
                        ?? Process.GetProcessesByName(GameConstants.ProcessName).FirstOrDefault();
        Process? parent = FindProcess(opts.GetValueOrDefault(WorkerProtocol.ArgParentPid));
        if (game is null)
        {
            Log.Info("Game process not found, exiting");
            return 2;
        }

        StreamWriter? pipe = ConnectPipe(opts.GetValueOrDefault(WorkerProtocol.ArgPipe));
        try
        {
            return RunSteam(game, parent, pipe);
        }
        finally
        {
            // App 先關閉時 pipe 已中斷，Dispose 的 Flush 會丟例外：這是正常結束，不是當機。
            try { pipe?.Dispose(); }
            catch (IOException) { }
        }
    }

    private static int RunSteam(Process game, Process? parent, StreamWriter? pipe)
    {
        // 以遊戲 AppId 初始化 Steam API。遊戲剛啟動時 Steam 可能還沒準備好，所以重試。
        Environment.SetEnvironmentVariable("SteamAppId", GameConstants.SteamAppId.ToString());
        Environment.SetEnvironmentVariable("SteamGameId", GameConstants.SteamAppId.ToString());
        bool steamReady = false;
        for (int attempt = 0; attempt < 10 && !steamReady && !game.HasExited; attempt++)
        {
            steamReady = SteamAPI.Init();
            if (!steamReady)
            {
                Send(pipe, Report(new WorkerStatus { Error = "SteamAPI.Init 失敗，重試中…" }, []));
                Thread.Sleep(3000);
            }
        }
        if (!steamReady)
        {
            Send(pipe, Report(new WorkerStatus { Error = "無法初始化 Steam API（Steam 是否正在執行？）" }, []));
            return 3;
        }

        try
        {
            Loop(game, parent, pipe);
        }
        finally
        {
            SteamAPI.Shutdown();
            Log.Info("Worker exit");
        }
        return 0;
    }

    private static void Loop(Process game, Process? parent, StreamWriter? pipe)
    {
        // 主程式本身不呼叫 Steam API，所以日誌中這個 exe 名稱的呼叫一定來自 Worker。
        string selfTag = Path.GetFileName(Environment.ProcessPath ?? "NightreignPingTracker.exe") + ":";
        string logPath = SteamPaths.IpcLogPath;
        Log.Info($"IPC log: {logPath}");

        using var etw = new EtwPingMonitor();
        var probe = new SteamPeerProbe(etw);
        var tracker = new PeerTracker();
        var tailer = new LogTailer(logPath);
        var selfTest = new LogIpcSelfTest(DateTime.UtcNow);
        var coplay = new CoplayTracker(GameConstants.SteamAppId);
        var connectedLogged = new HashSet<ulong>();
        bool firstBatch = true;
        DateTime lastFlush = DateTime.MinValue;
        DateTime lastDebugDump = DateTime.MinValue;

        while (!game.HasExited && parent?.HasExited != true)
        {
            var now = DateTime.UtcNow;
            SteamAPI.RunCallbacks();

            // 送出不常見的呼叫，讓 Steam 把 IPC 日誌寫入磁碟，同時作為 log_ipc 自我檢測。
            if (now - lastFlush > FlushInterval)
            {
                SteamFriends.SendClanChatMessage(new CSteamID(0), "");
                lastFlush = now;
            }

            foreach (var line in tailer.ReadNewLines())
            {
                if (!IpcLogParser.TryParse(line, GameConstants.IpcProcessTag, selfTag, out var evt)) continue;
                // 第一批是檔案尾端的舊資料：只用來還原隊友清單，不算進自我檢測。
                if (!firstBatch) selfTest.OnEvent(evt, now);
                if (evt.Kind == IpcEventKind.SelfTestEcho) continue;
                if (evt.Kind == IpcEventKind.BeginAuthSession && !firstBatch)
                    Log.Info($"[detect] ipc    {evt.SteamId64}");
                tracker.Apply(evt, now, probe, PeerSource.IpcLog);
            }
            firstBatch = false;

            // 第二個來源：Steam「最近一起玩的玩家」（遊戲呼叫 SetPlayedWith 時更新），不需要 log_ipc。
            foreach (ulong id in coplay.Poll(ReadCoplayList(), now))
            {
                bool added = tracker.Apply(new IpcEvent(IpcEventKind.BeginAuthSession, id), now, probe, PeerSource.Coplay);
                Log.Info($"[detect] coplay {id} \"{probe.GetName(id)}\"{(added ? "" : " (已由 ipc 偵測)")}");
            }

            var peers = tracker.Tick(now, probe);

            // 診斷：記下每位隊友第一次連上的時間與來源，用來比較兩種偵測方式的時機。
            foreach (var p in peers.Where(p => p.Connected && connectedLogged.Add(p.SteamId64)))
                Log.Info($"[connected] {p.SteamId64} \"{p.Name}\" via={p.DetectedBy} api={p.Api} relayed={p.Relayed} " +
                         $"detected+{(now - p.FirstSeenUtc).TotalSeconds:0.0}s");

            if (probe.LegacyPeerWithoutEtw && !etw.Running && EtwPingMonitor.IsElevated)
            {
                try { etw.Start(); }
                catch (Exception ex) { Log.Error("ETW start failed", ex); }
            }

            var status = new WorkerStatus
            {
                SteamApiReady = true,
                LogIpc = selfTest.GetState(now),
                IsElevated = EtwPingMonitor.IsElevated,
                NeedsElevation = probe.LegacyPeerWithoutEtw && !EtwPingMonitor.IsElevated,
            };
            var report = Report(status, peers);

            if (pipe is not null)
            {
                if (!Send(pipe, report)) break; // App 已關閉
            }
            else if (now - lastDebugDump > TimeSpan.FromSeconds(5))
            {
                Log.Info(WorkerProtocol.Serialize(report));
                lastDebugDump = now;
            }

            Thread.Sleep(TickInterval);
        }
    }

    private static IEnumerable<CoplayEntry> ReadCoplayList()
    {
        int count = SteamFriends.GetCoplayFriendCount();
        for (int i = 0; i < count; i++)
        {
            var id = SteamFriends.GetCoplayFriend(i);
            yield return new CoplayEntry(
                (ulong)id,
                SteamFriends.GetFriendCoplayTime(id),
                (uint)SteamFriends.GetFriendCoplayGame(id));
        }
    }

    private static WorkerReport Report(WorkerStatus status, IReadOnlyList<PeerSnapshot> peers) =>
        new() { TimestampUtc = DateTime.UtcNow, Status = status, Peers = peers };

    private static bool Send(StreamWriter? pipe, WorkerReport report)
    {
        if (pipe is null) return true;
        try
        {
            pipe.WriteLine(WorkerProtocol.Serialize(report));
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static StreamWriter? ConnectPipe(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var client = new NamedPipeClientStream(".", name, PipeDirection.Out);
        client.Connect(10_000);
        return new StreamWriter(client) { AutoFlush = true };
    }

    private static Process? FindProcess(string? pid)
    {
        if (!int.TryParse(pid, out int id)) return null;
        try { return Process.GetProcessById(id); }
        catch (ArgumentException) { return null; }
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var d = new Dictionary<string, string>();
        for (int i = 0; i + 1 < args.Length; i += 2) d[args[i]] = args[i + 1];
        return d;
    }
}
