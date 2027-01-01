#if !XGAMINGRUNTIME
using System;

namespace StarTruckMP.Client.Authentication;

/// <summary>
/// Steam MelonLoader builds do not ship an Il2Cpp XGamingRuntime assembly.
/// This stub keeps Xbox auth call sites compiling and inert.
/// </summary>
public class XboxAuthManager
{
    public bool IsSignedIn => false;
    public bool IsSigningIn => false;
    public ulong Xuid { get; private set; }
    public string Gamertag { get; private set; }
    public string XblToken { get; private set; }

    public event Action<ulong, string> OnSignedIn;
    public event Action<string> OnXblToken;
    public event Action<string> OnError;

    public void Initialize() { }

    public void Tick() { }

    public void Dispose() { }

    public void SignIn() { }

    public void RequestXblToken(string serviceUrl = "https://userpresence.xboxlive.com") { }
}
#endif
