using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Il2CppInterop.Runtime;
using Il2CppSteamworks;
using StarTruckMP.Client.Synchronization;

namespace StarTruckMP.Client.Steam;

/// <summary>
/// Steam lobby/invite session layer for App ID 2380050.
/// Gameplay sync stays on the LiteNetLib dedicated server.
/// Isolated so Steamworks types are only JIT-compiled when Steam is present.
/// </summary>
internal static class SteamLobbyHelper
{
    private const string KeyAddress = "ServerAddress";
    private const string KeyPort = "ServerPort";
    private const string KeyVersion = "ModVersion";
    private const string KeyName = "ModName";

    private static bool _started;
    private static CSteamID _lobbyId;
    private static Callback<LobbyCreated_t> _lobbyCreated;
    private static Callback<GameLobbyJoinRequested_t> _joinRequested;
    private static Callback<LobbyEnter_t> _lobbyEnter;
    private static Callback<LobbyDataUpdate_t> _lobbyDataUpdate;
    private static CallResult<LobbyCreated_t> _lobbyCreatedCall;
    private static CallResult<LobbyMatchList_t> _lobbyListCall;
    private static readonly List<FriendLobbyInfo> _friendLobbies = new();
    private static string _listStatus = "idle";

    public static bool InLobby => _lobbyId.m_SteamID != 0;
    public static ulong LobbyId => _lobbyId.m_SteamID;
    public static string ListStatus => _listStatus;
    public static IReadOnlyList<FriendLobbyInfo> FriendLobbies => _friendLobbies;

    public static bool SteamReady
    {
        get
        {
            try
            {
                return SteamAPI.IsSteamRunning() && SteamUser.BLoggedOn();
            }
            catch
            {
                return false;
            }
        }
    }

    public static int PlayerCount
    {
        get
        {
            if (!InLobby) return 0;
            try
            {
                return SteamMatchmaking.GetNumLobbyMembers(_lobbyId);
            }
            catch
            {
                return 0;
            }
        }
    }

    public static void Start()
    {
        if (_started) return;
        if (App.EnableSteamLobby == null || !App.EnableSteamLobby.Value)
        {
            App.Log.LogInfo("[SteamLobby] Disabled in config.");
            return;
        }

        try
        {
            if (!SteamAPI.IsSteamRunning() || !SteamUser.BLoggedOn())
            {
                App.Log.LogWarning("[SteamLobby] Steam is not ready, lobby support skipped.");
                return;
            }

            _lobbyCreated = Callback<LobbyCreated_t>.Create(
                DelegateSupport.ConvertDelegate<Callback<LobbyCreated_t>.DispatchDelegate>(
                    new Action<LobbyCreated_t>(result => OnLobbyCreated(result, false))));
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(
                DelegateSupport.ConvertDelegate<Callback<GameLobbyJoinRequested_t>.DispatchDelegate>(
                    new Action<GameLobbyJoinRequested_t>(OnJoinRequested)));
            _lobbyEnter = Callback<LobbyEnter_t>.Create(
                DelegateSupport.ConvertDelegate<Callback<LobbyEnter_t>.DispatchDelegate>(
                    new Action<LobbyEnter_t>(OnLobbyEnter)));
            _lobbyDataUpdate = Callback<LobbyDataUpdate_t>.Create(
                DelegateSupport.ConvertDelegate<Callback<LobbyDataUpdate_t>.DispatchDelegate>(
                    new Action<LobbyDataUpdate_t>(OnLobbyDataUpdate)));
            _started = true;
            App.Log.LogInfo("[SteamLobby] Listening for Steam lobbies and invites on App ID 2380050.");
        }
        catch (Exception ex)
        {
            App.Log.LogError("[SteamLobby] Failed to start: " + ex);
        }
    }

    public static void Tick()
    {
        if (!_started)
        {
            if (App.EnableSteamLobby != null && App.EnableSteamLobby.Value)
            {
                try
                {
                    if (SteamAPI.IsSteamRunning() && SteamUser.BLoggedOn())
                        Start();
                }
                catch
                {
                    // Steamworks may not be ready on the first frames.
                }
            }
            return;
        }

        try
        {
            SteamAPI.RunCallbacks();
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("[SteamLobby] RunCallbacks failed: " + ex.Message);
        }
    }

    public static void HostLobby()
    {
        if (!_started) Start();
        if (!_started) return;

        try
        {
            if (InLobby)
            {
                AdvertiseServer();
                App.Log.LogInfo("[SteamLobby] Already hosting lobby " + _lobbyId.m_SteamID);
                return;
            }

            var call = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, 8);
            _lobbyCreatedCall = CallResult<LobbyCreated_t>.Create(
                DelegateSupport.ConvertDelegate<CallResult<LobbyCreated_t>.APIDispatchDelegate>(
                    new Action<LobbyCreated_t, bool>(OnLobbyCreated)));
            _lobbyCreatedCall.Set(call);
            App.Log.LogInfo("[SteamLobby] Creating friends-only lobby...");
        }
        catch (Exception ex)
        {
            App.Log.LogError("[SteamLobby] CreateLobby failed: " + ex);
        }
    }

    public static void InviteFriends()
    {
        if (!InLobby)
        {
            HostLobby();
            App.Log.LogWarning("[SteamLobby] Lobby is not ready yet. Host first, then invite.");
            return;
        }

        try
        {
            AdvertiseServer();
            SteamFriends.ActivateGameOverlayInviteDialog(_lobbyId);
            App.Log.LogInfo("[SteamLobby] Opened Steam invite overlay.");
        }
        catch (Exception ex)
        {
            App.Log.LogError("[SteamLobby] Invite overlay failed: " + ex);
        }
    }

    public static void LeaveLobby()
    {
        if (!InLobby) return;
        try
        {
            SteamMatchmaking.LeaveLobby(_lobbyId);
            App.Log.LogInfo("[SteamLobby] Left lobby " + _lobbyId.m_SteamID);
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("[SteamLobby] LeaveLobby failed: " + ex.Message);
        }
        _lobbyId = default;
    }

    public static void RequestFriendLobbies()
    {
        if (!_started) Start();
        if (!_started)
        {
            _listStatus = "Steam is not ready";
            return;
        }

        try
        {
            _friendLobbies.Clear();
            _listStatus = "searching";
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(32);
            var call = SteamMatchmaking.RequestLobbyList();
            _lobbyListCall = CallResult<LobbyMatchList_t>.Create(
                DelegateSupport.ConvertDelegate<CallResult<LobbyMatchList_t>.APIDispatchDelegate>(
                    new Action<LobbyMatchList_t, bool>(OnLobbyMatchList)));
            _lobbyListCall.Set(call);
            App.Log.LogInfo("[SteamLobby] Requesting Star Trucker MP ReBorn friend lobbies...");
        }
        catch (Exception ex)
        {
            _listStatus = "search failed";
            App.Log.LogError("[SteamLobby] RequestLobbyList failed: " + ex);
        }
    }

    public static void JoinFriendLobby(ulong lobbyId)
    {
        if (lobbyId == 0) return;
        if (!_started) Start();
        if (!_started) return;

        try
        {
            if (InLobby)
                LeaveLobby();
            App.Log.LogInfo("[SteamLobby] Joining lobby " + lobbyId);
            SteamMatchmaking.JoinLobby(new CSteamID(lobbyId));
        }
        catch (Exception ex)
        {
            App.Log.LogError("[SteamLobby] JoinFriendLobby failed: " + ex);
        }
    }

    public static string MemberNames()
    {
        if (!InLobby) return "(none)";
        try
        {
            var count = SteamMatchmaking.GetNumLobbyMembers(_lobbyId);
            if (count <= 0) return "(none)";
            var names = new List<string>(count);
            for (var i = 0; i < count; i++)
            {
                var member = SteamMatchmaking.GetLobbyMemberByIndex(_lobbyId, i);
                var name = SteamFriends.GetFriendPersonaName(member);
                if (string.IsNullOrWhiteSpace(name) || name == "[unknown]")
                    name = member.m_SteamID.ToString();
                names.Add(name);
            }
            return string.Join(", ", names);
        }
        catch (Exception ex)
        {
            return "unavailable (" + ex.Message + ")";
        }
    }

    public static string AdvertisedEndpoint()
    {
        if (!InLobby) return "(none)";
        try
        {
            var address = SteamMatchmaking.GetLobbyData(_lobbyId, KeyAddress);
            var port = SteamMatchmaking.GetLobbyData(_lobbyId, KeyPort);
            if (string.IsNullOrWhiteSpace(address))
                return "(none)";
            return address + ":" + (string.IsNullOrWhiteSpace(port) ? "?" : port);
        }
        catch
        {
            return "(none)";
        }
    }

    public static string GetReachableAdvertiseAddress()
    {
        var address = App.ServerAddress?.Value?.Trim() ?? string.Empty;
        if (!IsLocalAddress(address))
            return address;

        var lan = GetLanIPv4();
        return string.IsNullOrWhiteSpace(lan) ? "127.0.0.1" : lan;
    }

    public static bool IsOurLobbyName(string modName)
    {
        return string.Equals(modName, PluginInfo.PLUGIN_NAME, StringComparison.Ordinal) ||
               string.Equals(modName, PluginInfo.PLUGIN_NAME_LEGACY, StringComparison.Ordinal);
    }

    public static bool IsLocalAddress(string address)
    {
        if (string.IsNullOrWhiteSpace(address))
            return false;
        return address.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
               address.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
               address.Equals("::1", StringComparison.OrdinalIgnoreCase);
    }

    private static void OnLobbyCreated(LobbyCreated_t result, bool ioFailure)
    {
        if (ioFailure || result.m_eResult != EResult.k_EResultOK)
        {
            App.Log.LogError("[SteamLobby] Lobby create failed: " + result.m_eResult);
            return;
        }

        _lobbyId = new CSteamID(result.m_ulSteamIDLobby);
        AdvertiseServer();
        App.Log.LogInfo("[SteamLobby] Hosting lobby " + _lobbyId.m_SteamID +
                        " -> " + GetReachableAdvertiseAddress() + ":" + App.ServerPort.Value);
    }

    private static void OnJoinRequested(GameLobbyJoinRequested_t request)
    {
        try
        {
            App.Log.LogInfo("[SteamLobby] Join requested for lobby " + request.m_steamIDLobby.m_SteamID);
            SteamMatchmaking.JoinLobby(request.m_steamIDLobby);
        }
        catch (Exception ex)
        {
            App.Log.LogError("[SteamLobby] JoinLobby failed: " + ex);
        }
    }

    private static void OnLobbyEnter(LobbyEnter_t result)
    {
        _lobbyId = new CSteamID(result.m_ulSteamIDLobby);
        var owner = SteamMatchmaking.GetLobbyOwner(_lobbyId);
        var local = SteamUser.GetSteamID();
        if (owner == local)
        {
            AdvertiseServer();
            App.Log.LogInfo("[SteamLobby] Entered own lobby " + _lobbyId.m_SteamID);
            return;
        }

        var address = SteamMatchmaking.GetLobbyData(_lobbyId, KeyAddress);
        var port = SteamMatchmaking.GetLobbyData(_lobbyId, KeyPort);
        if (string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(port))
        {
            App.Log.LogWarning("[SteamLobby] Lobby is missing server address metadata.");
            SteamMatchmaking.RequestLobbyData(_lobbyId);
            return;
        }

        ApplyJoinedEndpoint(address, port);
    }

    private static void OnLobbyDataUpdate(LobbyDataUpdate_t update)
    {
        if (update.m_bSuccess == 0)
            return;

        var lobby = new CSteamID(update.m_ulSteamIDLobby);
        if (InLobby && lobby == _lobbyId)
        {
            var owner = SteamMatchmaking.GetLobbyOwner(_lobbyId);
            if (owner != SteamUser.GetSteamID())
            {
                var address = SteamMatchmaking.GetLobbyData(_lobbyId, KeyAddress);
                var port = SteamMatchmaking.GetLobbyData(_lobbyId, KeyPort);
                if (!string.IsNullOrWhiteSpace(address) && !string.IsNullOrWhiteSpace(port) &&
                    (App.ServerAddress.Value != address || App.ServerPort.Value != port))
                {
                    ApplyJoinedEndpoint(address, port);
                }
            }
        }

        RefreshListedLobby(lobby);
    }

    private static void OnLobbyMatchList(LobbyMatchList_t result, bool ioFailure)
    {
        try
        {
            _friendLobbies.Clear();
            if (ioFailure)
            {
                _listStatus = "search failed";
                App.Log.LogWarning("[SteamLobby] Lobby list request failed.");
                return;
            }

            var matching = result.m_nLobbiesMatching;
            var count = matching > 32u ? 32 : (int)matching;
            for (var i = 0; i < count; i++)
            {
                var lobby = SteamMatchmaking.GetLobbyByIndex(i);
                SteamMatchmaking.RequestLobbyData(lobby);
                RefreshListedLobby(lobby);
            }

            _listStatus = _friendLobbies.Count == 0 ? "no friend lobbies" : _friendLobbies.Count + " lobby(s)";
            App.Log.LogInfo("[SteamLobby] Friend lobby list: " + _listStatus);
        }
        catch (Exception ex)
        {
            _listStatus = "search failed";
            App.Log.LogError("[SteamLobby] Lobby list handling failed: " + ex);
        }
    }

    private static void RefreshListedLobby(CSteamID lobby)
    {
        try
        {
            var modName = SteamMatchmaking.GetLobbyData(lobby, KeyName);
            if (!IsOurLobbyName(modName))
                return;

            var owner = SteamMatchmaking.GetLobbyOwner(lobby);
            var ownerName = SteamFriends.GetFriendPersonaName(owner);
            if (string.IsNullOrWhiteSpace(ownerName) || ownerName == "[unknown]")
                ownerName = owner.m_SteamID.ToString();

            var info = new FriendLobbyInfo
            {
                LobbyId = lobby.m_SteamID,
                OwnerName = ownerName,
                Address = SteamMatchmaking.GetLobbyData(lobby, KeyAddress),
                Port = SteamMatchmaking.GetLobbyData(lobby, KeyPort),
                Members = SteamMatchmaking.GetNumLobbyMembers(lobby)
            };

            for (var i = 0; i < _friendLobbies.Count; i++)
            {
                if (_friendLobbies[i].LobbyId == info.LobbyId)
                {
                    _friendLobbies[i] = info;
                    return;
                }
            }

            _friendLobbies.Add(info);
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("[SteamLobby] Could not read lobby " + lobby.m_SteamID + ": " + ex.Message);
        }
    }

    private static void ApplyJoinedEndpoint(string address, string port)
    {
        App.SetServerEndpoint(address, port);
        App.Log.LogInfo("[SteamLobby] Joined lobby. Dedicated server set to " + address + ":" + port);
        Plugin.ReauthenticateSteam();
        Network.RequestReconnect();
    }

    private static void AdvertiseServer()
    {
        if (!InLobby) return;
        var address = GetReachableAdvertiseAddress();
        SteamMatchmaking.SetLobbyData(_lobbyId, KeyAddress, address);
        SteamMatchmaking.SetLobbyData(_lobbyId, KeyPort, App.ServerPort.Value);
        SteamMatchmaking.SetLobbyData(_lobbyId, KeyVersion, PluginInfo.PLUGIN_VERSION);
        SteamMatchmaking.SetLobbyData(_lobbyId, KeyName, PluginInfo.PLUGIN_NAME);
        SteamMatchmaking.SetLobbyJoinable(_lobbyId, true);
        App.Log.LogInfo("[SteamLobby] Advertised dedicated server " + address + ":" + App.ServerPort.Value);
    }

    private static string GetLanIPv4()
    {
        try
        {
            string fallback = null;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                foreach (var addr in nic.GetIPProperties().UnicastAddresses)
                {
                    if (addr.Address.AddressFamily != AddressFamily.InterNetwork)
                        continue;
                    var ip = addr.Address.ToString();
                    if (IPAddress.IsLoopback(addr.Address) || ip.StartsWith("169.254.", StringComparison.Ordinal))
                        continue;
                    if (IsPrivateIPv4(ip))
                        return ip;
                    fallback ??= ip;
                }
            }

            return fallback;
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("[SteamLobby] LAN address lookup failed: " + ex.Message);
            return null;
        }
    }

    private static bool IsPrivateIPv4(string ip)
    {
        return ip.StartsWith("10.", StringComparison.Ordinal) ||
               ip.StartsWith("192.168.", StringComparison.Ordinal) ||
               ip.StartsWith("172.16.", StringComparison.Ordinal) ||
               ip.StartsWith("172.17.", StringComparison.Ordinal) ||
               ip.StartsWith("172.18.", StringComparison.Ordinal) ||
               ip.StartsWith("172.19.", StringComparison.Ordinal) ||
               ip.StartsWith("172.2", StringComparison.Ordinal) ||
               ip.StartsWith("172.30.", StringComparison.Ordinal) ||
               ip.StartsWith("172.31.", StringComparison.Ordinal);
    }
}

internal sealed class FriendLobbyInfo
{
    public ulong LobbyId;
    public string OwnerName;
    public string Address;
    public string Port;
    public int Members;
}
