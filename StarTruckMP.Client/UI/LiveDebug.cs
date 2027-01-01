using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using StarTruckMP.Client.Steam;
using StarTruckMP.Client.Synchronization;
using UnityEngine;

namespace StarTruckMP.Client.UI;

/// <summary>
/// In-game live debugger for local multiplayer testing.
/// F6 toggles the panel. Recent client events are also written to
/// UserData/StarTruckMP-ReBorn-debug.log.
/// </summary>
internal static class LiveDebug
{
    private const int MaxLines = 18;
    private static readonly object Sync = new();
    private static readonly Queue<string> Lines = new();
    private static string _logPath;
    private static Rect _window = new(16, 16, 560, 620);

    public static bool Visible { get; private set; }
    public static string LastError { get; private set; } = "";

    public static void Init()
    {
        // Keep recording for tests even when the panel is hidden.
        Visible = App.DebuggersEnabled && App.ShowLiveDebugger != null && App.ShowLiveDebugger.Value;
        try
        {
            var userData = Path.Combine(Environment.CurrentDirectory, "UserData");
            Directory.CreateDirectory(userData);
            _logPath = Path.Combine(userData, "StarTruckMP-ReBorn-debug.log");
            File.WriteAllText(_logPath, $"Star Trucker MP ReBorn live debugger started {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}");
        }
        catch
        {
            _logPath = null;
        }

        Record(!App.DebuggersEnabled
            ? "Debuggers are off. Enable them in G3G Mod Manager."
            : Visible
                ? "Live debugger ready and visible. Press F6 to hide."
                : "Live debugger running hidden. Press F6 to show.");
    }

    public static void Toggle()
    {
        if (!App.DebuggersEnabled)
        {
            Hide();
            return;
        }

        Visible = !Visible;
        if (App.ShowLiveDebugger != null)
        {
            App.ShowLiveDebugger.Value = Visible;
            App.Category?.SaveToFile(false);
        }
        Record(Visible ? "Live debugger shown." : "Live debugger hidden.");
    }

    public static void Hide()
    {
        if (!Visible)
            return;

        Visible = false;
        if (App.ShowLiveDebugger != null)
        {
            App.ShowLiveDebugger.Value = false;
            App.Category?.SaveToFile(false);
        }
    }

    public static void SyncFromConfig()
    {
        if (!App.DebuggersEnabled)
            Hide();
    }

    public static void Record(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        var line = DateTime.Now.ToString("HH:mm:ss") + "  " + message.Replace("\r", " ").Replace("\n", " ");
        lock (Sync)
        {
            Lines.Enqueue(line);
            while (Lines.Count > MaxLines)
                Lines.Dequeue();
        }

        if (message.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
            message.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ||
            message.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            LastError = message;
        }

        if (string.IsNullOrEmpty(_logPath))
            return;

        try
        {
            File.AppendAllText(_logPath, line + Environment.NewLine);
        }
        catch
        {
            // Debug file writes must never break the game loop.
        }
    }

    public static void Draw()
    {
        if (!App.DebuggersEnabled || !Visible)
            return;

        _window = GUI.Window(2380050, _window, (GUI.WindowFunction)DrawWindow, "Star Trucker MP ReBorn Live Debugger");
    }

    private static void DrawWindow(int id)
    {
        var auth = string.IsNullOrEmpty(PlayerState.Token) ? "waiting" : "ok";
        var sector = string.IsNullOrEmpty(PlayerState.Sector) ? "(menu / not in sector)" : PlayerState.Sector;
        var server = (App.ServerAddress?.Value ?? "?") + ":" + (App.ServerPort?.Value ?? "?");

        HotkeyHelp.Draw();
        GUILayout.Space(4);
        GUILayout.Label("Auth: " + auth);
        GUILayout.Label("Server: " + server);
        GUILayout.Label("Sector: " + sector);
        GUILayout.Label("UDP: " + Network.StatusText);
        GUILayout.Label("Handshake: " + (Network.HandshakeCompleted ? "yes" : "no") + "    NetId: " + Network.NetId);
        GUILayout.Label("Steam lobby: " + (SteamLobbyHelper.InLobby ? "in lobby" : "idle"));
        GUILayout.Label("Last error: " + (string.IsNullOrEmpty(LastError) ? "(none)" : LastError));
        GUILayout.Label("Shutdown check: " + ShutdownCheck.LastResult);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Reconnect", GUILayout.Width(110)))
        {
            Record("Reconnect requested from live debugger.");
            Network.RequestReconnect();
        }
        if (GUILayout.Button("Host Lobby (F4)", GUILayout.Width(130)))
            CoOpMenu.HostFromShortcut();
        if (GUILayout.Button("Invite (F5)", GUILayout.Width(100)))
            SteamLobbyHelper.InviteFriends();
        if (GUILayout.Button("Hide (F6)", GUILayout.Width(90)))
            Toggle();
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("Recent events");
        var snapshot = Snapshot();
        GUILayout.TextArea(snapshot, GUILayout.Height(180));

        GUI.DragWindow(new Rect(0, 0, 10000, 24));
    }

    private static string Snapshot()
    {
        lock (Sync)
        {
            var sb = new StringBuilder();
            foreach (var line in Lines)
                sb.AppendLine(line);
            return sb.ToString();
        }
    }
}
