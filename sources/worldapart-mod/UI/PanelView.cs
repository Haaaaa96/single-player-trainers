using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldApartMod;

/// <summary>Axis-aligned rectangle in panel pixels; independent of UnityEngine.</summary>
public readonly record struct Box(float X, float Y, float W, float H)
{
    public float XMax => X + W;
    public float YMax => Y + H;
    public bool Contains(float px, float py) => px >= X && px < X + W && py >= Y && py < Y + H;
    public Box Inset(float dx, float dy) => new(X + dx, Y + dy, Math.Max(0, W - 2 * dx), Math.Max(0, H - 2 * dy));
}

public enum Align { Left, Center, Right }

/// <summary>
/// Drawing primitives the panel needs. The game implements it with the IMGUI members this IL2CPP build
/// keeps; the offline preview implements it with HTML. Text arguments are rich text built by <see cref="Rich"/>.
/// </summary>
public interface IPanelCanvas
{
    /// <summary>Mouse position in the current drawing space (inside a scroll view: content space).</summary>
    (float X, float Y) Mouse { get; }
    void Fill(Box box, Rgba color);
    void Text(Box box, string rich, Rgba color, bool wrap);
    float TextHeight(string rich, float width);
    (float W, float H) TextSize(string rich);
    /// <summary>Invisible click target. Returns true on click; never clicks while disabled.</summary>
    bool Hit(Box box, bool enabled);
    /// <summary>
    /// Plain single-line text field (no rich text). Drawn without chrome; the caller draws the frame. It is
    /// called for disabled fields too, so keyboard control ids stay in the same order when a row becomes usable.
    /// <paramref name="key"/> identifies the field across frames: rows scrolled out of view are not drawn, so
    /// keyboard focus must follow the key, not the drawing order.
    /// </summary>
    string Field(string key, Box box, string value, bool enabled);
    /// <summary>Starts a vertically scrolling region; content coordinates start at (0,0).</summary>
    float BeginScroll(Box area, float scrollY, float contentWidth, float contentHeight);
    void EndScroll();
}

/// <summary>
/// The panel's layout, state and interaction, written once against <see cref="IPanelCanvas"/> so the
/// in-game panel and the offline preview are produced by the same code.
/// </summary>
public sealed class PanelView
{
    private const string AllCategories = "全部分类";
    private const float ScrollbarWidth = 14, CategoryColumns = 5;
    private static readonly string[] ProblemWords = { "失败", "错误", "无法", "拒绝", "不匹配", "停用", "超时", "异常", "不支持" };

    private readonly Dictionary<string, string> _inputs = new();
    private readonly Dictionary<string, MenuRow> _seen = new();
    private IReadOnlyList<MenuRow>? _lastRows;
    private float _scroll;
    private string _search = "";
    private int _categoryIndex;
    private string _category = AllCategories;
    private bool _showCategories;

    public string Search { get => _search; set => _search = value ?? ""; }

    /// <summary>Region of the title bar that drags the window (excludes the close button).</summary>
    public static Box DragHandle(Box window) => new(window.X, window.Y, window.W - 92, PanelTheme.TitleHeight);

    /// <summary>Draws the whole panel. Returns true when the user asked to close it.</summary>
    public bool Draw(IPanelCanvas canvas, MenuModel model, Box window, string version, string toggleLabel, string targetBuild)
    {
        if (!ReferenceEquals(_lastRows, model.Rows))
        {
            _seen.Clear(); _inputs.Clear(); _lastRows = model.Rows;
        }
        canvas.Fill(window, PanelTheme.Backdrop);
        Frame(canvas, window, PanelTheme.BorderStrong);
        if (DrawTitleBar(canvas, model, window, version)) return true;

        float pad = PanelTheme.Pad;
        float top = window.Y + PanelTheme.TitleHeight + pad;
        top = DrawNotice(canvas, model, new Box(window.X + pad, top, window.W - 2 * pad, 0), toggleLabel, targetBuild) + pad;

        string footer = "先备份存档。目标值是修改后的数值，新增量是本次增加量。请勿与独立修改器同时使用。";
        string footerRich = Rich.Styled(footer, PanelTheme.SmallSize);
        float footerHeight = canvas.TextHeight(footerRich, window.W - 2 * pad);
        float footerTop = window.YMax - pad - footerHeight;
        canvas.Fill(new Box(window.X + pad, footerTop - pad / 2, window.W - 2 * pad, 1), PanelTheme.Border);
        canvas.Text(new Box(window.X + pad, footerTop, window.W - 2 * pad, footerHeight), footerRich, PanelTheme.TextMuted, true);

        var nav = new Box(window.X + pad, top, PanelTheme.NavWidth, footerTop - pad - top);
        DrawNavigation(canvas, model, nav);
        canvas.Fill(new Box(nav.XMax + pad / 2, top, 1, nav.H), PanelTheme.Border);

        var content = new Box(nav.XMax + pad, top, window.XMax - pad - (nav.XMax + pad), nav.H);
        DrawContent(canvas, model, content);
        return false;
    }

    private bool DrawTitleBar(IPanelCanvas canvas, MenuModel model, Box window, string version)
    {
        var bar = new Box(window.X, window.Y, window.W, PanelTheme.TitleHeight);
        canvas.Fill(bar, PanelTheme.TitleBar);
        canvas.Fill(new Box(bar.X, bar.YMax - 1, bar.W, 1), PanelTheme.Border);
        canvas.Fill(new Box(bar.X, bar.Y, bar.W, 2), PanelTheme.Accent.WithAlpha(0.7f));

        float x = bar.X + PanelTheme.Pad;
        x = Line(canvas, new Box(x, bar.Y, 400, bar.H), Rich.Styled("不问凡尘", PanelTheme.TitleSize, true), PanelTheme.Accent, Align.Left) + 10;
        x = Line(canvas, new Box(x, bar.Y + 1, 300, bar.H), Rich.Styled("内置修改器", PanelTheme.BodySize), PanelTheme.TextSecondary, Align.Left) + 8;
        Line(canvas, new Box(x, bar.Y + 2, 120, bar.H), Rich.Styled("v" + version, PanelTheme.SmallSize), PanelTheme.TextMuted, Align.Left);

        var close = new Box(bar.XMax - PanelTheme.Pad - 64, bar.Y + (bar.H - 28) / 2, 64, 28);
        bool closing = Button(canvas, close, "收起", ButtonKind.Ghost, true);

        bool writable = model.WritesEnabled;
        string badge = writable ? "可修改" : "只读";
        var badgeRich = Rich.Styled(badge, PanelTheme.BadgeSize, true);
        float badgeWidth = canvas.TextSize(badgeRich).W + 20;
        var badgeBox = new Box(close.X - 12 - badgeWidth, bar.Y + (bar.H - 22) / 2, badgeWidth, 22);
        var tone = writable ? PanelTheme.Cinnabar : PanelTheme.Jade;
        canvas.Fill(badgeBox, writable ? PanelTheme.CinnabarSoft : PanelTheme.JadeSoft);
        Frame(canvas, badgeBox, tone.WithAlpha(0.55f));
        Line(canvas, badgeBox, badgeRich, tone, Align.Center);
        return closing;
    }

    private static float DrawNotice(IPanelCanvas canvas, MenuModel model, Box area, string toggleLabel, string targetBuild)
    {
        string info = $"{toggleLabel} 打开 / 收起 · 适配 Steam build {targetBuild}；游戏更新后按名称和签名实时复核，不符的功能会停用并说明原因。";
        var infoRich = Rich.Styled(info, PanelTheme.SmallSize);
        float height = canvas.TextHeight(infoRich, area.W);
        canvas.Text(new Box(area.X, area.Y, area.W, height), infoRich, PanelTheme.TextMuted, true);
        float bottom = area.Y + height;
        if (model.WritesEnabled) return bottom;

        string readOnly = "当前为只读模式。需要修改时，把 UserData/MelonPreferences.cfg 中 EnableWrites 改为 true 并重开游戏。";
        var rich = Rich.Styled(readOnly, PanelTheme.SmallSize);
        float textHeight = canvas.TextHeight(rich, area.W - 24);
        var callout = new Box(area.X, bottom + 8, area.W, textHeight + 14);
        canvas.Fill(callout, PanelTheme.JadeSoft);
        canvas.Fill(new Box(callout.X, callout.Y, PanelTheme.AccentBar, callout.H), PanelTheme.Jade);
        canvas.Text(new Box(callout.X + 14, callout.Y + 7, callout.W - 24, textHeight), rich, PanelTheme.TextPrimary, true);
        return callout.YMax;
    }

    private void DrawNavigation(IPanelCanvas canvas, MenuModel model, Box nav)
    {
        var caption = Rich.Styled("功能页", PanelTheme.BadgeSize, true);
        Line(canvas, new Box(nav.X + 12, nav.Y, nav.W, 20), caption, PanelTheme.TextMuted, Align.Left);
        float y = nav.Y + 26;
        for (int i = 0; i < model.Sections.Count; i++)
        {
            var item = new Box(nav.X, y, nav.W, PanelTheme.NavItemHeight);
            bool selected = i == model.Selected, enabled = !model.Busy;
            bool hover = enabled && Hovered(canvas, item);
            if (selected)
            {
                canvas.Fill(item, PanelTheme.AccentSoft);
                canvas.Fill(new Box(item.X, item.Y, PanelTheme.AccentBar, item.H), PanelTheme.Accent);
            }
            else if (hover) canvas.Fill(item, PanelTheme.SurfaceHover);
            var color = selected ? PanelTheme.TextPrimary : hover ? PanelTheme.TextPrimary : PanelTheme.TextSecondary;
            if (!enabled) color = color.Faded(0.6f);
            Line(canvas, new Box(item.X + 14, item.Y, item.W - 18, item.H), Rich.Styled(model.Sections[i].Name, PanelTheme.BodySize, selected), color, Align.Left);
            if (canvas.Hit(item, enabled))
            {
                model.Select(i); _scroll = 0; _search = "";
                _categoryIndex = 0; _category = AllCategories; _showCategories = false;
            }
            y += PanelTheme.NavItemHeight + 2;
        }
    }

    private void DrawContent(IPanelCanvas canvas, MenuModel model, Box content)
    {
        float top = content.Y;
        string title = model.Sections.Count > 0 ? model.Sections[model.Selected].Name : "正在初始化";
        var refresh = new Box(content.XMax - 112, top, 112, PanelTheme.ControlHeight);
        Line(canvas, new Box(content.X, top, content.W - 130, PanelTheme.ControlHeight), Rich.Styled(title, PanelTheme.HeadingSize, true), PanelTheme.TextPrimary, Align.Left);
        if (Button(canvas, refresh, "读取 / 刷新", ButtonKind.Secondary, !model.Busy && model.Sections.Count > 0)) model.QueueRefresh();
        top += PanelTheme.ControlHeight + 10;

        var categories = new[] { AllCategories }.Concat(model.Rows.Select(row => row.Category).Where(c => c.Length > 0).Distinct()).ToArray();
        if (_categoryIndex >= categories.Length) { _categoryIndex = 0; _category = AllCategories; }
        float categoryWidth = categories.Length > 1 ? 132 : 0;
        var search = new Box(content.X, top, content.W - (categoryWidth > 0 ? categoryWidth + PanelTheme.Gap : 0), PanelTheme.ControlHeight);
        _search = InputBox(canvas, "#search", search, _search, "搜索名称或说明", true);
        if (categoryWidth > 0)
        {
            var toggle = new Box(content.XMax - categoryWidth, top, categoryWidth, PanelTheme.ControlHeight);
            if (Button(canvas, toggle, _category + (_showCategories ? "  ▲" : "  ▼"), _showCategories ? ButtonKind.Selected : ButtonKind.Secondary, true))
                _showCategories = !_showCategories;
        }
        top += PanelTheme.ControlHeight + PanelTheme.Gap;

        if (_showCategories && categories.Length > 1)
        {
            float cellWidth = (content.W - (CategoryColumns - 1) * 6) / CategoryColumns;
            for (int i = 0; i < categories.Length; i++)
            {
                int column = i % (int)CategoryColumns, line = i / (int)CategoryColumns;
                var cell = new Box(content.X + column * (cellWidth + 6), top + line * 34, cellWidth, 28);
                if (Button(canvas, cell, categories[i], i == _categoryIndex ? ButtonKind.Selected : ButtonKind.Chip, true))
                {
                    _categoryIndex = i; _category = categories[i]; _showCategories = false; _scroll = 0;
                }
            }
            top += ((categories.Length + (int)CategoryColumns - 1) / (int)CategoryColumns) * 34 + 4;
        }

        string message = model.Busy ? "处理中，请稍候…" : model.Message;
        var messageRich = Rich.Styled(message, PanelTheme.SmallSize + 1);
        float messageText = Math.Min(80, canvas.TextHeight(messageRich, content.W - 28));
        var messageBox = new Box(content.X, content.YMax - messageText - 14, content.W, messageText + 14);
        var list = new Box(content.X, top, content.W, Math.Max(60, messageBox.Y - PanelTheme.Gap - top));
        DrawRows(canvas, model, list);
        DrawMessage(canvas, model, messageBox, messageRich, messageText);
    }

    private static void DrawMessage(IPanelCanvas canvas, MenuModel model, Box box, string rich, float textHeight)
    {
        string text = model.Busy ? "" : model.Message;
        bool problem = ProblemWords.Any(word => text.Contains(word));
        var tone = model.Busy ? PanelTheme.Accent : problem ? PanelTheme.Cinnabar : PanelTheme.Jade;
        canvas.Fill(box, model.Busy ? PanelTheme.AccentSoft : problem ? PanelTheme.CinnabarSoft : PanelTheme.JadeSoft);
        canvas.Fill(new Box(box.X, box.Y, PanelTheme.AccentBar, box.H), tone);
        canvas.Text(new Box(box.X + 14, box.Y + 7, box.W - 28, textHeight), rich, PanelTheme.TextPrimary, true);
    }

    private void DrawRows(IPanelCanvas canvas, MenuModel model, Box area)
    {
        var visible = model.Rows.Where(row =>
            (_categoryIndex == 0 || row.Category == _category) &&
            (_search.Length == 0 || row.Name.Contains(_search, StringComparison.OrdinalIgnoreCase) ||
             row.Hint.Contains(_search, StringComparison.OrdinalIgnoreCase))).ToList();
        float innerWidth = area.W - ScrollbarWidth - 4;
        if (visible.Count == 0)
        {
            canvas.Fill(area, PanelTheme.Surface.Faded(0.5f));
            Frame(canvas, area, PanelTheme.Border);
            string empty = model.Rows.Count == 0 ? "尚未读取。进入存档后点右上角“读取 / 刷新”。" : "没有符合搜索或分类的条目。";
            Line(canvas, area, Rich.Styled(empty, PanelTheme.BodySize), PanelTheme.TextMuted, Align.Center);
            return;
        }
        var heights = visible.Select(row => RowHeight(canvas, row, innerWidth)).ToList();
        float contentHeight = heights.Sum() + PanelTheme.RowGap * visible.Count;
        _scroll = canvas.BeginScroll(area, _scroll, innerWidth, Math.Max(contentHeight, area.H));
        try
        {
            float y = 0;
            for (int i = 0; i < visible.Count; i++)
            {
                // Only rows inside the viewport are drawn; text-field ids stay stable because the
                // visible set is computed identically for the layout and repaint passes of a frame.
                if (y + heights[i] >= _scroll && y <= _scroll + area.H)
                    DrawRow(canvas, model, visible[i], new Box(0, y, innerWidth, heights[i]));
                y += heights[i] + PanelTheme.RowGap;
            }
        }
        finally { canvas.EndScroll(); }
    }

    private static string HintRich(MenuRow row) => Rich.Styled(row.Hint, PanelTheme.SmallSize);

    private static float RowHeight(IPanelCanvas canvas, MenuRow row, float width)
    {
        float head = PanelTheme.ControlHeight;
        float hint = row.Hint.Length > 0 ? 4 + canvas.TextHeight(HintRich(row), width - 2 * PanelTheme.RowPadX) : 0;
        return PanelTheme.RowPadY * 2 + head + hint;
    }

    private void DrawRow(IPanelCanvas canvas, MenuModel model, MenuRow row, Box rect)
    {
        if (!_seen.TryGetValue(row.Key, out var previous) || !ReferenceEquals(previous, row))
        {
            _seen[row.Key] = row;
            _inputs[row.Key] = row.Input;
        }
        bool hasAction = row.Execute != null;
        bool hasInput = hasAction && row.Input != "#action";
        bool usable = row.Enabled && !model.Busy && (!row.RequiresWrite || model.WritesEnabled);
        bool hover = Hovered(canvas, rect);
        canvas.Fill(rect, hover ? PanelTheme.SurfaceHover : PanelTheme.Surface);
        Frame(canvas, rect, PanelTheme.Border);
        // Rows that only inform (or cannot act right now) carry a neutral marker; actionable rows stay clean.
        if (!hasAction || !row.Enabled) canvas.Fill(new Box(rect.X, rect.Y, PanelTheme.AccentBar, rect.H), PanelTheme.BorderStrong);

        float x = rect.X + PanelTheme.RowPadX, y = rect.Y + PanelTheme.RowPadY, right = rect.XMax - PanelTheme.RowPadX;
        float buttonWidth = 92, fieldWidth = 112;
        float actionWidth = hasAction ? buttonWidth + (hasInput ? fieldWidth + PanelTheme.Gap : 0) : 0;
        float nameWidth = Math.Min(220, (right - x - actionWidth) * 0.42f);
        var nameColor = hasAction && !row.Enabled ? PanelTheme.TextSecondary : PanelTheme.TextPrimary;
        Line(canvas, new Box(x, y, nameWidth, PanelTheme.ControlHeight), Rich.Styled(row.Name, PanelTheme.BodySize, true), nameColor, Align.Left);
        float valueX = x + nameWidth + 12;
        Line(canvas, new Box(valueX, y, Math.Max(40, right - actionWidth - valueX - 12), PanelTheme.ControlHeight),
            Rich.Styled(row.Value, PanelTheme.BodySize), PanelTheme.Value, Align.Left);

        if (hasAction)
        {
            float actionX = right - actionWidth;
            if (hasInput)
            {
                var field = new Box(actionX, y, fieldWidth, PanelTheme.ControlHeight);
                _inputs[row.Key] = InputBox(canvas, "row:" + row.Key, field, _inputs[row.Key], "", usable);
                actionX += fieldWidth + PanelTheme.Gap;
            }
            var kind = row.RequiresWrite ? ButtonKind.Primary : ButtonKind.Secondary;
            if (Button(canvas, new Box(actionX, y, buttonWidth, PanelTheme.ControlHeight), row.Button, kind, usable) &&
                model.QueueOperation(row, _inputs[row.Key]) && row.FocusResult)
            {
                _search = ""; _categoryIndex = 0; _category = AllCategories; _scroll = 0;
            }
        }
        if (row.Hint.Length > 0)
        {
            var hint = HintRich(row);
            float hintWidth = rect.W - 2 * PanelTheme.RowPadX;
            canvas.Text(new Box(x, y + PanelTheme.ControlHeight + 4, hintWidth, canvas.TextHeight(hint, hintWidth)), hint, PanelTheme.TextMuted, true);
        }
    }

    // ---- Controls -------------------------------------------------------------------------------

    private enum ButtonKind { Primary, Secondary, Ghost, Chip, Selected }

    private static bool Button(IPanelCanvas canvas, Box box, string label, ButtonKind kind, bool enabled)
    {
        bool hover = enabled && Hovered(canvas, box);
        float alpha = 1;
        Rgba fill, border, text;
        if (!enabled)
        {
            // Unavailable actions turn neutral instead of a dimmed accent, so they never read as "muddy gold".
            fill = PanelTheme.Surface; border = PanelTheme.Border; text = PanelTheme.TextMuted; alpha = 0.8f;
        }
        else switch (kind)
        {
            case ButtonKind.Primary:
                // Soft fill at rest keeps long lists calm; the solid accent appears under the pointer.
                fill = hover ? PanelTheme.Accent : PanelTheme.AccentSoft; border = PanelTheme.Accent.WithAlpha(hover ? 1 : 0.8f);
                text = hover ? PanelTheme.TextOnAccent : PanelTheme.AccentHover; break;
            case ButtonKind.Selected:
                fill = PanelTheme.AccentSoft; border = PanelTheme.Accent.WithAlpha(0.7f); text = PanelTheme.Accent; break;
            case ButtonKind.Ghost:
                fill = hover ? PanelTheme.SurfaceHover : PanelTheme.TitleBar; border = PanelTheme.Border; text = PanelTheme.TextSecondary; break;
            case ButtonKind.Chip:
                fill = hover ? PanelTheme.SurfaceHover : PanelTheme.Surface; border = PanelTheme.Border; text = PanelTheme.TextSecondary; break;
            default:
                fill = hover ? PanelTheme.AccentSoft : PanelTheme.Surface; border = PanelTheme.Accent.WithAlpha(0.45f); text = PanelTheme.Accent; break;
        }
        canvas.Fill(box, fill.Faded(alpha));
        Frame(canvas, box, border.Faded(alpha));
        Line(canvas, box, Rich.Styled(label, kind == ButtonKind.Chip || kind == ButtonKind.Selected ? PanelTheme.SmallSize : PanelTheme.BodySize - 1, kind == ButtonKind.Primary && enabled),
            text.Faded(alpha), Align.Center);
        return canvas.Hit(box, enabled);
    }

    private static string InputBox(IPanelCanvas canvas, string key, Box box, string value, string placeholder, bool enabled)
    {
        canvas.Fill(box, enabled ? PanelTheme.Field : PanelTheme.Field.Faded(0.5f));
        Frame(canvas, box, enabled && Hovered(canvas, box) ? PanelTheme.BorderStrong : PanelTheme.Border);
        if (value.Length == 0 && placeholder.Length > 0)
            Line(canvas, new Box(box.X + 9, box.Y, box.W - 12, box.H), Rich.Styled(placeholder, PanelTheme.SmallSize), PanelTheme.TextMuted, Align.Left);
        return canvas.Field(key, new Box(box.X + 6, box.Y + 5, box.W - 10, box.H - 8), value, enabled);
    }

    private static bool Hovered(IPanelCanvas canvas, Box box)
    {
        var (mx, my) = canvas.Mouse;
        return box.Contains(mx, my);
    }

    private static void Frame(IPanelCanvas canvas, Box box, Rgba color)
    {
        canvas.Fill(new Box(box.X, box.Y, box.W, 1), color);
        canvas.Fill(new Box(box.X, box.YMax - 1, box.W, 1), color);
        canvas.Fill(new Box(box.X, box.Y + 1, 1, box.H - 2), color);
        canvas.Fill(new Box(box.XMax - 1, box.Y + 1, 1, box.H - 2), color);
    }

    /// <summary>Draws one line of text aligned inside the box and vertically centred. Returns its right edge.</summary>
    private static float Line(IPanelCanvas canvas, Box box, string rich, Rgba color, Align align)
    {
        var (w, h) = canvas.TextSize(rich);
        w = Math.Min(w, box.W);
        float x = align switch { Align.Center => box.X + (box.W - w) / 2, Align.Right => box.XMax - w, _ => box.X };
        canvas.Text(new Box(x, box.Y + (box.H - h) / 2, w + 1, h), rich, color, false);
        return x + w;
    }
}
