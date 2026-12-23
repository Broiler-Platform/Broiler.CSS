using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;

namespace Broiler.CSS.Dom;

/// <summary>
/// The way the text of an element runs and its lines follow each other, by its writing mode and its direction.
/// Its flow-relative properties go by that (CSS Logical Properties 1 §4). Each is another name for a physical
/// one: <c>margin-inline-start</c> is the left margin where text runs from left to right, and the right margin
/// where it runs from right to left.
/// </summary>
internal sealed class CssFlow
{
    private static readonly string[] WritingModes =
        ["horizontal-tb", "vertical-rl", "vertical-lr", "sideways-rl", "sideways-lr"];

    /// <summary>
    /// The flow-relative properties: the longhands, each with its index in <see cref="Longhands"/>, and the
    /// shorthands, each with its longhands. They are in one table because every declaration is looked up in it.
    /// </summary>
    private static readonly FrozenDictionary<string, (int Index, string[]? Longhands)> LogicalProperties =
        Names(WritingModes[0], isRightToLeft: false)
            .Select(static (name, index) => KeyValuePair.Create(name.Logical, (index, (string[]?)null)))
            .Concat(ShorthandsWithLonghands()
                .Select(static entry => KeyValuePair.Create(entry.Shorthand, (-1, (string[]?)entry.Longhands))))
            .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly CssFlow[] All =
        [.. WritingModes.SelectMany(static mode => new[] { new CssFlow(mode, false), new CssFlow(mode, true) })];

    /// <summary>The flow of the initial values: horizontal text that runs from left to right.</summary>
    public static CssFlow Initial { get; } = All[0];

    private readonly string _writingMode;
    private readonly bool _isRightToLeft;

    private CssFlow(string writingMode, bool isRightToLeft)
    {
        _writingMode = writingMode;
        _isRightToLeft = isRightToLeft;
        Longhands = [.. Names(writingMode, isRightToLeft)];
    }

    /// <summary>
    /// Every flow-relative longhand with the physical one that it stands for, in the same order for every flow.
    /// Those of the corner shapes, such as <c>corner-start-start-shape</c>, are left out: nothing draws a shape.
    /// </summary>
    public (string Logical, string Physical)[] Longhands { get; }

    /// <summary>Whether the lines are vertical, so that the inline size is the height.</summary>
    public bool IsVertical => CssWritingMode.IsVertical(_writingMode);

    /// <summary>
    /// The flow of an element that inherits this one and has a <c>writing-mode</c> or a <c>direction</c> of its
    /// own. Null, or anything else than one of their keywords, stands for the inherited value.
    /// </summary>
    public CssFlow With(string? writingMode, string? direction)
    {
        writingMode = CssWritingMode.Normalize(writingMode) ?? _writingMode;
        var isRightToLeft = direction?.Trim().ToLowerInvariant() switch
        {
            "rtl" => true,
            "ltr" => false,
            _ => _isRightToLeft,
        };
        return Array.Find(All, flow => flow._writingMode == writingMode && flow._isRightToLeft == isRightToLeft)!;
    }

    /// <summary>Whether <paramref name="property"/> is flow-relative, a longhand or a shorthand.</summary>
    public static bool IsLogical(string property) => LogicalProperties.ContainsKey(property);

    /// <summary>
    /// The physical property that <paramref name="property"/> stands for, or null if it is no flow-relative
    /// longhand.
    /// </summary>
    public string? PhysicalNameOf(string property) =>
        LogicalProperties.TryGetValue(property, out var entry) && entry.Longhands is null
            ? Longhands[entry.Index].Physical
            : null;

    /// <summary>
    /// The longhands of <paramref name="shorthand"/> if it is a flow-relative one: the start and the end of an
    /// axis, or of a border the width, the style and the color, for one side or for the start and then the end.
    /// Null for any other property.
    /// </summary>
    public static string[]? LonghandsOf(string shorthand) => LogicalProperties.GetValueOrDefault(shorthand).Longhands;

    private static IEnumerable<(string Shorthand, string[] Longhands)> ShorthandsWithLonghands()
    {
        foreach (var axis in new[] { "block", "inline" })
        {
            foreach (var box in new[] { "margin", "padding", "inset", "scroll-margin", "scroll-padding" })
                yield return ($"{box}-{axis}", [$"{box}-{axis}-start", $"{box}-{axis}-end"]);
            foreach (var part in new[] { "width", "style", "color" })
                yield return ($"border-{axis}-{part}", [$"border-{axis}-start-{part}", $"border-{axis}-end-{part}"]);

            var (start, end) = (Line($"{axis}-start"), Line($"{axis}-end"));
            yield return ($"border-{axis}-start", start);
            yield return ($"border-{axis}-end", end);
            yield return ($"border-{axis}", [.. start, .. end]);
        }

        static string[] Line(string edge) => [$"border-{edge}-width", $"border-{edge}-style", $"border-{edge}-color"];
    }

    /// <summary>Every flow-relative longhand, always in the same order, with the physical one it stands for.</summary>
    private static IEnumerable<(string Logical, string Physical)> Names(string writingMode, bool isRightToLeft)
    {
        // The two sides of each axis, from its start to its end.
        var isVertical = CssWritingMode.IsVertical(writingMode);
        string[] block = writingMode switch
        {
            "vertical-rl" or "sideways-rl" => ["right", "left"],
            "vertical-lr" or "sideways-lr" => ["left", "right"],
            _ => ["top", "bottom"],
        };
        string[] inline = isVertical ? ["top", "bottom"] : ["left", "right"];

        // In sideways-lr the lines run upwards.
        if (isRightToLeft != (writingMode == "sideways-lr"))
            Array.Reverse(inline);

        string[] ends = ["start", "end"];
        for (var end = 0; end < ends.Length; end++)
        {
            foreach (var (axis, side) in new[] { ("block", block[end]), ("inline", inline[end]) })
            {
                var edge = $"{axis}-{ends[end]}";
                foreach (var box in new[] { "margin", "padding", "scroll-margin", "scroll-padding" })
                    yield return ($"{box}-{edge}", $"{box}-{side}");
                foreach (var part in new[] { "width", "style", "color" })
                    yield return ($"border-{edge}-{part}", $"border-{side}-{part}");
                yield return ($"inset-{edge}", side);
            }
        }

        // border-start-end-radius is that of the corner where the block starts and the line ends. The physical names
        // have the top or the bottom first.
        for (var blockEnd = 0; blockEnd < ends.Length; blockEnd++)
        {
            for (var inlineEnd = 0; inlineEnd < ends.Length; inlineEnd++)
            {
                var corner = isVertical ? $"{inline[inlineEnd]}-{block[blockEnd]}" : $"{block[blockEnd]}-{inline[inlineEnd]}";
                yield return ($"border-{ends[blockEnd]}-{ends[inlineEnd]}-radius", $"border-{corner}-radius");
            }
        }

        foreach (var bound in new[] { "", "min-", "max-", "contain-intrinsic-" })
        {
            yield return ($"{bound}inline-size", bound + (isVertical ? "height" : "width"));
            yield return ($"{bound}block-size", bound + (isVertical ? "width" : "height"));
        }

        foreach (var behavior in new[] { "overflow", "overscroll-behavior" })
        {
            yield return ($"{behavior}-inline", behavior + (isVertical ? "-y" : "-x"));
            yield return ($"{behavior}-block", behavior + (isVertical ? "-x" : "-y"));
        }
    }
}
