using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using MelonLoader;
using StarTruckMP.Client.Authentication;
using StarTruckMP.Client.Components;
using StarTruckMP.Client.Http;
using StarTruckMP.Client.Steam;
using StarTruckMP.Client.Synchronization;
using StarTruckMP.Client.UI;
using StarTruckMP.Shared.Cmd.Api;
using StarTruckMP.Shared.Dto.Api;
using UnityEngine;

namespace StarTruckMP.Client;

public class Plugin : MelonMod
{
    internal static MelonLog Log;

    private static GameObject _root;

    /// <summary>Global access to the Xbox auth manager. Available after OnInitializeMelon().</summary>
    private static XboxAuthManager XboxAuth => GdkTickerComponent.AuthManager;

    public override void OnInitializeMelon()
    {
        Log = new MelonLog();

        // For some reason the assembly System.Collections.Immutable is not being autoloaded by the runtime,
        // so we need to force this behavior.
        HookAssemblyResolver();

        App.Log = Log;
        App.Configure();
        UI.LiveDebug.Init();
        UI.LocalServerHost.EnsureStarted();
        UI.ShutdownCheck.Init();

        SetupXboxAuth();
        SetupSteamAuth();
        SetupSteamLobby();
        SetupComponents();
        SetupUI();

        Network.SetupConnection();

        Log.LogInfo($"{PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION} by {PluginInfo.PLUGIN_AUTHOR} loaded.");

        #if DEBUG
        OverlayManager.MessageReceived += (type, payload) =>
        {
            if (type == "overlayLoaded")
                App.Log.LogInfo("[Overlay] Overlay has loaded and is ready to receive messages.");
        };
        #endif
    }

    public override void OnUpdate()
    {
        var auth = XboxAuth;
        if (auth != null && !auth.IsSignedIn && !auth.IsSigningIn)
            auth.SignIn();

        SteamLobbyHelper.Tick();

        if (Input.GetKeyDown(KeyCode.F4))
            UI.CoOpMenu.HostFromShortcut();
        if (Input.GetKeyDown(KeyCode.F5))
            SteamLobbyHelper.InviteFriends();
    }

    public override void OnApplicationQuit()
    {
        ShutdownSession();
    }

    public override void OnDeinitializeMelon()
    {
        ShutdownSession();
    }

    private static void ShutdownSession()
    {
        SteamLobbyHelper.LeaveLobby();
        UI.ShutdownCheck.Run();
        App.Category?.SaveToFile(false);
    }

    private void SetupUI()
    {
        OverlayManager.Launch();
        // Navigation is deferred until a session token is obtained from auth.
    }

    private void SetupComponents()
    {
        ClassInjector.RegisterTypeInIl2Cpp<TruckControllerComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<GameEventsComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<NetworkEventsComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<RunCodeComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<CbRadioPttComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<CbRadioSpeakerComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<LiveDebugComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<CoOpMenuComponent>();

        _root ??= CreateRoot();
        _root.AddComponent<GameEventsComponent>();
        _root.AddComponent<NetworkEventsComponent>();
        _root.AddComponent<RunCodeComponent>();
        _root.AddComponent<LiveDebugComponent>();
        _root.AddComponent<CoOpMenuComponent>();
    }

    /// <summary>
    /// Re-authenticates with Steam against the current dedicated-server address.
    /// Used when Host Dedicated, Direct Connect, or a lobby join changes the endpoint.
    /// </summary>
    public static void ReauthenticateSteam()
    {
        if (!HasAssembly("Il2Cppcom.rlabrecque.steamworks.net") &&
            !HasAssembly("com.rlabrecque.steamworks.net"))
            return;

        StartAttachedThread(SteamAuthHelper.Restart);
    }

    #region Steam auth

    private void SetupSteamAuth()
    {
        if (!HasAssembly("Il2Cppcom.rlabrecque.steamworks.net") &&
            !HasAssembly("com.rlabrecque.steamworks.net"))
        {
            Log.LogInfo("Steamworks.NET not found, skipping Steam authentication setup.");
            return;
        }

        // Delegate to the isolated helper so the CLR never JIT-compiles Steamworks
        // types on platforms where the assembly is absent (e.g. Xbox Game Pass).
        StartAttachedThread(SteamAuthHelper.Run);
    }

    private void SetupSteamLobby()
    {
        if (!HasAssembly("Il2Cppcom.rlabrecque.steamworks.net") &&
            !HasAssembly("com.rlabrecque.steamworks.net"))
        {
            Log.LogInfo("Steamworks.NET not found, skipping Steam lobby setup.");
            return;
        }

        Log.LogInfo("Steam lobby support armed. Use Co-Op on the main menu or pause menu, or F4 to host and F5 to invite.");
    }

    #endregion
    
    #region Xbox auth

    private void SetupXboxAuth()
    {
        // Check if XGamingRuntime is loaded, that means we're on Xbox Game Pass version
        if (!HasAssembly("XGamingRuntime") && !HasAssembly("Il2CppXGamingRuntime"))
        {
            Log.LogInfo("XGamingRuntime not found, skipping Xbox authentication setup.");
            return;
        }
        
        ClassInjector.RegisterTypeInIl2Cpp<GdkTickerComponent>();
        _root ??= CreateRoot();
        _root.AddComponent<GdkTickerComponent>(); // Awake() runs synchronously → AuthManager is set

        // Wire events now that AuthManager is ready.
        XboxAuth.OnError += msg => Log.LogError("[Auth] " + msg);
        XboxAuth.OnSignedIn += (_, _) =>
        {
            // Once signed in, request the XBL3.0 token.
            // "userpresence.xboxlive.com" is confirmed to work with Star Trucker's Xbox Live config.
            XboxAuth.RequestXblToken();
        };
        XboxAuth.OnXblToken += token =>
        {
            // Capture values — Auth properties are accessed from the game thread,
            // but the HTTP call runs on a background thread to avoid blocking the game loop.
            var xuid = XboxAuth.Xuid;
            var gamertag = XboxAuth.Gamertag;
            StartAttachedThread(() => SendXboxAuth(xuid, gamertag, token));
        };
    }

    /// <summary>
    /// POST /api/auth/xbox  with the following JSON body:
    /// {
    ///   "xuid":     "2535412345678901",
    ///   "gamertag": "PlayerName",
    ///   "token":    "XBL3.0 x={uhs};{jwt}"
    /// }
    ///
    /// Server-side token validation:
    ///   1. Split the token on ';' → take the JWT part (index 1).
    ///   2. Fetch Microsoft's public keys:
    ///        GET https://xsts.auth.xboxlive.com/xsts/properties/x509certs
    ///   3. Verify the JWT RS256 signature with those keys.
    ///   4. Extract XUID from the JWT claims and compare with the posted xuid field.
    /// </summary>
    private static void SendXboxAuth(ulong xuid, string gamertag, string xblToken)
    {
        var url = $"https://{App.ServerAddress.Value}:{App.ServerPortText}/api/auth/xbox";
        try
        {
            var cmd = new XboxAuthCmd
            {
                Xuid = xuid,
                Gamertag = gamertag,
                XblToken = xblToken
            };

            TicketAuthenticationDto body;
            if (SteamRelay.IsClient)
            {
                url = "steam-relay:/api/auth/xbox";
                if (!SteamRelay.Post("/api/auth/xbox", JsonSerializer.Serialize(cmd), out var status, out var raw) || status != 200)
                {
                    Log.LogWarning("[Auth] Steam Relay authentication failed, retrying in 5 seconds...");
                    Thread.Sleep(5000);
                    StartAttachedThread(() => SendXboxAuth(xuid, gamertag, xblToken));
                    return;
                }

                body = JsonSerializer.Deserialize<TicketAuthenticationDto>(raw, App.JsonReaderOptions);
            }
            else
            {
                using var content = new StringContent(JsonSerializer.Serialize(cmd), Encoding.UTF8, "application/json");
                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Content = content;
                using var response = HttpFactory.Create().Send(request);

                Log.LogInfo("[Auth] Server responded " + (int)response.StatusCode);
                if (response.StatusCode != HttpStatusCode.OK)
                {
                    // sometimes the Xbox API is not updated real-time, we can repeat this request
                    Log.LogWarning("[Auth] Authentication failed, retrying in 5 seconds...");
                    Thread.Sleep(5000);
                    StartAttachedThread(() => SendXboxAuth(xuid, gamertag, xblToken));
                    return;
                }

                using var stream = response.Content.ReadAsStream();
                body = JsonSerializer.Deserialize<TicketAuthenticationDto>(stream, App.JsonReaderOptions);
            }
            App.Log.LogInfo($"[Auth] Token: {body?.Token}");

            if (body?.Token == null) return;
            PlayerState.Token = body.Token;

            if (!string.IsNullOrEmpty(body.ServerPublicKey))
            {
                try
                {
                    PlayerState.ServerPublicKey = Convert.FromBase64String(body.ServerPublicKey);
                    App.Log.LogInfo("[Auth] Xbox - server public key stored for ECDH.");
                }
                catch (Exception ex)
                {
                    App.Log.LogError("[Auth] Xbox - failed to decode server public key: " + ex.Message);
                }
            }
            else
            {
                App.Log.LogWarning("[Auth] Xbox - server did not return a public key; UDP encryption will not be established.");
            }

            OverlayManager.SetSessionTokenAndNavigate(
                body.Token,
                $"https://{App.ServerAddress.Value}:{App.ServerPortText}/overlay");
        }
        catch (Exception ex)
        {
            Log.LogError($"[Auth] HTTP request failed: ({url})");
            Log.LogError(ex);

            Log.LogWarning("[Auth] Authentication failed, retrying in 5 seconds...");
            Thread.Sleep(5000);
            StartAttachedThread(() => SendXboxAuth(xuid, gamertag, xblToken));
        }
    }

    #endregion

    #region Force Assembly Load

    private static readonly string[] ManagedAssemblyNames =
    [
        "System.Collections.Immutable",
        "Microsoft.Extensions.Primitives",
        "System.Reflection.Metadata"
    ];

    private static void HookAssemblyResolver()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            var requested = new AssemblyName(args.Name);
            if (!IsManagedAssembly(requested.Name))
                return null;

            // MelonLoader already has these runtime assemblies. Loading the
            // MessagePack 8.0 copies from the mod folder makes the resolver throw.
            var existing = FindLoadedAssembly(requested.Name, requested.Version)
                           ?? FindLoadedAssembly(requested.Name);
            if (existing != null)
                return existing;

            try
            {
                return Assembly.Load(new AssemblyName(requested.Name));
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Could not bind {requested.Name} {requested.Version}: {ex.Message}");
                return null;
            }
        };

        // Force preload to make sure later serializer initialization binds to these copies.
        foreach (var assemblyName in ManagedAssemblyNames)
            TryPreloadAssembly(assemblyName);
    }

    private static bool IsManagedAssembly(string name)
    {
        foreach (var managed in ManagedAssemblyNames)
            if (string.Equals(name, managed, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static Assembly FindLoadedAssembly(string assemblyName, Version requiredVersion = null)
    {
        return FindAssembly(requiredVersion, assemblyName);
    }

    private static void TryPreloadAssembly(string assemblyName)
    {
        var loaded = FindLoadedAssembly(assemblyName);
        if (loaded == null)
        {
            try
            {
                loaded = Assembly.Load(new AssemblyName(assemblyName));
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Runtime copy of {assemblyName} was not loaded: {ex.Message}");
                return;
            }
        }

        Log.LogInfo($"Using runtime {assemblyName} {loaded.GetName().Version}.");
    }

    #endregion
    
    /// <summary>
    /// Starts a background thread that is attached to the IL2CPP domain, preventing
    /// "GC: Collecting from unknown thread" errors when IL2CPP objects are used
    /// from threads not created by the IL2CPP runtime.
    /// </summary>
    public static void StartAttachedThread(Action action)
    {
        new Thread(() =>
        {
            var domain = IL2CPP.il2cpp_domain_get();
            var thread = IL2CPP.il2cpp_thread_attach(domain);
            try
            {
                action();
            }
            finally
            {
                IL2CPP.il2cpp_thread_detach(thread);
            }
        }) { IsBackground = true }.Start();
    }

    private static GameObject CreateRoot()
    {
        var root = new GameObject(PluginInfo.PLUGIN_NAME);
        UnityEngine.Object.DontDestroyOnLoad(root);
        root.hideFlags = HideFlags.HideAndDontSave;
        return root;
    }

    private static bool HasAssembly(string assemblyName)
    {
        return FindAssembly(null, assemblyName) != null;
    }

    private static Assembly FindAssembly(Version requiredVersion, string assemblyName)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!string.Equals(asm.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (requiredVersion == null || asm.GetName().Version == requiredVersion)
                return asm;
        }

        return null;
    }
}
