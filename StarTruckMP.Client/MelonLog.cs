using MelonLoader;

namespace StarTruckMP.Client;

/// <summary>
/// Thin adapter so existing BepInEx-style log calls keep working on MelonLoader.
/// </summary>
public sealed class MelonLog
{
    public void LogInfo(object data)
    {
        var text = data?.ToString() ?? string.Empty;
        MelonLogger.Msg(text);
        UI.LiveDebug.Record(text);
    }

    public void LogWarning(object data)
    {
        var text = data?.ToString() ?? string.Empty;
        MelonLogger.Warning(text);
        UI.LiveDebug.Record("WARN  " + text);
    }

    public void LogError(object data)
    {
        var text = data?.ToString() ?? string.Empty;
        MelonLogger.Error(text);
        UI.LiveDebug.Record("ERROR  " + text);
    }
}
