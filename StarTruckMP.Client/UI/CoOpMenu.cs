using System;
using HarmonyLib;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppTMPro;
using Il2Cppcom.monsterandmonster.Menu;
using StarTruckMP.Client.Steam;
using StarTruckMP.Client.Synchronization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StarTruckMP.Client.UI;

/// <summary>
/// Main-menu and pause-menu Co-Op button, plus the IMGUI lobby panel.
/// Uses the same Harmony hook style as the G3G Mods button.
/// </summary>
internal static class CoOpMenu
{
    private const string ButtonName = "StarTruckMP_CoOpButton";
    private const string PauseButtonName = "StarTruckMP_CoOpPauseButton";
    private const string G3GButtonName = "G3G_ModsButton";
    private const string G3GPauseButtonName = "G3G_ModsPauseButton";

    public static MainMenuScreen Menu;
    public static MenuButton Button;
    public static PauseScreen PauseMenu;
    public static MenuButton PauseButton;

    private static MenuButton _above;
    private static MenuButton _pauseAbove;
    private static bool _failed;
    private static bool _pauseFailed;
    private static bool _blocked;
    private static float _unblockAt;
    private static CanvasGroup _group;
    private static bool _groupWas = true;
    private static ScreenController _focusScreen;
    private static bool _visible;
    private static string _dedicatedAddress = "127.0.0.1";
    private static string _dedicatedPort = "7777";
    private static string _directAddress = "127.0.0.1";
    private static string _directPort = "7777";
    private static string _statusLine = "Load a save after hosting or joining.";
    private static float _nextLobbyRefresh;
    private static float _nextLocalCheck;
    private static bool _localRunning;
    private static bool _loggedDraw;
    private static Action _later;
    private static readonly object DedicatedAddressId = new();
    private static readonly object DedicatedPortId = new();
    private static readonly object DirectAddressId = new();
    private static readonly object DirectPortId = new();

    public static bool Visible => _visible;

    public static bool MenuVisible
    {
        get
        {
            if (Menu != null && Menu.isActiveAndEnabled)
                return true;
            return PauseVisible;
        }
    }

    public static bool PauseVisible => PauseMenu != null && PauseMenu.isActiveAndEnabled;

    [HarmonyPatch(typeof(MainMenuScreen), "Start")]
    private static class StartPatch
    {
        private static void Postfix(MainMenuScreen __instance)
        {
            Add(__instance);
        }
    }

    [HarmonyPatch(typeof(MainMenuScreen), "SetButtonNavigation")]
    private static class NavPatch
    {
        private static void Postfix()
        {
            try
            {
                PlaceAfterMods();
                Link();
            }
            catch (Exception ex)
            {
                App.Log?.LogWarning("Could not link Co-Op menu navigation: " + ex.Message);
            }
        }
    }

    [HarmonyPatch(typeof(MenuButton), "OnPointerClick")]
    private static class ClickPatch
    {
        private static void Postfix(MenuButton __instance)
        {
            if (IsOurs(__instance))
                Open();
        }
    }

    [HarmonyPatch(typeof(MenuButton), "OnSubmit")]
    private static class SubmitPatch
    {
        private static void Postfix(MenuButton __instance)
        {
            if (IsOurs(__instance))
                Open();
        }
    }

    [HarmonyPatch(typeof(MainMenuScreen), "OnSecondaryActionButton")]
    private static class SecondaryPatch
    {
        private static bool Prefix()
        {
            return !_blocked;
        }
    }

    [HarmonyPatch(typeof(MainMenuScreen), "OnResetButton")]
    private static class ResetPatch
    {
        private static bool Prefix()
        {
            return !_blocked;
        }
    }

    [HarmonyPatch(typeof(PauseScreen), "Awake")]
    private static class PauseAwakePatch
    {
        private static void Postfix(PauseScreen __instance)
        {
            AddPause(__instance);
        }
    }

    [HarmonyPatch(typeof(PauseScreen), "OnSecondaryActionButton")]
    private static class PauseSecondaryPatch
    {
        private static bool Prefix()
        {
            return !_blocked;
        }
    }

    [HarmonyPatch(typeof(PauseScreen), "OnPauseButton")]
    private static class PauseButtonPatch
    {
        private static bool Prefix()
        {
            return !_blocked;
        }
    }

    public static void Tick()
    {
        if (_blocked && !_visible && Time.realtimeSinceStartup >= _unblockAt)
            Unblock();

        if (_visible && !MenuVisible)
            Close();

        if (_visible)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            CoOpUi.TypeKeys();
            if (Time.realtimeSinceStartup >= _nextLocalCheck)
            {
                _localRunning = LocalServerHost.IsRunning();
                _nextLocalCheck = Time.realtimeSinceStartup + 1f;
            }
            if (Time.realtimeSinceStartup >= _nextLobbyRefresh)
            {
                SteamLobbyHelper.RequestFriendLobbies();
                _nextLobbyRefresh = Time.realtimeSinceStartup + 8f;
            }
        }

        if (Time.frameCount % 20 != 0)
            return;

        try
        {
            TickMainMenu();
            TickPauseMenu();
        }
        catch (Exception ex)
        {
            App.Log?.LogWarning("Co-Op menu check failed: " + ex.Message);
        }
    }

    private static void TickMainMenu()
    {
        var instance = MainMenuScreen.s_Instance;
        if (instance == null)
        {
            Menu = null;
            Button = null;
            _above = null;
            return;
        }

        if (Button == null || Menu == null || Menu.Pointer != instance.Pointer)
        {
            if (!_failed)
                Add(instance);
        }
        else if (instance.isActiveAndEnabled)
        {
            PlaceAfterMods();
            Link();
        }
    }

    private static void TickPauseMenu()
    {
        PauseScreen instance = null;
        try
        {
            instance = UnityEngine.Object.FindObjectOfType<PauseScreen>();
        }
        catch
        {
            instance = PauseMenu;
        }

        if (instance == null || !instance.isActiveAndEnabled)
        {
            if (!PauseVisible)
            {
                PauseMenu = instance;
                if (instance == null)
                    PauseButton = null;
            }
            return;
        }

        if (PauseButton == null || PauseMenu == null || PauseMenu.Pointer != instance.Pointer)
        {
            if (!_pauseFailed)
                AddPause(instance);
        }
        else
        {
            PlacePauseAfterMods();
            LinkPause();
        }
    }

    public static void Draw()
    {
        if (!_visible)
            return;

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        CoOpUi.Begin();
        try
        {
            DrawWindow();
            if (!_loggedDraw)
            {
                _loggedDraw = true;
                LiveDebug.Record("Co-Op panel drawn.");
            }
        }
        catch (Exception ex)
        {
            App.Log?.LogError("Co-Op panel draw failed: " + ex);
            LiveDebug.Record("Co-Op panel draw failed: " + ex.Message);
        }
        finally
        {
            CoOpUi.End();
        }

        var later = _later;
        _later = null;
        later?.Invoke();
    }

    public static void Open()
    {
        if (_visible)
            return;

        _dedicatedAddress = App.ServerAddress?.Value ?? "127.0.0.1";
        _dedicatedPort = App.ServerPortText;
        _directAddress = _dedicatedAddress;
        _directPort = _dedicatedPort;
        _visible = true;
        _loggedDraw = false;
        _later = null;
        CoOpUi.CancelEdit();
        _statusLine = PauseVisible
            ? "Host or invite friends. You are already in a save."
            : "Host or join, then load a save.";
        _localRunning = LocalServerHost.IsRunning();
        _nextLocalCheck = Time.realtimeSinceStartup + 1f;
        Block();
        SteamLobbyHelper.RequestFriendLobbies();
        _nextLobbyRefresh = Time.realtimeSinceStartup + 8f;
        LiveDebug.Record("Co-Op panel opened.");
    }

    public static void Close()
    {
        if (!_visible && !_blocked)
            return;

        _visible = false;
        _later = null;
        CoOpUi.CancelEdit();
        Release();
        LiveDebug.Record("Co-Op panel closed.");
    }

    public static void HostLocal()
    {
        var port = App.ServerPortText;
        var previous = App.ServerAddress?.Value + ":" + App.ServerPortText;
        App.SetServerEndpoint("127.0.0.1", port);
        LocalServerHost.StartOnDemand();
        if (previous != "127.0.0.1:" + port || string.IsNullOrEmpty(PlayerState.Token))
            Plugin.ReauthenticateSteam();
        if (SteamLobbyHelper.InLobby)
            SteamLobbyHelper.LeaveLobby();
        SteamLobbyHelper.HostLobby();
        _statusLine = PauseVisible
            ? "Hosting locally on 127.0.0.1:" + port + ". Friends join through Steam Relay."
            : "Hosting locally on 127.0.0.1:" + port + ". Friends join through Steam Relay. Load a save.";
        LiveDebug.Record("Host Local requested.");
    }

    public static void HostDedicated(string address, string port)
    {
        if (string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(port))
        {
            _statusLine = "Enter a dedicated server address and port.";
            return;
        }

        var previous = App.ServerAddress?.Value + ":" + App.ServerPortText;
        App.SetServerEndpoint(address.Trim(), port.Trim());
        var next = App.ServerAddress.Value + ":" + App.ServerPortText;
        if (previous != next || string.IsNullOrEmpty(PlayerState.Token))
            Plugin.ReauthenticateSteam();
        if (SteamLobbyHelper.InLobby)
            SteamLobbyHelper.LeaveLobby();
        SteamLobbyHelper.HostLobby();
        _statusLine = "Hosting dedicated " + next + ". Invite friends, then load a save.";
        LiveDebug.Record("Host Dedicated requested for " + next);
    }

    public static void HostFromShortcut()
    {
        if (SteamLobbyHelper.IsLocalAddress(App.ServerAddress?.Value))
            HostLocal();
        else
            HostDedicated(App.ServerAddress?.Value, App.ServerPortText);
    }

    public static void DirectConnect(string address, string port)
    {
        if (string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(port))
        {
            _statusLine = "Enter a direct-connect address and port.";
            return;
        }

        App.SetServerEndpoint(address.Trim(), port.Trim());
        Plugin.ReauthenticateSteam();
        Network.RequestReconnect();
        _statusLine = "Direct connect set to " + App.ServerAddress.Value + ":" + App.ServerPortText + ". Load a save.";
        LiveDebug.Record("Direct connect set to " + App.ServerAddress.Value + ":" + App.ServerPortText);
    }

    private static bool IsOurs(MenuButton button)
    {
        if (button == null)
            return false;
        if (Button != null && button.Pointer == Button.Pointer)
            return true;
        return PauseButton != null && button.Pointer == PauseButton.Pointer;
    }

    private static void Add(MainMenuScreen menu)
    {
        try
        {
            if (menu == null || menu.newGameButton == null)
                return;
            if (Button != null && Menu != null && Menu.Pointer == menu.Pointer)
                return;

            Menu = menu;
            _above = menu.newGameButton;
            var parent = _above.transform.parent;
            var clone = UnityEngine.Object.Instantiate(_above.gameObject, parent);
            clone.name = ButtonName;
            clone.transform.SetSiblingIndex(_above.transform.GetSiblingIndex() + 1);
            clone.SetActive(true);

            foreach (var lookup in clone.GetComponentsInChildren<StringTableLookup>(true))
                UnityEngine.Object.DestroyImmediate(lookup);
            foreach (var text in clone.GetComponentsInChildren<TMP_Text>(true))
                text.text = "Co-Op";

            Button = clone.GetComponent<MenuButton>();
            Button.m_OnClick = new Button.ButtonClickedEvent();
            Button.isSelected = false;
            Button.isHoverHighlighted = false;
            Button.isPressed = false;
            Button.disableOnEnable = false;
            ((CustomButton)Button).SetEnabled(true);
            Button.ForceRefresh();

            if (parent.GetComponent<LayoutGroup>() == null)
                Spread(parent);

            PlaceAfterMods();
            Link();
            App.Log.LogInfo("Added the Co-Op button to the main menu.");
            LiveDebug.Record("Added the Co-Op button to the main menu.");
        }
        catch (Exception ex)
        {
            _failed = true;
            App.Log.LogError("Could not add the Co-Op button: " + ex);
        }
    }

    private static void AddPause(PauseScreen menu)
    {
        try
        {
            if (menu == null)
                return;
            if (PauseButton != null && PauseMenu != null && PauseMenu.Pointer == menu.Pointer)
                return;

            var anchor = PauseAnchor(menu);
            if (anchor == null)
                return;

            PauseMenu = menu;
            _pauseAbove = anchor;
            var parent = _pauseAbove.transform.parent;
            var clone = UnityEngine.Object.Instantiate(_pauseAbove.gameObject, parent);
            clone.name = PauseButtonName;
            clone.transform.SetSiblingIndex(_pauseAbove.transform.GetSiblingIndex() + 1);
            clone.SetActive(true);

            foreach (var lookup in clone.GetComponentsInChildren<StringTableLookup>(true))
                UnityEngine.Object.DestroyImmediate(lookup);
            foreach (var text in clone.GetComponentsInChildren<TMP_Text>(true))
                text.text = "Co-Op";

            PauseButton = clone.GetComponent<MenuButton>();
            PauseButton.m_OnClick = new Button.ButtonClickedEvent();
            PauseButton.isSelected = false;
            PauseButton.isHoverHighlighted = false;
            PauseButton.isPressed = false;
            PauseButton.disableOnEnable = false;
            ((CustomButton)PauseButton).SetEnabled(true);
            PauseButton.ForceRefresh();

            if (parent.GetComponent<LayoutGroup>() == null)
                SpreadPause(parent);

            PlacePauseAfterMods();
            LinkPause();
            App.Log.LogInfo("Added the Co-Op button to the pause menu.");
            LiveDebug.Record("Added the Co-Op button to the pause menu.");
        }
        catch (Exception ex)
        {
            _pauseFailed = true;
            App.Log.LogError("Could not add the pause-menu Co-Op button: " + ex);
        }
    }

    private static MenuButton PauseAnchor(PauseScreen menu)
    {
        if (menu.m_saveOption != null)
        {
            var save = menu.m_saveOption.GetComponent<MenuButton>();
            if (save == null)
                save = menu.m_saveOption.GetComponentInParent<MenuButton>();
            if (save != null)
                return save;
        }

        var buttons = menu.GetComponentsInChildren<MenuButton>(true);
        if (buttons == null || buttons.Length == 0)
            return null;
        return buttons[0];
    }

    private static void PlaceAfterMods()
    {
        if (Button == null)
            return;

        var parent = Button.transform.parent;
        if (parent == null)
            return;

        Transform mods = null;
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child != null && child.name == G3GButtonName)
            {
                mods = child;
                break;
            }
        }

        if (mods == null)
            return;

        var desired = mods.GetSiblingIndex() + 1;
        if (Button.transform.GetSiblingIndex() != desired)
            Button.transform.SetSiblingIndex(desired);

        var modsButton = mods.GetComponent<MenuButton>();
        if (modsButton != null)
            _above = modsButton;
    }

    private static void PlacePauseAfterMods()
    {
        if (PauseButton == null)
            return;

        var parent = PauseButton.transform.parent;
        if (parent == null)
            return;

        Transform mods = null;
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child != null && child.name == G3GPauseButtonName)
            {
                mods = child;
                break;
            }
        }

        if (mods == null)
            return;

        var desired = mods.GetSiblingIndex() + 1;
        if (PauseButton.transform.GetSiblingIndex() != desired)
            PauseButton.transform.SetSiblingIndex(desired);

        var modsButton = mods.GetComponent<MenuButton>();
        if (modsButton != null)
            _pauseAbove = modsButton;
    }

    private static void Spread(Transform parent)
    {
        var buttonRect = Button.transform.Cast<RectTransform>();
        var aboveY = _above.transform.Cast<RectTransform>().anchoredPosition.y;
        var spacing = 0f;
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child.Pointer == buttonRect.Pointer || !child.gameObject.activeSelf)
                continue;
            var delta = aboveY - child.Cast<RectTransform>().anchoredPosition.y;
            if (delta > 1f && (spacing == 0f || delta < spacing))
                spacing = delta;
        }

        if (spacing == 0f)
            spacing = buttonRect.rect.height;

        for (var i = 0; i < parent.childCount; i++)
        {
            var rect = parent.GetChild(i).Cast<RectTransform>();
            var pos = rect.anchoredPosition;
            if (rect.Pointer == buttonRect.Pointer || pos.y < aboveY - 1f)
                rect.anchoredPosition = new Vector2(pos.x, pos.y - spacing);
        }
    }

    private static void SpreadPause(Transform parent)
    {
        var buttonRect = PauseButton.transform.Cast<RectTransform>();
        var aboveY = _pauseAbove.transform.Cast<RectTransform>().anchoredPosition.y;
        var spacing = 0f;
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child.Pointer == buttonRect.Pointer || !child.gameObject.activeSelf)
                continue;
            var delta = aboveY - child.Cast<RectTransform>().anchoredPosition.y;
            if (delta > 1f && (spacing == 0f || delta < spacing))
                spacing = delta;
        }

        if (spacing == 0f)
            spacing = buttonRect.rect.height;

        for (var i = 0; i < parent.childCount; i++)
        {
            var rect = parent.GetChild(i).Cast<RectTransform>();
            var pos = rect.anchoredPosition;
            if (rect.Pointer == buttonRect.Pointer || pos.y < aboveY - 1f)
                rect.anchoredPosition = new Vector2(pos.x, pos.y - spacing);
        }
    }

    private static void Link()
    {
        if (Button == null || _above == null)
            return;

        var above = _above;
        if (!above.gameObject.activeSelf)
        {
            above = null;
            var parent = Button.transform.parent;
            var index = Button.transform.GetSiblingIndex() - 1;
            while (index >= 0 && above == null)
            {
                var candidate = parent.GetChild(index).GetComponent<MenuButton>();
                if (candidate != null && candidate.gameObject.activeSelf)
                    above = candidate;
                index--;
            }

            if (above == null)
                return;
        }

        var aboveNav = above.navigation;
        if (aboveNav.mode != Navigation.Mode.Explicit)
        {
            var buttonNav = Button.navigation;
            if (buttonNav.mode != aboveNav.mode)
            {
                buttonNav.mode = aboveNav.mode;
                Button.navigation = buttonNav;
            }
            return;
        }

        var selectOnDown = aboveNav.selectOnDown;
        if (selectOnDown != null && selectOnDown.Pointer == Button.Pointer)
            return;

        var nav = Button.navigation;
        nav.mode = Navigation.Mode.Explicit;
        nav.selectOnUp = above;
        nav.selectOnDown = selectOnDown;
        nav.selectOnLeft = aboveNav.selectOnLeft;
        nav.selectOnRight = aboveNav.selectOnRight;
        Button.navigation = nav;

        aboveNav.selectOnDown = Button;
        above.navigation = aboveNav;

        if (selectOnDown != null)
        {
            var downNav = selectOnDown.navigation;
            if (downNav.selectOnUp != null && downNav.selectOnUp.Pointer == above.Pointer)
            {
                downNav.selectOnUp = Button;
                selectOnDown.navigation = downNav;
            }
        }
    }

    private static void LinkPause()
    {
        if (PauseButton == null || _pauseAbove == null)
            return;

        var above = _pauseAbove;
        if (!above.gameObject.activeSelf)
        {
            above = null;
            var parent = PauseButton.transform.parent;
            var index = PauseButton.transform.GetSiblingIndex() - 1;
            while (index >= 0 && above == null)
            {
                var candidate = parent.GetChild(index).GetComponent<MenuButton>();
                if (candidate != null && candidate.gameObject.activeSelf)
                    above = candidate;
                index--;
            }

            if (above == null)
                return;
        }

        var aboveNav = above.navigation;
        if (aboveNav.mode != Navigation.Mode.Explicit)
        {
            var buttonNav = PauseButton.navigation;
            if (buttonNav.mode != aboveNav.mode)
            {
                buttonNav.mode = aboveNav.mode;
                PauseButton.navigation = buttonNav;
            }
            return;
        }

        var selectOnDown = aboveNav.selectOnDown;
        if (selectOnDown != null && selectOnDown.Pointer == PauseButton.Pointer)
            return;

        var nav = PauseButton.navigation;
        nav.mode = Navigation.Mode.Explicit;
        nav.selectOnUp = above;
        nav.selectOnDown = selectOnDown;
        nav.selectOnLeft = aboveNav.selectOnLeft;
        nav.selectOnRight = aboveNav.selectOnRight;
        PauseButton.navigation = nav;

        aboveNav.selectOnDown = PauseButton;
        above.navigation = aboveNav;

        if (selectOnDown != null)
        {
            var downNav = selectOnDown.navigation;
            if (downNav.selectOnUp != null && downNav.selectOnUp.Pointer == above.Pointer)
            {
                downNav.selectOnUp = PauseButton;
                selectOnDown.navigation = downNav;
            }
        }
    }

    private static void Block()
    {
        if (_blocked)
            return;

        _focusScreen = PauseVisible ? PauseMenu : Menu;
        if (_focusScreen == null)
            return;

        _blocked = true;
        try
        {
            _focusScreen.SetInputFocusBlocked(ScreenController.InputFocusBlockingFlags.PopupActive, true);
            _group = _focusScreen.GetComponent<CanvasGroup>();
            if (_group == null)
                _group = _focusScreen.gameObject.AddComponent<CanvasGroup>();
            _groupWas = _group.blocksRaycasts;
            _group.blocksRaycasts = false;
            var events = EventSystem.current;
            if (events != null)
            {
                events.SetSelectedGameObject(null);
                events.sendNavigationEvents = false;
            }
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("Could not block menu input: " + ex.Message);
        }
    }

    private static void Release()
    {
        _unblockAt = Time.realtimeSinceStartup + 0.25f;
    }

    private static void Unblock()
    {
        _blocked = false;
        try
        {
            var events = EventSystem.current;
            if (events != null)
                events.sendNavigationEvents = true;
            if (_group != null)
                _group.blocksRaycasts = _groupWas;
            if (_focusScreen != null)
            {
                _focusScreen.SetInputFocusBlocked(ScreenController.InputFocusBlockingFlags.PopupActive, false);
                var focusButton = PauseVisible ? PauseButton : Button;
                if (focusButton != null && MenuVisible)
                {
                    if (PauseVisible)
                        PauseMenu.ReapplyFocus(focusButton.gameObject);
                    else if (Menu != null)
                        Menu.ReapplyFocus(focusButton.gameObject);
                }
            }
        }
        catch (Exception ex)
        {
            App.Log.LogWarning("Could not restore menu input: " + ex.Message);
        }

        _group = null;
        _focusScreen = null;
    }

    private static void DrawWindow()
    {
        var steam = SteamLobbyHelper.SteamReady ? "ready" : "waiting";
        var auth = string.IsNullOrEmpty(PlayerState.Token) ? "waiting" : "ok";
        var server = (App.ServerAddress?.Value ?? "?") + ":" + App.ServerPortText;
        var lobby = SteamLobbyHelper.InLobby ? "in lobby" : "idle";
        var localServer = _localRunning ? "running" : "stopped";

        var frame = CoOpUi.DrawWindow(980f, 860f);
        var x = frame.x + 24f;
        var y = frame.y + 18f;
        var w = frame.width - 48f;

        CoOpUi.Label(new Rect(x, y, w, 34f), "STAR TRUCKER MP REBORN", CoOpUi.Cyan, 28, TextAnchor.MiddleLeft, false, true);
        y += 34f;
        CoOpUi.Label(new Rect(x, y, w, 22f), PauseVisible ? "Host, invite, or join from the pause menu." : "Host, invite, join, then load a save.", CoOpUi.Muted, 14);
        y += 30f;

        CoOpUi.Label(new Rect(x, y, w, 22f), "STATUS", CoOpUi.Purple, 15, TextAnchor.MiddleLeft, false, true);
        y += 24f;
        y = DrawStatusRow(x, y, w, "Steam", steam, SteamLobbyHelper.SteamReady);
        y = DrawStatusRow(x, y, w, "Auth", auth, !string.IsNullOrEmpty(PlayerState.Token));
        y = DrawStatusRow(x, y, w, "Server", server + "    UDP: " + Network.StatusText, Network.HandshakeCompleted);
        y = DrawStatusRow(x, y, w, "Local server", localServer, _localRunning);
        y = DrawStatusRow(x, y, w, "Lobby", lobby + "    Players: " + SteamLobbyHelper.PlayerCount, SteamLobbyHelper.InLobby);
        y = DrawStatusRow(x, y, w, "Relay", SteamRelay.StatusText, SteamRelay.IsHosting || SteamRelay.IsClient);
        y = DrawStatusRow(x, y, w, "Members", SteamLobbyHelper.MemberNames(), SteamLobbyHelper.InLobby);
        CoOpUi.Label(new Rect(x, y, w, 22f), _statusLine, CoOpUi.Muted, 14);
        y += 28f;

        CoOpUi.Label(new Rect(x, y, w, 22f), "HOTKEYS", CoOpUi.Purple, 15, TextAnchor.MiddleLeft, false, true);
        y += 24f;
        var col = (w - 16f) / 2f;
        CoOpUi.Label(new Rect(x, y, col, 20f), "F2  Overlay mouse on/off", CoOpUi.Text, 14);
        CoOpUi.Label(new Rect(x + col + 16f, y, col, 20f), "Esc  Close this panel, or turn overlay mouse off", CoOpUi.Text, 14);
        y += 20f;
        CoOpUi.Label(new Rect(x, y, col, 20f), "F4  Host a Steam lobby", CoOpUi.Text, 14);
        if (App.DebuggersEnabled)
            CoOpUi.Label(new Rect(x + col + 16f, y, col, 20f), "F6  Show or hide the live debugger", CoOpUi.Text, 14);
        else
            CoOpUi.Label(new Rect(x + col + 16f, y, col, 20f), "Debuggers are off. Enable them in G3G Mod Manager.", CoOpUi.Muted, 13);
        y += 20f;
        CoOpUi.Label(new Rect(x, y, col, 20f), "F5  Invite Steam friends", CoOpUi.Text, 14);
        if (App.DebuggersEnabled)
        {
            CoOpUi.Label(new Rect(x + col + 16f, y, col, 20f), "F3  Inspect the object under the mouse", CoOpUi.Text, 14);
            y += 20f;
            CoOpUi.Label(new Rect(x + col + 16f, y, col, 20f), "F8  Open overlay diagnostics", CoOpUi.Text, 14);
        }
        y += 28f;

        var btnW = (w - 16f) / 3f;
        if (CoOpUi.Button(new Rect(x, y, btnW, 34f), "Host Local  (F4)"))
            _later = HostLocal;
        if (CoOpUi.Button(new Rect(x + btnW + 8f, y, btnW, 34f), "Invite Friends  (F5)"))
            _later = SteamLobbyHelper.InviteFriends;
        if (CoOpUi.Button(new Rect(x + (btnW + 8f) * 2f, y, btnW, 34f), "Leave Lobby"))
        {
            _later = () =>
            {
                SteamLobbyHelper.LeaveLobby();
                _statusLine = "Left the Steam lobby.";
            };
        }
        y += 46f;

        CoOpUi.Label(new Rect(x, y, w, 22f), "HOST DEDICATED", CoOpUi.Purple, 15, TextAnchor.MiddleLeft, false, true);
        y += 26f;
        CoOpUi.Label(new Rect(x, y, 70f, 28f), "Address", CoOpUi.Muted, 14);
        CoOpUi.Field(DedicatedAddressId, new Rect(x + 74f, y, 260f, 28f), _dedicatedAddress, value => _dedicatedAddress = value);
        CoOpUi.Label(new Rect(x + 344f, y, 40f, 28f), "Port", CoOpUi.Muted, 14);
        CoOpUi.Field(DedicatedPortId, new Rect(x + 386f, y, 80f, 28f), _dedicatedPort, value => _dedicatedPort = value, 8);
        if (CoOpUi.Button(new Rect(x + 476f, y, 160f, 28f), "Host Dedicated"))
            _later = () => HostDedicated(_dedicatedAddress, _dedicatedPort);
        y += 40f;

        CoOpUi.Label(new Rect(x, y, w - 110f, 28f), "FRIEND LOBBIES  (" + SteamLobbyHelper.ListStatus + ")", CoOpUi.Purple, 15, TextAnchor.MiddleLeft, false, true);
        if (CoOpUi.Button(new Rect(x + w - 100f, y, 100f, 28f), "Refresh"))
            _later = SteamLobbyHelper.RequestFriendLobbies;
        y += 34f;

        var lobbies = SteamLobbyHelper.FriendLobbies;
        CoOpUi.Fill(new Rect(x, y, w, 112f), CoOpUi.Panel);
        if (lobbies.Count == 0)
        {
            CoOpUi.Label(new Rect(x + 10f, y + 8f, w - 20f, 24f), "No Star Trucker MP ReBorn friend lobbies yet.", CoOpUi.Muted, 14);
        }
        else
        {
            var shown = Math.Min(3, lobbies.Count);
            for (var i = 0; i < shown; i++)
            {
                var lobbyInfo = lobbies[i];
                var rowY = y + 8f + i * 34f;
                var label = lobbyInfo.OwnerName + "  Steam Relay  (" + lobbyInfo.Members + ")";
                CoOpUi.Label(new Rect(x + 10f, rowY, w - 110f, 28f), label, CoOpUi.Text, 14);
                if (CoOpUi.Button(new Rect(x + w - 90f, rowY, 80f, 28f), "Join"))
                {
                    var id = lobbyInfo.LobbyId;
                    var owner = lobbyInfo.OwnerName;
                    _later = () =>
                    {
                        SteamLobbyHelper.JoinFriendLobby(id);
                        _statusLine = "Joining " + owner + ". Load a save after the address is set.";
                    };
                }
            }
        }
        y += 122f;

        CoOpUi.Label(new Rect(x, y, w, 22f), "DIRECT CONNECT", CoOpUi.Purple, 15, TextAnchor.MiddleLeft, false, true);
        y += 26f;
        CoOpUi.Label(new Rect(x, y, 70f, 28f), "Address", CoOpUi.Muted, 14);
        CoOpUi.Field(DirectAddressId, new Rect(x + 74f, y, 260f, 28f), _directAddress, value => _directAddress = value);
        CoOpUi.Label(new Rect(x + 344f, y, 40f, 28f), "Port", CoOpUi.Muted, 14);
        CoOpUi.Field(DirectPortId, new Rect(x + 386f, y, 80f, 28f), _directPort, value => _directPort = value, 8);
        if (CoOpUi.Button(new Rect(x + 476f, y, 120f, 28f), "Connect"))
            _later = () => DirectConnect(_directAddress, _directPort);
        y += 38f;

        CoOpUi.Label(new Rect(x, y, w, 22f), "Friends join through Steam Relay. They do not need your LAN address.", CoOpUi.Muted, 13);
        y = frame.yMax - 52f;
        if (CoOpUi.Button(new Rect(x, y, w, 34f), "Close  (Esc)"))
            _later = Close;
    }

    private static float DrawStatusRow(float x, float y, float w, string label, string value, bool good)
    {
        CoOpUi.Label(new Rect(x, y, 110f, 20f), label, CoOpUi.Muted, 14);
        CoOpUi.Label(new Rect(x + 114f, y, w - 114f, 20f), value ?? string.Empty, good ? CoOpUi.Good : CoOpUi.Text, 14);
        return y + 20f;
    }
}
