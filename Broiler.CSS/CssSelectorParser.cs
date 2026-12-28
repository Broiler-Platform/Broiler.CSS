using System;
using System.Buffers;
using System.Collections.Generic;

namespace Broiler.CSS;

public static class CssSelectorParser
{
    public static CssSelectorList Parse(string? source) => Parse(source, out _);

    internal static CssSelectorList Parse(string? source, out bool hasEmptyEntry)
    {
        hasEmptyEntry = false;
        source ??= string.Empty;
        if (!source.Contains(','))
        {
            var selector = CssSyntax.TrimPreservingEscapes(source);
            if (selector.Length == 0)
            {
                hasEmptyEntry = CssSyntax.IsOnlyWhitespace(source);
                return CssSelectorList.Empty;
            }

            return CssSelectorList.FromSingle(new CssSelector(selector, CalculateComplexSpecificity(selector, out _)));
        }

        CssSelector? first = null;
        List<CssSelector>? selectors = null;
        var position = 0;
        while (position <= source.Length)
        {
            var entry = ReadListEntry(source, ref position);
            var text = CssSyntax.TrimWhitespacePreservingEscapes(entry);
            if (text.IsEmpty)
            {
                hasEmptyEntry |= CssSyntax.IsOnlyWhitespace(entry);
                continue;
            }

            // ReadListEntry has already found the top-level boundary. Commas belonging to a
            // functional pseudo-class are handled when calculating that argument's specificity.
            // URL recognition looks behind the name, so an entry beginning with url( can tokenize
            // differently after it is detached from the preceding source.
            var specificity = text.StartsWith("url(", StringComparison.OrdinalIgnoreCase)
                ? CalculateListSpecificity(text, isForgiving: false, out _)
                : CalculateComplexSpecificity(text, out _);
            var selector = new CssSelector(text.ToString(), specificity);
            if (first is null)
                first = selector;
            else
                (selectors ??= [first]).Add(selector);
        }

        if (selectors is not null)
            return CssSelectorList.FromOwnedList(selectors);
        return first is null ? CssSelectorList.Empty : CssSelectorList.FromSingle(first);
    }

    public static CssSpecificity CalculateSpecificity(string? selector) =>
        CalculateListSpecificity(selector, isForgiving: false, out _);

    // Two colons, or one and a name that may have only one.
    private static readonly SearchValues<string> PseudoElementStarts = SearchValues.Create(
        ["::", ":before", ":after", ":first-line", ":first-letter"], StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a selector in <paramref name="list"/> names a pseudo-element, with one colon or two. One that an
    /// <c>:is()</c> or <c>:where()</c> drops from its own list does not count.
    /// </summary>
    internal static bool NamesPseudoElement(string list)
    {
        // The parser asks this of the parent of every nested rule, and hardly any has the text of one.
        if (!list.AsSpan().ContainsAny(PseudoElementStarts))
            return false;

        CalculateListSpecificity(list, isForgiving: false, out var namesPseudoElement);
        return namesPseudoElement;
    }

    /// <summary>
    /// Whether <paramref name="selector"/>, one of an <c>@scope</c>, is relative to the scoping root without
    /// saying so (CSS Cascade 6 §"scoped-rules"): <c>.a</c> is <c>:scope .a</c> there, and <c>&gt; .a</c> is
    /// <c>:scope &gt; .a</c>. One that names <c>:scope</c> says where the root is, and may ask for something
    /// outside of it, as <c>.dark :scope .a</c> does, unless it starts with a combinator.
    /// </summary>
    public static bool IsRelativeToScope(string selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return selector.AsSpan().TrimStart() is ['>' or '+' or '~', ..] || !NamesScope(selector);
    }

    /// <summary>
    /// Whether <paramref name="selector"/> names <c>:scope</c>, wherever that is: like the nesting selector, it
    /// counts in an argument too, and even in one that is not valid.
    /// </summary>
    internal static bool NamesScope(ReadOnlySpan<char> selector)
    {
        // Hardly any has a colon.
        if (!selector.Contains(':'))
            return false;

        var index = 0;
        while (index < selector.Length)
        {
            switch (selector[index])
            {
                case '"' or '\'':
                    index = SkipString(selector, index);
                    break;
                case '\\':
                    index = ConsumeEscape(selector, index);
                    break;
                case ':':
                    var isPseudoElement = index + 1 < selector.Length && selector[index + 1] == ':';
                    var nameStart = index + (isPseudoElement ? 2 : 1);
                    index = ConsumeName(selector, nameStart);
                    var name = selector[nameStart..index];
                    if (!isPseudoElement && (name.Equals("scope", StringComparison.OrdinalIgnoreCase) ||
                        (name.Contains('\\') && RendererStyleQueries.UnescapeIdentifier(name.ToString())
                            .Equals("scope", StringComparison.OrdinalIgnoreCase))))
                        return true;
                    break;
                default:
                    index++;
                    break;
            }
        }

        return false;
    }

    /// <summary>The specificity of the most specific selector in <paramref name="list"/>.</summary>
    /// <param name="isForgiving">
    /// Whether the list is that of an <c>:is()</c>, which drops the selectors that are not valid in it. One
    /// that names a pseudo-element is not (Selectors 4 §4.2) and has no weight there: <c>:is(p, #a::before)</c>
    /// weighs what <c>p</c> does, and so does the <c>&amp;</c> of a rule nested in <c>p, #a::before</c>.
    /// </param>
    /// <param name="namesPseudoElement">Whether a selector that is not dropped names one.</param>
    private static CssSpecificity CalculateListSpecificity(ReadOnlySpan<char> list, bool isForgiving, out bool namesPseudoElement)
    {
        namesPseudoElement = false;
        if (list.IsEmpty)
            return default;

        if (!list.Contains(','))
        {
            var specificity = CalculateComplexSpecificity(list, out var candidateNamesOne);
            if (isForgiving && candidateNamesOne)
                return default;
            namesPseudoElement = candidateNamesOne;
            return specificity;
        }

        var maximum = default(CssSpecificity);
        var position = 0;
        while (position <= list.Length)
        {
            var specificity = CalculateComplexSpecificity(ReadListEntry(list, ref position), out var candidateNamesOne);
            if (isForgiving && candidateNamesOne)
                continue;
            namesPseudoElement |= candidateNamesOne;
            if (specificity.CompareTo(maximum) > 0)
                maximum = specificity;
        }
        return maximum;
    }

    internal static bool HasEmptyEntry(ReadOnlySpan<char> list)
    {
        var position = 0;
        while (position <= list.Length)
        {
            if (CssSyntax.IsOnlyWhitespace(ReadListEntry(list, ref position)))
                return true;
        }

        return false;
    }

    internal static ReadOnlySpan<char> ReadListEntry(ReadOnlySpan<char> list, scoped ref int position, bool hasComma = true)
    {
        var separator = hasComma ? CssSyntax.FindTopLevelSeparator(list, ',', position) : -1;
        var end = separator < 0 ? list.Length : separator;
        var entry = list[position..end];
        position = end + 1;
        return entry;
    }

    private static CssSpecificity CalculateComplexSpecificity(ReadOnlySpan<char> selector, out bool namesPseudoElement)
    {
        var total = default(CssSpecificity);
        namesPseudoElement = false;
        var position = 0;
        while (ReadCompound(selector, ref position, out var compound))
            total += CalculateCompoundSpecificity(selector[compound], ref namesPseudoElement);
        return total;
    }

    private static CssSpecificity CalculateCompoundSpecificity(ReadOnlySpan<char> compound, ref bool namesPseudoElement)
    {
        var ids = 0;
        var classes = 0;
        var types = 0;
        var index = 0;
        var typeAllowed = true;

        while (index < compound.Length)
        {
            var character = compound[index];
            if (char.IsWhiteSpace(character) || character is '>' or '+' or '~')
            {
                index++;
                typeAllowed = true;
                continue;
            }

            switch (character)
            {
                case '#':
                    ids++;
                    index = ConsumeName(compound, index + 1);
                    typeAllowed = false;
                    break;
                case '.':
                    classes++;
                    index = ConsumeName(compound, index + 1);
                    typeAllowed = false;
                    break;
                case '[':
                    classes++;
                    // An unterminated '[' swallows the rest of the compound: there is no further
                    // simple selector after it, and advancing past the end is what keeps this loop
                    // finite now that a failed search answers -1 rather than an index.
                    var closeBracket = CssSyntax.FindMatchingDelimiter(compound, index, '[', ']');
                    index = closeBracket < 0 ? compound.Length : closeBracket + 1;
                    typeAllowed = false;
                    break;
                case ':':
                    var pseudoElement = index + 1 < compound.Length && compound[index + 1] == ':';
                    index += pseudoElement ? 2 : 1;
                    var nameStart = index;
                    index = ConsumeName(compound, index);
                    var name = compound[nameStart..index].ToString().ToLowerInvariant();
                    ReadOnlySpan<char> argument = default;
                    if (index < compound.Length && compound[index] == '(')
                    {
                        var close = CssSyntax.FindMatchingDelimiter(compound, index, '(', ')');
                        argument = close < 0 ? compound[(index + 1)..] : compound[(index + 1)..close];
                        index = close < 0 ? compound.Length : close + 1;
                    }

                    if (pseudoElement || name is "before" or "after" or "first-line" or "first-letter")
                    {
                        types++;
                        namesPseudoElement = true;
                        // `::slotted(.x)` weighs what its argument does as well (CSS Scoping 1 §3.2.2).
                        if (pseudoElement && name == "slotted")
                        {
                            var slotted = CalculateListSpecificity(argument, isForgiving: false, out _);
                            ids += slotted.Ids;
                            classes += slotted.Classes;
                            types += slotted.Types;
                        }
                    }
                    else
                    {
                        var ofArgument = CalculateListSpecificity(
                            name is "nth-child" or "nth-last-child" ? ExtractNthOfSelector(argument) : argument,
                            isForgiving: name is "is" or "where" or "-webkit-any",
                            out var argumentNamesOne);
                        // No pseudo-class takes a pseudo-element. `p:not(::before)` is as invalid in the
                        // list of an :is() as `p::before` is, and is dropped with it.
                        namesPseudoElement |= argumentNamesOne;
                        var pseudoSpecificity = name switch
                        {
                            "where" => default,
                            "is" or "not" or "has" => ofArgument,
                            "nth-child" or "nth-last-child" or "host" or "host-context" =>
                                new CssSpecificity(0, 1, 0) + ofArgument,
                            _ => new CssSpecificity(0, 1, 0),
                        };
                        ids += pseudoSpecificity.Ids;
                        classes += pseudoSpecificity.Classes;
                        types += pseudoSpecificity.Types;
                    }
                    typeAllowed = false;
                    break;
                case '*':
                    index++;
                    typeAllowed = false;
                    break;
                case '|':
                    index++;
                    break;
                case '\\':
                    if (typeAllowed)
                        types++;
                    index = ConsumeEscape(compound, index);
                    typeAllowed = false;
                    break;
                default:
                    if (typeAllowed && IsNameStart(character))
                    {
                        types++;
                        index = ConsumeName(compound, index);
                        typeAllowed = false;
                    }
                    else
                    {
                        index++;
                    }
                    break;
            }
        }

        return new CssSpecificity(ids, classes, types);
    }

    /// <summary>
    /// Locates the compounds of one complex selector and the combinators between them, as offsets
    /// into <paramref name="selector"/>. Nothing is re-serialised, because a caller rewriting one
    /// compound needs the parts it leaves alone to come through character for character.
    /// </summary>
    /// <remarks>
    /// A combinator missing a compound on one side — a leading <c>&gt;</c>, as a relative selector
    /// has, or a trailing one in malformed text — is dropped, so the combinator count is always one
    /// less than the compound count. A comment does not separate compounds, since it is not a token:
    /// <c>div/* */.a</c> is one compound whose offsets simply span the comment.
    /// </remarks>
    internal static CssSelectorStructure AnalyzeStructure(string selector)
    {
        var compounds = new List<CssCompoundSelector>();
        var combinators = new List<CssCombinator>();
        var compoundStart = -1;
        CssCombinator? pending = null;
        var index = 0;

        while (index < selector.Length)
        {
            if (selector[index] == '/' && index + 1 < selector.Length && selector[index + 1] == '*')
            {
                var commentEnd = selector.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = commentEnd < 0 ? selector.Length : commentEnd + 2;
                continue;
            }

            var combinator = CombinatorAt(selector, index, out var width);
            if (combinator is { } separator)
            {
                if (compoundStart >= 0)
                {
                    compounds.Add(DescribeCompound(selector, compoundStart, index));
                    compoundStart = -1;
                }

                // An explicit combinator outranks the white space around it, which is why the
                // descendant answer only fills a gap that nothing else has claimed.
                pending = separator == CssCombinator.Descendant ? pending ?? separator : separator;
                index += width;
                continue;
            }

            if (compoundStart < 0)
            {
                compoundStart = index;
                if (compounds.Count > 0)
                    combinators.Add(pending ?? CssCombinator.Descendant);
                pending = null;
            }

            index = SkipCompoundUnit(selector, index);
        }

        if (compoundStart >= 0)
            compounds.Add(DescribeCompound(selector, compoundStart, selector.Length));

        return new CssSelectorStructure(compounds.AsReadOnly(), combinators.AsReadOnly());
    }

    private static CssCombinator? CombinatorAt(string selector, int index, out int width)
    {
        width = 1;
        var character = selector[index];
        if (char.IsWhiteSpace(character))
            return CssCombinator.Descendant;

        switch (character)
        {
            case '>':
                return CssCombinator.Child;
            case '+':
                return CssCombinator.NextSibling;
            case '~':
                return CssCombinator.SubsequentSibling;
            // Doubled, this is the column combinator; alone it is the namespace separator and
            // belongs to the compound it sits in.
            case '|' when index + 1 < selector.Length && selector[index + 1] == '|':
                width = 2;
                return CssCombinator.Column;
            default:
                return null;
        }
    }

    private static CssCompoundSelector DescribeCompound(string selector, int start, int end) =>
        new(start, end - start, TypeSelectorEnd(selector, start, end), PseudoElementStart(selector, start, end));

    private static int TypeSelectorEnd(string selector, int start, int end)
    {
        var index = start;
        if (index < end && selector[index] == '*')
            index++;
        else if (index < end && StartsName(selector[index]))
            index = Math.Min(ConsumeName(selector, index), end);
        else if (index >= end || selector[index] != '|')
            return start;

        // `ns|type`, `*|type` and `|type` are all one type selector. The `=` test keeps an
        // attribute operator out of it, which a compound cannot really lead with but costs a char.
        if (index < end && selector[index] == '|' && (index + 1 >= end || selector[index + 1] != '='))
        {
            index++;
            if (index < end && selector[index] == '*')
                index++;
            else if (index < end && StartsName(selector[index]))
                index = Math.Min(ConsumeName(selector, index), end);
        }

        return index;
    }

    private static int PseudoElementStart(string selector, int start, int end)
    {
        var index = start;
        while (index < end)
        {
            if (selector[index] == ':' && index + 1 < end && selector[index + 1] == ':')
                return index;
            index = SkipCompoundUnit(selector, index);
        }
        return -1;
    }

    /// <summary>
    /// Advances past one unit of a compound. A string, a bracketed or parenthesised group and an
    /// escape are each skipped whole, which is what keeps the <c>~</c> of <c>[a~="b"]</c>, the
    /// <c>+</c> of <c>:nth-child(2n+1)</c> and the space of <c>.a\ b</c> from reading as
    /// combinators.
    /// </summary>
    private static int SkipCompoundUnit(string selector, int index) => selector[index] switch
    {
        '"' or '\'' => SkipString(selector, index),
        '[' => SkipBracketed(selector, index, '[', ']'),
        '(' => SkipBracketed(selector, index, '(', ')'),
        '\\' => ConsumeEscape(selector, index),
        _ => index + 1,
    };

    private static int SkipBracketed(string selector, int index, char open, char close)
    {
        // An unterminated group runs to the end of the selector, which is what FindMatching's -1
        // says has happened.
        var closeIndex = CssSyntax.FindMatching(selector, index, open, close);
        return closeIndex < 0 ? selector.Length : closeIndex + 1;
    }

    private static int SkipString(ReadOnlySpan<char> selector, int index)
    {
        var quote = selector[index];
        for (var i = index + 1; i < selector.Length; i++)
        {
            if (selector[i] == '\\')
                i++;
            else if (selector[i] == quote)
                return i + 1;
        }
        return selector.Length;
    }

    private static bool ReadCompound(ReadOnlySpan<char> selector, ref int position, out Range compound)
    {
        var start = position;
        var bracketDepth = 0;
        var parenthesisDepth = 0;
        char quote = '\0';
        for (var index = position; index < selector.Length; index++)
        {
            var character = selector[index];
            if (quote != '\0')
            {
                if (character == '\\')
                    index++;
                else if (character == quote)
                    quote = '\0';
                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }
            // An escape is copied whole: the space of `#q\ r` is part of the id, not a combinator.
            if (CssSyntax.IsValidEscape(selector, index))
            {
                index = CssSyntax.ConsumeEscape(selector, index) - 1;
                continue;
            }
            if (character == '[') bracketDepth++;
            else if (character == ']') bracketDepth--;
            else if (character == '(') parenthesisDepth++;
            else if (character == ')') parenthesisDepth--;
            else if (bracketDepth == 0 && parenthesisDepth == 0 &&
                     (char.IsWhiteSpace(character) || character is '>' or '+' or '~'))
            {
                if (index > start)
                {
                    compound = start..index;
                    position = index + 1;
                    return true;
                }
                start = index + 1;
            }
        }

        compound = start..selector.Length;
        position = selector.Length;
        return start < selector.Length;
    }

    private static ReadOnlySpan<char> ExtractNthOfSelector(ReadOnlySpan<char> argument)
    {
        var of = FindNthOf(argument);
        return of < 0 ? default : argument[(of + 2)..].Trim();
    }

    /// <summary>
    /// The index of the <c>of</c> in <paramref name="argument"/>, that of an <c>:nth-child()</c> or an
    /// <c>:nth-last-child()</c> such as <c>2n+1 of .item</c>, or <c>-1</c> if it has none. The selectors start two
    /// characters further on.
    /// </summary>
    /// <remarks>
    /// It is a word, with any white space in front of it, line breaks included. None has to follow where the
    /// selectors start with what is no part of a name, as in <c>1 of.item</c>.
    /// </remarks>
    public static int FindNthOf(ReadOnlySpan<char> argument)
    {
        var depth = 0;
        for (var index = 1; index < argument.Length - 2; index++)
        {
            if (argument[index] is '(' or '[') depth++;
            else if (argument[index] is ')' or ']') depth--;
            else if (depth == 0 && CssSyntax.IsWhitespace(argument[index - 1]) &&
                     argument.Slice(index, 2).Equals("of", StringComparison.OrdinalIgnoreCase) &&
                     !CssSyntax.IsNameCharacter(argument[index + 2]) && argument[index + 2] != '\\')
            {
                return index;
            }
        }
        return -1;
    }

    /// <summary>Index just past the name at <paramref name="index"/>, or <paramref name="index"/> when there is none.</summary>
    internal static int ConsumeName(ReadOnlySpan<char> text, int index)
    {
        while (index < text.Length)
        {
            if (text[index] == '\\')
            {
                index = ConsumeEscape(text, index);
                continue;
            }
            if (!CssSyntax.IsNameCharacter(text[index]))
                break;
            index++;
        }
        return index;
    }

    private static int ConsumeEscape(ReadOnlySpan<char> text, int index) => CssSyntax.ConsumeEscape(text, index);

    /// <summary>
    /// The <em>key</em> of a complex selector: a simple selector its subject element must carry
    /// for the selector to have any chance of matching. This is what lets a cascade bucket rules
    /// by their rightmost simple selector and test only the handful an element could match,
    /// instead of every rule of every sheet (multithreading roadmap item #11).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The key comes from the <em>rightmost</em> compound, because that is the compound the
    /// subject element itself has to satisfy — everything to its left constrains ancestors and
    /// siblings. <c>#main .row > td.cell:hover</c> keys on class <c>cell</c>: an element without
    /// that class cannot match, whatever its ancestry.
    /// </para>
    /// <para>
    /// <b>The contract is one-sided and that is the whole safety argument.</b> A key is a
    /// <em>necessary</em> condition, never a sufficient one — a keyed rule is a candidate that
    /// still goes through the full matcher. So the only way this can be wrong is by returning a
    /// key an element lacks for a selector that would have matched it, and every case that is not
    /// certainly narrower resolves to <see cref="CssSelectorKeyKind.Universal"/>: a bare
    /// <c>:not(…)</c>, an <c>:is(…)</c> with several selectors, an attribute-only compound, a
    /// namespaced type, an escaped identifier, or anything this scanner does not recognise. Losing
    /// selectivity costs time; losing a rule loses the page.
    /// </para>
    /// <para>
    /// Within one compound an id beats a class beats a type, which is simply the order of how
    /// much each one narrows the candidate set.
    /// </para>
    /// </remarks>
    public static CssSelectorKey GetKey(string? selector)
    {
        while (!string.IsNullOrWhiteSpace(selector))
        {
            var position = 0;
            if (!ReadCompound(selector, ref position, out var rightmost))
                break;
            while (ReadCompound(selector, ref position, out var compound))
                rightmost = compound;

            var key = KeyOfCompound(selector[rightmost], out selector);
            if (key != CssSelectorKey.Universal)
                return key;
        }

        return CssSelectorKey.Universal;
    }

    /// <param name="onlyBranch">
    /// The selector of an <c>:is()</c> or <c>:where()</c> in <paramref name="compound"/> that has no other. What
    /// matches the compound matches that as well, so its key will do for a compound without one of its own. And
    /// always that in a <c>::slotted()</c>, which the compound is for.
    /// </param>
    private static CssSelectorKey KeyOfCompound(string compound, out string? onlyBranch)
    {
        onlyBranch = null;

        // An escaped identifier would have to be unescaped to compare against a DOM value, and a
        // namespaced type (`svg|rect`) is not the plain tag name a bucket is keyed on. Both are
        // rare; neither is worth a subtle bug.
        if (compound.IndexOf('\\') >= 0 || compound.IndexOf('|') >= 0)
            return CssSelectorKey.Universal;

        string? id = null;
        string? className = null;
        string? tag = null;
        string? branch = null;
        var index = 0;

        if (index < compound.Length && IsNameStart(compound[index]))
        {
            var end = ConsumeName(compound, index);
            tag = compound[index..end];
            index = end;
        }
        else if (index < compound.Length && compound[index] == '*')
        {
            index++;
        }

        while (index < compound.Length)
        {
            switch (compound[index])
            {
                case '#':
                {
                    var end = ConsumeName(compound, index + 1);
                    if (end == index + 1)
                        return CssSelectorKey.Universal;
                    id ??= compound[(index + 1)..end];
                    index = end;
                    break;
                }

                case '.':
                {
                    var end = ConsumeName(compound, index + 1);
                    if (end == index + 1)
                        return CssSelectorKey.Universal;
                    className ??= compound[(index + 1)..end];
                    index = end;
                    break;
                }

                case '[':
                {
                    // An attribute filter narrows nothing this index can key on, but it also does
                    // not widen the compound — skip it and keep whatever id/class/type it sits on.
                    var end = SkipBalanced(compound, index, '[', ']');
                    if (end <= index)
                        return CssSelectorKey.Universal;
                    index = end;
                    break;
                }

                case ':':
                {
                    // Same for a pseudo-class or pseudo-element: `td.cell:hover` and
                    // `div::before` still require the td/div they are attached to. A functional
                    // pseudo's argument is skipped wholesale — a key from inside `:not(...)` would
                    // be exactly backwards, and one from inside `:is(...)` holds only if every
                    // branch agrees. That is only decided where there is a single one, as in the
                    // `.dark :is(.nav .item)` that the parser makes of a nested `.dark &`.
                    index++;
                    var isElement = index < compound.Length && compound[index] == ':';
                    if (isElement)
                        index++;

                    var end = ConsumeName(compound, index);
                    if (end == index)
                        return CssSelectorKey.Universal;
                    var name = compound[index..end].ToLowerInvariant();
                    index = end;

                    if (index < compound.Length && compound[index] == '(')
                    {
                        var close = SkipBalanced(compound, index, '(', ')');
                        if (close <= index)
                            return CssSelectorKey.Universal;
                        var argument = compound[(index + 1)..(close - 1)];
                        switch (name)
                        {
                            // `slot.wide::slotted(p)` is for a p. What stands before it is about the slot
                            // the p is in, and so is no key for it.
                            case "slotted" when isElement:
                                onlyBranch = OnlySelectorOf(argument);
                                return CssSelectorKey.Universal;

                            // And `x-tabs::part(label)` for something inside of the tabs, whatever it is.
                            case "part" when isElement:
                                return CssSelectorKey.Universal;

                            case "is" or "where":
                                branch = OnlySelectorOf(argument) ?? branch;
                                break;
                        }

                        index = close;
                    }

                    break;
                }

                default:
                    // Something this scanner does not model; assume it could match anything.
                    return CssSelectorKey.Universal;
            }
        }

        if (id is not null)
            return new CssSelectorKey(CssSelectorKeyKind.Id, id);
        if (className is not null)
            return new CssSelectorKey(CssSelectorKeyKind.Class, className);
        if (tag is not null)
            return new CssSelectorKey(CssSelectorKeyKind.Type, tag);

        // Only here, where all of the compound has been read.
        onlyBranch = branch;
        return CssSelectorKey.Universal;

        static string? OnlySelectorOf(string selectorList) =>
            !selectorList.Contains(',') || CssSyntax.FindTopLevelSeparator(selectorList, ',') < 0 ? selectorList : null;
    }

    /// <summary>Index just past the <paramref name="close"/> matching the <paramref name="open"/>
    /// at <paramref name="index"/>, or <paramref name="index"/> when it is unbalanced.</summary>
    private static int SkipBalanced(string text, int index, char open, char close)
    {
        var depth = 0;
        char quote = '\0';
        for (var i = index; i < text.Length; i++)
        {
            var character = text[i];
            if (quote != '\0')
            {
                if (character == '\\')
                    i++;
                else if (character == quote)
                    quote = '\0';
                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }

            if (character == open)
            {
                depth++;
            }
            else if (character == close)
            {
                depth--;
                if (depth == 0)
                    return i + 1;
            }
        }

        return index;
    }

    private static bool IsNameStart(char character) => CssSyntax.IsNameStart(character) || character == '-';

    private static bool StartsName(char character) => IsNameStart(character) || character == '\\';
}
