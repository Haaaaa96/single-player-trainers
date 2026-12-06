using UnityEngine;

namespace WorldApartMod;

/// <summary>
/// IMGUI implementation of <see cref="IPanelCanvas"/>. This game's IL2CPP build strips most style setters
/// (fontSize, fontStyle, alignment, GUIStyleState.background, hover/active states), so every visual is
/// drawn here from members that are present in the shipped metadata (checked offline against build
/// 27076172): GUI.DrawTexture tinted through GUI.color, GUI.Label with rich-text size tags,
/// GUI.contentColor/backgroundColor, GUIStyle.richText/wordWrap/padding/clipping, GUIStyle.CalcSize/CalcHeight,
/// GUI.Button with a blank style as an invisible click target, GUI.DoTextField and the full
/// GUI.BeginScrollView overload.
/// </summary>
public sealed class UnityPanelCanvas : IPanelCanvas
{
    private const int TextFieldHint = 0x5741_544D;
    private static bool _selectOnFocusFailed;
    private static readonly Color Clear = new(0, 0, 0, 0);
    private readonly GUIStyle _line, _wrap, _hit, _field, _scrollbar;
    private readonly Texture2D _white;

    public UnityPanelCanvas()
    {
        var skin = GUI.skin;
        _line = TextStyle(skin.label, wrap: false);
        _wrap = TextStyle(skin.label, wrap: true);
        _hit = new GUIStyle();
        _field = new GUIStyle(skin.textField) { richText = false, wordWrap = false, clipping = TextClipping.Clip };
        _field.padding = new RectOffset(2, 2, 2, 2);
        _field.normal.textColor = ToColor(PanelTheme.TextPrimary);
        _scrollbar = skin.verticalScrollbar;
        _white = Texture2D.whiteTexture; // engine-owned; tinted through GUI.color, never destroyed
    }

    private static GUIStyle TextStyle(GUIStyle source, bool wrap)
    {
        var style = new GUIStyle(source) { richText = true, wordWrap = wrap, clipping = TextClipping.Clip };
        style.padding = new RectOffset(0, 0, 0, 0);
        style.normal.textColor = new Color(1, 1, 1, 1); // tinted per call through GUI.contentColor
        return style;
    }

    public static Color ToColor(Rgba c) => new(c.R, c.G, c.B, c.A);
    private static Rect ToRect(Box b) => new(b.X, b.Y, b.W, b.H);
    private static GUIContent Content(string text) => new(text);

    public (float X, float Y) Mouse
    {
        get
        {
            var current = Event.current;
            if (current == null) return (float.NegativeInfinity, float.NegativeInfinity);
            var position = current.mousePosition;
            return (position.x, position.y);
        }
    }

    public void Fill(Box box, Rgba color)
    {
        if (box.W <= 0 || box.H <= 0 || color.A <= 0) return;
        var original = GUI.color;
        GUI.color = ToColor(color);
        try { GUI.DrawTexture(ToRect(box), _white, ScaleMode.StretchToFill, true); }
        finally { GUI.color = original; }
    }

    public void Text(Box box, string rich, Rgba color, bool wrap)
    {
        var original = GUI.contentColor;
        GUI.contentColor = ToColor(color);
        try { GUI.Label(ToRect(box), Content(rich), wrap ? _wrap : _line); }
        finally { GUI.contentColor = original; }
    }

    public float TextHeight(string rich, float width) =>
        rich.Length == 0 ? 0 : Mathf.Max(16, _wrap.CalcHeight(Content(rich), width));

    public (float W, float H) TextSize(string rich)
    {
        var size = _line.CalcSize(Content(rich));
        return (size.x, size.y);
    }

    public bool Hit(Box box, bool enabled)
    {
        bool original = GUI.enabled;
        GUI.enabled = enabled;
        try { return GUI.Button(ToRect(box), Content(""), _hit) && enabled; }
        finally { GUI.enabled = original; }
    }

    public string Field(string key, Box box, string value, bool enabled)
    {
        var rect = ToRect(box);
        // IMGUI matches control ids by hint. One shared hint made ids follow drawing order, so after
        // scrolling (off-screen rows are not drawn) the caret and typed text moved to another row.
        int id = GUIUtility.GetControlID(FieldHint(key), FocusType.Keyboard, rect);
        bool hadFocus = GUIUtility.keyboardControl == id;
        var content = Content(value);
        var originalBackground = GUI.backgroundColor;
        bool originalEnabled = GUI.enabled;
        GUI.backgroundColor = Clear; // hide the skin's field texture; PanelView draws the frame
        GUI.enabled = enabled;       // IMGUI ignores input and dims the text of disabled fields
        try { GUI.DoTextField(rect, id, content, false, 32, _field); }
        finally { GUI.backgroundColor = originalBackground; GUI.enabled = originalEnabled; }
        if (enabled && !hadFocus && GUIUtility.keyboardControl == id) SelectAll(id);
        return enabled ? content.text ?? "" : value;
    }

    /// <summary>A click that focuses a field selects its text, so typing replaces the old number.</summary>
    private static void SelectAll(int id)
    {
        if (_selectOnFocusFailed) return;
        try
        {
            var state = GUIUtility.GetStateObject(Il2CppInterop.Runtime.Il2CppType.Of<TextEditor>(), id);
            state?.TryCast<TextEditor>()?.SelectAll();
        }
        catch (System.Exception ex)
        {
            _selectOnFocusFailed = true; // cosmetic only: keep typing usable without it
            MelonLoader.MelonLogger.Warning("Field select-all unavailable: " + ex.Message);
        }
    }

    /// <summary>Stable per-field hint (FNV-1a), independent of process string-hash randomisation.</summary>
    private static int FieldHint(string key)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char character in key) { hash ^= character; hash *= 16777619; }
            return (int)hash ^ TextFieldHint;
        }
    }

    public float BeginScroll(Box area, float scrollY, float contentWidth, float contentHeight)
    {
        var original = GUI.backgroundColor;
        GUI.backgroundColor = ToColor(PanelTheme.Accent.WithAlpha(0.45f)); // tints the skin scrollbar
        try
        {
            var position = GUI.BeginScrollView(ToRect(area), new Vector2(0, scrollY), new Rect(0, 0, contentWidth, contentHeight),
                false, true, GUIStyle.none, _scrollbar, GUIStyle.none);
            return position.y;
        }
        finally { GUI.backgroundColor = original; }
    }

    public void EndScroll() => GUI.EndScrollView(true);
}
