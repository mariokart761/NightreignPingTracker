// 此檔的 STUN 封包量測方式參考 tremwil/SteamP2PInfo（MIT License）的 ETWPingMonitor.cs。
using System.Net;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;
using Microsoft.Diagnostics.Tracing.Session;

namespace NPT.SteamWorker;

/// <summary>
/// 舊版 ISteamNetworking 沒有提供 ping，改用 ETW 觀察與對端之間的 STUN 封包：
/// 送出 56 bytes、收到 68 bytes 的往返時間即為 RTT。需要系統管理員權限。
/// </summary>
internal sealed class EtwPingMonitor : IDisposable
{
    private const int StunRequestSize = 56;
    private const int StunResponseSize = 68;
    private const int SampleCount = 10;

    private sealed class Endpoint
    {
        public double PendingSendMs = -1;
        public readonly double[] Samples = new double[SampleCount];
        public int Count;
        public double LastPing = -1;
    }

    private readonly object _gate = new();
    private readonly Dictionary<ulong, Endpoint> _endpoints = new();
    private TraceEventSession? _session;
    private Thread? _thread;

    public static bool IsElevated => TraceEventSession.IsElevated() ?? false;
    public bool Running => _session is not null;

    public static ulong Key(IPAddress ip, int port)
    {
        var bytes = ip.MapToIPv4().GetAddressBytes();
        return (ulong)(uint)port << 32 | BitConverter.ToUInt32(bytes, 0);
    }

    public void Start()
    {
        if (_session is not null) return;
        if (!IsElevated) throw new InvalidOperationException("ETW 需要系統管理員權限");

        // 注意：核心 ETW session 全系統只有一個，請勿與 SteamP2PInfo 同時執行。
        _session = new TraceEventSession(KernelTraceEventParser.KernelSessionName);
        _session.EnableKernelProvider(KernelTraceEventParser.Keywords.NetworkTCPIP);
        _session.Source.Kernel.UdpIpSend += OnSend;
        _session.Source.Kernel.UdpIpRecv += OnRecv;
        _thread = new Thread(() => _session.Source.Process()) { IsBackground = true, Name = "ETW" };
        _thread.Start();
        Log.Info("ETW ping monitor started");
    }

    public void Register(ulong key)
    {
        lock (_gate) _endpoints[key] = new Endpoint();
    }

    public void Unregister(ulong key)
    {
        lock (_gate) _endpoints.Remove(key);
    }

    /// <summary>回傳 (平均 ping, 抖動)；樣本不足時回傳最後一次的 ping。</summary>
    public (double? ping, double? jitter) Get(ulong key)
    {
        lock (_gate)
        {
            if (!_endpoints.TryGetValue(key, out var ep) || ep.Count == 0) return (null, null);
            int n = Math.Min(ep.Count, SampleCount);
            if (n < 3) return (ep.LastPing, null);

            double avg = 0;
            for (int i = 0; i < n; i++) avg += ep.Samples[i];
            avg /= n;
            double variance = 0;
            for (int i = 0; i < n; i++) variance += Math.Pow(ep.Samples[i] - avg, 2);
            return (avg, Math.Sqrt(variance / n));
        }
    }

    private void OnSend(UdpIpTraceData p)
    {
        if (p.size != StunRequestSize) return;
        ulong key = Key(p.daddr, p.dport);
        lock (_gate)
        {
            if (_endpoints.TryGetValue(key, out var ep) && ep.PendingSendMs < 0)
                ep.PendingSendMs = p.TimeStampRelativeMSec;
        }
    }

    private void OnRecv(UdpIpTraceData p)
    {
        if (p.size != StunResponseSize) return;
        ulong key = Key(p.saddr, p.sport);
        lock (_gate)
        {
            if (!_endpoints.TryGetValue(key, out var ep) || ep.PendingSendMs < 0) return;
            double rtt = p.TimeStampRelativeMSec - ep.PendingSendMs;
            ep.PendingSendMs = -1;
            if (rtt is < 0 or > 5000) return;
            ep.LastPing = rtt;
            ep.Samples[ep.Count++ % SampleCount] = rtt;
        }
    }

    public void Dispose()
    {
        _session?.Stop();
        _session?.Dispose();
        _session = null;
    }
}
