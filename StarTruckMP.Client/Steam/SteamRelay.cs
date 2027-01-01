using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppSteamworks;
using StarTruckMP.Client.Http;

namespace StarTruckMP.Client.Steam;

/// <summary>
/// Carries friend HTTP auth and LiteNetLib UDP through Steam P2P relay.
/// The host still runs the local dedicated server. Friends do not need the
/// host LAN address or an opened port.
/// </summary>
internal static class SteamRelay
{
    private const int UdpChannel = 0;
    private const int HttpChannel = 1;
    private const int MaxPacket = 64 * 1024;

    private static readonly ConcurrentQueue<OutboundPacket> Outbound = new();
    private static readonly ConcurrentDictionary<uint, PendingHttp> Pending = new();
    private static readonly Dictionary<ulong, HostPeer> HostPeers = new();
    private static readonly object Sync = new();

    private static Callback<P2PSessionRequest_t> _sessionRequest;
    private static bool _started;
    private static bool _hosting;
    private static bool _client;
    private static CSteamID _hostId;
    private static UdpClient _clientUdp;
    private static IPEndPoint _clientPeer;
    private static Thread _clientUdpThread;
    private static volatile bool _clientUdpRunning;
    private static int _localUdpPort;
    private static uint _nextHttpId = 1;

    public static bool IsClient => _client;
    public static bool IsHosting => _hosting;
    public static int LocalUdpPort => _localUdpPort;

    public static string StatusText
    {
        get
        {
            if (_client) return "Steam Relay";
            if (_hosting) return "Steam Relay host";
            return "off";
        }
    }

    public static void Start()
    {
        if (_started) return;
        try
        {
            SteamNetworking.AllowP2PPacketRelay(true);
            try { SteamNetworkingUtils.InitRelayNetworkAccess(); } catch { }
            _sessionRequest = Callback<P2PSessionRequest_t>.Create(
                DelegateSupport.ConvertDelegate<Callback<P2PSessionRequest_t>.DispatchDelegate>(
                    new Action<P2PSessionRequest_t>(OnSessionRequest)));
            _started = true;
            App.Log.LogInfo("[SteamRelay] Steam P2P relay is ready.");
        }
        catch (Exception ex)
        {
            App.Log.LogError("[SteamRelay] Failed to start: " + ex);
        }
    }

    public static void StartHost()
    {
        Start();
        if (!_started) return;
        StopClient();
        _hosting = true;
        App.Log.LogInfo("[SteamRelay] Hosting Steam relay for lobby friends.");
        LiveDebugRecord("Steam Relay host started.");
    }

    public static void StartClient(CSteamID hostId)
    {
        Start();
        if (!_started || hostId.m_SteamID == 0) return;
        StopHostPeers();
        _hosting = false;
        _client = true;
        _hostId = hostId;
        EnsureClientUdp();
        SendUdp(hostId, new byte[] { 0 });
        App.Log.LogInfo("[SteamRelay] Joining host " + hostId.m_SteamID + " through Steam Relay.");
        LiveDebugRecord("Steam Relay client started.");
    }

    public static void Stop()
    {
        StopClient();
        StopHostPeers();
        _hosting = false;
        _client = false;
        _hostId = default;
    }

    public static void Tick()
    {
        if (!_started) return;
        try
        {
            DrainOutbound();
            ReadChannel(UdpChannel, OnUdpPacket);
            ReadChannel(HttpChannel, OnHttpPacket);
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("[SteamRelay] Tick failed: " + ex.Message);
        }
    }

    public static bool Post(string path, string json, out int status, out string body)
    {
        status = 0;
        body = string.Empty;
        if (!_client || _hostId.m_SteamID == 0)
            return false;

        var id = NextHttpId();
        var pending = new PendingHttp();
        Pending[id] = pending;
        try
        {
            var payload = EncodeHttpRequest(id, path ?? "/", json ?? string.Empty);
            SendHttp(_hostId, payload);
            if (!pending.Done.Wait(15000))
            {
                App.Log.LogWarning("[SteamRelay] HTTP relay timed out for " + path);
                return false;
            }

            status = pending.Status;
            body = pending.Body ?? string.Empty;
            return status > 0;
        }
        finally
        {
            Pending.TryRemove(id, out _);
            pending.Done.Dispose();
        }
    }

    private static void OnSessionRequest(P2PSessionRequest_t request)
    {
        try
        {
            if (!IsAllowedPeer(request.m_steamIDRemote))
            {
                App.Log.LogWarning("[SteamRelay] Rejected P2P session from " + request.m_steamIDRemote.m_SteamID);
                return;
            }

            SteamNetworking.AcceptP2PSessionWithUser(request.m_steamIDRemote);
            App.Log.LogInfo("[SteamRelay] Accepted P2P session from " + request.m_steamIDRemote.m_SteamID);
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("[SteamRelay] Session request failed: " + ex.Message);
        }
    }

    private static void OnUdpPacket(CSteamID remote, byte[] data)
    {
        if (!IsAllowedPeer(remote))
            return;

        if (_client && remote.m_SteamID == _hostId.m_SteamID)
        {
            SendClientUdp(data);
            return;
        }

        if (_hosting)
        {
            var peer = GetOrCreateHostPeer(remote);
            peer?.SendToServer(data);
        }
    }

    private static void OnHttpPacket(CSteamID remote, byte[] data)
    {
        if (!IsAllowedPeer(remote) || data == null || data.Length < 5)
            return;

        if (_client && remote.m_SteamID == _hostId.m_SteamID)
        {
            CompleteHttp(data);
            return;
        }

        if (_hosting)
            Plugin.StartAttachedThread(() => HandleHostHttp(remote, data));
    }

    private static void HandleHostHttp(CSteamID remote, byte[] data)
    {
        try
        {
            if (!DecodeHttpRequest(data, out var id, out var path, out var json))
                return;

            var port = App.ServerPortText;
            var url = "https://127.0.0.1:" + port + path;
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            using var response = HttpFactory.Create().Send(request);
            var body = response.Content.ReadAsStringAsync().Result;
            SendHttp(remote, EncodeHttpResponse(id, (int)response.StatusCode, body ?? string.Empty));
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("[SteamRelay] Host HTTP forward failed: " + ex.Message);
        }
    }

    private static void CompleteHttp(byte[] data)
    {
        if (!DecodeHttpResponse(data, out var id, out var status, out var body))
            return;
        if (!Pending.TryGetValue(id, out var pending))
            return;
        pending.Status = status;
        pending.Body = body;
        pending.Done.Set();
    }

    private static void EnsureClientUdp()
    {
        if (_clientUdp != null) return;
        _clientUdp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        _localUdpPort = ((IPEndPoint)_clientUdp.Client.LocalEndPoint).Port;
        _clientUdpRunning = true;
        _clientUdpThread = new Thread(ClientUdpLoop) { IsBackground = true, Name = "StarTruckMP.SteamRelay.ClientUdp" };
        _clientUdpThread.Start();
        App.Log.LogInfo("[SteamRelay] Local UDP proxy on 127.0.0.1:" + _localUdpPort);
    }

    private static void ClientUdpLoop()
    {
        while (_clientUdpRunning)
        {
            try
            {
                var remote = new IPEndPoint(IPAddress.Loopback, 0);
                var data = _clientUdp.Receive(ref remote);
                _clientPeer = remote;
                if (data != null && data.Length > 0 && _hostId.m_SteamID != 0)
                    SendUdp(_hostId, data);
            }
            catch (SocketException)
            {
                if (!_clientUdpRunning) return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (_clientUdpRunning)
                    App.Log.LogWarning("[SteamRelay] Client UDP loop: " + ex.Message);
            }
        }
    }

    private static void SendClientUdp(byte[] data)
    {
        try
        {
            if (_clientUdp == null || _clientPeer == null || data == null || data.Length == 0)
                return;
            _clientUdp.Send(data, data.Length, _clientPeer);
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("[SteamRelay] Client UDP reply failed: " + ex.Message);
        }
    }

    private static HostPeer GetOrCreateHostPeer(CSteamID remote)
    {
        lock (Sync)
        {
            if (HostPeers.TryGetValue(remote.m_SteamID, out var existing))
                return existing;

            var peer = new HostPeer(remote);
            HostPeers[remote.m_SteamID] = peer;
            peer.Start();
            App.Log.LogInfo("[SteamRelay] Opened local server path for " + remote.m_SteamID);
            return peer;
        }
    }

    private static void SendUdp(CSteamID remote, byte[] data) =>
        Outbound.Enqueue(new OutboundPacket(remote, data, UdpChannel));

    private static void SendHttp(CSteamID remote, byte[] data) =>
        Outbound.Enqueue(new OutboundPacket(remote, data, HttpChannel));

    private static void DrainOutbound()
    {
        while (Outbound.TryDequeue(out var packet))
        {
            if (packet.Data == null || packet.Data.Length == 0) continue;
            var buffer = ToIl2Cpp(packet.Data);
            SteamNetworking.SendP2PPacket(packet.Remote, buffer, (uint)packet.Data.Length, EP2PSend.k_EP2PSendReliable, packet.Channel);
        }
    }

    private static void ReadChannel(int channel, Action<CSteamID, byte[]> handler)
    {
        while (SteamNetworking.IsP2PPacketAvailable(out var size, channel))
        {
            if (size == 0 || size > MaxPacket)
            {
                var discard = new Il2CppStructArray<byte>(1);
                SteamNetworking.ReadP2PPacket(discard, 1, out _, out _, channel);
                continue;
            }

            var buffer = new Il2CppStructArray<byte>((int)size);
            if (!SteamNetworking.ReadP2PPacket(buffer, size, out var read, out var remote, channel) || read == 0)
                continue;

            var data = new byte[read];
            for (var i = 0; i < read; i++)
                data[i] = buffer[i];
            handler(remote, data);
        }
    }

    private static bool IsAllowedPeer(CSteamID remote)
    {
        if (remote.m_SteamID == 0) return false;
        if (_client && remote.m_SteamID == _hostId.m_SteamID) return true;
        if (!_hosting || !SteamLobbyHelper.InLobby) return false;
        try
        {
            var count = SteamMatchmaking.GetNumLobbyMembers(SteamLobbyHelper.LobbySteamId);
            for (var i = 0; i < count; i++)
            {
                if (SteamMatchmaking.GetLobbyMemberByIndex(SteamLobbyHelper.LobbySteamId, i).m_SteamID == remote.m_SteamID)
                    return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static uint NextHttpId()
    {
        lock (Sync)
        {
            if (_nextHttpId == 0) _nextHttpId = 1;
            return _nextHttpId++;
        }
    }

    private static Il2CppStructArray<byte> ToIl2Cpp(byte[] data)
    {
        var buffer = new Il2CppStructArray<byte>(data.Length);
        for (var i = 0; i < data.Length; i++)
            buffer[i] = data[i];
        return buffer;
    }

    private static byte[] EncodeHttpRequest(uint id, string path, string json)
    {
        var pathBytes = Encoding.UTF8.GetBytes(path);
        var bodyBytes = Encoding.UTF8.GetBytes(json);
        var packet = new byte[4 + 2 + pathBytes.Length + 4 + bodyBytes.Length];
        WriteUInt(packet, 0, id);
        packet[4] = (byte)(pathBytes.Length >> 8);
        packet[5] = (byte)pathBytes.Length;
        Buffer.BlockCopy(pathBytes, 0, packet, 6, pathBytes.Length);
        var bodyAt = 6 + pathBytes.Length;
        WriteUInt(packet, bodyAt, (uint)bodyBytes.Length);
        Buffer.BlockCopy(bodyBytes, 0, packet, bodyAt + 4, bodyBytes.Length);
        return packet;
    }

    private static bool DecodeHttpRequest(byte[] packet, out uint id, out string path, out string json)
    {
        id = 0;
        path = "/";
        json = string.Empty;
        if (packet.Length < 10) return false;
        id = ReadUInt(packet, 0);
        var pathLen = (packet[4] << 8) | packet[5];
        if (packet.Length < 10 + pathLen) return false;
        path = Encoding.UTF8.GetString(packet, 6, pathLen);
        var bodyAt = 6 + pathLen;
        var bodyLen = (int)ReadUInt(packet, bodyAt);
        if (bodyLen < 0 || packet.Length < bodyAt + 4 + bodyLen) return false;
        json = Encoding.UTF8.GetString(packet, bodyAt + 4, bodyLen);
        return true;
    }

    private static byte[] EncodeHttpResponse(uint id, int status, string body)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body ?? string.Empty);
        var packet = new byte[10 + bodyBytes.Length];
        WriteUInt(packet, 0, id);
        packet[4] = (byte)(status >> 8);
        packet[5] = (byte)status;
        WriteUInt(packet, 6, (uint)bodyBytes.Length);
        Buffer.BlockCopy(bodyBytes, 0, packet, 10, bodyBytes.Length);
        return packet;
    }

    private static bool DecodeHttpResponse(byte[] packet, out uint id, out int status, out string body)
    {
        id = 0;
        status = 0;
        body = string.Empty;
        if (packet.Length < 10) return false;
        id = ReadUInt(packet, 0);
        status = (packet[4] << 8) | packet[5];
        var bodyLen = (int)ReadUInt(packet, 6);
        if (bodyLen < 0 || packet.Length < 10 + bodyLen) return false;
        body = Encoding.UTF8.GetString(packet, 10, bodyLen);
        return true;
    }

    private static void WriteUInt(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static uint ReadUInt(byte[] buffer, int offset) =>
        ((uint)buffer[offset] << 24) | ((uint)buffer[offset + 1] << 16) | ((uint)buffer[offset + 2] << 8) | buffer[offset + 3];

    private static void StopClient()
    {
        _clientUdpRunning = false;
        try { _clientUdp?.Close(); } catch { }
        _clientUdp = null;
        _clientPeer = null;
        _localUdpPort = 0;
        _client = false;
    }

    private static void StopHostPeers()
    {
        lock (Sync)
        {
            foreach (var peer in HostPeers.Values)
                peer.Stop();
            HostPeers.Clear();
        }
        _hosting = false;
    }

    private static void LiveDebugRecord(string line)
    {
        try { StarTruckMP.Client.UI.LiveDebug.Record(line); } catch { }
    }

    private readonly struct OutboundPacket
    {
        public readonly CSteamID Remote;
        public readonly byte[] Data;
        public readonly int Channel;

        public OutboundPacket(CSteamID remote, byte[] data, int channel)
        {
            Remote = remote;
            Data = data;
            Channel = channel;
        }
    }

    private sealed class PendingHttp
    {
        public readonly ManualResetEventSlim Done = new(false);
        public int Status;
        public string Body;
    }

    private sealed class HostPeer
    {
        private readonly CSteamID _remote;
        private readonly UdpClient _udp;
        private readonly IPEndPoint _server;
        private Thread _thread;
        private volatile bool _running;

        public HostPeer(CSteamID remote)
        {
            _remote = remote;
            _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            _server = new IPEndPoint(IPAddress.Loopback, int.Parse(App.ServerPortText));
        }

        public void Start()
        {
            _running = true;
            _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "StarTruckMP.SteamRelay.HostUdp" };
            _thread.Start();
        }

        public void SendToServer(byte[] data)
        {
            try
            {
                if (!_running || data == null || data.Length == 0) return;
                if (data.Length == 1 && data[0] == 0) return;
                _udp.Send(data, data.Length, _server);
            }
            catch (Exception ex)
            {
                App.Log.LogWarning("[SteamRelay] Host UDP forward failed: " + ex.Message);
            }
        }

        public void Stop()
        {
            _running = false;
            try { _udp.Close(); } catch { }
        }

        private void ReceiveLoop()
        {
            while (_running)
            {
                try
                {
                    var remote = new IPEndPoint(IPAddress.Loopback, 0);
                    var data = _udp.Receive(ref remote);
                    if (data != null && data.Length > 0)
                        SendUdp(_remote, data);
                }
                catch (SocketException)
                {
                    if (!_running) return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (_running)
                        App.Log.LogWarning("[SteamRelay] Host UDP loop: " + ex.Message);
                }
            }
        }
    }
}
