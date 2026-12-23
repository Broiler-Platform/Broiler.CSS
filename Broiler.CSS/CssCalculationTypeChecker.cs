using System;
using System.Globalization;

namespace Broiler.CSS;

/// <summary>
/// Tells what a number, a dimension or a math function comes out as, without evaluating it: the type checking of
/// CSS Values 4 §10.9. That decides whether a declaration is valid.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="CssCalculation{TUnits}"/> has the values, for layout, and cannot tell. It takes some that browsers
/// drop, such as <c>calc(100%-10px)</c>, which lacks white space. And it does not know all that is valid: not
/// <c>round()</c>, nor that <c>100vw / 1px</c> is a number.
/// </para>
/// <para>
/// The answers are those of Chromium 159. Not checked are the arguments of <c>anchor-size()</c> and what
/// <c>random()</c> has in front of its own.
/// </para>
/// </remarks>
internal ref struct CssCalculationTypeChecker
{
    // A type is the sum of the units that are multiplied, less those that it is divided by, and each kind of unit
    // has bits of its own. So a number is 0, a length is 1, and 1px * 1px is 2.
    private const long Number = 0;
    private const long Length = 1;
    private const long Angle = 1L << 12;
    private const long Time = 1L << 24;
    private const long Frequency = 1L << 36;
    private const long Resolution = 1L << 48;

    /// <summary>
    /// How deep functions and parentheses may nest: as deep as in <see cref="CssCalculation{TUnits}"/>, and for
    /// the same reason.
    /// </summary>
    private const int MaxNesting = 100;

    private readonly string _text;
    private int _position;
    private int _nesting;
    private bool _hasSubstitution;

    // A percentage is as good as a length in a calculation, but not every property that takes the one takes the other.
    private bool _hasLength;
    private bool _hasPercentage;

    private CssCalculationTypeChecker(string text) => _text = text;

    /// <summary>
    /// Whether <paramref name="text"/> is a length or a percentage, or a 0. It can be if it has a function in it
    /// that is only substituted later, such as <c>var()</c>.
    /// </summary>
    public static bool IsLengthPercentage(string text)
    {
        text = text.Trim().ToLowerInvariant();
        if (CssLengthParser.TryScanCssNumber(text, out var end))
        {
            return end == text.Length
                ? double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) == 0
                : TypeOf(text.AsSpan(end)) == Length;
        }

        var checker = new CssCalculationTypeChecker(text);
        var name = checker.ReadName();
        return (!name.IsEmpty && checker.TryReadFunction(name, out var type) &&
            type == Length && checker._position == text.Length) || checker._hasSubstitution;
    }

    /// <summary>
    /// What the math function <paramref name="text"/>, which is in lower case, comes out as. Null if it has a function in
    /// it that is only substituted later.
    /// </summary>
    public static CssValueTypes? TypesOfFunction(string text)
    {
        var checker = new CssCalculationTypeChecker(text);
        var isValid = checker.TryReadFunction(checker.ReadName(), out var type) && checker._position == text.Length;
        if (checker._hasSubstitution)
            return null;
        if (!isValid)
            return CssValueTypes.None;

        // A number is rounded where an integer is asked for.
        return type switch
        {
            Number => CssValueTypes.Number | CssValueTypes.Integer,
            Length when checker._hasPercentage =>
                checker._hasLength ? CssValueTypes.LengthAndPercentage : CssValueTypes.Percentage,
            _ => TypesOf(type),
        };
    }

    /// <summary>What a dimension with <paramref name="unit"/> is, which can be <c>%</c>.</summary>
    public static CssValueTypes TypesOfUnit(ReadOnlySpan<char> unit) => unit switch
    {
        "%" => CssValueTypes.Percentage,
        "fr" => CssValueTypes.Flex,
        _ => TypeOf(unit) is { } type ? TypesOf(type) : CssValueTypes.None,
    };

    private static CssValueTypes TypesOf(long type) => type switch
    {
        Length => CssValueTypes.Length,
        Angle => CssValueTypes.Angle,
        Time => CssValueTypes.Time,
        Resolution => CssValueTypes.Resolution,
        _ => CssValueTypes.None,
    };

    public static bool IsMathFunction(ReadOnlySpan<char> name) => !name.IsEmpty && ArgumentsOf(name) is not null;

    /// <summary>The type of <paramref name="unit"/>, which can be <c>%</c>, or null if there is no such unit.</summary>
    private static long? TypeOf(ReadOnlySpan<char> unit) => unit switch
    {
        "deg" or "grad" or "rad" or "turn" => Angle,
        "s" or "ms" => Time,
        "hz" or "khz" => Frequency,
        "dpi" or "dpcm" or "dppx" or "x" => Resolution,
        // The lengths that only layout can resolve, by a container or a font.
        "cqw" or "cqh" or "cqi" or "cqb" or "cqmin" or "cqmax" or "cap" or "rcap" or "rex" or "rch" or "ric" => Length,
        _ => CssLengthParser.CanonicalUnit(unit) is null ? null : Length,
    };

    /// <summary>How many arguments a math function takes, or null if it is none. Parentheses alone have no name.</summary>
    private static (int Least, int Most)? ArgumentsOf(ReadOnlySpan<char> function) => function switch
    {
        "" or "calc" or "-webkit-calc" or "abs" or "sign" => (1, 1),
        "sin" or "cos" or "tan" or "asin" or "acos" or "atan" or "sqrt" or "exp" => (1, 1),
        "atan2" or "pow" or "mod" or "rem" => (2, 2),
        "clamp" or "progress" => (3, 3),
        "log" or "round" => (1, 2),
        "random" => (2, 3),
        "min" or "max" or "hypot" => (1, int.MaxValue),
        "sibling-index" or "sibling-count" => (0, 0),
        _ => null,
    };

    /// <summary>
    /// What a math function comes out as whose arguments are all of one <paramref name="type"/>, or null if it
    /// takes none of that type.
    /// </summary>
    private static long? ResultOf(ReadOnlySpan<char> function, long type, int arguments) => function switch
    {
        "sign" or "progress" => Number,
        "sin" or "cos" or "tan" => type is Number or Angle ? Number : null,
        "asin" or "acos" or "atan" => type == Number ? Angle : null,
        "atan2" => Angle,
        "sqrt" or "exp" or "pow" or "log" => type == Number ? Number : null,
        // Only a number can go without what it is rounded to a multiple of.
        "round" => type == Number || arguments == 2 ? type : null,
        _ => type,
    };

    private static bool IsConstant(ReadOnlySpan<char> word) => word is "pi" or "e" or "infinity" or "-infinity" or "nan";

    private readonly char Current => _position < _text.Length ? _text[_position] : '\0';

    private bool TryReadSum(out long type)
    {
        if (!TryReadProduct(out type))
            return false;

        while (true)
        {
            var end = _position;
            SkipWhiteSpace();
            if (Current is not ('+' or '-'))
                return true;

            // Without white space on both sides it is the sign of a number, or part of a name.
            if (_position++ == end || !CssSyntax.IsWhitespace(Current) || !TryReadProduct(out var next) || next != type)
                return false;
        }
    }

    private bool TryReadProduct(out long type)
    {
        if (!TryReadValue(out type))
            return false;

        while (true)
        {
            var end = _position;
            var divide = TryTake('/');
            if (!divide && !TryTake('*'))
            {
                _position = end;
                return true;
            }

            if (!TryReadValue(out var next))
                return false;

            type += divide ? -next : next;
        }
    }

    private bool TryReadValue(out long type)
    {
        type = Number;
        SkipWhiteSpace();
        if (!CssLengthParser.TryScanCssNumber(_text.AsSpan(_position), out var length))
        {
            var name = ReadName();
            return Current == '(' ? TryReadFunction(name, out type) : IsConstant(name);
        }

        _position += length;
        var unit = Current == '%' ? _text.AsSpan(_position++, 1) : ReadName();
        if (unit.IsEmpty)
            return true;
        if (TypeOf(unit) is not { } found)
            return false;

        type = found;
        _hasPercentage |= unit is "%";
        _hasLength |= found == Length && unit is not "%";
        return true;
    }

    /// <summary>Reads what is behind the <paramref name="name"/> of a function.</summary>
    private bool TryReadFunction(ReadOnlySpan<char> name, out long type)
    {
        type = Number;
        if (Current != '(' || _nesting == MaxNesting)
            return false;

        // The second counts only in a calculation, as the properties that take it by itself are few.
        if (name is "anchor-size" || (name is "anchor" && _nesting > 0))
        {
            // A length, whatever its arguments are.
            type = Length;
            _hasLength = true;
            _position = CssSyntax.FindMatching(_text, _position, '(', ')') + 1;
            return _position > 0;
        }

        if (ArgumentsOf(name) is not (var least, var most))
        {
            _hasSubstitution = name is "var" or "env" or "attr" or "if" || name.StartsWith("--");
            return false;
        }

        _position++;
        _nesting++;
        if (!TryReadArguments(name, out var argument, out var count) || count < least || count > most ||
            ResultOf(name, argument, count) is not { } result)
        {
            return false;
        }

        _nesting--;
        type = result;
        return true;
    }

    /// <summary>
    /// Reads the arguments of a math function, which have to be of one <paramref name="type"/>, and the
    /// parenthesis behind them.
    /// </summary>
    private bool TryReadArguments(ReadOnlySpan<char> function, out long type, out int count)
    {
        type = Number;
        count = 0;
        if (TryTake(')'))
            return true;

        if (function is "round" or "random")
            SkipOption(function);

        long? common = null;
        do
        {
            // clamp(none, 50%, 300px) has one bound.
            if (function is not "clamp" || count == 1 || !TrySkipNone())
            {
                if (!TryReadSum(out var next) || (common ?? next) != next)
                    return false;

                common = next;
            }

            count++;
        }
        while (TryTake(','));

        type = common ?? Number;
        return TryTake(')');
    }

    /// <summary>Skips what <c>round(up, …)</c> and <c>random(--name, …)</c> can have in front of the calculations.</summary>
    private void SkipOption(ReadOnlySpan<char> function)
    {
        SkipWhiteSpace();
        var start = _position;
        var isNumber = CssLengthParser.TryScanCssNumber(_text.AsSpan(start), out _);
        var word = ReadName();
        var isOption = function is "round"
            ? word is "up" or "down" or "nearest" or "to-zero"
            : !isNumber && !word.IsEmpty && Current != '(' && !IsConstant(word);

        // What it takes there is still changing, so any words will do.
        if (isOption && function is "random")
            _position = Math.Max(_position, _text.IndexOf(',', _position));

        if (!isOption || !TryTake(','))
            _position = start;
    }

    private bool TrySkipNone()
    {
        SkipWhiteSpace();
        var start = _position;
        if (ReadName() is "none")
            return true;

        _position = start;
        return false;
    }

    private ReadOnlySpan<char> ReadName()
    {
        var start = _position;
        while (_position < _text.Length && CssSyntax.IsNameCharacter(_text[_position]))
            _position++;

        return _text.AsSpan(start, _position - start);
    }

    /// <summary>Takes <paramref name="expected"/> and the white space before it, or just the white space.</summary>
    private bool TryTake(char expected)
    {
        SkipWhiteSpace();
        if (Current != expected)
            return false;

        _position++;
        return true;
    }

    private void SkipWhiteSpace()
    {
        while (CssSyntax.IsWhitespace(Current))
            _position++;
    }
}
