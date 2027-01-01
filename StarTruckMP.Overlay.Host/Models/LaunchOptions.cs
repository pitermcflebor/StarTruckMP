namespace StarTruckMP.Overlay.Host.Models;

internal sealed record LaunchOptions(nint GameWindowHandle, int GameProcessId, bool IgnoreCertificateErrors, bool KillLocalServer);

