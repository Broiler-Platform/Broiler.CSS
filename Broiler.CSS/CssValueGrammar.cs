using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace Broiler.CSS;

/// <summary>
/// The values that a definition such as <c>auto | &lt;integer&gt;</c> describes, in the notation of the CSS specifications
/// (CSS Values 4 §2).
/// </summary>
/// <remarks>
/// <para>
/// A definition consists of words, functions with a definition of their arguments, commas, slashes, <c>'['</c> and
/// <c>']'</c>, and types such as <c>&lt;length [0,∞]&gt;</c>, with the range that a number has to be in. One after the
/// other, they have to come in this order. All of <c>a &amp;&amp; b</c> come in any order, one or more of <c>a || b</c> do,
/// and one of <c>a | b</c>. That is also from the tightest to the loosest, and brackets group. Behind something can be how
/// often it comes: <c>?</c>, <c>*</c>, <c>+</c>, <c>{2}</c>, <c>{1,4}</c>, or <c>#</c> for a list with commas.
/// </para>
/// <para>
/// A name in angle brackets can also be that of another definition, and <c>&lt;'top'&gt;</c> is that of the property
/// <c>top</c>. Behind <c>&lt;custom-ident except&gt;</c> are the words that it cannot be.
/// </para>
/// <para>
/// The specifications leave out a comma next to something that is left out. A definition here has to say so.
/// </para>
/// </remarks>
internal sealed class CssValueGrammar
{
    private static readonly Dictionary<string, CssValueTypes> NumericTypes = new()
    {
        ["integer"] = CssValueTypes.Integer,
        ["number"] = CssValueTypes.Number,
        ["zero"] = CssValueTypes.Zero,
        ["unitless"] = CssValueTypes.Unitless,
        ["length"] = CssValueTypes.Length | CssValueTypes.Zero,
        ["percentage"] = CssValueTypes.Percentage,
        ["length-percentage"] =
            CssValueTypes.Length | CssValueTypes.Zero | CssValueTypes.Percentage | CssValueTypes.LengthAndPercentage,
        ["angle"] = CssValueTypes.Angle,
        ["time"] = CssValueTypes.Time,
        ["resolution"] = CssValueTypes.Resolution,
        ["flex"] = CssValueTypes.Flex,
    };

    private static readonly Dictionary<string, Predicate<CssValuePart>> OtherTypes = new()
    {
        ["string"] = static part => part.Kind == CssValuePartKind.String,
        ["ident"] = static part => part.Kind == CssValuePartKind.Word,
        ["url"] = static part => part.Kind == CssValuePartKind.Url,
        ["hex-color"] = static part =>
            part is { Kind: CssValuePartKind.Hash, Text.Length: 3 or 4 or 6 or 8 } && IsHexadecimal(part.Text),
        ["hashless-color"] = static part => CssDocumentMode.QuirksMode && IsHashlessColor(part),
        // An escaped space would be trimmed: `red\9` is no color.
        ["named-color"] = static part => part.IsWord && char.IsAsciiLetter(part.Text[^1]) &&
            CssValueParser.TryParseColor(part.Text, out _),
        ["custom-ident"] = static part => part.Kind == CssValuePartKind.Word &&
            part.Text is not ("inherit" or "initial" or "unset" or "revert" or "revert-layer" or "revert-rule" or "default"),
        ["opentype-tag"] = static part =>
            part is { Kind: CssValuePartKind.String, Text.Length: 4 } && !part.Text.AsSpan().ContainsAnyExceptInRange(' ', '~'),
        ["dashed-ident"] = static part =>
            part.Kind == CssValuePartKind.Word && part.Text.StartsWith("--", StringComparison.Ordinal),
        ["any"] = static _ => true,
    };

    private readonly Node _root;

    private CssValueGrammar(Node root) => _root = root;

    /// <summary>
    /// Reads a <paramref name="definition"/>. A name in it that is no type of this class is looked up with
    /// <paramref name="find"/> when it is first needed.
    /// </summary>
    public static CssValueGrammar Read(string definition, Func<string, CssValueGrammar> find) =>
        new(new Reader(definition, find).ReadAll());

    /// <summary>Whether <paramref name="parts"/> are a value of this grammar.</summary>
    public bool Matches(CssValuePart[] parts) => _root.Matches(parts);

    /// <summary>Whether a value of this grammar can only have words in it.</summary>
    public bool HasOnlyWords => _root.HasOnlyWords;

    /// <summary>
    /// The keywords among the words of <paramref name="parts"/>, which are a value of this grammar, and of the functions in
    /// it, and the numbers with a unit, from the first to the last. The other words are names that a page has chosen.
    /// </summary>
    /// <remarks>
    /// Where a word can be either, it is a name only if the value does not match with it as a keyword (CSS Values 4 §4.2).
    /// The first words come first: in <c>ease ease</c>, an <c>animation</c>, the second one is the name. In a value with
    /// more parts than are checked, all of these words count as keywords.
    /// </remarks>
    public IEnumerable<CssValuePart> FindKeywordsAndUnits(CssValuePart[] parts) => FindKeywordsAndUnits(_root, parts);

    private static IEnumerable<CssValuePart> FindKeywordsAndUnits(Node definition, CssValuePart[] parts)
    {
        var leaves = definition.Leaves.ToArray();
        parts = [.. parts];
        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];
            if (part is { Kind: CssValuePartKind.Numeric, End: > 0 })
                yield return part;

            if (part.Arguments is { } arguments && Array.Find(leaves, leaf => leaf.Takes(part)) is { } function)
            {
                // What takes any function takes anything in it, too.
                foreach (var found in FindKeywordsAndUnits(function.Arguments ?? function, arguments.Parts))
                    yield return found;
            }

            var word = part with { Kind = CssValuePartKind.Keyword };
            if (part.Kind != CssValuePartKind.Word || !Array.Exists(leaves, leaf => leaf.Takes(word)))
                continue;

            parts[index] = word;
            var canBeName = Array.Exists(leaves, leaf => leaf.Takes(part) && !leaf.Takes(word));
            if (canBeName && !definition.Matches(parts))
                parts[index] = part;
            else
                yield return part;
        }
    }

    private static bool IsHexadecimal(ReadOnlySpan<char> text) => !text.ContainsAnyExcept("0123456789abcdef");

    /// <summary>
    /// Whether quirks mode reads <paramref name="part"/> as a color whose <c>#</c> is missing. One that starts with a
    /// digit is a number, with a unit or not, and gets the zeros that it lacks.
    /// </summary>
    private static bool IsHashlessColor(CssValuePart part)
    {
        if (part.Kind == CssValuePartKind.Word)
            return part.Text.Length is 3 or 6 && IsHexadecimal(part.Text);

        var text = part.Text.AsSpan().TrimStart('+');
        return CssLengthParser.TryScanCssNumber(text, out var length) && !text[..length].Contains('e') &&
            text.Length <= 6 && IsHexadecimal(text);
    }

    // ---- Matching ----------------------------------------------------------

    private abstract class Node
    {
        /// <summary>
        /// Where this can end when it starts at one of <paramref name="starts"/>. The number of the parts before it is a
        /// position, and a set of positions has the bits with their numbers.
        /// </summary>
        public abstract ulong Match(CssValuePart[] parts, ulong starts);

        public abstract bool HasOnlyWords { get; }

        /// <summary>What takes one part each, in this and in what it consists of, but not in the arguments of a function.</summary>
        public abstract IEnumerable<SinglePart> Leaves { get; }

        /// <summary>
        /// Whether this matches all of <paramref name="parts"/>. More than there are positions for are not checked, so
        /// that a long list counts as it is.
        /// </summary>
        public bool Matches(CssValuePart[] parts) => parts.Length > 63 || (Match(parts, 1) & 1UL << parts.Length) != 0;
    }

    private sealed class SinglePart(Predicate<CssValuePart> takes, bool isWord = false, Node? arguments = null) : Node
    {
        /// <summary>The definition of the arguments if this takes a function, or else null.</summary>
        public Node? Arguments => arguments;

        public override bool HasOnlyWords => isWord;

        public override IEnumerable<SinglePart> Leaves => [this];

        public bool Takes(CssValuePart part) => takes(part);

        public override ulong Match(CssValuePart[] parts, ulong starts)
        {
            var ends = 0UL;
            for (; starts != 0; starts &= starts - 1)
            {
                var index = BitOperations.TrailingZeroCount(starts);
                if (index < parts.Length && takes(parts[index]))
                    ends |= 2UL << index;
            }

            return ends;
        }
    }

    private sealed class Reference(string name, Func<string, CssValueGrammar> find) : Node
    {
        private Node? _target;

        private Node Target => _target ??= find(name)._root;

        public override bool HasOnlyWords => Target.HasOnlyWords;

        public override IEnumerable<SinglePart> Leaves => Target.Leaves;

        public override ulong Match(CssValuePart[] parts, ulong starts) => Target.Match(parts, starts);
    }

    private sealed class Sequence(Node[] items) : Node
    {
        public override bool HasOnlyWords => items.All(static item => item.HasOnlyWords);

        public override IEnumerable<SinglePart> Leaves => items.SelectMany(static item => item.Leaves);

        public override ulong Match(CssValuePart[] parts, ulong starts)
        {
            for (var index = 0; index < items.Length && starts != 0; index++)
                starts = items[index].Match(parts, starts);
            return starts;
        }
    }

    private sealed class Choice(Node[] items) : Node
    {
        public override bool HasOnlyWords => items.All(static item => item.HasOnlyWords);

        public override IEnumerable<SinglePart> Leaves => items.SelectMany(static item => item.Leaves);

        public override ulong Match(CssValuePart[] parts, ulong starts)
        {
            var ends = 0UL;
            foreach (var item in items)
                ends |= item.Match(parts, starts);
            return ends;
        }
    }

    /// <summary>The <paramref name="items"/> in any order, each once at most: all of them, or one at least.</summary>
    private sealed class AnyOrder(Node[] items, bool needsAll) : Node
    {
        public override bool HasOnlyWords => items.All(static item => item.HasOnlyWords);

        public override IEnumerable<SinglePart> Leaves => items.SelectMany(static item => item.Leaves);

        public override ulong Match(CssValuePart[] parts, ulong starts) => Match(parts, starts, used: 0);

        private ulong Match(CssValuePart[] parts, ulong starts, int used)
        {
            var isComplete = needsAll ? used == (1 << items.Length) - 1 : used != 0;
            var ends = isComplete ? starts : 0;
            for (var index = 0; index < items.Length; index++)
            {
                if ((used & 1 << index) == 0 && items[index].Match(parts, starts) is var next and not 0)
                    ends |= Match(parts, next, used | 1 << index);
            }

            return ends;
        }
    }

    private sealed class Repetition(Node item, int least, int most, Node? separator) : Node
    {
        public override bool HasOnlyWords => item.HasOnlyWords;

        public override IEnumerable<SinglePart> Leaves => item.Leaves;

        public override ulong Match(CssValuePart[] parts, ulong starts)
        {
            var ends = least == 0 ? starts : 0;
            for (var count = 1; count <= most && starts != 0; count++)
            {
                if (count > 1 && separator is not null)
                    starts = separator.Match(parts, starts);

                starts = item.Match(parts, starts);
                if (count >= least)
                {
                    // Where it has been before, it finds nothing new.
                    starts &= ~ends;
                    ends |= starts;
                }
            }

            return ends;
        }
    }

    /// <summary>Whether <paramref name="arguments"/> match the <paramref name="definition"/>, which is asked once.</summary>
    private static bool Fit(CssValueArguments arguments, Node definition)
    {
        if (!arguments.Fits.TryGetValue(definition, out var fit))
            arguments.Fits[definition] = fit = definition.Matches(arguments.Parts);
        return fit;
    }

    // ---- Reading a definition ----------------------------------------------

    private sealed class Reader(string text, Func<string, CssValueGrammar> find)
    {
        private int _position;

        public Node ReadAll()
        {
            var node = ReadChoice();
            return _position == text.Length ? node : throw Error();
        }

        private Node ReadChoice()
        {
            // The words are looked up at once.
            var words = new HashSet<string>();
            var items = new List<Node>();
            do
            {
                var start = _position;
                var word = ReadName();
                var isAlone = _position == text.Length || text[_position] is ']' or ')' || (IsNext("|") && !IsNext("||"));
                if (word.Length > 0 && isAlone)
                {
                    words.Add(word);
                    continue;
                }

                _position = start;
                items.Add(ReadAnyOrder("||", () => ReadAnyOrder("&&", ReadSequence, needsAll: true), needsAll: false));
            }
            while (TryTake("|"));

            if (words.Count > 0)
                items.Insert(0, Words(words));
            return items is [var only] ? only : new Choice([.. items]);
        }

        private Node ReadAnyOrder(string combinator, Func<Node> readItem, bool needsAll)
        {
            var items = new List<Node>();
            do
                items.Add(readItem());
            while (TryTake(combinator));

            return items is [var only] ? only : new AnyOrder([.. items], needsAll);
        }

        private Node ReadSequence()
        {
            var items = new List<Node>();
            while (_position < text.Length && text[_position] is not ('|' or '&' or ']' or ')'))
                items.Add(ReadMultipliers(ReadItem()));

            return items is [var only] ? only : items.Count > 0 ? new Sequence([.. items]) : throw Error();
        }

        private Node ReadItem()
        {
            foreach (var symbol in (string[])[",", "/", "'['", "']'"])
            {
                if (TryTake(symbol))
                    return Symbol(symbol.Trim('\''));
            }

            if (TryTake("["))
            {
                var group = ReadChoice();
                Take("]");
                return group;
            }

            if (TryTake("<"))
                return ReadType();

            var name = ReadName();
            if (name.Length == 0)
                throw Error();
            if (!TryTake("("))
                return Words([name]);

            var arguments = IsNext(")") ? new Sequence([]) : ReadChoice();
            Take(")");
            return new SinglePart(
                part => part.Kind == CssValuePartKind.Function && part.Text == name && Fit(part.Arguments!, arguments),
                arguments: arguments);
        }

        private Node ReadType()
        {
            var end = text.IndexOf('>', _position);
            var words = text[_position..end].Split((char[])[' ', '[', ',', ']'], StringSplitOptions.RemoveEmptyEntries);
            _position = end;
            Take(">");

            var name = words[0];
            if (OtherTypes.TryGetValue(name, out var takes))
            {
                return words is [_, "except", .. var others]
                    ? new SinglePart(part => takes(part) && !others.Contains(part.Text))
                    : new SinglePart(takes);
            }

            if (!NumericTypes.TryGetValue(name, out var types))
                return new Reference(name[0] == '\'' ? name.Trim('\'') : $"<{name}>", find);

            var (least, most) = words is [_, var from, var to] ? (Bound(from), Bound(to)) : (Bound("-∞"), Bound("∞"));
            return new SinglePart(part => (part.Types & types) != 0 && !(part.Number < least) && !(part.Number > most));
        }

        private static double Bound(string written) => written switch
        {
            "∞" => double.PositiveInfinity,
            "-∞" => double.NegativeInfinity,
            _ => double.Parse(written, CultureInfo.InvariantCulture),
        };

        private Node ReadMultipliers(Node item)
        {
            while (true)
            {
                if (TryTake("?"))
                {
                    item = new Repetition(item, 0, 1, null);
                }
                else if (TryTake("*"))
                {
                    item = new Repetition(item, 0, int.MaxValue, null);
                }
                else if (TryTake("+"))
                {
                    item = new Repetition(item, 1, int.MaxValue, null);
                }
                else if (TryTake("#"))
                {
                    var (least, most) = ReadCounts() ?? (1, int.MaxValue);
                    item = new Repetition(item, least, most, Symbol(","));
                }
                else if (ReadCounts() is var (fewest, highest))
                {
                    item = new Repetition(item, fewest, highest, null);
                }
                else
                {
                    return item;
                }
            }
        }

        /// <summary>Reads <c>{2}</c>, <c>{1,4}</c> or <c>{2,}</c>, if one of these is next.</summary>
        private (int Least, int Most)? ReadCounts()
        {
            if (!TryTake("{"))
                return null;

            var least = int.Parse(ReadName(), CultureInfo.InvariantCulture);
            var most = !TryTake(",") ? least : IsNext("}") ? int.MaxValue : int.Parse(ReadName(), CultureInfo.InvariantCulture);
            Take("}");
            return (least, most);
        }

        private static SinglePart Words(HashSet<string> words) =>
            new(part => part.IsWord && words.Contains(part.Text), isWord: true);

        private static SinglePart Symbol(string symbol) =>
            new(part => part.Kind == CssValuePartKind.Symbol && part.Text == symbol, isWord: true);

        private string ReadName()
        {
            var start = _position;
            while (_position < text.Length && CssSyntax.IsNameCharacter(text[_position]))
                _position++;

            var name = text[start.._position];
            SkipSpace();
            return name;
        }

        private bool IsNext(string expected) => string.CompareOrdinal(text, _position, expected, 0, expected.Length) == 0;

        private bool TryTake(string expected)
        {
            if (!IsNext(expected))
                return false;

            _position += expected.Length;
            SkipSpace();
            return true;
        }

        private void Take(string expected)
        {
            if (!TryTake(expected))
                throw Error();
        }

        private void SkipSpace()
        {
            while (_position < text.Length && CssSyntax.IsWhitespace(text[_position]))
                _position++;
        }

        private FormatException Error() => new($"No definition, from character {_position} on: {text}");
    }
}
