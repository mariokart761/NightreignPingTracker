using System.Net;
using NPT.Core;
using NPT.Core.Peers;
using Steamworks;

namespace NPT.SteamWorker;

/// <summary>
/// 以 Steamworks 查詢隊友連線。先試新版 ISteamNetworkingMessages，
/// 不行再試舊版 ISteamNetworking（ping 由 ETW 量測）。
/// </summary>
internal sealed class SteamPeerProbe : IPeerProbe
{
    /// <summary>SteamNetConnectionInfo_t.m_nFlags：k_nSteamNetworkConnectionInfoFlags_Relayed。</summary>
    private const int ConnectionInfoFlagRelayed = 16;

    private readonly EtwPingMonitor _etw;
    private readonly Dictionary<ulong, ulong> _legacyEndpoints = new();
    private readonly HashSet<ulong> _nameRequested = new();

    /// <summary>出現過舊版 API 的隊友，但無法啟動 ETW（沒有系統管理員權限）。</summary>
    public bool LegacyPeerWithoutEtw { get; private set; }

    public SteamPeerProbe(EtwPingMonitor etw) => _etw = etw;

    public ProbeResult Probe(ulong steamId64)
    {
        var sid = new CSteamID(steamId64);

        // 新版 API
        var identity = new SteamNetworkingIdentity();
        identity.SetSteamID(sid);
        var state = SteamNetworkingMessages.GetSessionConnectionInfo(
            ref identity, out SteamNetConnectionInfo_t info, out SteamNetConnectionRealTimeStatus_t rt);

        if (state is ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected
                  or ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting)
        {
            bool connected = state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected;
            return new ProbeResult(
                Connected: true,
                Api: PeerApiKind.NetworkingMessages,
                PingMs: connected && rt.m_nPing >= 0 ? rt.m_nPing : null,
                Quality: connected && rt.m_flConnectionQualityLocal >= 0 ? rt.m_flConnectionQualityLocal : null,
                Relayed: (info.m_nFlags & ConnectionInfoFlagRelayed) != 0);
        }

        // 舊版 API
        if (SteamNetworking.GetP2PSessionState(sid, out P2PSessionState_t s)
            && s.m_eP2PSessionError == 0
            && (s.m_bConnectionActive != 0 || s.m_bConnecting != 0))
        {
            double? ping = null, quality = null;
            if (_etw.Running)
            {
                var ip = new IPAddress(BitConverter.GetBytes(s.m_nRemoteIP).Reverse().ToArray());
                ulong key = EtwPingMonitor.Key(ip, s.m_nRemotePort);
                if (!_legacyEndpoints.TryGetValue(steamId64, out var oldKey) || oldKey != key)
                {
                    if (_legacyEndpoints.ContainsKey(steamId64)) _etw.Unregister(oldKey);
                    _legacyEndpoints[steamId64] = key;
                    _etw.Register(key);
                }
                (ping, var jitter) = _etw.Get(key);
                if (jitter is { } j) quality = 1d / (0.01d * j + 1d);
            }
            else
            {
                LegacyPeerWithoutEtw = true;
            }

            return new ProbeResult(true, PeerApiKind.LegacyNetworking, ping, quality, s.m_bUsingRelay != 0);
        }

        return new ProbeResult(false, PeerApiKind.Unknown);
    }

    public string GetName(ulong steamId64)
    {
        var sid = new CSteamID(steamId64);
        if (_nameRequested.Add(steamId64))
            SteamFriends.RequestUserInformation(sid, true); // true = 只要名稱
        return SteamFriends.GetFriendPersonaName(sid);
    }

    public void Forget(ulong steamId64)
    {
        if (_legacyEndpoints.Remove(steamId64, out var key)) _etw.Unregister(key);
        _nameRequested.Remove(steamId64);
    }
}
