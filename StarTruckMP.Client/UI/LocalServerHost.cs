using System;
using System.Diagnostics;
using System.IO;

namespace StarTruckMP.Client.UI;

/// <summary>
/// Starts the localhost dedicated server with no console window for local testing.
/// </summary>
internal static class LocalServerHost
{
    public static void EnsureStarted()
    {
        if (App.StartLocalServerHidden == null || !App.StartLocalServerHidden.Value)
            return;

        if (!IsLocalServer())
            return;

        StartHidden();
    }

    /// <summary>
    /// Host Local always starts the hidden localhost server, even if the
    /// client was previously pointed at a dedicated address.
    /// </summary>
    public static void StartOnDemand()
    {
        StartHidden();
    }

    public static bool IsRunning()
    {
        try
        {
            return Process.GetProcessesByName("StarTruckMP.Server").Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private static void StartHidden()
    {
        if (IsRunning())
        {
            LiveDebug.Record("Local dedicated server already running.");
            return;
        }

        var exe = ResolveServerExe();
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            LiveDebug.Record("Hidden local server exe was not found: " + exe);
            return;
        }

        try
        {
            var workDir = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory;
            WriteServerPort(workDir, App.ServerPortText);
            var start = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = workDir,
                Arguments = "--hidden",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(start);
            LiveDebug.Record("Started hidden local dedicated server on port " + App.ServerPortText + ".");
        }
        catch (Exception ex)
        {
            LiveDebug.Record("Failed to start hidden local dedicated server: " + ex.Message);
        }
    }

    private static void WriteServerPort(string workDir, string port)
    {
        try
        {
            Directory.CreateDirectory(workDir);
            var path = Path.Combine(workDir, "server.json");
            var json = File.Exists(path) ? File.ReadAllText(path) : "{}";
            json = SetJsonPort(json, port);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            LiveDebug.Record("Could not write the local server port: " + ex.Message);
        }
    }

    private static string SetJsonPort(string json, string port)
    {
        if (string.IsNullOrWhiteSpace(json))
            json = "{}";

        if (System.Text.RegularExpressions.Regex.IsMatch(json, "\"Port\"\\s*:\\s*\\d+"))
            return System.Text.RegularExpressions.Regex.Replace(json, "\"Port\"\\s*:\\s*\\d+", "\"Port\": " + port);

        var trimmed = json.Trim();
        if (trimmed == "{}")
            return "{\r\n  \"Port\": " + port + "\r\n}\r\n";

        var insertAt = trimmed.LastIndexOf('}');
        if (insertAt < 0)
            return "{\r\n  \"Port\": " + port + "\r\n}\r\n";

        var prefix = trimmed.Substring(0, insertAt).TrimEnd();
        if (!prefix.EndsWith("{") && !prefix.EndsWith(","))
            prefix += ",";
        return prefix + "\r\n  \"Port\": " + port + "\r\n}\r\n";
    }

    private static string ResolveServerExe()
    {
        var configured = App.LocalServerExe?.Value?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
            return configured;

        var gameDir = Environment.CurrentDirectory;
        var candidates = new[]
        {
            Path.Combine(gameDir, "Mods", "StarTruckMP-ReBorn", "server", "StarTruckMP.Server.exe"),
            Path.Combine(gameDir, "Mods", "StarTruckMP-ReBorn", "StarTruckMP.Server.exe"),
            Path.Combine(gameDir, "StarTruckMP.Server.exe")
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        return string.IsNullOrWhiteSpace(configured) ? candidates[0] : configured;
    }

    private static bool IsLocalServer()
    {
        var address = App.ServerAddress?.Value ?? string.Empty;
        return address.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
               address.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
               address.Equals("::1", StringComparison.OrdinalIgnoreCase);
    }
}
