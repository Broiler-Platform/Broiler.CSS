using System;
using System.Collections.Generic;
using System.Globalization;
using Broiler.CSS.Cssom;

namespace Broiler.CSS;

/// <summary>What a number, a dimension or a math function can stand for, which can be several of these.</summary>
[Flags]
internal enum CssValueTypes
{
    None = 0,
    Integer = 1,
    Number = 2,

    /// <summary>A 0 without a unit, which is a length too.</summary>
    Zero = 4,

    /// <summary>A number without a unit in quirks mode, where some properties take it for a length.</summary>
    Unitless = 8,
    Length = 16,
    Percentage = 32,

    /// <summary>A calculation with both. Only a property that takes either one takes it.</summary>
    LengthAndPercentage = 64,
    Angle = 128,
    Time = 256,
    Resolution = 512,
    Flex = 1024,
}

internal enum CssValuePartKind
{
    /// <summary>What no property takes, such as a unit that does not exist, a brace or a broken url.</summary>
    Unknown,
    Word,

    /// <summary>A word that is one of the definition, and not a name: see <see cref="CssValueGrammar.MarkKeywords"/>.</summary>
    Keyword,

    /// <summary>A number, a dimension, a percentage, or a math function that comes out as one.</summary>
    Numeric,
    Function,
    String,
    Url,
    Hash,

    /// <summary>A comma, a slash or a square bracket.</summary>
    Symbol,
}

/// <summary>The arguments of a function.</summary>
internal sealed class CssValueArguments(CssValuePart[] parts)
{
    public CssValuePart[] Parts => parts;

    /// <summary>
    /// Whether they fit the definitions they have been held against. A definition can come back to the same function by
    /// another way, as <c>&lt;color&gt; &amp;&amp; &lt;percentage&gt;?</c> does. If that was checked again, each function
    /// around it would double the time.
    /// </summary>
    public Dictionary<object, bool> Fits { get; } = [];
}

/// <summary>One of the parts of a value: a token, or a function with its arguments.</summary>
/// <param name="Text">
/// A word or the name of a function, without escapes, or a number as it is written. What is in the quotes of a string or
/// behind the <c>#</c> of a hash.
/// </param>
/// <param name="Number">
/// That of a numeric part, for an angle in degrees. A math function has none, as its result is brought into range.
/// </param>
/// <param name="Arguments">What is in the parentheses of a function.</param>
internal readonly record struct CssValuePart(
    CssValuePartKind Kind,
    string Text = "",
    CssValueTypes Types = CssValueTypes.None,
    double Number = double.NaN,
    CssValueArguments? Arguments = null)
{
    /// <summary>
    /// How deep functions may nest: as deep as in <see cref="CssCalculation{TUnits}"/>, and for the same reason.
    /// </summary>
    private const int MaxNesting = 100;

    private static readonly CssValuePart Unknown = new(CssValuePartKind.Unknown);

    public bool IsWord => Kind is CssValuePartKind.Word or CssValuePartKind.Keyword;

    /// <summary>Whether this is a word or a number with its unit, and no math function.</summary>
    public bool HasPlace => IsWord || !double.IsNaN(Number);

    /// <summary>
    /// The parts of <paramref name="value"/>, with their words, names and numbers in lower case. Null if one is a function that
    /// stands for something else, such as <c>attr()</c>. What that is shows later.
    /// </summary>
    /// <param name="places">Gets where in the value the parts are that have a place, from the first to the last.</param>
    public static CssValuePart[]? Read(string value, List<Range>? places = null)
    {
        var index = 0;
        return ReadAll(value, ref index, nesting: 0, places);
    }

    /// <summary>Only the letters of ASCII are the same in either case (CSS Values 4 §2.4): a KELVIN SIGN is no <c>k</c>.</summary>
    private static string ToLower(string text)
    {
        if (!text.AsSpan().ContainsAnyInRange('A', 'Z'))
            return text;

        return string.Create(text.Length, text, static (lower, text) =>
        {
            for (var index = 0; index < lower.Length; index++)
                lower[index] = char.IsAsciiLetterUpper(text[index]) ? (char)(text[index] | 0x20) : text[index];
        });
    }

    /// <summary>Reads on to the end of the text, or to the parenthesis behind the arguments of a function.</summary>
    private static CssValuePart[]? ReadAll(string text, ref int index, int nesting, List<Range>? places)
    {
        var parts = new List<CssValuePart>();
        while (true)
        {
            index = SkipSpaceAndComments(text, index);
            if (index == text.Length || (nesting > 0 && text[index] == ')'))
                return [.. parts];

            var start = index;
            if (ReadNext(text, ref index, nesting, places) is not { } part)
                return null;

            if (part.HasPlace)
                places?.Add(start..index);
            parts.Add(part);
        }
    }

    private static CssValuePart? ReadNext(string text, ref int index, int nesting, List<Range>? places)
    {
        var start = index;
        if (CssLengthParser.TryScanCssNumber(text.AsSpan(index), out var length))
        {
            index += length;
            return ReadNumeric(text, start, ref index);
        }

        switch (text[index])
        {
            case '"' or '\'':
                index = CssSyntax.SkipString(text, index);
                return new CssValuePart(CssValuePartKind.String, text[(start + 1)..index].TrimEnd(text[start]));

            case ',' or '/' or '[' or ']':
                index++;
                return new CssValuePart(CssValuePartKind.Symbol, text[start..index]);

            case '#':
                index++;
                return new CssValuePart(CssValuePartKind.Hash, ReadName(text, ref index));

            // One token with the name behind it, so that there is no function in `@attr(x)`.
            case '@':
                index++;
                ReadName(text, ref index);
                return Unknown;
        }

        var name = ReadName(text, ref index);
        if (index < text.Length && text[index] == '(')
            return ReadFunction(text, name, start, ref index, nesting, places);
        if (name is not ("" or "-"))
            return new CssValuePart(CssValuePartKind.Word, name);

        index = start + 1;
        return Unknown;
    }

    /// <summary>Reads the number from <paramref name="start"/> to <paramref name="index"/>, and the unit behind it.</summary>
    private static CssValuePart ReadNumeric(string text, int start, ref int index)
    {
        var written = text.AsSpan(start, index - start);
        var number = double.Parse(written, NumberStyles.Float, CultureInfo.InvariantCulture);

        // A hyphen can be the sign of the next number, too: `0-1px` is two.
        var behindUnit = index;
        if (index < text.Length &&
            (text[index] == '%' || CssLayerNameMetadata.TryConsumeIdent(text, ref behindUnit) || IsEscape(text, index)))
        {
            var unit = text[index] == '%' ? text[index++].ToString() : ReadName(text, ref index);
            number *= unit switch { "grad" => 0.9, "rad" => 180 / Math.PI, "turn" => 360, _ => 1 };
            var types = CssCalculationTypeChecker.TypesOfUnit(unit);
            var kind = types == CssValueTypes.None ? CssValuePartKind.Unknown : CssValuePartKind.Numeric;
            return new CssValuePart(kind, ToLower(string.Concat(written, unit)), types, number);
        }

        var isInteger = written.IndexOfAny('.', 'e', 'E') < 0;
        return new CssValuePart(CssValuePartKind.Numeric, ToLower(text[start..index]), CssValueTypes.Number |
            (isInteger ? CssValueTypes.Integer : 0) |
            (number == 0 ? CssValueTypes.Zero : 0) |
            (CssDocumentMode.QuirksMode ? CssValueTypes.Unitless : 0), number);
    }

    /// <summary>
    /// Reads the function <paramref name="name"/> that begins at <paramref name="start"/>, from its parenthesis at
    /// <paramref name="index"/> on.
    /// </summary>
    private static CssValuePart? ReadFunction(string text, string name, int start, ref int index, int nesting, List<Range>? places)
    {
        if (CssSyntax.TryReadUrl(text, index, out _, out var close))
        {
            index = Math.Min(close + 1, text.Length);
            return close == text.Length || text[close] == ')' ? new CssValuePart(CssValuePartKind.Url) : Unknown;
        }

        // The functions that stand for something else in any property (CSS Values 5 §7).
        if (name is "var" or "env" or "attr" or "if" || name.StartsWith("--", StringComparison.Ordinal))
            return null;

        if (CssCalculationTypeChecker.IsMathFunction(name))
        {
            var end = CssSyntax.FindMatching(text, index, '(', ')');
            index = end < 0 ? text.Length : end + 1;
            return CssCalculationTypeChecker.TypesOfFunction(ToLower(text[start..index])) switch
            {
                null => null,
                CssValueTypes.None => Unknown,
                { } types => new CssValuePart(CssValuePartKind.Numeric, name, types),
            };
        }

        if (nesting == MaxNesting)
        {
            index = text.Length;
            return Unknown;
        }

        index++;
        if (ReadAll(text, ref index, nesting + 1, places) is not { } arguments)
            return null;

        index = Math.Min(index + 1, text.Length);
        return name is "url" && arguments is [{ Kind: CssValuePartKind.String }]
            ? new CssValuePart(CssValuePartKind.Url)
            : new CssValuePart(CssValuePartKind.Function, name, Arguments: new CssValueArguments(arguments));
    }

    private static string ReadName(string text, ref int index)
    {
        var start = index;
        var hasEscape = false;
        while (index < text.Length)
        {
            if (CssSyntax.IsNameCharacter(text[index]))
            {
                index++;
            }
            else if (IsEscape(text, index))
            {
                index = CssSyntax.ConsumeEscape(text, index);
                hasEscape = true;
            }
            else
            {
                break;
            }
        }

        var name = text[start..index];
        return ToLower(hasEscape ? RendererStyleQueries.UnescapeIdentifier(name) : name);
    }

    /// <summary>A backslash at the end of the text is one, too: a trim can have taken the space behind it.</summary>
    private static bool IsEscape(string text, int index) =>
        text[index] == '\\' && (index == text.Length - 1 || CssSyntax.IsValidEscape(text, index));

    private static int SkipSpaceAndComments(string text, int index)
    {
        while (index < text.Length)
        {
            if (CssSyntax.IsWhitespace(text[index]))
            {
                index++;
            }
            else if (string.CompareOrdinal(text, index, "/*", 0, 2) == 0)
            {
                var end = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = end < 0 ? text.Length : end + 2;
            }
            else
            {
                break;
            }
        }

        return index;
    }
}
