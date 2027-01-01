using System.Text.Json;
using MelonLoader;

namespace StarTruckMP.Client;

public static class App
{
    public static MelonPreferences_Category Category;
    public static MelonPreferences_Entry<string> ServerAddress;
    public static MelonPreferences_Entry<string> ServerPort;
    public static MelonPreferences_Entry<string> MicrophoneDeviceName;
    public static MelonPreferences_Entry<bool> PreferSystemDefaultMicrophone;
    public static MelonPreferences_Entry<float> RadioEffectOutputGain;
    public static MelonPreferences_Entry<bool> IgnoreSslValidation;
    public static MelonPreferences_Entry<bool> EnableSteamLobby;
    public static MelonPreferences_Entry<bool> EnableDebuggers;
    public static MelonPreferences_Entry<bool> ShowLiveDebugger;
    public static MelonPreferences_Entry<bool> KillLocalServerOnGameClose;
    public static MelonPreferences_Entry<bool> StartLocalServerHidden;
    public static MelonPreferences_Entry<string> LocalServerExe;

    public static void Configure()
    {
        Category = MelonPreferences.CreateCategory("StarTruckMP-ReBorn", PluginInfo.PLUGIN_NAME);
        Category.SetFilePath("UserData/StarTruckMP-ReBorn.cfg");

        ServerAddress = Category.CreateEntry("ServerAddress", "127.0.0.1", "Server Address",
            "Star Trucker MP ReBorn dedicated server address.");
        ServerPort = Category.CreateEntry("ServerPort", "7777", "Server Port",
            "Port used by Host Local and Steam lobbies. Default 7777. Change this in G3G Mod Manager if that port is blocked, then Save and restart the game.");
        MicrophoneDeviceName = Category.CreateEntry("MicrophoneDeviceName", string.Empty, "Microphone Device Name",
            "Exact microphone device name to use. Leave empty to auto-select.");
        PreferSystemDefaultMicrophone = Category.CreateEntry("PreferSystemDefaultMicrophone", true, "Prefer System Default Microphone",
            "When auto-selecting, try the Windows default microphone before explicit devices.");
        RadioEffectOutputGain = Category.CreateEntry("RadioEffectOutputGain", 1.0f, "Radio Effect Output Gain",
            "Final output gain applied after the NWaves radio voice effect.");
        IgnoreSslValidation = Category.CreateEntry("IgnoreSslValidation", true, "Ignore SSL Validation",
            "Ignore SSL certificate validation errors. Default true for local dedicated-server testing with the self-signed certificate.");
        EnableSteamLobby = Category.CreateEntry("EnableSteamLobby", true, "Enable Steam Lobby",
            "Use Steam lobbies and invites on App ID 2380050 to share the dedicated server address.");
        EnableDebuggers = Category.CreateEntry("EnableDebuggers", false, "Enable Debuggers",
            "Turn Star Trucker MP ReBorn debug tools on or off. When on, F6 opens the live debugger, F3 inspects objects, and F8 opens overlay diagnostics.");
        ShowLiveDebugger = Category.CreateEntry("ShowLiveDebugger", false, "Show Live Debugger",
            "Show the in-game Star Trucker MP ReBorn live debugger panel. The debugger still records while hidden. Press F6 to toggle it.",
            true);
        KillLocalServerOnGameClose = Category.CreateEntry("KillLocalServerOnGameClose", true, "Kill Local Server On Game Close",
            "When the game closes, stop a local StarTruckMP.Server if the client is pointed at localhost.");
        StartLocalServerHidden = Category.CreateEntry("StartLocalServerHidden", true, "Start Local Server Hidden",
            "When the client points at localhost, start StarTruckMP.Server with no console window if it is not already running.");
        LocalServerExe = Category.CreateEntry("LocalServerExe",
            string.Empty,
            "Local Server Exe",
            "Optional full path to StarTruckMP.Server.exe. Leave empty to use Mods\\StarTruckMP-ReBorn\\server\\StarTruckMP.Server.exe.");

        Category.SaveToFile(false);
    }

    public static bool DebuggersEnabled => EnableDebuggers != null && EnableDebuggers.Value;

    public static string ServerPortText => NormalizePort(ServerPort?.Value);

    public static string NormalizePort(string port)
    {
        if (int.TryParse(port?.Trim(), out var value) && value >= 1 && value <= 65535)
            return value.ToString();
        return "7777";
    }

    public static void SetServerEndpoint(string address, string port)
    {
        if (!string.IsNullOrWhiteSpace(address))
            ServerAddress.Value = address.Trim();
        if (!string.IsNullOrWhiteSpace(port))
            ServerPort.Value = NormalizePort(port);
        Category?.SaveToFile(false);
    }

    public static MelonLog Log;

    public static JsonSerializerOptions JsonReaderOptions = new() { PropertyNameCaseInsensitive = true };
    public static JsonSerializerOptions JsonWriterOptions = new() { WriteIndented = false };
}
