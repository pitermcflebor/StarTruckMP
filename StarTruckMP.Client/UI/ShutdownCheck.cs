using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using StarTruckMP.Client.Synchronization;

namespace StarTruckMP.Client.UI;

/// <summary>
/// Cleans up local test processes when the game closes and records whether
/// the overlay and localhost dedicated server actually exited.
/// </summary>
internal static class ShutdownCheck
{
    private static bool _ran;
    private static string _reportPath;
    public static string LastResult { get; private set; } = "not checked yet";

    public static void Init()
    {
        try
        {
            var userData = Path.Combine(Environment.CurrentDirectory, "UserData");
            Directory.CreateDirectory(userData);
            _reportPath = Path.Combine(userData, "StarTruckMP-ReBorn-shutdown.log");
        }
        catch
        {
            _reportPath = null;
        }

        LastResult = ReadPreviousReport();
        StartCrashWatchdog();
        // A localhost dedicated server is expected to be running while the game is open.
        // Overlay leftovers from a previous session are the startup problem to catch.
        var leftovers = DescribeLeftovers(includeServer: false);
        if (leftovers.Length == 0)
        {
            LiveDebug.Record("Startup leftover check: overlay processes are clear.");
        }
        else
        {
            LiveDebug.Record("Startup leftover check found: " + leftovers);
            LastResult = "leftovers at startup: " + leftovers;
        }
    }

    public static void Run()
    {
        if (_ran)
            return;
        _ran = true;

        var report = new StringBuilder();
        report.AppendLine("StarTruckMP-ReBorn shutdown check " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

        try
        {
            Network.Shutdown();
            report.AppendLine("UDP client disconnected.");
        }
        catch (Exception ex)
        {
            report.AppendLine("UDP disconnect failed: " + ex.Message);
        }

        OverlayManager.Shutdown();
        report.AppendLine(CheckGone("StarTruckMP.Overlay", "overlay"));
        report.AppendLine(CheckGone("CefSharp.BrowserSubprocess", "CefSharp subprocess"));

        if (ShouldStopLocalServer())
        {
            StopLocalServer();
            report.AppendLine(CheckGone("StarTruckMP.Server", "local dedicated server"));
        }
        else
        {
            report.AppendLine("Local dedicated server left running (not a localhost test session).");
        }

        var text = report.ToString().TrimEnd();
        LastResult = text.Replace(Environment.NewLine, " | ");
        LiveDebug.Record("Shutdown check: " + LastResult);
        WriteReport(text);
    }

    /// <summary>
    /// Survives a game crash. MelonLoader quit callbacks do not run if the process dies hard,
    /// so a separate watcher stops the localhost dedicated server after this game PID exits.
    /// </summary>
    private static void StartCrashWatchdog()
    {
        if (!ShouldStopLocalServer())
            return;

        try
        {
            var gamePid = Process.GetCurrentProcess().Id;
            var reportPath = _reportPath ?? Path.Combine(Environment.CurrentDirectory, "UserData", "StarTruckMP-ReBorn-shutdown.log");
            var escapedReport = reportPath.Replace("'", "''");
            var script =
                "Wait-Process -Id " + gamePid + " -ErrorAction SilentlyContinue; " +
                "Start-Sleep -Seconds 1; " +
                "if (Get-Process -Name 'Star Trucker' -ErrorAction SilentlyContinue) { exit 0 }; " +
                "Get-Process -Name 'StarTruckMP.Overlay','CefSharp.BrowserSubprocess','StarTruckMP.Server' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; " +
                "Start-Sleep -Milliseconds 500; " +
                "$overlay = @(Get-Process -Name 'StarTruckMP.Overlay' -ErrorAction SilentlyContinue); " +
                "$cef = @(Get-Process -Name 'CefSharp.BrowserSubprocess' -ErrorAction SilentlyContinue); " +
                "$server = @(Get-Process -Name 'StarTruckMP.Server' -ErrorAction SilentlyContinue); " +
                "$lines = @(" +
                "'StarTruckMP-ReBorn shutdown check ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')," +
                "'Game process ended. Crash watchdog ran.'," +
                "$(if ($overlay.Count -eq 0) { 'overlay killed correctly.' } else { 'overlay still running: ' + $overlay.Count + ' process(es).' })," +
                "$(if ($cef.Count -eq 0) { 'CefSharp subprocess killed correctly.' } else { 'CefSharp subprocess still running: ' + $cef.Count + ' process(es).' })," +
                "$(if ($server.Count -eq 0) { 'local dedicated server killed correctly.' } else { 'local dedicated server still running: ' + $server.Count + ' process(es).' })" +
                "); " +
                "Set-Content -Path '" + escapedReport + "' -Value ($lines -join [Environment]::NewLine);";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(psi);
            LiveDebug.Record("Crash watchdog armed for game pid " + gamePid + ".");
        }
        catch (Exception ex)
        {
            LiveDebug.Record("Crash watchdog failed to start: " + ex.Message);
        }
    }

    private static bool ShouldStopLocalServer()
    {
        if (App.KillLocalServerOnGameClose != null && !App.KillLocalServerOnGameClose.Value)
            return false;
        return IsLocalServer();
    }

    private static bool IsLocalServer()
    {
        var address = App.ServerAddress?.Value ?? string.Empty;
        return address.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
               address.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
               address.Equals("::1", StringComparison.OrdinalIgnoreCase);
    }

    private static void StopLocalServer()
    {
        foreach (var process in Process.GetProcessesByName("StarTruckMP.Server"))
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(true);
                    process.WaitForExit(4000);
                }
            }
            catch (Exception ex)
            {
                LiveDebug.Record("Failed to stop local server pid " + process.Id + ": " + ex.Message);
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    private static string CheckGone(string processName, string label)
    {
        var remaining = Process.GetProcessesByName(processName);
        try
        {
            if (remaining.Length == 0)
                return label + " killed correctly.";

            return label + " still running: " + remaining.Length + " process(es).";
        }
        finally
        {
            foreach (var process in remaining)
                process.Dispose();
        }
    }

    private static string DescribeLeftovers(bool includeServer)
    {
        var parts = new StringBuilder();
        AppendCount(parts, "StarTruckMP.Overlay");
        AppendCount(parts, "CefSharp.BrowserSubprocess");
        if (includeServer)
            AppendCount(parts, "StarTruckMP.Server");
        return parts.ToString().Trim();
    }

    private static void AppendCount(StringBuilder parts, string processName)
    {
        var processes = Process.GetProcessesByName(processName);
        try
        {
            if (processes.Length == 0)
                return;
            if (parts.Length > 0)
                parts.Append(", ");
            parts.Append(processName).Append("=").Append(processes.Length);
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    private static string ReadPreviousReport()
    {
        if (string.IsNullOrEmpty(_reportPath) || !File.Exists(_reportPath))
            return "no previous shutdown report";

        try
        {
            return File.ReadAllText(_reportPath).Replace(Environment.NewLine, " | ").Trim();
        }
        catch
        {
            return "previous shutdown report could not be read";
        }
    }

    private static void WriteReport(string text)
    {
        if (string.IsNullOrEmpty(_reportPath))
            return;

        try
        {
            File.WriteAllText(_reportPath, text + Environment.NewLine);
        }
        catch
        {
            // Shutdown reporting must not block game exit.
        }
    }
}
