using UnityEngine;

namespace StarTruckMP.Client.UI;

/// <summary>
/// Shared F-key legend for the Co-Op panel and live debugger.
/// </summary>
internal static class HotkeyHelp
{
    public static void Draw()
    {
        GUILayout.Label("Hotkeys");
        GUILayout.Label("F2  Overlay mouse on/off");
        if (App.DebuggersEnabled)
            GUILayout.Label("F3  Inspect the object under the mouse");
        GUILayout.Label("F4  Host a Steam lobby");
        GUILayout.Label("F5  Invite Steam friends");
        if (App.DebuggersEnabled)
        {
            GUILayout.Label("F6  Show or hide the live debugger");
            GUILayout.Label("F8  Open overlay diagnostics");
        }
        GUILayout.Label("Esc  Close the Co-Op panel, or turn overlay mouse off");
        if (!App.DebuggersEnabled)
            GUILayout.Label("Debuggers are off. Enable them in G3G Mod Manager.");
    }
}
