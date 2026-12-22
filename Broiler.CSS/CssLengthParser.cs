using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

namespace Broiler.CSS;

/// <summary>
/// Shared static CSS length and number resolution used by the layout engine
/// (<c>ParseLength</c>, <c>ParseNumber</c>, <c>IsValidLength</c>, and
/// <c>GetActualBorderWidth</c>).
/// Viewport-relative units depend on <see cref="SetViewportSize(float, float, string)"/> being called
/// per layout pass, mirroring the renderer.
/// </summary>
public static class CssLengthParser
{
    private const string Percent = "%";

    /// <summary>A line of <c>line-height: normal</c> at the default font size.</summary>
    private const double DefaultLineHeightPx = CssMetrics.DefaultFontSizePx * CssMetrics.NormalLineHeightFactor;

    /// <summary>
    /// Whether this thread has been through <see cref="SetViewportSize(float, float, string?)"/>.
    /// </summary>
    /// <remarks>
    /// The read-side half of the P0-c ambient-state contract, which
    /// <c>Broiler.Layout.AmbientRenderState</c> owns the other half of. It lives
    /// here rather than there because the eight factors below are
    /// <c>[ThreadStatic]</c> in this assembly and Broiler.CSS cannot reference
    /// Broiler.Layout — the dependency runs the other way. What it buys: a worker
    /// thread that never established the viewport reads every factor as zero, so
    /// every <c>vh</c>/<c>vw</c> length silently becomes zero and the render is
    /// wrong in a way that looks like a layout bug. Recording the write here lets
    /// a thread that calls <see cref="SetViewportSize(float, float, string?)"/>
    /// directly — which <c>HtmlContainerInt.PerformLayout</c> does — be credited
    /// for it, which is the gap that kept this slot uninstrumented.
    /// </remarks>
    [ThreadStatic]
    private static bool _viewportEstablished;

    [ThreadStatic]
    private static bool _enforceViewportAssertion;

    /// <summary>True when this thread has set the viewport size.</summary>
    public static bool ViewportEstablishedOnThisThread => _viewportEstablished;

    /// <summary>
    /// Arms the debug-mode check below for the calling thread. Thread-scoped for the
    /// same reason <c>AmbientRenderState.EnforceOnThisThread</c> is: a process-wide
    /// switch armed by one test would fire inside whatever layout test runs beside it.
    /// </summary>
    public static bool EnforceViewportAssertion
    {
        get => _enforceViewportAssertion;
        set => _enforceViewportAssertion = value;
    }

    /// <summary>
    /// Forgets that this thread established the viewport, so a pooled thread does
    /// not vouch for the previous document's dimensions. Deliberately leaves the
    /// factors alone: zeroing them would turn a stale read into a zero read, which
    /// is equally wrong and harder to recognise.
    /// </summary>
    public static void ClearViewportEstablishedRecord() => _viewportEstablished = false;

    private static double ViewportFactor(double factor, string unit)
    {
        AssertViewportEstablished(unit);
        return factor;
    }

    [Conditional("DEBUG")]
    private static void AssertViewportEstablished(string unit)
    {
        if (!_enforceViewportAssertion || _viewportEstablished)
            return;

        throw new InvalidOperationException(
            $"A '{unit}' length was resolved on thread {Environment.CurrentManagedThreadId}, which "
            + "never called CssLengthParser.SetViewportSize — every viewport-relative length on this "
            + "thread is resolving against a zero viewport. A thread that runs layout or paint must "
            + "call AmbientRenderState.Establish first; see "
            + "docs/architecture/multithreading-static-state.md.");
    }

    /// <summary>Pre-computed factor for 1vh (viewport height / 100).</summary>
    [ThreadStatic]
    private static double _vhFactor;

    /// <summary>Pre-computed factor for 1vw (viewport width / 100).</summary>
    [ThreadStatic]
    private static double _vwFactor;

    /// <summary>Pre-computed factor for 1vmin (min dimension / 100).</summary>
    [ThreadStatic]
    private static double _vminFactor;

    /// <summary>Pre-computed factor for 1vmax (max dimension / 100).</summary>
    [ThreadStatic]
    private static double _vmaxFactor;

    /// <summary>
    /// Pre-computed factor for 1vi — 1% of the initial containing block along the
    /// root element's <em>inline</em> axis. Set by <see cref="SetViewportSize(float, float, string)"/>;
    /// equal to <see cref="_vwFactor"/> in a horizontal writing mode.
    /// </summary>
    [ThreadStatic]
    private static double _viFactor;

    /// <summary>
    /// Pre-computed factor for 1vb — 1% of the initial containing block along the
    /// root element's <em>block</em> axis. Set by <see cref="SetViewportSize(float, float, string)"/>;
    /// equal to <see cref="_vhFactor"/> in a horizontal writing mode.
    /// </summary>
    [ThreadStatic]
    private static double _vbFactor;

    /// <summary>
    /// Element <c>zoom</c> factor applied to <em>absolute</em> used lengths
    /// (<c>px</c>/<c>mm</c>/<c>cm</c>/<c>in</c>/<c>pt</c>/<c>pc</c>/<c>q</c>/<c>rem</c>/<c>rlh</c>)
    /// during evaluation — including the sub-terms of a <c>calc()</c>/<c>min()</c>/<c>max()</c>/<c>clamp()</c>
    /// expression, which is why the scaling lives here rather than as a post-multiply at the call
    /// site. Font-relative units (<c>em</c>/<c>ex</c>/<c>ch</c>/<c>ic</c>/<c>lh</c>) are deliberately
    /// excluded: they already ride the caller's zoomed <c>emFactor</c>/<c>lineHeightFactor</c>.
    /// Viewport units are excluded too (element zoom does not scale the viewport). <c>0</c> (the
    /// thread-static default) is treated as the neutral <c>1.0</c>, so a caller that never opts in
    /// is byte-identical to the pre-zoom parser.
    /// </summary>
    [ThreadStatic]
    private static double _absoluteZoom;

    /// <summary>
    /// Element <c>zoom</c> factor applied to <em>percentage</em> terms. Percentages resolve against
    /// their (already resolved) <c>hundredPercent</c> basis; when that basis is the ancestor-zoomed
    /// containing block the caller passes its own zoom here to reach the effective factor, and when
    /// the basis is the box's own already-scaled size it passes <c>1.0</c>. <c>0</c> is treated as
    /// the neutral <c>1.0</c>.
    /// </summary>
    [ThreadStatic]
    private static double _percentZoom;

    private static double AbsoluteZoom => _absoluteZoom > 0 ? _absoluteZoom : 1.0;
    private static double PercentZoom => _percentZoom > 0 ? _percentZoom : 1.0;

    /// <summary>
    /// Sets the viewport dimensions used by <see cref="ParseLength(string, double, double, bool)"/> to
    /// resolve CSS viewport-relative units, assuming a horizontal writing mode
    /// for the logical units (<c>vi</c>/<c>vb</c>).
    /// </summary>
    public static void SetViewportSize(float width, float height) =>
        SetViewportSize(width, height, rootWritingMode: null);

    /// <summary>
    /// Sets the viewport dimensions used by <see cref="ParseLength(string, double, double, bool)"/> to resolve
    /// CSS viewport-relative units, mapping the logical units against
    /// <paramref name="rootWritingMode"/>.
    /// <para>
    /// CSS Values 4 §6.1.4 defines <c>vi</c>/<c>vb</c> against the <em>root
    /// element's</em> inline/block axis — not the axis of the element the unit
    /// appears on — so a per-pass factor is the right granularity. Under a
    /// vertical writing mode the axes swap: the inline axis runs down the page
    /// (so 1vi is 1% of the viewport height) and the block axis runs across it.
    /// </para>
    /// <para>
    /// DIAGNOSTIC NOTE (WPT issue #1491, problem 30): before <c>vb</c> resolved,
    /// <c>page-box-008-print.html</c>'s <c>block-size: 100vb</c> box got no size
    /// at all, so the test rendered 99% hotpink body background where Chromium
    /// renders 99% yellow.
    /// </para>
    /// </summary>
    public static void SetViewportSize(float width, float height, string? rootWritingMode)
    {
        _vwFactor = width * 0.01;
        _vhFactor = height * 0.01;
        _vminFactor = Math.Min(width, height) * 0.01;
        _vmaxFactor = Math.Max(width, height) * 0.01;

        if (CssWritingMode.IsVertical(rootWritingMode))
        {
            _viFactor = _vhFactor;
            _vbFactor = _vwFactor;
        }
        else
        {
            _viFactor = _vwFactor;
            _vbFactor = _vhFactor;
        }

        _viewportEstablished = true;
    }

    /// <summary>
    /// Sets the element <c>zoom</c> factors used while resolving lengths, so a <c>calc()</c> whose
    /// sub-terms mix absolute, percentage and font-/viewport-relative units scales each term
    /// correctly (the hardcoded absolute unit→pixel factors are the only lever that cannot be reached
    /// from outside the parser). Callers set the factors around a parse and reset them to
    /// <c>1.0, 1.0</c> afterwards. Both default to the neutral <c>1.0</c>, so the parser is unchanged
    /// unless a caller opts in. See <see cref="_absoluteZoom"/>/<see cref="_percentZoom"/> for the
    /// unit split.
    /// </summary>
    public static void SetElementZoom(double absoluteZoom, double percentZoom)
    {
        _absoluteZoom = absoluteZoom;
        _percentZoom = percentZoom;
    }

    /// <summary>
    /// Whether <paramref name="unit"/> is an absolute used-length unit that element <c>zoom</c>
    /// scales. Mirrors the engine's non-<c>calc()</c> zoom classification: absolute physical units
    /// plus root-relative <c>rem</c>/<c>rlh</c>; excludes <c>em</c>/<c>ex</c>/<c>ch</c>/<c>ic</c>/<c>lh</c>
    /// (ride the zoomed font metrics) and the viewport units (unaffected by element zoom).
    /// </summary>
    private static bool IsElementZoomAbsoluteUnit(string unit) => unit switch
    {
        CssConstants.Px or CssConstants.Mm or CssConstants.Cm or CssConstants.In or
        CssConstants.Pt or CssConstants.Pc or CssConstants.Q or
        CssConstants.Rem or CssConstants.Rlh => true,
        _ => false,
    };

    /// <summary>
    /// Whether <see cref="ParseLength(string, double, double, bool)"/> can make a length of
    /// <paramref name="value"/>: a dimension, a percentage or a math function that comes out as one,
    /// or a number by itself.
    /// </summary>
    public static bool IsValidLength(string value) =>
        CssCalculation<AnyLength>.TryEvaluate(value, default, out var result) && IsLength(value, result);

    /// <summary>
    /// Whether a declaration can have <paramref name="value"/> where CSS asks for a
    /// <c>&lt;length-percentage&gt;</c>: a number with a unit, a 0 without one, or a math function that comes
    /// out as a length.
    /// </summary>
    /// <remarks>
    /// This is what browsers take, and <see cref="IsValidLength"/> what
    /// <see cref="ParseLength(string, double, double, bool)"/> makes something of. That is also
    /// <c>100% - 10px</c>, <c>calc(100%-10px)</c> and <c>10 px</c>, which browsers drop. And it is not
    /// <c>10cqw</c>, <c>round(up, 50%, 10px)</c> or <c>calc(100vw / 1px * 1em)</c>, which are valid. A function
    /// that only some properties can have counts for all of them, as <c>anchor-size()</c> does.
    /// </remarks>
    public static bool IsLengthPercentage(string value) => CssCalculationTypeChecker.IsLengthPercentage(value);

    public static double ParseNumber(string number, double hundredPercent)
    {
        if (string.IsNullOrEmpty(number))
            return 0f;

        string toParse = number;
        bool isPercent = number.EndsWith('%');

        if (isPercent)
            toParse = number[..^1];

        if (!TryParseCssNumber(toParse, out double result))
            return 0f;

        if (isPercent)
            result = result / 100f * hundredPercent;

        return result;
    }

    public static double ParseLength(string length, double hundredPercent, double emFactor, bool fontAdjust = false) =>
        ParseLength(length, hundredPercent, emFactor, null, fontAdjust, false);

    public static double ParseLength(string length, double hundredPercent, double emFactor, string? defaultUnit) =>
        ParseLength(length, hundredPercent, emFactor, defaultUnit, false, false);

    /// <summary>
    /// <see cref="ParseLength(string, double, double, string?, bool, bool, double?, double?, double?)"/> with the
    /// default font size for that of the root. Assemblies that were compiled when there was no other one call this,
    /// and would stop with a <see cref="MissingMethodException"/> without it.
    /// </summary>
    public static double ParseLength(string length, double hundredPercent, double emFactor, string? defaultUnit,
        bool fontAdjust, bool returnPoints, double? lineHeightFactor, double? rootLineHeightFactor) =>
        ParseLength(length, hundredPercent, emFactor, defaultUnit, fontAdjust, returnPoints, lineHeightFactor,
            rootLineHeightFactor, rootEmFactor: null);

    /// <summary>
    /// Resolves a length of an element: a dimension, a percentage, a number, or a math function over them. It is
    /// 0 for anything else (see <see cref="IsValidLength"/>).
    /// </summary>
    /// <param name="emFactor">The font size of the element, which <c>em</c> goes by.</param>
    /// <param name="rootEmFactor">
    /// The font size of the root element, which <c>rem</c> goes by, also in a function. It is the default font
    /// size if there is none, as for the <c>sizes</c> of an image, which belong to no element. For a length of an
    /// element the caller has to know it, since nothing here does.
    /// </param>
    public static double ParseLength(string length, double hundredPercent, double emFactor, string? defaultUnit,
        bool fontAdjust, bool returnPoints, double? lineHeightFactor = null, double? rootLineHeightFactor = null,
        double? rootEmFactor = null)
    {
        //Return zero if no length specified, zero specified
        if (string.IsNullOrEmpty(length) || length == "0")
            return 0f;

        var bases = new ElementBases(hundredPercent, emFactor,
            lineHeightFactor ?? (emFactor * CssMetrics.NormalLineHeightFactor),
            rootLineHeightFactor ?? DefaultLineHeightPx, rootEmFactor ?? CssMetrics.DefaultFontSizePx,
            fontAdjust, returnPoints);
        if (!CssCalculation<ElementBases>.TryEvaluate(length, bases, out var result) || !IsLength(length, result))
            return 0;

        // A number by itself is in the default unit, or in pixels without one.
        if (!result.IsNumber || string.IsNullOrEmpty(defaultUnit))
            return result.Value;

        return bases.TryResolve(result.Value, defaultUnit, out var pixels) ? pixels : 0;
    }

    /// <summary>
    /// Whether what <paramref name="text"/> comes out as is a length. A number by itself is one, as an
    /// HTML attribute gives it. A math function that comes out as a number is not: browsers drop
    /// <c>width: calc(2 * 30)</c>.
    /// </summary>
    private static bool IsLength(string text, CssCalculationResult result) =>
        !result.IsNumber || TryParseCssNumber(text, out _);

    /// <summary>What a unit stands for when that does not matter, but only whether there is such a unit.</summary>
    private readonly struct AnyLength : ICssUnits
    {
        public bool TryResolve(double number, ReadOnlySpan<char> written, out double value)
        {
            value = number;
            return CanonicalUnit(written) is not null;
        }
    }

    /// <summary>
    /// What a unit stands for on an element: the font and percentage bases the caller gives, the
    /// viewport of <see cref="SetViewportSize(float, float, string)"/> and the zoom of
    /// <see cref="SetElementZoom"/>.
    /// </summary>
    private readonly struct ElementBases(double hundredPercent, double emFactor, double lineHeightFactor,
        double rootLineHeightFactor, double rootEmFactor, bool fontAdjust, bool returnPoints) : ICssUnits
    {
        public bool TryResolve(double number, ReadOnlySpan<char> written, out double pixels)
        {
            pixels = 0;
            if (CanonicalUnit(written) is not { } unit)
                return false;

            if (unit == Percent)
            {
                pixels = number / 100 * hundredPercent * PercentZoom;
                return true;
            }

            // pt with returnPoints yields the raw point count (no px conversion).
            var factor = unit == CssConstants.Pt && returnPoints
                ? 1
                : UnitToPixelFactor(unit, emFactor, fontAdjust, lineHeightFactor, rootLineHeightFactor, rootEmFactor);

            pixels = factor * number;
            if (IsElementZoomAbsoluteUnit(unit))
                pixels *= AbsoluteZoom;
            return !double.IsNaN(factor);
        }
    }

    /// <summary>
    /// Resolves a CSS unit token to its multiplicative CSS-pixel factor. Single
    /// source of the unit → pixel table, shared by <see cref="ElementBases"/> and
    /// <see cref="ViewportBases"/>. Returns <see cref="double.NaN"/> for an
    /// unrecognized unit. The <c>pt</c> factor is always the px-per-point ratio —
    /// the <c>returnPoints</c> special case (yield the raw point count) is handled
    /// at the call site.
    /// </summary>
    private static double UnitToPixelFactor(string unit, double emFactor, bool fontAdjust,
        double lineHeightFactor, double rootLineHeightFactor, double rootEmFactor) => unit switch
    {
        CssConstants.Em => emFactor,
        CssConstants.Rem => rootEmFactor,
        CssConstants.Ex => emFactor / 2,
        // Approximate 1ch as half an em (8px advance for 16px monospace text).
        CssConstants.Ch => emFactor / 2,
        // Approximate 1ic as 1em.
        CssConstants.Ic => emFactor,
        CssConstants.Lh => lineHeightFactor,
        CssConstants.Rlh => rootLineHeightFactor,
        CssConstants.Px => fontAdjust ? CssMetrics.PxToPt : 1.0, //TODO: hi-dpi support
        CssConstants.Mm => CssMetrics.PxPerMm,
        CssConstants.Cm => CssMetrics.PxPerCm,
        CssConstants.In => CssMetrics.PxPerInch,
        CssConstants.Pt => CssMetrics.PtToPx,
        CssConstants.Pc => CssMetrics.PxPerPica,
        CssConstants.Q => CssMetrics.PxPerQ,
        // CSS Values 3 §5.1.2: viewport-relative units (1% of the axis).
        CssConstants.Vh => ViewportFactor(_vhFactor, CssConstants.Vh),
        CssConstants.Vw => ViewportFactor(_vwFactor, CssConstants.Vw),
        CssConstants.Vmin => ViewportFactor(_vminFactor, CssConstants.Vmin),
        CssConstants.Vmax => ViewportFactor(_vmaxFactor, CssConstants.Vmax),
        // CSS Values 4 §6.1.4: the logical viewport units. CanonicalViewportUnit
        // maps the small/large/dynamic variants (svb, lvb, dvb, …) onto these, so
        // the table stays six entries wide.
        CssConstants.Vi => ViewportFactor(_viFactor, CssConstants.Vi),
        CssConstants.Vb => ViewportFactor(_vbFactor, CssConstants.Vb),
        _ => double.NaN,
    };

    private static readonly string[] Units =
    [
        CssConstants.Px, Percent, CssConstants.Em, CssConstants.Rem, CssConstants.Pt, CssConstants.Pc,
        CssConstants.In, CssConstants.Cm, CssConstants.Mm, CssConstants.Q, CssConstants.Ex,
        CssConstants.Ch, CssConstants.Ic, CssConstants.Lh, CssConstants.Rlh,
    ];

    private static readonly string[] ViewportUnits =
    [
        CssConstants.Vw, CssConstants.Vh, CssConstants.Vmin, CssConstants.Vmax, CssConstants.Vi, CssConstants.Vb,
    ];

    /// <summary>
    /// The spelling this parser goes by for a unit as it is <paramref name="written"/>, in whatever
    /// case, <c>%</c> included. Null when it knows no such unit.
    /// </summary>
    internal static string? CanonicalUnit(ReadOnlySpan<char> written) =>
        FindUnit(Units, written) ?? CanonicalViewportUnit(written);

    /// <summary>
    /// Maps a viewport-unit token onto its canonical default-viewport spelling,
    /// or returns <see langword="null"/> when the token is not a viewport unit.
    /// <para>
    /// CSS Values 4 §6.1.2–6.1.4 defines four viewport sizes — default, small
    /// (<c>sv*</c>), large (<c>lv*</c>) and dynamic (<c>dv*</c>) — which differ
    /// only when retractable UA chrome overlaps the viewport. Broiler renders
    /// headless into a fixed surface with no such chrome, so all four coincide
    /// and the variants collapse onto the default spelling. That keeps one
    /// factor per axis rather than four identical copies; if a UA with dynamic
    /// chrome ever appears, this is the single place that has to split.
    /// </para>
    /// </summary>
    private static string? CanonicalViewportUnit(ReadOnlySpan<char> written)
    {
        // Strip the small/large/dynamic viewport prefix, if any.
        if (written.Length >= 3 && written[0] is 's' or 'S' or 'l' or 'L' or 'd' or 'D' && written[1] is 'v' or 'V')
            written = written[1..];

        return FindUnit(ViewportUnits, written);
    }

    private static string? FindUnit(string[] units, ReadOnlySpan<char> written)
    {
        foreach (var unit in units)
        {
            if (written.Equals(unit, StringComparison.OrdinalIgnoreCase))
                return unit;
        }

        return null;
    }

    /// <summary>
    /// Viewport-unit spellings by character count, longest first — the scan order
    /// <see cref="TryScanTrailingViewportUnit"/> walks. Static so the hot length
    /// path does not allocate per call.
    /// </summary>
    private static readonly int[] ViewportUnitLengths = [5, 4, 3, 2];

    /// <summary>
    /// Scans <paramref name="length"/> for a trailing viewport unit, longest
    /// spelling first so <c>svmin</c> is not read as a stray <c>s</c> followed by
    /// <c>vmin</c>. Reports the canonical default-viewport spelling
    /// (<paramref name="canonical"/>) and how many characters the written unit
    /// occupied (<paramref name="tokenLength"/>) — the two differ for the
    /// small/large/dynamic variants. Every candidate leaves at least one
    /// character of number ahead of the unit, so a bare unit is not a length.
    /// </summary>
    private static bool TryScanTrailingViewportUnit(string length, out string canonical, out int tokenLength)
    {
        // 5: svmin/svmax/lvmin/lvmax/dvmin/dvmax · 4: vmin/vmax
        // 3: svw/svh/svi/svb and lv*/dv* peers   · 2: vw/vh/vi/vb

        foreach (var candidate in ViewportUnitLengths)
        {
            if (length.Length <= candidate)
                continue;

            if (CanonicalViewportUnit(length.AsSpan()[^candidate..]) is { } match)
            {
                canonical = match;
                tokenLength = candidate;
                return true;
            }
        }

        canonical = string.Empty;
        tokenLength = 0;
        return false;
    }

    /// <summary>
    /// Index of the last top-level <c>+</c>/<c>-</c> operator in a <c>calc()</c>-style
    /// expression (scanning right-to-left, ignoring operators inside parentheses and
    /// those that are actually a sign on the following term), or <c>-1</c> if none.
    /// Canonical CSS-syntax utility shared with the HtmlBridge length parser.
    /// </summary>
    public static int FindTopLevelAdditiveOperator(string expression)
    {
        var depth = 0;
        for (int i = expression.Length - 1; i >= 1; i--)
        {
            switch (expression[i])
            {
                case ')':
                    depth++;
                    break;
                case '(':
                    depth--;
                    break;
                case '+':
                case '-':
                    if (depth != 0)
                        break;

                    var leftIndex = i - 1;
                    while (leftIndex >= 0 && char.IsWhiteSpace(expression[leftIndex]))
                        leftIndex--;

                    var rightIndex = i + 1;
                    while (rightIndex < expression.Length && char.IsWhiteSpace(expression[rightIndex]))
                        rightIndex++;

                    if (leftIndex >= 0 &&
                        rightIndex < expression.Length &&
                        expression[leftIndex] != '(' &&
                        expression[leftIndex] != ',' &&
                        expression[leftIndex] != '+' &&
                        expression[leftIndex] != '-' &&
                        // A '-' straight after a product operator is the sign of the operand that
                        // follows it, the same way it is after '(' — `calc(2 * -3px)` is one
                        // product, not a subtraction with an empty left-hand side.
                        expression[leftIndex] != '*' &&
                        expression[leftIndex] != '/')
                    {
                        return i;
                    }
                    break;
            }
        }

        return -1;
    }

    /// <summary>
    /// Index of the last top-level <c>*</c>/<c>/</c> operator in a <c>calc()</c>-style
    /// expression (scanning right-to-left, ignoring operators inside parentheses), or
    /// <c>-1</c> if none. The product tier binds tighter than the sum tier, so this is
    /// consulted only once no top-level <c>+</c>/<c>-</c> is left.
    /// </summary>
    public static int FindTopLevelMultiplicativeOperator(string expression)
    {
        var depth = 0;
        for (int i = expression.Length - 1; i >= 1; i--)
        {
            switch (expression[i])
            {
                case ')':
                    depth++;
                    break;
                case '(':
                    depth--;
                    break;
                case '*':
                case '/':
                    if (depth == 0)
                        return i;
                    break;
            }
        }

        return -1;
    }

    /// <summary>
    /// Splits a comma-separated argument list (e.g. a <c>min()</c>/<c>max()</c> body) on its
    /// top-level commas, keeping nested <c>fn(...)</c> groups intact and trimming each argument.
    /// Canonical CSS-syntax utility shared with the HtmlBridge length parser.
    /// </summary>
    public static List<string> SplitTopLevelArguments(string value)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;

        for (int i = 0; i < value.Length; i++)
        {
            switch (value[i])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(value[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        parts.Add(value[start..].Trim());
        return parts;
    }

    /// <summary>
    /// Font-free approximation of a CSS length value to pixels, used where no live
    /// font/box metrics are available: <c>em</c>/<c>rem</c>/<c>ic</c> = 16px, <c>ex</c>/<c>ch</c> = 8px,
    /// <c>lh</c>/<c>rlh</c> = 19.2px, and the viewport units — <c>vw</c>/<c>vh</c>, the logical
    /// <c>vi</c>/<c>vb</c>, <c>vmin</c>/<c>vmax</c>, and their <c>sv*</c>/<c>lv*</c>/<c>dv*</c>
    /// variants — resolved against the supplied viewport (0 = unavailable → those units yield
    /// <see cref="double.NaN"/>). <paramref name="rootWritingMode"/> selects the axes for the
    /// logical units. A number, calculated or not, is treated as pixels. Returns
    /// <see cref="double.NaN"/> when the value cannot be parsed, and for a percentage, which has
    /// nothing to resolve against here. Distinct from <see cref="ParseLength(string, double, double, bool)"/>,
    /// which resolves against caller-supplied font/percentage bases.
    /// </summary>
    public static double ParseToPixels(string value, int viewportWidth = 0, int viewportHeight = 0,
        string? rootWritingMode = null) =>
        ParseToPixels(value, viewportWidth, viewportHeight, rootWritingMode,
            CssMetrics.DefaultFontSizePx, CssMetrics.DefaultFontSizePx);

    /// <summary>
    /// <see cref="ParseToPixels(string, int, int, string?)"/> where the font sizes are known, but not the font:
    /// <c>em</c> and <c>rem</c> go by them. The other units that go by a font, such as <c>ch</c>, are those of the
    /// default one all the same.
    /// </summary>
    /// <param name="emFactor">The font size of the element, which <c>em</c> goes by.</param>
    /// <param name="rootEmFactor">The font size of the root element, which <c>rem</c> goes by.</param>
    /// <param name="hundredPercent">What a percentage is of, or null if there is nothing to resolve it against.</param>
    public static double ParseToPixels(string value, int viewportWidth, int viewportHeight, string? rootWritingMode,
        double emFactor, double rootEmFactor, double? hundredPercent = null)
    {
        var bases = new ViewportBases(viewportWidth, viewportHeight, rootWritingMode, emFactor, rootEmFactor, hundredPercent);
        return CssCalculation<ViewportBases>.TryEvaluate(value, bases, out var result) ? result.Value : double.NaN;
    }

    /// <summary>What a unit stands for without the metrics of a font: the font sizes, the viewport and the
    /// percentage base that the caller gives, and otherwise the default font.</summary>
    private readonly struct ViewportBases(int width, int height, string? rootWritingMode,
        double emFactor, double rootEmFactor, double? hundredPercent) : ICssUnits
    {
        public bool TryResolve(double number, ReadOnlySpan<char> written, out double pixels)
        {
            pixels = 0;
            if (CanonicalUnit(written) is not { } unit)
                return false;

            if (unit == Percent)
            {
                pixels = number / 100 * (hundredPercent ?? 0);
                return hundredPercent is not null;
            }

            var isVertical = CssWritingMode.IsVertical(rootWritingMode);
            int? axis = unit switch
            {
                CssConstants.Vw => width,
                CssConstants.Vh => height,
                CssConstants.Vi => isVertical ? height : width,
                CssConstants.Vb => isVertical ? width : height,
                CssConstants.Vmin => Math.Min(width, height),
                CssConstants.Vmax => Math.Max(width, height),
                _ => null,
            };

            pixels = axis is { } size ? number / 100 * size
                : unit == CssConstants.Em ? number * emFactor
                : number * UnitToPixelFactor(unit, CssMetrics.DefaultFontSizePx, fontAdjust: false,
                    DefaultLineHeightPx, DefaultLineHeightPx, rootEmFactor);
            return axis is null or > 0;
        }
    }

    /// <summary>
    /// Parses a CSS <c>&lt;number&gt;</c> (CSS Syntax 3 §4.3.12): an optional sign, digits with an
    /// optional fraction or a fraction alone, and an optional exponent, and nothing else.
    /// Surrounding white space is tolerated, as the <see cref="NumberStyles.Number"/> parsing this
    /// replaces tolerated it.
    /// </summary>
    /// <remarks>
    /// <see cref="double.TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider, out double)"/>
    /// is only the conversion. On its own it admits forms that are not CSS numbers: a thousands
    /// separator under <see cref="NumberStyles.Number"/> (so <c>1,5px</c> read as <c>15px</c>), no
    /// exponent under that style (so <c>1e2px</c> was rejected), and under any style a trailing dot,
    /// <c>NaN</c> and <c>Infinity</c>.
    /// </remarks>
    internal static bool TryParseCssNumber(ReadOnlySpan<char> text, out double value)
    {
        value = 0;
        text = text.Trim();
        return TryScanCssNumber(text, out var length)
            && length == text.Length
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Measures the CSS <c>&lt;number&gt;</c> (CSS Syntax 3 §4.3.12) that <paramref name="text"/>
    /// starts with, reporting its length in <paramref name="length"/>. Leading white space is not
    /// tolerated here; what follows the number is left to the caller.
    /// </summary>
    /// <remarks>
    /// The scan never consumes a code point that is not part of the number, which is what lets
    /// <see cref="CssValueParser.TryParseNumeric"/> take the rest as a unit: <c>1e2px</c> is the
    /// number <c>1e2</c> and the unit <c>px</c>, while <c>1em</c> is the number <c>1</c> and the
    /// unit <c>em</c>, because <c>em</c> is not a well-formed exponent. Both parsers scan here so
    /// that a form cannot be a number to one of them and not to the other.
    /// </remarks>
    internal static bool TryScanCssNumber(ReadOnlySpan<char> text, out int length)
    {
        length = 0;
        var index = 0;
        if (index < text.Length && text[index] is '+' or '-')
            index++;

        var integerDigits = CountAsciiDigits(text, ref index);
        var fractionDigits = 0;
        if (index + 1 < text.Length && text[index] == '.' && char.IsAsciiDigit(text[index + 1]))
        {
            index++;
            fractionDigits = CountAsciiDigits(text, ref index);
        }

        if (integerDigits == 0 && fractionDigits == 0)
            return false;

        // The exponent joins the number only when it is complete, so a lone 'e' stays behind for
        // the unit rather than failing the scan.
        var afterExponent = index;
        if (afterExponent < text.Length && text[afterExponent] is 'e' or 'E')
        {
            afterExponent++;
            if (afterExponent < text.Length && text[afterExponent] is '+' or '-')
                afterExponent++;
            if (CountAsciiDigits(text, ref afterExponent) > 0)
                index = afterExponent;
        }

        length = index;
        return true;
    }

    private static int CountAsciiDigits(ReadOnlySpan<char> text, ref int index)
    {
        var start = index;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
            index++;
        return index - start;
    }

    /// <summary>
    /// Unwraps a length value that is a single-argument <c>calc()</c>/<c>min()</c>/<c>max()</c>
    /// function (or redundant parentheses) down to its inner length token — e.g.
    /// <c>calc(10px)</c> → <c>10px</c>, <c>((2em))</c> → <c>2em</c>. A function containing a
    /// top-level comma (a genuine multi-argument <c>min()</c>/<c>max()</c>) or an operator is
    /// left untouched. Canonical CSS-syntax utility shared with the HtmlBridge length parser.
    /// </summary>
    public static string NormalizeSingleValueLengthFunction(string value)
    {
        var current = value.Trim();
        while (TryUnwrapSingleValueFunction(current, "calc", out var inner) ||
               TryUnwrapSingleValueFunction(current, "max", out inner) ||
               TryUnwrapSingleValueFunction(current, "min", out inner))
        {
            current = inner.Trim();
        }

        while (current.Length >= 2 && current[0] == '(' && current[^1] == ')' && HasBalancedParens(current[1..^1]))
            current = current[1..^1].Trim();

        return current;
    }

    private static bool TryUnwrapSingleValueFunction(string value, string functionName, out string inner)
    {
        inner = string.Empty;
        if (!value.StartsWith(functionName + "(", StringComparison.OrdinalIgnoreCase) || value[^1] != ')')
            return false;

        var content = value[(functionName.Length + 1)..^1];
        if (!HasBalancedParens(content))
            return false;

        var depth = 0;
        foreach (var ch in content)
        {
            switch (ch)
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
                case ',' when depth == 0:
                    return false;
            }
        }

        inner = content;
        return true;
    }

    /// <summary>
    /// Whether every <c>(</c> in <paramref name="value"/> has a matching <c>)</c> and no
    /// <c>)</c> appears before its opener — i.e. the parentheses nest correctly. Canonical
    /// CSS-syntax utility shared with the HtmlBridge length parser (used to validate the
    /// body of a <c>calc()</c>/<c>min()</c>/<c>max()</c>/<c>clamp()</c> before evaluating it).
    /// </summary>
    public static bool HasBalancedParens(string value)
    {
        var depth = 0;
        foreach (var ch in value)
        {
            if (ch == '(')
            {
                depth++;
            }
            else if (ch == ')')
            {
                depth--;
                if (depth < 0)
                    return false;
            }
        }

        return depth == 0;
    }

    /// <summary>
    /// Scans a length token for its trailing CSS unit, on behalf of
    /// <see cref="CssLength"/>, which takes most units in lower case only (a length
    /// expression goes by <see cref="CanonicalUnit"/>). Returns the canonical unit
    /// string and sets <paramref name="hasUnit"/>, or an empty string when no unit
    /// is present, and reports how many characters the unit occupied <em>as
    /// written</em>.
    /// <para>
    /// The two can differ: the small/large/dynamic viewport variants canonicalise
    /// onto a shorter spelling (<c>svmin</c> → <c>vmin</c>), so a caller that
    /// trims the number by the canonical unit's length would leave the variant
    /// prefix behind — <c>"100svmin"</c> would yield the number <c>"100s"</c> and
    /// fail to parse. Every site that splits number-from-unit must use
    /// <paramref name="unitLength"/>, not <c>unit.Length</c>.
    /// </para>
    /// </summary>
    internal static string GetUnit(string length, out bool hasUnit, out int unitLength)
    {
        // The viewport family (vw/vh/vi/vb, vmin/vmax, and their sv*/lv*/dv*
        // variants) is scanned longest-spelling-first in one place, so "svmin" is
        // not mistaken for "vmin" preceded by a stray 's'.
        if (TryScanTrailingViewportUnit(length, out var viewportUnit, out var viewportUnitLength))
        {
            hasUnit = true;
            unitLength = viewportUnitLength;
            return viewportUnit;
        }

        // Check for 3-character units first (e.g. "rem")
        if (length.Length >= 4)
        {
            if (length.EndsWith(CssConstants.Rem, StringComparison.Ordinal))
            {
                hasUnit = true;
                unitLength = 3;
                return CssConstants.Rem;
            }

            if (length.EndsWith(CssConstants.Rlh, StringComparison.OrdinalIgnoreCase))
            {
                hasUnit = true;
                unitLength = 3;
                return CssConstants.Rlh;
            }
        }

        unitLength = 2;
        var unit = length.Length >= 3 ? length.Substring(length.Length - 2, 2) : string.Empty;
        switch (unit)
        {
            case CssConstants.Em:
            case CssConstants.Ex:
            case CssConstants.Ch:
            case CssConstants.Ic:
            case CssConstants.Lh:
            case CssConstants.Px:
            case CssConstants.Mm:
            case CssConstants.Cm:
            case CssConstants.In:
            case CssConstants.Pt:
            case CssConstants.Pc:
                hasUnit = true;
                break;
            default:
                // The 2-character viewport units (vh/vw/vi/vb) were already taken
                // by TryScanTrailingViewportUnit above.
                // Check for single-character units (e.g. "Q" / "q")
                if (length.Length >= 2)
                {
                    char lastChar = char.ToLowerInvariant(length[^1]);
                    char prevChar = length[^2];
                    if (lastChar == 'q' && (char.IsDigit(prevChar) || prevChar == '.'))
                    {
                        hasUnit = true;
                        unitLength = 1;
                        return CssConstants.Q;
                    }
                }
                hasUnit = false;
                unitLength = 0;
                unit = string.Empty;
                break;
        }
        return unit;
    }

    /// <summary>
    /// <see cref="GetActualBorderWidth(string, double, double?)"/> with the default font size for that of the root.
    /// </summary>
    public static double GetActualBorderWidth(string borderValue, double emHeight) =>
        GetActualBorderWidth(borderValue, emHeight, rootEmHeight: null);

    /// <summary>
    /// The width that a border or an outline has: that of a keyword, or a length, which goes by the font sizes of
    /// the element and of the root as in
    /// <see cref="ParseLength(string, double, double, string?, bool, bool, double?, double?, double?)"/>.
    /// </summary>
    public static double GetActualBorderWidth(string borderValue, double emHeight, double? rootEmHeight)
    {
        if (string.IsNullOrEmpty(borderValue))
            return GetActualBorderWidth(CssConstants.Medium, emHeight, rootEmHeight);

        // CSS spec / browser used values for the border-width keywords: thin=1px,
        // medium=3px, thick=5px. This is the single source of truth for the keyword
        // widths across the layout engine, the HtmlBridge anchor resolver, and the
        // native anchor path (which previously carried their own drifted copies).
        return borderValue switch
        {
            CssConstants.Thin => (double)1f,
            CssConstants.Medium => (double)3f,
            CssConstants.Thick => (double)5f,
            _ => Math.Abs(ParseLength(borderValue, 1, emHeight, defaultUnit: null, fontAdjust: false,
                returnPoints: false, rootEmFactor: rootEmHeight)),
        };
    }
}
