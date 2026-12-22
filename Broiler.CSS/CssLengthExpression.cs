using System;
using System.Globalization;

namespace Broiler.CSS;

/// <summary>What the units of a <see cref="CssLengthExpression{TBases}"/> stand for.</summary>
internal interface ICssLengthBases
{
    /// <summary>
    /// Resolves <paramref name="number"/> of <paramref name="unit"/>, a unit as
    /// <see cref="CssLengthParser.CanonicalUnit"/> spells it. False when there is nothing to resolve
    /// it against.
    /// </summary>
    bool TryToPixels(double number, string unit, out double pixels);
}

/// <summary>What an expression comes out as: a length in pixels, or a plain number.</summary>
internal readonly record struct CssLengthResult(double Value, bool IsNumber);

/// <summary>
/// Evaluates a length as a style sheet writes it: a dimension, a percentage, or the math functions
/// of CSS Values 4 §10 over them, <c>calc()</c>, <c>min()</c>, <c>max()</c> and <c>clamp()</c>.
/// </summary>
/// <remarks>
/// <para>
/// The only evaluator of lengths. <see cref="CssLengthParser"/> had one for <c>ParseLength</c> and one
/// for <c>ParseToPixels</c>, and each lacked something the other knew: <c>calc(10px * (1 + 2))</c> was
/// 0 to the first, and <c>calc(min(10px, 20px))</c> was no length to the second. What their callers
/// really differ in is what a unit stands for, and that is <typeparamref name="TBases"/>: a struct,
/// because layout evaluates thousands of lengths in a pass and should not allocate for any.
/// </para>
/// <para>The grammar, with a method for each of its rules:
/// <code>
/// sum     = product [ [ '+' | '-' ] product ]*        -- all of them numbers, or all lengths
/// product = value [ [ '*' | '/' ] value ]*            -- at most one length, and never a divisor
/// value   = number [ unit | '%' ]? | [ 'calc' ]? '(' sum ')' | 'clamp(' sum ',' sum ',' sum ')'
///         | [ 'min(' | 'max(' ] sum [ ',' sum ]* ')'
/// </code>
/// In two places it takes what a browser does not, as both of its predecessors did: <c>+</c> and
/// <c>-</c> need no white space around them, and a number may have some before its unit.
/// </para>
/// </remarks>
internal ref struct CssLengthExpression<TBases>
    where TBases : struct, ICssLengthBases
{
    /// <summary>
    /// How deep functions and parentheses may nest, which is as deep as Chromium lets them. Without a
    /// limit a hostile page could take the process down: a .NET stack overflow cannot be caught.
    /// </summary>
    private const int MaxNesting = 100;

    private readonly ReadOnlySpan<char> _text;
    private readonly TBases _bases;
    private int _position;
    private int _nesting;

    private CssLengthExpression(ReadOnlySpan<char> text, TBases bases)
    {
        _text = text;
        _bases = bases;
    }

    /// <summary>Evaluates all of <paramref name="text"/>. False when it is not an expression, or has a
    /// unit that <paramref name="bases"/> cannot resolve.</summary>
    public static bool TryEvaluate(ReadOnlySpan<char> text, TBases bases, out CssLengthResult result)
    {
        var expression = new CssLengthExpression<TBases>(text, bases);
        return expression.TryReadSum(out result) && expression.IsAtEnd();
    }

    /// <summary>Evaluates <paramref name="text"/> if it is a math function, and nothing besides.</summary>
    public static bool TryEvaluateFunction(ReadOnlySpan<char> text, TBases bases, out CssLengthResult result)
    {
        result = default;
        text = text.TrimStart();
        var expression = new CssLengthExpression<TBases>(text, bases);
        return !text.IsEmpty && char.IsAsciiLetter(text[0]) && expression.TryReadFunction(out result) && expression.IsAtEnd();
    }

    private bool TryReadSum(out CssLengthResult result)
    {
        if (!TryReadProduct(out result))
            return false;

        while (true)
        {
            var subtract = TryTake('-');
            if (!subtract && !TryTake('+'))
                return true;

            if (!TryReadProduct(out var next) || next.IsNumber != result.IsNumber)
                return false;

            result = result with { Value = subtract ? result.Value - next.Value : result.Value + next.Value };
        }
    }

    private bool TryReadProduct(out CssLengthResult result)
    {
        if (!TryReadValue(out result))
            return false;

        while (true)
        {
            var divide = TryTake('/');
            if (!divide && !TryTake('*'))
                return true;

            if (!TryReadValue(out var next))
                return false;

            // `2em * 3em` is no length, and neither is anything divided by a length or by 0.
            if (divide ? !next.IsNumber || next.Value == 0 : !next.IsNumber && !result.IsNumber)
                return false;

            result = new CssLengthResult(
                divide ? result.Value / next.Value : result.Value * next.Value,
                result.IsNumber && next.IsNumber);
        }
    }

    private bool TryReadValue(out CssLengthResult result)
    {
        SkipWhiteSpace();
        return CssLengthParser.TryScanCssNumber(_text[_position..], out var length)
            ? TryReadNumber(length, out result)
            : TryReadFunction(out result);
    }

    /// <summary>Reads a function, or parentheses, which are a <c>calc()</c> without its name.</summary>
    private bool TryReadFunction(out CssLengthResult result)
    {
        result = default;
        var function = ReadLetters();
        if (_position == _text.Length || _text[_position] != '(' || _nesting == MaxNesting)
            return false;

        _position++;
        _nesting++;
        var isRead =
            function.IsEmpty || Is(function, "calc") ? TryReadSum(out result)
            : Is(function, "min") ? TryReadMinOrMax(Math.Min, out result)
            : Is(function, "max") ? TryReadMinOrMax(Math.Max, out result)
            : Is(function, "clamp") && TryReadClamp(out result);
        _nesting--;

        return isRead && TryTake(')');
    }

    private bool TryReadNumber(int length, out CssLengthResult result)
    {
        var number = double.Parse(_text.Slice(_position, length), NumberStyles.Float, CultureInfo.InvariantCulture);
        _position += length;

        // TryTake skips the white space that is tolerated before a unit.
        ReadOnlySpan<char> written = TryTake('%') ? "%" : ReadLetters();
        result = new CssLengthResult(number, IsNumber: true);
        if (written.IsEmpty)
            return true;

        if (CssLengthParser.CanonicalUnit(written) is not { } unit || !_bases.TryToPixels(number, unit, out var pixels))
            return false;

        result = new CssLengthResult(pixels, IsNumber: false);
        return true;
    }

    private bool TryReadMinOrMax(Func<double, double, double> choose, out CssLengthResult result)
    {
        if (!TryReadSum(out result))
            return false;

        while (TryTake(','))
        {
            if (!TryReadSum(out var next) || next.IsNumber != result.IsNumber)
                return false;

            result = result with { Value = choose(result.Value, next.Value) };
        }

        return true;
    }

    private bool TryReadClamp(out CssLengthResult result)
    {
        if (!TryReadSum(out result)
            || !TryTake(',') || !TryReadSum(out var preferred) || preferred.IsNumber != result.IsNumber
            || !TryTake(',') || !TryReadSum(out var maximum) || maximum.IsNumber != result.IsNumber)
        {
            return false;
        }

        // clamp(min, val, max) == max(min, min(val, max)); the minimum wins a crossover.
        result = result with { Value = Math.Max(result.Value, Math.Min(preferred.Value, maximum.Value)) };
        return true;
    }

    private ReadOnlySpan<char> ReadLetters()
    {
        var start = _position;
        while (_position < _text.Length && char.IsAsciiLetter(_text[_position]))
            _position++;

        return _text[start.._position];
    }

    /// <summary>Takes <paramref name="expected"/> and the white space before it, or just the white space.</summary>
    private bool TryTake(char expected)
    {
        SkipWhiteSpace();
        if (_position == _text.Length || _text[_position] != expected)
            return false;

        _position++;
        return true;
    }

    private bool IsAtEnd()
    {
        SkipWhiteSpace();
        return _position == _text.Length;
    }

    private void SkipWhiteSpace()
    {
        while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
            _position++;
    }

    private static bool Is(ReadOnlySpan<char> written, string name) =>
        written.Equals(name, StringComparison.OrdinalIgnoreCase);
}
