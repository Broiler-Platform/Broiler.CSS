using System;
using System.Buffers;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace Broiler.CSS;

/// <summary>
/// The used color scheme a system color is resolved against (CSS Color Adjust
/// Module Level 1). Defaults to <see cref="Light"/>: a document that says
/// nothing about <c>color-scheme</c> renders against the light palette, which is
/// what a reference browser does and therefore what the WPT references show.
/// </summary>
public enum CssColorScheme
{
    Light,
    Dark,
}

/// <summary>
/// Resolves the CSS Color Module Level 4 <em>system colors</em> (§6) — the
/// <c>&lt;color&gt;</c> keywords that name a part of the UA/platform palette,
/// e.g. <c>Canvas</c>, <c>CanvasText</c>, <c>ButtonFace</c>, <c>LinkText</c>.
/// <para>
/// DIAGNOSTIC NOTE (WPT issue #1491, problem 28): this table used to carry only
/// <c>Field</c> and <c>FieldText</c>. Every other system color fell through to
/// the named-color lookup, which does not know them, so each resolved to the
/// unknown-color fallback — black. <c>forced-colors-mode-20.html</c> paints
/// <c>body { background-color: Canvas }</c> and rendered a 98% black canvas
/// against Chromium's 98% white, and the whole system-color family failed the
/// same way. If a system color paints black again, this table is the place to
/// look.
/// </para>
/// <para>
/// The light values match what Chromium reports for a default document, because
/// the WPT references are Chromium screenshots — a divergence here is a
/// whole-canvas pixel mismatch. The dark ones are those of Chromium 158.
/// Forced-colors mode is a separate palette that nothing currently emulates, so
/// <c>forced-colors</c> keeps computing to <c>none</c> and these values stand.
/// </para>
/// </summary>
public static class CssSystemColors
{
    /// <summary>Each name with its color in a light scheme and in a dark one.</summary>
    private static readonly FrozenDictionary<string, (CssColor Light, CssColor Dark)> Palette = CreatePalette();

    private static readonly SearchValues<string> Names =
        SearchValues.Create([.. Palette.Keys], StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves <paramref name="colorName"/> against the light palette. This is
    /// the default for a document that does not use a dark <c>color-scheme</c>.
    /// </summary>
    public static bool TryResolve(string colorName, out CssColor color) =>
        TryResolve(colorName, CssColorScheme.Light, out color);

    /// <summary>
    /// Resolves <paramref name="colorName"/> (case-insensitive, surrounding
    /// whitespace ignored) against the palette for <paramref name="scheme"/>.
    /// Returns <see langword="false"/> when the name is not a system color, so
    /// callers fall through to their named-color lookup unchanged.
    /// </summary>
    public static bool TryResolve(string colorName, CssColorScheme scheme, out CssColor color)
    {
        var isKnown = Palette.TryGetValue(colorName?.Trim() ?? string.Empty, out var colors);
        color = scheme == CssColorScheme.Dark ? colors.Dark : colors.Light;
        return isKnown;
    }

    /// <summary>
    /// Reports whether <paramref name="colorName"/> names a CSS system color,
    /// without resolving it — for callers that only need to classify a keyword.
    /// </summary>
    public static bool IsSystemColor(string colorName) =>
        TryResolve(colorName, CssColorScheme.Light, out _);

    /// <summary>
    /// Whether the name of a system color is in <paramref name="value"/>, if only as a part of another word: a cheap
    /// question for a caller that has many values, of which hardly any has one.
    /// </summary>
    public static bool MayBeIn(string value) => value.AsSpan().ContainsAny(Names);

    private static FrozenDictionary<string, (CssColor Light, CssColor Dark)> CreatePalette()
    {
        CssColor black = new(0, 0, 0), white = new(255, 255, 255);

        // CSS Color 4 §6.1: the current system colors.
        var palette = new Dictionary<string, (CssColor Light, CssColor Dark)>(StringComparer.OrdinalIgnoreCase)
        {
            ["AccentColor"] = InBoth(new(0, 117, 255)),
            ["AccentColorText"] = InBoth(white),
            ["ActiveText"] = InBoth(new(255, 0, 0)),
            ["ButtonBorder"] = (new(118, 118, 118), white),
            ["ButtonFace"] = (new(239, 239, 239), new(107, 107, 107)),
            ["ButtonText"] = (black, white),
            // The dark backdrop that the canvas-background paint path uses, so a dark document stays self-consistent.
            ["Canvas"] = (white, new(18, 18, 18)),
            ["CanvasText"] = (black, white),
            ["Field"] = (white, new(59, 59, 59)),
            ["FieldText"] = (black, white),
            ["GrayText"] = InBoth(new(128, 128, 128)),
            ["Highlight"] = (new(0, 117, 255), new(0, 65, 198, 204)),
            ["HighlightText"] = InBoth(white),
            ["LinkText"] = (new(0, 0, 238), new(158, 158, 255)),
            ["Mark"] = InBoth(new(255, 255, 0)),
            ["MarkText"] = InBoth(black),
            ["SelectedItem"] = (new(0, 117, 255), new(153, 200, 255)),
            ["SelectedItemText"] = (white, new(59, 59, 59)),
            ["VisitedText"] = (new(85, 26, 139), new(208, 173, 240)),
        };

        // §6.2: the deprecated ones. The spec keeps these for compatibility and defines each as an alias of a current
        // system color, so they have no values of their own.
        Alias("ButtonBorder", "ActiveBorder", "InactiveBorder", "ThreeDDarkShadow", "ThreeDHighlight",
            "ThreeDLightShadow", "ThreeDShadow", "WindowFrame");
        Alias("ButtonFace", "ButtonHighlight", "ButtonShadow", "ThreeDFace");
        Alias("Canvas", "ActiveCaption", "AppWorkspace", "Background", "InactiveCaption", "InfoBackground", "Menu",
            "Scrollbar", "Window");
        Alias("CanvasText", "CaptionText", "InfoText", "MenuText", "WindowText");
        Alias("GrayText", "InactiveCaptionText");
        return palette.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        static (CssColor Light, CssColor Dark) InBoth(CssColor color) => (color, color);

        void Alias(string current, params ReadOnlySpan<string> deprecated)
        {
            foreach (var name in deprecated)
                palette.Add(name, palette[current]);
        }
    }
}
