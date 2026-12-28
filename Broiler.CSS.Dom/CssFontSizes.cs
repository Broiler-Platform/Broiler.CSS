using System;
using System.Collections.Generic;
using System.Globalization;

namespace Broiler.CSS.Dom;

/// <summary>The sizes of the font size keywords, and how a size is written.</summary>
internal static class CssFontSizes
{
    // ---- Computed font size ------------------------------------------------
    //
    // CSS Fonts 4 §2.5: font-size computes to an absolute length. The engine resolves every value
    // whose length depends on where the element sits -- em, percentages, larger/smaller, math, rem
    // and the viewport units -- and converts absolute units to px. The absolute-size
    // keywords (small, medium, ...) are left as written: they mean the same thing wherever they are
    // inherited, and the renderer sizes a keyword by the family it reaches (13px rather than 16px
    // for monospace), which a px value would lose. ex, ch, calc() and the like need font metrics or
    // arithmetic the engine does not have, and also stay as written.
    //
    // A size in px can go back to a keyword as well: the initial one, and what is relative to a keyword.
    // That is another size for a child whose family is of the other kind, so a style has a CssFontSize
    // next to the text, and its children have theirs from that.

    // The sizes that Chromium gives CSS Fonts 4 §2.5's absolute-size keywords, in px: in most fonts, where the
    // generic monospace is the only family, and there in quirks mode. For monospace, not all of them are 13/16 of
    // the usual size, as medium is. The renderer has the same table (KeywordFontSizePoints in Broiler.Layout's
    // CssBoxProperties), and a size that changes here has to change there.
    internal static readonly Dictionary<string, (double Px, double MonospacePx, double QuirksMonospacePx)> KeywordFontSizes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["xx-small"] = (9, 9, 9),
            ["x-small"] = (10, 10, 9),
            ["small"] = (13, 12, 10),
            ["medium"] = (CssMetrics.DefaultFontSizePx, 13, 13),
            ["large"] = (18, 16, 16),
            ["x-large"] = (24, 20, 20),
            ["xx-large"] = (32, 26, 26),
            ["xxx-large"] = (48, 39, 40),
            ["-webkit-xxx-large"] = (48, 39, 40), // The older name of xxx-large.
        };

    // What is relative to a keyword has a size for each kind of font, too. The one for monospace is 13/16 of the other,
    // whatever it is for the keyword itself.
    internal const double MonospaceSizeRatio = 13.0 / 16.0;

    // CSS Fonts 4 §2.5: larger/smaller scale the parent's size by this ratio.
    internal const double RelativeSizeRatio = 1.2;

    /// <summary>
    /// What <paramref name="style"/> declares for the font size, as it is written, or null. The style has the result of a
    /// calculation after this, and what a CSS-wide keyword stands for soon, and neither says what it goes back to.
    /// </summary>
    internal static string? TakeDeclaredFontSize(Dictionary<string, string> style)
    {
        if (style.TryGetValue("font-size", out var declared))
            style["font-size"] = CssMathFunctions.Calculate("font-size", declared);
        return declared;
    }

    internal static string FormatFontSizePx(double px) =>
        $"{RoundFontSizePx(px).ToString("0.####", CultureInfo.InvariantCulture)}px";

    internal static double RoundFontSizePx(double px) => Math.Round(px, 4);
}
