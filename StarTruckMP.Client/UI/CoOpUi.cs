using System;
using UnityEngine;

namespace StarTruckMP.Client.UI;

/// <summary>
/// IMGUI look matching the G3G Mod Manager window.
/// Uses Rect drawing only. GUILayout is unsafe in this IL2CPP game.
/// </summary>
internal static class CoOpUi
{
    public static readonly Color Bg = new(0.035f, 0.03f, 0.08f, 0.98f);
    public static readonly Color Panel = new(0.07f, 0.06f, 0.14f, 1f);
    public static readonly Color Row = new(0.1f, 0.09f, 0.19f, 1f);
    public static readonly Color Btn = new(0.15f, 0.12f, 0.28f, 1f);
    public static readonly Color Cyan = new(0.1f, 0.9f, 1f, 1f);
    public static readonly Color Purple = new(0.68f, 0.36f, 1f, 1f);
    public static readonly Color Text = new(0.92f, 0.93f, 1f, 1f);
    public static readonly Color Muted = new(0.62f, 0.62f, 0.78f, 1f);
    public static readonly Color Dim = new(0.4f, 0.4f, 0.52f, 1f);
    public static readonly Color Good = new(0.35f, 0.95f, 0.65f, 1f);
    public static readonly Color Warn = new(1f, 0.72f, 0.25f, 1f);

    public static float W;
    public static float H;

    private static Matrix4x4 _matrix;
    private static GUIStyle _style;
    private static GUIContent _content;
    private static Texture2D _grad;
    private static bool _clickedField;
    private static Vector2 _mouse;

    public static object Focus;
    public static string Buffer = "";
    private static int _max = 64;
    private static bool _all;
    private static Action<string> _commit;
    private static float _repeat;

    public static Color A(Color c, float a) => new(c.r, c.g, c.b, a);

    public static void Begin()
    {
        _matrix = GUI.matrix;
        var scale = Mathf.Min(Screen.height / 1080f, Screen.width / 1500f);
        if (scale < 0.6f)
            scale = 0.6f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        W = Screen.width / scale;
        H = Screen.height / scale;
        Ensure();
        _clickedField = false;
        var e = Event.current;
        _mouse = e.mousePosition;
    }

    public static void End()
    {
        var e = Event.current;
        if (Focus != null && !_clickedField && e.rawType == EventType.MouseDown)
            Commit();
        GUI.matrix = _matrix;
        GUI.color = Color.white;
        GUI.contentColor = Color.white;
    }

    public static Rect DrawWindow(float width, float height)
    {
        Fill(new Rect(0f, 0f, W, H), new Color(0.01f, 0f, 0.04f, 0.75f));
        var w = Mathf.Min(width, W - 60f);
        var h = Mathf.Min(height, H - 60f);
        var r = new Rect((W - w) / 2f, (H - h) / 2f, w, h);
        Glow(r);
        Fill(r, Bg);
        Grad(new Rect(r.x, r.y, w, 3f));
        Grad(new Rect(r.x, r.yMax - 3f, w, 3f));
        Fill(new Rect(r.x, r.y, 3f, h), Cyan);
        Fill(new Rect(r.xMax - 3f, r.y, 3f, h), Purple);
        return r;
    }

    public static void Fill(Rect r, Color c)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    public static void Grad(Rect r, float a = 1f)
    {
        if (Event.current.type != EventType.Repaint || _grad == null)
            return;
        GUI.color = new Color(1f, 1f, 1f, a);
        GUI.DrawTexture(r, _grad, ScaleMode.StretchToFill, true);
        GUI.color = Color.white;
    }

    public static void Frame(Rect r, Color c, float t = 1f)
    {
        Fill(new Rect(r.x, r.y, r.width, t), c);
        Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
        Fill(new Rect(r.x, r.y + t, t, r.height - 2f * t), c);
        Fill(new Rect(r.xMax - t, r.y + t, t, r.height - 2f * t), c);
    }

    public static void Label(Rect r, string t, Color c, int size = 16, TextAnchor a = TextAnchor.MiddleLeft, bool wrap = false, bool bold = false)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(t))
            return;
        Style(size, a, wrap, bold);
        _content.text = t;
        GUI.contentColor = c;
        GUI.Label(r, _content, _style);
        GUI.contentColor = Color.white;
    }

    public static bool Hover(Rect r)
    {
        return r.Contains(_mouse);
    }

    public static bool Click(Rect r)
    {
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 0 && Hover(r))
        {
            e.Use();
            if (Focus != null)
                Commit();
            return true;
        }

        return false;
    }

    public static bool Button(Rect r, string t, bool on = false)
    {
        var hov = Hover(r);
        var edge = on ? Cyan : Purple;
        Fill(r, on ? Color.Lerp(Btn, edge, 0.35f) : hov ? Color.Lerp(Btn, edge, 0.25f) : Btn);
        Frame(r, A(edge, on || hov ? 1f : 0.55f));
        Label(r, t, on ? Color.white : Text, 15, TextAnchor.MiddleCenter, false, true);
        return Click(r);
    }

    public static void Field(object id, Rect r, string value, Action<string> commit, int max = 64)
    {
        var e = Event.current;
        var foc = ReferenceEquals(Focus, id);
        var hov = Hover(r);
        if (hov && e.type == EventType.MouseDown && e.button == 0)
        {
            _clickedField = true;
            e.Use();
            if (!foc)
            {
                if (Focus != null)
                    Commit();
                Focus = id;
                Buffer = value ?? "";
                _commit = commit;
                _max = max;
                _all = Buffer.Length > 0;
                foc = true;
            }
            else
            {
                _all = false;
            }
        }

        Fill(r, Bg);
        Frame(r, foc ? Cyan : hov ? Purple : A(Purple, 0.45f), foc ? 2f : 1f);
        var inner = new Rect(r.x + 8f, r.y, r.width - 16f, r.height);
        if (!foc)
        {
            Label(inner, value ?? "", Text, 15);
            return;
        }

        var shown = Buffer;
        if (_all)
            Fill(new Rect(inner.x, r.y + 5f, Mathf.Min(Width(shown, 15), inner.width), r.height - 10f), A(Purple, 0.6f));
        else if ((int)(Time.realtimeSinceStartup * 2f) % 2 == 0)
            shown += "|";
        Label(inner, shown, Color.white, 15, Width(Buffer, 15) > inner.width - 8f ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
    }

    public static void Commit()
    {
        var c = _commit;
        var b = Buffer;
        Focus = null;
        _commit = null;
        _all = false;
        c?.Invoke(b);
    }

    public static void CancelEdit()
    {
        Focus = null;
        _commit = null;
        _all = false;
        Buffer = "";
    }

    public static void TypeKeys()
    {
        if (Focus == null)
            return;

        var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            Commit();
            return;
        }

        if (ctrl)
        {
            if (Input.GetKeyDown(KeyCode.A))
                _all = Buffer.Length > 0;
            if (Input.GetKeyDown(KeyCode.C))
                GUIUtility.systemCopyBuffer = Buffer;
            if (Input.GetKeyDown(KeyCode.X))
            {
                GUIUtility.systemCopyBuffer = Buffer;
                Buffer = "";
                _all = false;
            }
            if (Input.GetKeyDown(KeyCode.V))
                Insert((GUIUtility.systemCopyBuffer ?? "").Replace("\r", "").Replace("\n", " "));
            return;
        }

        if (Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Delete))
        {
            Erase();
            _repeat = Time.realtimeSinceStartup + 0.45f;
        }
        else if (Input.GetKey(KeyCode.Backspace) && Time.realtimeSinceStartup >= _repeat)
        {
            Erase();
            _repeat = Time.realtimeSinceStartup + 0.04f;
        }

        var typed = Input.inputString;
        if (!string.IsNullOrEmpty(typed))
            Insert(typed);
    }

    private static void Erase()
    {
        if (_all)
        {
            Buffer = "";
            _all = false;
        }
        else if (Buffer.Length > 0)
        {
            Buffer = Buffer.Substring(0, Buffer.Length - 1);
        }
    }

    private static void Insert(string s)
    {
        foreach (var c in s)
        {
            if (char.IsControl(c))
                continue;
            if (_all)
            {
                Buffer = "";
                _all = false;
            }

            if (Buffer.Length < _max)
                Buffer += c;
        }
    }

    private static float Width(string t, int size)
    {
        Style(size, TextAnchor.MiddleLeft, false, false);
        _content.text = t ?? "";
        return _style.CalcSize(_content).x;
    }

    private static void Glow(Rect r)
    {
        for (var i = 6; i >= 1; i--)
        {
            var grow = i * 3f;
            var glow = new Rect(r.x - grow, r.y - grow, r.width + grow * 2f, r.height + grow * 2f);
            Fill(new Rect(glow.x, glow.y + 3f, 3f, glow.height - 6f), A(Cyan, 0.16f - i * 0.022f));
            Fill(new Rect(glow.xMax - 3f, glow.y + 3f, 3f, glow.height - 6f), A(Purple, 0.16f - i * 0.022f));
        }
    }

    private static void Style(int size, TextAnchor a, bool wrap, bool bold)
    {
        _style.fontSize = size;
        _style.alignment = a;
        _style.wordWrap = wrap;
        _style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        _style.clipping = TextClipping.Clip;
    }

    private static void Ensure()
    {
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label);
            _style.normal.textColor = Color.white;
            _style.richText = false;
            _style.padding = new RectOffset();
            _style.margin = new RectOffset();
            _content = new GUIContent();
        }

        if (_grad != null)
            return;

        _grad = new Texture2D(64, 1, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        for (var i = 0; i < 64; i++)
            _grad.SetPixel(i, 0, Color.Lerp(Cyan, Purple, i / 63f));
        _grad.Apply();
    }
}
