using System;
using System.Collections.Generic;
using System.Linq;

namespace Broiler.CSS.Dom;

/// <summary>What the longhands of a <c>transition</c> come to in a computed style, as browsers write them for a script.</summary>
internal static class CssTransitions
{
    /// <summary>Replaces each of the <paramref name="longhands"/>, which are valid, by its computed value.</summary>
    /// <remarks>
    /// This is not part of the expansion of the shorthand, as HtmlBridge uses that for <c>element.style</c> as well, where
    /// <c>200ms</c> and <c>step-end</c> stay what they are.
    /// </remarks>
    internal static void Compute(Dictionary<string, string> longhands)
    {
        foreach (var (longhand, value) in longhands.ToArray())
        {
            Func<string, string>? compute = longhand switch
            {
                "transition-duration" or "transition-delay" => ComputeTime,
                "transition-timing-function" => ComputeEasing,
                "transition-property" => ComputeName,
                _ => null,
            };
            if (compute is not null)
                longhands[longhand] = string.Join(", ", CssSyntax.SplitTopLevel(value, ',').Select(item => compute(item.Trim())));
        }
    }

    /// <summary>A time is in seconds.</summary>
    private static string ComputeTime(string time) =>
        CssValueParser.TryParseNumeric(time, out var number) && number.Unit is CssUnit.S or CssUnit.Ms
            ? new CssNumericValue(number.Unit == CssUnit.Ms ? number.Number / 1000 : number.Number, CssUnit.S).ToCssString()
            : time;

    /// <summary>The name of a property that is known is in lower case. Any other, and that of a custom one, stays as it is written.</summary>
    private static string ComputeName(string name)
    {
        var property = RendererStyleQueries.UnescapeIdentifier(name);
        var plain = property.StartsWith("-webkit-", StringComparison.OrdinalIgnoreCase) ? property["-webkit-".Length..] : property;
        return CssFeatureQueries.KnownProperties.Contains(plain) || CssComputedDefaults.InitialValues.ContainsKey(property)
            ? property.ToLowerInvariant()
            : name;
    }

    /// <summary>
    /// CSS Easing 2 §serialization: the numbers of a function are computed, a <c>steps()</c> does not say <c>end</c>, and a
    /// <c>linear()</c> has the place of each point.
    /// </summary>
    private static string ComputeEasing(string easing)
    {
        if (easing == "step-start")
            return "steps(1, start)";
        if (easing == "step-end")
            return "steps(1)";

        var open = easing.IndexOf('(');
        if (open < 0)
            return easing;

        var function = easing[..open].ToLowerInvariant();
        var arguments = CssSyntax.SplitTopLevel(easing[(open + 1)..^1], ',').Select(static argument => argument.Trim());
        if (function == "linear")
            return PointsOf([.. arguments]) is { } points ? $"linear({string.Join(", ", points)})" : easing;

        if (function == "steps")
            arguments = arguments.Where(static argument => argument is not ("end" or "jump-end"));

        return $"{function}({string.Join(", ", arguments.Select(ComputeNumber))})";
    }

    private static string ComputeNumber(string text) => CssValueParser.TryParseNumeric(text, out var number) ? number.ToCssString() : text;

    /// <summary>
    /// The points of a <c>linear()</c>, each with its place (CSS Easing 2 §linear-easing-function-parsing), or null if they cannot be
    /// read. None is before the one that it follows, and those that do not say where they are have the same distance between them.
    /// </summary>
    private static List<string>? PointsOf(string[] arguments)
    {
        var points = new List<(double Output, double? Place)>();
        var last = double.NegativeInfinity;
        for (var i = 0; i < arguments.Length; i++)
        {
            double? output = null;
            var places = new List<double>();
            foreach (var part in CssShorthands.SplitCssValues(arguments[i]))
            {
                if (!CssValueParser.TryParseNumeric(part, out var number))
                    return null;

                if (number.IsPercentage)
                    places.Add(number.Number);
                else
                    output = number.Number;
            }

            if (output is not { } y)
                return null;

            if (places.Count == 0 && i > 0 && i < arguments.Length - 1)
            {
                points.Add((y, null));
                continue;
            }

            if (places.Count == 0)
                places.Add(i == 0 ? 0 : 100);

            foreach (var place in places)
            {
                last = Math.Max(place, last);
                points.Add((y, last));
            }
        }

        for (var i = 1; i < points.Count; i++)
        {
            if (points[i].Place is not null)
                continue;

            // The one before has its place by now, and the last one always has.
            var next = points.FindIndex(i, static point => point.Place is not null);
            var before = points[i - 1].Place!.Value;
            points[i] = (points[i].Output, before + (points[next].Place!.Value - before) / (next - i + 1));
        }

        return [.. points.Select(static point =>
            $"{new CssNumericValue(point.Output, CssUnit.None).ToCssString()} {new CssNumericValue(point.Place!.Value, CssUnit.Percent).ToCssString()}")];
    }
}
