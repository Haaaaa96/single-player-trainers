using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WorldApartMod;

/// <summary>RGBA colour in 0–1 floats. Kept free of UnityEngine so the offline preview can share it.</summary>
public readonly record struct Rgba(float R, float G, float B, float A = 1f)
{
    public static Rgba Hex(string hex, float alpha = 1f)
    {
        int value = int.Parse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgba(((value >> 16) & 0xFF) / 255f, ((value >> 8) & 0xFF) / 255f, (value & 0xFF) / 255f, alpha);
    }

    public Rgba WithAlpha(float alpha) => this with { A = alpha };
    public Rgba Faded(float factor) => this with { A = A * factor };
    public string ToHtml() => $"rgba({(int)(R * 255)},{(int)(G * 255)},{(int)(B * 255)},{A.ToString("0.###", CultureInfo.InvariantCulture)})";
}

/// <summary>
/// Design tokens for the in-game panel: ink-wash dark surfaces, parchment text, gold accent, jade for
/// safe/read-only state and cinnabar for writes and errors. Every visual value the panel uses comes from here.
/// </summary>
public static class PanelTheme
{
    // Surfaces, darkest to lightest.
    public static readonly Rgba Backdrop = Rgba.Hex("0F1114", 0.97f);
    public static readonly Rgba TitleBar = Rgba.Hex("181B20");
    public static readonly Rgba Surface = Rgba.Hex("1A1E23");
    public static readonly Rgba SurfaceHover = Rgba.Hex("222831");
    public static readonly Rgba Field = Rgba.Hex("0C0E11");
    public static readonly Rgba Border = Rgba.Hex("2E353E");
    public static readonly Rgba BorderStrong = Rgba.Hex("4A525C");

    // Text.
    public static readonly Rgba TextPrimary = Rgba.Hex("ECE6D8");
    public static readonly Rgba TextSecondary = Rgba.Hex("B4AD9F");
    public static readonly Rgba TextMuted = Rgba.Hex("7F8790");
    public static readonly Rgba TextOnAccent = Rgba.Hex("1A1408");
    /// <summary>Current values: a pale gold that reads as data, quieter than the accent used for actions.</summary>
    public static readonly Rgba Value = Rgba.Hex("DCCBA6");

    // Accents.
    public static readonly Rgba Accent = Rgba.Hex("D8B26E");
    public static readonly Rgba AccentHover = Rgba.Hex("E7C688");
    public static readonly Rgba AccentSoft = Rgba.Hex("D8B26E", 0.14f);
    public static readonly Rgba Jade = Rgba.Hex("6DBFA6");
    public static readonly Rgba JadeSoft = Rgba.Hex("6DBFA6", 0.14f);
    public static readonly Rgba Cinnabar = Rgba.Hex("E07A5F");
    public static readonly Rgba CinnabarSoft = Rgba.Hex("E07A5F", 0.14f);

    // Type scale, applied through rich-text size tags (GUIStyle.fontSize is stripped in this game build).
    public const int TitleSize = 19, HeadingSize = 17, BodySize = 15, SmallSize = 13, BadgeSize = 12;

    // Spacing and geometry.
    public const float Pad = 14, Gap = 8, TitleHeight = 44, NavWidth = 164, NavItemHeight = 38,
        ControlHeight = 30, RowGap = 6, RowPadX = 12, RowPadY = 9, AccentBar = 3;
}

/// <summary>Builds the rich-text strings the panel draws. Game text is escaped so it can never open a tag.</summary>
public static class Rich
{
    private static readonly Regex TagLike = new("<(?=/?(b|i|size|color|material|quad)\\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string Escape(string text) => TagLike.Replace(text ?? "", "＜");

    public static string Styled(string text, int size, bool bold = false)
    {
        string body = $"<size={size}>{Escape(text)}</size>";
        return bold ? "<b>" + body + "</b>" : body;
    }
}
