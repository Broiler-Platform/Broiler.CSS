using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

public sealed partial class CssSelectorMatcher(ICssSelectorStateProvider? stateProvider = null)
{
    private static readonly SearchValues<char> AsciiWhitespace = SearchValues.Create(" \t\n\r\f");
    private static readonly Regex AttributePattern = AttributeRegex();

    // Set by any step that answers from leniency rather than from knowledge, and read by TryMatch
    // alone. Thread-static because one matcher serves every thread the style engine styles on, and
    // a match runs to completion on the thread that started it.
    [ThreadStatic]
    private static bool _answeredLeniently;

    /// <summary>
    /// Whether <paramref name="element"/> genuinely matches <paramref name="selector"/>, for a
    /// caller that must not act on a guess. The answer lands in <paramref name="matches"/> and is
    /// meaningful only when this returns <see langword="true"/>; <see langword="false"/> means the
    /// selector leant on something this matcher does not model, so no answer is available.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Matches"/> is deliberately lenient: a pseudo-class the specs define but this
    /// matcher does not implement (<c>:defined</c>, and <c>:host</c> inside a shadow tree) and
    /// a vendor-prefixed one other than Mozilla's and Microsoft's match every element, and a
    /// <c>::</c> pseudo-element is stripped so its rule reaches the originating element. For the
    /// cascade that is the right trade — an over-applied declaration beats a dropped one — but it
    /// makes a <c>true</c> from those paths a guess rather than a fact. That distinction is
    /// invisible in a <see cref="bool"/>, which is what this method adds.
    /// </para>
    /// <para>
    /// Only leniency that actually decided the outcome counts. A selector is evaluated from the
    /// subject leftwards and a logical combinator stops at its first hit, so an answer this reports
    /// as knowable is one that no lenient step contributed to — <c>div:read-only &gt; p</c> against
    /// a <c>span</c> is a plain "no", because it never got as far as the pseudo-class. An unknown
    /// pseudo-class such as <c>:bogus</c> or <c>:-moz-focusring</c> is knowable too, and so is a
    /// pseudo-element inside <c>:not()</c> or <c>:has()</c>: either makes the selector invalid, and
    /// matching nothing is the answer the specs give, not a guess.
    /// </para>
    /// <para>
    /// <paramref name="selector"/> is one complex selector, as it is for <see cref="Matches"/>: a
    /// comma-separated list is not split here, and neither method reports one usefully. Split a
    /// rule's prelude — <c>CssSelectorParser.Parse</c> or <c>CssSyntax.SplitTopLevel</c> does it —
    /// and ask about each selector in turn.
    /// </para>
    /// <para>
    /// <paramref name="scope"/> is the scoping root, which <c>:scope</c> stands for wherever it is in the
    /// selector. Without one that is the root element (Selectors 4 §"the-scope-pseudo"). A <c>&amp;</c> stands
    /// for the same, as the parser leaves it only where there is no style rule around it.
    /// </para>
    /// </remarks>
    public bool TryMatch(DomElement element, string selector, out bool matches, DomElement? scope = null)
    {
        _answeredLeniently = false;
        matches = Matches(element, selector, scope);
        if (!_answeredLeniently)
            return true;

        matches = false;
        return false;
    }

    public bool Matches(DomElement element, string selector, DomElement? scope = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        return MatchesText(element, selector, new Context(scope));
    }

    /// <summary>What a selector is matched against, apart from the element.</summary>
    /// <param name="Scope">The scoping root, or null.</param>
    /// <param name="Tree">
    /// The root of the tree whose style sheet the selector is in, or null when it is in none, or in one that
    /// came without its tree.
    /// </param>
    internal readonly record struct Context(DomElement? Scope, DomNode? Tree = null)
    {
        /// <summary>
        /// Whether <c>:scope</c> stands for <paramref name="element"/>. Without a scoping root it stands for the
        /// root element, which is nothing that a sheet of a shadow tree can see. Chromium has it so too.
        /// </summary>
        public bool IsScope(DomElement element) =>
            Scope is null ? IsRoot(element) : ReferenceEquals(element, Scope);

        /// <summary>Whether <paramref name="element"/> is the host of <see cref="Tree"/>, which that tree sees in its own way.</summary>
        public bool IsHost(DomElement element) => Tree is DomShadowRoot tree && ReferenceEquals(element, tree.Host);

        /// <summary>
        /// The next element up from <paramref name="element"/>. For a sheet of a shadow tree that is the host,
        /// from the top of the tree, and nothing from there.
        /// </summary>
        public DomElement? ParentOf(DomElement element) =>
            Tree is not DomShadowRoot tree ? element.ParentElement
            : IsHost(element) ? null
            : element.ParentElement ?? (ReferenceEquals(element.ParentNode, tree) ? tree.Host : null);
    }

    private bool MatchesText(DomElement element, string selector, Context context) =>
        !string.IsNullOrWhiteSpace(selector) &&
        MatchesParts(element, SplitParts(CssSyntax.TrimPreservingEscapes(selector)), context);

    private bool MatchesParts(DomElement element, SelectorPart[] parts, Context context) =>
        parts.Length > 0 && MatchesCompound(element, parts[^1], context) &&
        (parts.Length == 1 || MatchBackwards(parts, parts.Length - 2, element, context));

    private bool MatchBackwards(SelectorPart[] parts, int index, DomElement current, Context context)
    {
        if (index < 0)
            return true;
        // Nothing is above or beside the host of the tree the selector is in: `section :host` matches nothing.
        if (context.IsHost(current))
            return false;

        var compound = parts[index];
        switch (parts[index + 1].Combinator)
        {
            case ' ':
                for (var ancestor = context.ParentOf(current); ancestor is not null; ancestor = context.ParentOf(ancestor))
                {
                    if (MatchesCompound(ancestor, compound, context) &&
                        MatchBackwards(parts, index - 1, ancestor, context))
                        return true;
                }
                return false;
            case '>':
                var parent = context.ParentOf(current);
                return parent is not null &&
                    MatchesCompound(parent, compound, context) &&
                    MatchBackwards(parts, index - 1, parent, context);
            case '+':
                var previous = current.PreviousElementSibling;
                return previous is not null &&
                    MatchesCompound(previous, compound, context) &&
                    MatchBackwards(parts, index - 1, previous, context);
            case '~':
                foreach (var sibling in SiblingsBefore(current, fromEnd: false))
                {
                    if (MatchesCompound(sibling, compound, context) &&
                        MatchBackwards(parts, index - 1, sibling, context))
                        return true;
                }
                return false;
            default:
                return false;
        }
    }

    private bool MatchesCompound(DomElement element, SelectorPart part, Context context)
    {
        if (context.IsHost(element))
            return MatchesHost(element, part, context);

        var compound = part.Parsed;
        // An invalid selector matches nothing, which is the specs' answer and not a lenient one.
        if (compound.IsInvalid)
            return false;

        // Stripping a pseudo-element is what lets `div::before { … }` reach the div at all, and it is
        // also the point at which this stops being able to say whether the element itself was selected.
        if (compound.StripsPseudoElement)
            _answeredLeniently = true;

        if (compound.Type is { } type && !AsciiEquals(element.LocalName, type))
            return false;
        // An element has one id, so two different ones match nothing.
        foreach (var id in compound.Ids)
        {
            if (!string.Equals(element.Id, id, StringComparison.Ordinal))
                return false;
        }

        if (compound.Classes.Length > 0 && !HasClasses(element.ClassName, compound.Classes))
            return false;

        foreach (var filter in compound.Attributes)
        {
            if (!MatchesAttribute(element, filter))
                return false;
        }

        // The pseudo-classes come last because they cost the most: some look at every sibling or every
        // descendant, or ask the host. They are also the ones this may have to guess at, and a compound
        // that fails on its type or a class is a plain "no".
        if (!MatchesPseudoClasses(element, compound.PseudoClasses, context))
            return false;

        // Whatever the scan skipped only matters now that everything it did read has matched.
        if (compound.ScannedLeniently)
            _answeredLeniently = true;

        return true;
    }

    /// <summary>A compound selector read into what an element is tested against.</summary>
    /// <param name="IsInvalid">
    /// Whether one of its pseudo-classes makes it invalid (<see cref="MakesSelectorInvalid"/>), or a type selector
    /// behind a <c>&amp;</c>.
    /// </param>
    /// <param name="StripsPseudoElement">Whether a <c>::</c> pseudo-element was cut off the end.</param>
    /// <param name="PseudoClasses">Its pseudo-classes in order, each name in lower case and its argument trimmed.</param>
    /// <param name="Type">The type selector, unescaped, or null for none or <c>*</c>.</param>
    /// <param name="Ids">The id selectors, unescaped.</param>
    /// <param name="Classes">The class selectors, unescaped.</param>
    /// <param name="Attributes">The attribute selectors outside any pseudo-class.</param>
    /// <param name="ScannedLeniently">Whether the scan skipped something it does not model.</param>
    private sealed record ParsedCompound(
        bool IsInvalid,
        bool StripsPseudoElement,
        PseudoClass[] PseudoClasses,
        string? Type,
        string[] Ids,
        string[] Classes,
        AttributeFilter[] Attributes,
        bool ScannedLeniently);

    /// <param name="Nth">Its argument read as <c>An+B [of S]</c>, for an <c>:nth-*()</c> with a valid one.</param>
    private readonly record struct PseudoClass(string Name, string? Argument, NthArgument? Nth)
    {
        public ParsedSelectorList? ParsedArguments { get; } =
            Argument is not null && Name is ("is" or "where" or "not" or "has" or "-webkit-any")
                ? new ParsedSelectorList(Argument, relative: Name == "has")
                : null;
    }

    /// <summary>An <c>An+B</c>, and the selector list that may follow it: <c>An+B of S</c>.</summary>
    private sealed class NthArgument(int a, int b, string? selector)
    {
        public ParsedSelectorList? Of { get; } = selector is null ? null : new ParsedSelectorList(selector, relative: false);

        /// <summary>Whether <paramref name="position"/> is <c>An+B</c> for some <c>n</c> from 0 up.</summary>
        public bool Includes(int position)
        {
            // In 64 bits: an author's -n-2147483647 overflows in 32.
            var offset = (long)position - b;
            return a == 0 ? offset == 0 : offset % a == 0 && offset / a >= 0;
        }
    }

    // What a compound says is a function of its text alone. The cascade tests the same compounds
    // against every element, and reading one again for each -- its pseudo-classes, its attribute
    // selectors through a regular expression, the element's classes into a set -- was most of what
    // matching cost. Bounded like the selector splits.
    private static readonly BoundedCache<string, ParsedCompound> CompoundCache = new(limit: 8192);

    private static ParsedCompound ParseCompound(string source)
    {
        if (CompoundCache.TryGetValue(source, out var cached))
            return cached;

        var parsed = ParseCompoundUncached(source);
        CompoundCache.Add(source, parsed);
        return parsed;
    }

    private static ParsedCompound ParseCompoundUncached(string source)
    {
        var compound = StripPseudoElement(source);
        var stripsPseudoElement = compound.Length != source.Length;

        // Pseudo-classes come out BEFORE attributes. A functional pseudo's argument can itself
        // contain an attribute selector (e.g. the `[open]` in `:not([open])`); ExtractPseudos is
        // bracket-aware and takes such a pseudo whole, and the recursive matcher evaluates the
        // nested `[open]`. Stripping attributes first would instead hoist the nested `[open]` into a
        // top-level *positive* filter and leave an empty `:not()`, inverting `:not([attr])` so it
        // matched elements that HAVE the attribute — which, for the UA
        // `dialog:not([open]){display:none}` rule, hid OPEN dialogs.
        var pseudos = ExtractPseudos(compound);
        var pseudoClasses = new PseudoClass[pseudos.Count];
        for (var index = 0; index < pseudos.Count; index++)
        {
            var name = pseudos[index].Name.ToLowerInvariant();
            var argument = pseudos[index].Argument is { } text ? CssSyntax.TrimPreservingEscapes(text) : null;
            if (argument is not null && TakesForgivingList(name))
                argument = DropInvalidArguments(argument);
            var nth = argument is not null && name.StartsWith("nth-", StringComparison.Ordinal) ? ParseNth(argument) : null;
            pseudoClasses[index] = new PseudoClass(name, argument, nth);
        }
        if (pseudos.Count > 0)
            compound = RemovePseudos(compound, pseudos);

        var attributes = new List<AttributeFilter>();
        // The attribute regex only ever matches when a '[' is present. It runs on the pseudo-free
        // compound, so only top-level `[...]` remain.
        if (compound.IndexOf('[') >= 0)
        {
            compound = AttributePattern.Replace(compound, match =>
            {
                // The `\[` of `.w-\[10px\]` is part of the class and stays where it is.
                if (match.Groups["escape"].Success)
                    return match.Value;

                var name = match.Groups["name"].Value;
                attributes.Add(new AttributeFilter(
                    Unescape(name),
                    match.Groups["op"].Success ? match.Groups["op"].Value : null,
                    match.Groups["value"].Success
                        ? AttributeValue(match.Groups["value"].Value)
                        : null,
                    match.Groups["flag"].Success
                        ? char.ToLowerInvariant(match.Groups["flag"].Value[0]) == 'i'
                        : null,
                    name.Contains('\\')));
                return string.Empty;
            });
        }

        string? type = null;
        var ids = new List<string>();
        var classes = new List<string>();
        var scannedLeniently = false;
        var isInvalid = pseudos.Exists(pseudo => MakesSelectorInvalid(pseudo, depth: 0));
        var hasNestingSelector = false;
        for (var index = 0; index < compound.Length;)
        {
            switch (compound[index])
            {
                case '#':
                    ids.Add(Unescape(ReadName(compound, ref index)));
                    break;
                case '.':
                    classes.Add(Unescape(ReadName(compound, ref index)));
                    break;
                // The parser leaves one only where there is no style rule around it. There it is another :scope
                // (CSS Nesting 1 §"nest-selector"). No type selector may come behind it: `&-primary` makes a class
                // name in Sass, and is invalid in CSS.
                case '&':
                    hasNestingSelector = true;
                    index++;
                    break;
                case '*':
                    isInvalid |= hasNestingSelector;
                    index++;
                    break;
                default:
                    if (IsNameStart(compound[index]) || CssSyntax.IsValidEscape(compound, index))
                    {
                        isInvalid |= hasNestingSelector;
                        var start = index;
                        index = ConsumeName(compound, index);
                        var candidate = compound[start..index];
                        var pipe = candidate.LastIndexOf('|');
                        type = pipe >= 0 ? candidate[(pipe + 1)..] : candidate;
                    }
                    else
                    {
                        // Nothing this scanner models: a leading namespace separator, the `||`
                        // column combinator that SplitParts leaves as its own compound, the
                        // remains of an attribute selector the pattern did not recognise.
                        // Skipping it is lenient in the same way an unmodelled pseudo-class is,
                        // and is recorded the same way.
                        scannedLeniently = true;
                        index++;
                    }
                    break;
            }
        }

        return new ParsedCompound(
            isInvalid,
            stripsPseudoElement,
            hasNestingSelector ? [.. pseudoClasses, new PseudoClass("scope", null, null)] : pseudoClasses,
            type is not null && type != "*" ? Unescape(type) : null,
            [.. ids],
            [.. classes],
            [.. attributes],
            scannedLeniently);
    }

    /// <summary>
    /// Whether <paramref name="pseudo"/> makes the selector it is in invalid, so that nothing matches it. An
    /// unknown name does, or one of Mozilla's or Microsoft's, also in the argument of another:
    /// <c>:not(:bogus)</c> is as invalid as <c>:bogus</c>. No pseudo-class takes a pseudo-element, modeled
    /// here or not. <c>:not()</c>, <c>:has()</c> and the <c>of S</c> of <c>:nth-child()</c> take a list that
    /// has to be valid as a whole (Selectors 4 §4.3, §4.5), which one with an empty entry is not, and
    /// <c>:not()</c> and <c>:has()</c> need a selector in it.
    /// </summary>
    /// <remarks>
    /// <c>:is()</c> and <c>:where()</c> never do: their list is forgiving, so
    /// <see cref="DropInvalidArguments"/> leaves out what is not valid there. A <c>:not()</c> around them
    /// shows the difference: <c>:not(:is(::before))</c> matches every element and
    /// <c>:not(:not(::before))</c> none.
    /// </remarks>
    private static bool MakesSelectorInvalid(Pseudo pseudo, int depth)
    {
        var name = pseudo.Name.ToLowerInvariant();
        if (ClassifyPseudoClass(name) is CssSelectorGapKind.Invalid)
            return true;
        if (pseudo.Argument is not { } argument || TakesForgivingList(name))
            return false;

        if (PseudoElementStart(argument) >= 0)
            return true;

        if (name is "host" or "host-context")
            return !IsCompoundSelector(argument, depth);

        var isEmpty = true;
        foreach (var selector in SelectorArguments(name, argument))
        {
            isEmpty = false;
            if (selector.All(CssSyntax.IsWhitespace) || !IsValidArgument(selector, depth))
                return true;
        }

        return isEmpty && name is ("not" or "has");
    }

    // How deep a question about a whole selector goes into its arguments.
    private const int MaxFollowedDepth = 32;

    /// <summary>
    /// Whether <paramref name="selector"/> is valid in the argument of a pseudo-class, or in the prelude of an
    /// <c>@scope</c>: it names no pseudo-element, in either spelling, and nothing in it is invalid.
    /// </summary>
    /// <remarks>
    /// As in <see cref="DescribeGaps(string?)"/>, a page's selectors do not nest deeply and a hostile one is
    /// cut off: followed all the way down, it would overflow the stack.
    /// </remarks>
    internal static bool IsValidArgument(string selector, int depth) =>
        PseudoElementStart(selector) < 0 &&
        (depth >= MaxFollowedDepth || !SplitParts(selector).Any(part =>
            ExtractPseudos(part.Compound).Exists(pseudo => MakesSelectorInvalid(pseudo, depth + 1))));

    /// <summary>
    /// Whether one of the selectors in <paramref name="list"/>, that of a style rule as it is written, is valid as
    /// far as this matcher can tell: no pseudo-class makes it invalid, and it has no <c>&amp;-primary</c>.
    /// </summary>
    /// <remarks>
    /// Pseudo-elements are not judged. Which ones browsers know is not known here, nor what may follow each. So
    /// <c>a::-moz-focus-inner</c> and <c>a::before:hover</c> count as valid, and in Chromium they are not.
    /// </remarks>
    internal static bool HasValidSelector(string list) => SplitList(list).Any(static selector =>
        !Array.Exists(SplitParts(selector), static part => part.Parsed.IsInvalid) &&
        // A compound is only read up to its pseudo-element. The name of that has two colons before it.
        !ExtractPseudos(selector).Exists(pseudo =>
            (pseudo.Start == 0 || selector[pseudo.Start - 1] != ':') && MakesSelectorInvalid(pseudo, depth: 0)));

    /// <summary>
    /// Whether <paramref name="argument"/> is one compound selector and valid as an argument, which is what
    /// <c>:host()</c>, <c>:host-context()</c> and <c>::slotted()</c> take: no list and no combinator.
    /// </summary>
    private static bool IsCompoundSelector(string argument, int depth) =>
        SplitList(argument, keepsBlank: true).Take(2).Count() == 1 &&
        SplitParts(CssSyntax.TrimPreservingEscapes(argument)) is [{ Combinator: '\0' }] &&
        IsValidArgument(argument, depth);

    /// <summary>
    /// Reads the <c>::slotted()</c> at <paramref name="start"/> of <paramref name="selector"/>, where its first
    /// pseudo-element is: the compound selector in it, and the offset behind it. Answers no for any other
    /// pseudo-element, and for one whose argument is not valid.
    /// </summary>
    internal static bool TryReadSlotted(string selector, int start, out string argument, out int end) =>
        TryReadFunction(selector, start, "slotted", out argument, out end) && IsCompoundSelector(argument, depth: 0);

    /// <summary>
    /// Reads the <c>::part()</c> at <paramref name="start"/> of <paramref name="selector"/>, as
    /// <see cref="TryReadSlotted"/> reads a <c>::slotted()</c>: the names in it, one or more identifiers, and
    /// the offset behind it.
    /// </summary>
    internal static bool TryReadPart(string selector, int start, out string[] names, out int end)
    {
        names = [];
        if (!TryReadFunction(selector, start, "part", out var argument, out end))
            return false;

        // Not split at the spaces: one can be the end of an escape, as in `\31 a`.
        var found = new List<string>();
        for (var index = 0; index < argument.Length;)
        {
            var nameEnd = ScanIdentifier(argument, index);
            if (nameEnd == index)
                return false;

            found.Add(Unescape(argument[index..nameEnd]));
            for (index = nameEnd; index < argument.Length && CssSyntax.IsWhitespace(argument[index]);)
                index++;
        }

        names = [.. found];
        return names.Length > 0;
    }

    /// <summary>
    /// The end of the identifier at <paramref name="start"/> of <paramref name="text"/>, or
    /// <paramref name="start"/> when none is there: <c>1a</c> and <c>-1a</c> are none (CSS Syntax 3 §4.3.9).
    /// </summary>
    private static int ScanIdentifier(string text, int start)
    {
        var first = text[start] == '-' ? start + 1 : start;
        if (first >= text.Length ||
            !(CssSyntax.IsNameStart(text[first]) || CssSyntax.IsValidEscape(text, first) || first > start && text[first] == '-'))
        {
            return start;
        }

        var end = first;
        while (end < text.Length)
        {
            if (CssSyntax.IsValidEscape(text, end)) end = CssSyntax.ConsumeEscape(text, end);
            else if (CssSyntax.IsNameCharacter(text[end])) end++;
            else break;
        }

        return end;
    }

    /// <summary>Whether <paramref name="selector"/> ends in a <c>::slotted()</c> or <c>::part()</c>, and so is for another element than the one before that.</summary>
    internal static bool IsForElementInside(string selector) =>
        PseudoElementStart(selector) is >= 0 and var start &&
        (TryReadSlotted(selector, start, out _, out _) || TryReadPart(selector, start, out _, out _));

    private static bool TryReadFunction(string selector, int start, string name, out string argument, out int end)
    {
        argument = string.Empty;
        end = start;
        if (start + 1 >= selector.Length || selector[start + 1] != ':')
            return false;

        var nameEnd = ScanPseudoName(selector, start + 2);
        if (nameEnd >= selector.Length || selector[nameEnd] != '(' ||
            !Unescape(selector[(start + 2)..nameEnd]).Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var close = FindMatching(selector, nameEnd, '(', ')');
        if (close < 0)
            return false;

        argument = CssSyntax.TrimPreservingEscapes(selector[(nameEnd + 1)..close]);
        end = close + 1;
        return true;
    }

    /// <summary>
    /// Whether <paramref name="selector"/> is one compound of pseudo-classes that ask for the state an element
    /// is in, and not for what it is or where: all that may stand behind a <c>::part()</c>, as a component
    /// shows no more of itself (CSS Shadow Parts 1 §3).
    /// </summary>
    internal static bool AsksOnlyForState(string selector, int depth = 0) =>
        SplitParts(CssSyntax.TrimPreservingEscapes(selector)) is [{ Combinator: '\0' } part] &&
        part.Parsed is
        {
            IsInvalid: false, StripsPseudoElement: false, ScannedLeniently: false,
            Type: null, Ids.Length: 0, Classes.Length: 0, Attributes.Length: 0,
        } &&
        !part.Compound.StartsWith('*') &&
        Array.TrueForAll(part.Parsed.PseudoClasses, pseudo => pseudo.Name switch
        {
            "is" or "where" or "not" or "-webkit-any" => pseudo.Argument is not null && depth < MaxFollowedDepth &&
                SplitList(pseudo.Argument).All(argument => AsksOnlyForState(argument, depth + 1)),
            "root" or "scope" or "empty" or "has" or "host" or "host-context" => false,
            _ => !pseudo.Name.EndsWith("-child", StringComparison.Ordinal) && !pseudo.Name.EndsWith("-of-type", StringComparison.Ordinal),
        });

    /// <summary>
    /// The list <c>:is()</c> and <c>:where()</c> match against: <paramref name="list"/> without the
    /// selectors that are not valid in it (Selectors 4, "parse as a forgiving selector list").
    /// </summary>
    private static string DropInvalidArguments(string list)
    {
        var selectors = SplitList(list).ToList();
        return selectors.RemoveAll(selector => !IsValidArgument(selector, depth: 0)) > 0
            ? string.Join(", ", selectors)
            : list;
    }

    private static bool TakesForgivingList(string name) => name is "is" or "where" or "-webkit-any";

    /// <summary>Whether every one of <paramref name="classes"/> is a token of <paramref name="classAttribute"/>.</summary>
    private static bool HasClasses(string? classAttribute, string[] classes)
    {
        if (string.IsNullOrEmpty(classAttribute))
            return false;

        foreach (var cssClass in classes)
        {
            if (!HasToken(classAttribute, cssClass, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    /// <summary>Whether <paramref name="wanted"/> is one of the whitespace-separated tokens of <paramref name="text"/>.</summary>
    private static bool HasToken(string text, string wanted, StringComparison comparison)
    {
        var remaining = text.AsSpan();
        while (TryReadWhitespaceToken(ref remaining, out var token))
        {
            if (token.Equals(wanted, comparison))
                return true;
        }

        return false;
    }

    // Class selectors and ~= use CSS ASCII whitespace, including form feed.
    internal static bool TryReadWhitespaceToken(ref ReadOnlySpan<char> remaining, out ReadOnlySpan<char> token)
    {
        var start = remaining.IndexOfAnyExcept(AsciiWhitespace);
        if (start < 0)
        {
            token = default;
            return false;
        }

        remaining = remaining[start..];
        var end = remaining.IndexOfAny(AsciiWhitespace);
        token = end < 0 ? remaining : remaining[..end];
        remaining = end < 0 ? default : remaining[end..];
        return true;
    }

    /// <summary>
    /// Whether <paramref name="part"/>, in a style sheet of the shadow tree that <paramref name="host"/> hosts,
    /// matches the host.
    /// </summary>
    /// <remarks>
    /// From in there the host is featureless (CSS Scoping 1 §3.2.1): it has no name, class or attribute, and
    /// only <c>:host</c> and its kind say anything about it. So <c>:host(.wide)</c> matches it, and neither
    /// <c>.wide</c> nor <c>:host.wide</c> nor <c>*</c> does. In an <c>@scope</c> whose root it is,
    /// <c>:scope</c> does as well (CSS Cascade 6 §"scope-effects").
    /// </remarks>
    private bool MatchesHost(DomElement host, SelectorPart part, Context context) =>
        RelevanceToHost(part, depth: 0) == HostRelevance.About &&
        Array.TrueForAll(part.Parsed.PseudoClasses, pseudo => pseudo.Name switch
        {
            // The argument is about the host as the tree around it sees it.
            "host" => pseudo.Argument is null || MatchesText(host, pseudo.Argument, default),
            "host-context" => pseudo.Argument is not null && MatchesAround(host, pseudo.Argument),
            "scope" => context.IsScope(host),
            "has" => MatchesHas(host, pseudo.ParsedArguments!, context),
            "not" => !MatchesAny(host, pseudo.ParsedArguments!, context),
            _ => MatchesAny(host, pseudo.ParsedArguments!, context),
        });

    /// <summary>What a compound selector in a style sheet of a shadow tree has to do with the host of the tree.</summary>
    private enum HostRelevance
    {
        /// <summary>The host has no answer to it: <c>.wide</c>, and so <c>:not(.wide)</c> as well.</summary>
        None,

        /// <summary>
        /// The host has an answer, and is not meant: <c>:has(p)</c> is about the elements of the tree. That goes
        /// for an argument too, so <c>:host:not(:has(p))</c> matches whatever is in the tree, as in Chromium.
        /// </summary>
        Beside,

        /// <summary>
        /// It is about the host: <c>:host(.wide)</c>, <c>:not(:host(.wide))</c> or <c>:host:has(p)</c>. So is
        /// <c>:scope</c>, whatever that stands for: <c>:not(:scope)</c> matches a host that is not the scoping root.
        /// </summary>
        About,
    }

    /// <summary>
    /// What <paramref name="part"/> as a whole has to do with the host: it needs an answer to all of it, and one
    /// pseudo-class that is about it. Of the selectors in an argument one will do for either.
    /// </summary>
    private static HostRelevance RelevanceToHost(SelectorPart part, int depth)
    {
        if (part.Parsed is not
            {
                IsInvalid: false, StripsPseudoElement: false, ScannedLeniently: false,
                Type: null, Ids.Length: 0, Classes.Length: 0, Attributes.Length: 0,
            } || part.Compound.StartsWith('*'))
        {
            return HostRelevance.None;
        }

        var ofAll = HostRelevance.Beside;
        foreach (var pseudo in part.Parsed.PseudoClasses)
        {
            var relevance = pseudo switch
            {
                { Name: "host" or "host-context" or "scope" } => HostRelevance.About,
                { Name: "has", Argument: not null } => HostRelevance.Beside,
                { Name: "is" or "where" or "not" or "-webkit-any", ParsedArguments: { } list } when depth < MaxFollowedDepth =>
                    OfArguments(list),
                _ => HostRelevance.None,
            };
            if (relevance == HostRelevance.None)
                return HostRelevance.None;

            if (relevance == HostRelevance.About)
                ofAll = HostRelevance.About;
        }

        return ofAll;

        HostRelevance OfArguments(ParsedSelectorList arguments)
        {
            var result = HostRelevance.None;
            foreach (var parts in arguments.Parts)
            {
                if (parts is not [var only])
                    continue;

                var relevance = RelevanceToHost(only, depth + 1);
                if (relevance > result)
                    result = relevance;
            }
            return result;
        }
    }

    /// <summary>
    /// Whether <paramref name="selector"/> matches <paramref name="host"/> or an element around it, out through
    /// every shadow tree and through the slots on the way, as browsers go.
    /// </summary>
    private bool MatchesAround(DomElement host, string selector)
    {
        for (DomElement? element = host; element is not null; element = CssTreeContexts.ParentInFlatTree(element))
        {
            if (MatchesText(element, selector, default))
                return true;
        }

        return false;
    }

    private bool MatchesPseudoClasses(DomElement element, PseudoClass[] pseudos, Context context)
    {
        foreach (var pseudo in pseudos)
        {
            var argument = pseudo.Argument;
            var name = pseudo.Name;
            var matches = name switch
            {
                "first-child" => IsFirstChild(element),
                "last-child" => IsLastChild(element),
                "only-child" => IsFirstChild(element) && IsLastChild(element),
                "first-of-type" => IsFirstOfType(element, fromEnd: false),
                "last-of-type" => IsFirstOfType(element, fromEnd: true),
                "only-of-type" => IsFirstOfType(element, fromEnd: false) && IsFirstOfType(element, fromEnd: true),
                "nth-child" => MatchesNth(element, pseudo.Nth, fromEnd: false, ofType: false, context),
                "nth-last-child" => MatchesNth(element, pseudo.Nth, fromEnd: true, ofType: false, context),
                "nth-of-type" => MatchesNth(element, pseudo.Nth, fromEnd: false, ofType: true, context),
                "nth-last-of-type" => MatchesNth(element, pseudo.Nth, fromEnd: true, ofType: true, context),
                "empty" => IsEmpty(element),
                "root" => IsRoot(element),
                "scope" => context.IsScope(element),
                "not" => pseudo.ParsedArguments is not { } excluded || !MatchesAny(element, excluded, context),
                "is" or "where" => pseudo.ParsedArguments is { } choices && MatchesAny(element, choices, context),
                // The historical spellings of :is(). Only the -webkit- one is still accepted by a
                // browser, and it behaves exactly like :is(); :matches(), :any() and :-moz-any()
                // were removed, so they are invalid selectors whose rule is dropped and which match
                // nothing. All four used to fall through to the lenient default below and match
                // EVERY element — `:-webkit-any(h1) { color: red }` painted the whole page, and the
                // cascade goes through this same matcher, so it was a rendering bug and not only a
                // querySelector one. Measured against a browser.
                "-webkit-any" => pseudo.ParsedArguments is { } legacyChoices && MatchesAny(element, legacyChoices, context),
                "matches" or "any" or "-moz-any" => false,
                "has" => pseudo.ParsedArguments is { } relatives && MatchesHas(element, relatives, context),
                // For the host itself MatchesHost answers, in a sheet that came with its shadow tree. One that
                // came without may be that of a component, so for what is in a shadow tree this stays a guess.
                // On anything else it matches nothing, as in the sheet of a page. It used to match every
                // element there, and with Pico CSS, which has `:where(:root), :where(:host) { background-color:
                // … }`, each had the background of the page, and the variables of the root over its own.
                "host" or "host-context" =>
                    context.Tree is null && element.GetRootNode() is DomShadowRoot && MatchesUnmodeledPseudo(name),
                "lang" => argument is not null && MatchesLanguage(element, argument),
                "dir" => argument is not null && MatchesDirectionality(element, argument),
                "open" => IsNamed(element, "details", "dialog") && element.HasAttribute("open"),
                // HTML §4.16.3: an element that can be disabled and is "actually disabled" -- by its
                // own attribute, by a disabled fieldset it is in (outside that fieldset's first
                // legend), or, for an option, by a disabled optgroup parent. Only the element's own
                // attribute counted, so a control in a disabled fieldset styled as enabled.
                "enabled" => CanBeDisabled(element) && !IsActuallyDisabled(element),
                "disabled" => CanBeDisabled(element) && IsActuallyDisabled(element),
                // A checkbox drawn as neither is not :checked either, in Chromium, whatever its checkedness.
                "checked" => IsCheckable(element) && IsChecked(element) && !IsIndeterminateCheckbox(element),
                // Every element used to match this one and those below it, as a guess. Bootstrap fills a
                // checkbox that is :indeterminate, so each unticked one was solid blue with a dash in it.
                "indeterminate" => IsIndeterminate(element),
                "default" => IsDefault(element),
                // The two divide the HTML elements between them, and no other element matches either.
                "read-write" => IsReadWrite(element),
                "read-only" => IsHtmlElement(element) && !IsReadWrite(element),
                "in-range" => IsConstraintValidationCandidate(element) && RangeOf(element) == RangeState.Within,
                "out-of-range" => IsConstraintValidationCandidate(element) && RangeOf(element) == RangeState.Outside,
                // Nothing plays here, and a video or an audio element is paused until it does.
                "paused" => IsNamed(element, "audio", "video"),
                "muted" => IsNamed(element, "audio", "video") && element.HasAttribute("muted"),
                // HTML §4.10.16.3: the constraint-validation pseudo-classes match only elements
                // that take part in constraint validation at all — so an element barred from it
                // matches NEITHER :valid nor :invalid, which is why each arm tests the candidacy
                // predicate rather than negating the other.
                "valid" => IsConstraintValidationCandidate(element) && !HasConstraintViolation(element),
                "invalid" => IsConstraintValidationCandidate(element) && HasConstraintViolation(element),
                "required" => SupportsRequiredState(element) && IsRequiredControl(element),
                "optional" => SupportsRequiredState(element) && !IsRequiredControl(element),
                // SVG 1.1 §17.1 / SVG 2 §14.1: an SVG <a> is a link through `xlink:href` as well
                // as `href`, and the deprecated attribute still carries the link on its own — WPT
                // svg/linking/reftests/href-a-element-attr-change removes `href` at load and
                // asserts the element keeps its link status, so `a:link rect { fill: lime }` must
                // still match. Testing `href` alone repainted that rect red.
                //
                // In a visited link's visited style -- the second cascade the engine computes for a
                // visited link and what is inside it -- :link no longer matches that link.
                "link" => IsLink(element) && !(CssVisitedLinkMatching.Active && IsVisitedLink(element)),
                // Selectors 4 §7.1 pairs :link and :visited, but they are not synonyms —
                // :visited matches a link this user has been to, and it is the one selector a page
                // must never be able to read the user's history through. So it matches only in a
                // visited link's visited style, only where a renderer's provider says the link is
                // visited, and only colours come of it (CssStyleEngine.GetCascadedStyle); every
                // other answer -- querySelector, matches, getComputedStyle -- is as if the link were
                // not visited. Treating it as :link applied every visited style to every link,
                // which is not a subtle shading difference — the rule comes later in the sheet and
                // wins the cascade, so on www.mediawiki.org every link in the article rendered in
                // the visited purple (#6a60b0) where a browser shows the unvisited blue (#36c).
                "visited" => CssVisitedLinkMatching.Active && IsLink(element) && IsVisitedLink(element),
                // :any-link is the union of the two, and unlike :visited it is knowable: it
                // is any element that IS a hyperlink. It used to fall through to the lenient
                // default below and match every element, not just links, and so did its older
                // spelling.
                "any-link" or "-webkit-any-link" => IsLink(element),
                // The user-action pseudo-classes (Selectors 4 §9) match what the state
                // provider says the user is doing to the element: a page someone is using
                // has an element under the pointer, one pressed, one focused. Without a
                // provider it is what the document's markup carries (CssUserActionStateMarkup),
                // which in a still render is nothing, so a UA rule like
                // `:focus { outline: thin dotted invert }` applies to no element.
                "hover" => HasUserAction(element, CssUserActionState.Hover),
                "active" => HasUserAction(element, CssUserActionState.Active),
                "focus" => HasUserAction(element, CssUserActionState.Focus),
                "focus-visible" => HasUserAction(element, CssUserActionState.FocusVisible),
                "focus-within" => HasUserAction(element, CssUserActionState.FocusWithin),
                // The element the fragment of the document's URL names, as the provider or the
                // markup (CssElementStateMarkup) reports it. :target-within, which no browser
                // implements, matches nothing.
                "target" => HasElementState(element, CssElementState.Target),
                "target-within" => false,
                // A showing popover, and a dialog open as a modal one (or the fullscreen element): states
                // only a script or the user puts an element in, which the provider or the markup reports.
                // Both used to fall through to the lenient default and match every element, so a closed
                // popover was never `[popover]:not(:popover-open)` and every element was `:modal`.
                "popover-open" => HasElementState(element, CssElementState.PopoverOpen),
                "modal" => HasElementState(element, CssElementState.Modal),
                "fullscreen" or "-webkit-full-screen" => HasElementState(element, CssElementState.Fullscreen),
                // HTML §4.10.16.3: a control's validity, once the user has interacted with it --
                // committed a change to it, or tried to submit its form.
                "user-valid" => IsUserValidityCandidate(element)
                    && HasElementState(element, CssElementState.UserInteracted)
                    && !HasConstraintViolation(element),
                "user-invalid" => IsUserValidityCandidate(element)
                    && HasElementState(element, CssElementState.UserInteracted)
                    && HasConstraintViolation(element),
                // An empty field showing its placeholder.
                "placeholder-shown" => IsPlaceholderShown(element),
                // Nothing here fills a form in for the user, so nothing is autofilled. The older spelling
                // used to fall through to the lenient default and match every element, so Bootstrap's
                // `.form-control:-webkit-autofill ~ label` shrank the label of every empty field.
                "autofill" or "-webkit-autofill" => false,
                // A recognized-but-unmodeled pseudo-class (:defined) stays lenient — matching as it did
                // before — so this is a strict narrowing.
                // A genuinely UNKNOWN pseudo-class (e.g. :unknownpseudo) is an
                // invalid selector: per the Selectors spec the whole rule must be
                // ignored, so it must NOT match. Treating unknowns as match-all
                // (the old `_ => true`) made the standard WPT "invalid selector is
                // ignored" idiom — `:bogus { background: red }` — paint red on
                // every element (CSS2 cascade/at-import-010 and siblings).
                _ => MatchesUnmodeledPseudo(name),
            };
            if (!matches)
                return false;
        }

        return true;
    }

    /// <summary>
    /// The attributes whose values decide whether an element matches the pseudo-class
    /// <paramref name="name"/> (lower-case): every one the switch in <see cref="MatchesPseudoClasses"/>
    /// reads to answer for it, on the element or on another it looks at from there. Empty when no
    /// attribute has a part in the answer, and <see langword="null"/> when this does not know.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For <see cref="CascadeInvalidationSet"/>, which has to see that <c>:disabled</c> tests an
    /// attribute the selector never names. Where a state provider can answer instead of the markup, the
    /// markup's attribute is listed all the same.
    /// </para>
    /// <para>
    /// This mirrors that switch rather than driving it, as <see cref="ClassifyPseudoClass"/> does, so a
    /// name given an arm there has to be listed here too. Until it is, it is no longer classified as a
    /// guess and so is null, which costs a rebuild and not a stale page. <c>CascadeInvalidationSetTests</c>
    /// pins the mirror against the matcher's own answers, by writing each attribute and looking for the
    /// pseudo-classes whose answer that changes.
    /// </para>
    /// </remarks>
    internal static string[]? AttributesReadBy(string name) => name switch
    {
        "open" => ["open"],
        // On the element, a fieldset around it, or an option's optgroup.
        "enabled" or "disabled" => ["disabled"],
        "checked" => ["checked", "type", CssElementStateMarkup.AttributeName],
        // Of a radio button also whether another of its group is checked, and which are in it.
        "indeterminate" => ["checked", "type", "name", "form", "id", "value", CssElementStateMarkup.AttributeName],
        // Of a submit button also which others the form has in front of it.
        "default" => ["checked", "selected", "type", "form", "id", "command", "commandfor"],
        "read-only" or "read-write" => ["type", "readonly", "disabled", "contenteditable"],
        "in-range" or "out-of-range" => ["type", "min", "max", "value", "readonly", "disabled"],
        "muted" => ["muted"],
        "required" or "optional" => ["required", "type"],
        // What bars a control from validation, its constraints, and its value; for a form or a fieldset
        // those of the controls in it, and for a select its options'.
        "valid" or "invalid" or "user-valid" or "user-invalid" =>
        [
            "type", "disabled", "readonly", "required", "pattern", "min", "max", "minlength", "maxlength",
            "value", "checked", "selected", CssElementStateMarkup.AttributeName,
        ],
        "placeholder-shown" => ["placeholder", "type", "value"],
        "link" or "visited" or "any-link" or "-webkit-any-link" => ["href", "xlink:href"],
        "lang" => ["lang", "xml:lang"],
        // A text field with dir="auto" takes its direction from its value.
        "dir" => ["dir", "value"],
        "hover" or "active" or "focus" or "focus-visible" or "focus-within" => [CssUserActionStateMarkup.AttributeName],
        "target" or "popover-open" or "modal" or "fullscreen" or "-webkit-full-screen" => [CssElementStateMarkup.AttributeName],
        // An element's place in the tree, or the selectors in the argument, which are read for themselves.
        "first-child" or "last-child" or "only-child" or "first-of-type" or "last-of-type" or "only-of-type"
            or "nth-child" or "nth-last-child" or "nth-of-type" or "nth-last-of-type"
            or "empty" or "root" or "scope" or "not" or "is" or "where" or "-webkit-any" or "has" => [],
        // Every video and audio element, as nothing plays here.
        "paused" => [],
        // Never matches in either spelling, as nothing fills a form in; and the four that are pseudo-elements.
        "autofill" or "-webkit-autofill" or "before" or "after" or "first-line" or "first-letter" => [],
        // A guess matches every element and an invalid or unmodeled name none, whatever their attributes.
        _ when ClassifyPseudoClass(name)
            is CssSelectorGapKind.Guessed or CssSelectorGapKind.Invalid or CssSelectorGapKind.NotModeled => [],
        _ => null,
    };

    /// <summary>
    /// Whether <paramref name="element"/> is in <paramref name="state"/>: as the state provider reports
    /// it, or without one as the element's markup says (<see cref="CssUserActionStateMarkup"/>).
    /// </summary>
    private bool HasUserAction(DomElement element, CssUserActionState state) =>
        ((stateProvider?.GetUserActionState(element) ?? CssUserActionStateMarkup.Read(element)) & state) != 0;

    /// <summary>
    /// The lenient arm of the pseudo-class switch: a name the specs define but this matcher does
    /// not model, or a vendor-prefixed name, matches so that the cascade over-applies its rule
    /// rather than dropping it — and records that it did, because that answer is a guess.
    /// </summary>
    private static bool MatchesUnmodeledPseudo(string name)
    {
        // An unknown name is not a guess: it is an invalid selector, and matching nothing is what
        // the specs ask for. Nor is one of NeverMatchedPseudoClasses, which nothing here can match.
        if (!IsGuessed(name))
            return false;

        _answeredLeniently = true;
        return true;
    }

    /// <summary>Whether the pseudo-class <paramref name="name"/> (lower-case), if the matcher does not model it, is guessed to match.</summary>
    private static bool IsGuessed(string name) =>
        name.StartsWith('-')
            ? !IsForeignPseudoClass(name) && !NeverMatchedPseudoClasses.Contains(name)
            : RecognizedPseudoClasses.Contains(name);

    /// <summary>
    /// Whether the pseudo-class <paramref name="name"/> is one of Mozilla's or Microsoft's own. Chromium,
    /// which the matcher follows, knows none of them, so a selector with one is invalid. They used to be
    /// guessed to match like any other prefixed name. Tailwind CSS has
    /// <c>:-moz-focusring { outline: auto }</c>, and every element on such a page had an outline. Bootstrap
    /// colors placeholders with <c>.form-control:-ms-input-placeholder</c>, and that was the color of the
    /// text in every field.
    /// </summary>
    private static bool IsForeignPseudoClass(string name) =>
        name.StartsWith("-moz-", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("-ms-", StringComparison.OrdinalIgnoreCase);

    private bool MatchesAny(DomElement element, ParsedSelectorList selectors, Context context)
    {
        foreach (var parts in selectors.Parts)
        {
            if (MatchesParts(element, parts, context))
                return true;
        }

        return false;
    }

    // The selectors are relative to the element, but :scope in one is the scoping root and not the element.
    private bool MatchesHas(DomElement element, ParsedSelectorList selectors, Context context)
    {
        foreach (var parts in selectors.Parts)
        {
            if (parts.Length > 0 && MatchRelative(parts, 0, element, context))
                return true;
        }

        return false;
    }

    private bool MatchRelative(SelectorPart[] parts, int index, DomElement current, Context context)
    {
        if (index >= parts.Length)
            return true;

        var combinator = parts[index].Combinator;
        var isHost = context.IsHost(current);
        if (combinator is '\0' or ' ' or '>')
        {
            // A host seen from its own shadow tree has that tree as its children.
            var root = isHost ? context.Tree! : current;
            return MatchRelativeTree(parts, index, root, descendants: combinator != '>', context);
        }

        // Nothing is beside the host when it is seen from within its own shadow tree.
        if (isHost)
            return false;

        if (combinator == '+')
            return current.NextElementSibling is { } next && MatchesRelativeCandidate(parts, index, next, context);

        if (combinator == '~' && current.ParentNode?.ChildNodes is { } siblings)
        {
            // Keep the existing last-to-first order, without the sibling iterator.
            for (var i = siblings.Count - 1; i >= 0 && i < siblings.Count; i--)
            {
                var node = siblings[i];
                if (ReferenceEquals(node, current))
                    break;
                if (node is DomElement sibling && MatchesRelativeCandidate(parts, index, sibling, context))
                    return true;
            }
        }

        return false;
    }

    private bool MatchesRelativeCandidate(SelectorPart[] parts, int index, DomElement candidate, Context context) =>
        MatchesCompound(candidate, parts[index], context) && MatchRelative(parts, index + 1, candidate, context);

    [InlineArray(8)]
    private struct InlineRelativeNodes
    {
        private DomNode _first;
    }

    private bool MatchRelativeTree(SelectorPart[] parts, int index, DomNode root, bool descendants, Context context)
    {
        InlineRelativeNodes inline = default;
        Span<DomNode> pending = inline;
        DomNode[]? rented = null;
        var count = 0;
        try
        {
            PushRelativeChildren(root, ref pending, ref rented, ref count);
            while (count > 0)
            {
                var node = pending[--count];
                if (node is DomElement candidate && MatchesRelativeCandidate(parts, index, candidate, context))
                    return true;

                if (descendants)
                    PushRelativeChildren(node, ref pending, ref rented, ref count);
            }

            return false;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<DomNode>.Shared.Return(rented, clearArray: true);
        }
    }

    private static void PushRelativeChildren(DomNode parent, scoped ref Span<DomNode> pending,
        ref DomNode[]? rented, ref int count)
    {
        if (parent.FirstChild is not { } first)
            return;

        if (ReferenceEquals(first, parent.LastChild))
        {
            EnsureRelativeCapacity(count + 1, count, ref pending, ref rented);
            pending[count++] = first;
            return;
        }

        // Snapshot each level before matching against it. A state-provider callback can mutate
        // the live children mid-match. Pushing in reverse visits them in tree order.
        var children = parent.ChildNodes;
        var childCount = children.Count;
        EnsureRelativeCapacity(count + childCount, count, ref pending, ref rented);
        for (var i = childCount - 1; i >= 0; i--)
            pending[count++] = children[i];
    }

    private static void EnsureRelativeCapacity(int required, int count, scoped ref Span<DomNode> pending, ref DomNode[]? rented)
    {
        if (required <= pending.Length)
            return;

        var larger = ArrayPool<DomNode>.Shared.Rent(Math.Max(required, pending.Length * 2));
        pending[..count].CopyTo(larger);
        if (rented is not null)
            ArrayPool<DomNode>.Shared.Return(rented, clearArray: true);
        rented = larger;
        pending = larger;
    }

    private bool MatchesNth(DomElement element, NthArgument? nth, bool fromEnd, bool ofType, Context context)
    {
        if (nth is null || SiblingParent(element) is null)
            return false;

        // `:nth-child(An+B of S)` only matches elements that themselves match S.
        var of = nth.Of;
        if (!IsCounted(element))
            return false;

        var position = 1;
        foreach (var sibling in SiblingsBefore(element, fromEnd))
        {
            if ((!ofType || IsSameType(sibling, element)) && IsCounted(sibling))
                position++;
        }

        return nth.Includes(position);

        bool IsCounted(DomElement candidate) => of is null || MatchesAny(candidate, of, context);
    }

    private static bool MatchesAttribute(DomElement element, AttributeFilter filter)
    {
        if (!element.TryGetAttributeByQualifiedName(filter.Name, out var actual))
            return false;
        if (filter.InNoNamespace && !HasAttributeInNoNamespace(element, filter.Name))
            return false;
        return MatchesValue(actual, filter,
            filter.CaseInsensitive ?? (filter.Operator is not null && HasCaseInsensitiveValue(element, filter.Name)));
    }

    private static bool MatchesValue(string actual, AttributeFilter filter, bool ignoresCase)
    {
        if (filter.Operator is null || filter.Value is null)
            return true;

        var comparison = ignoresCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return filter.Operator switch
        {
            "=" => string.Equals(actual, filter.Value, comparison),
            "|=" => string.Equals(actual, filter.Value, comparison) || actual.StartsWith(filter.Value + "-", comparison),
            "~=" => HasToken(actual, filter.Value, comparison),
            "^=" => actual.StartsWith(filter.Value, comparison),
            "$=" => actual.EndsWith(filter.Value, comparison),
            "*=" => actual.Contains(filter.Value, comparison),
            _ => false,
        };
    }

    /// <summary>
    /// Whether <paramref name="selector"/>, an attribute selector on <c>class</c> with its brackets, answers
    /// differently for two values of the attribute; <see langword="null"/> stands for an element without
    /// one. True as well for a selector this cannot read.
    /// </summary>
    /// <remarks>
    /// For <see cref="CascadeInvalidationSet"/>, and answered by the matcher's own test, so that the two
    /// cannot disagree. Only for <c>class</c>: whether the case of its value counts does not depend on the
    /// element.
    /// </remarks>
    internal static bool ClassSelectorTellsApart(string selector, string? first, string? second)
    {
        if (ParseCompound(selector) is not { ScannedLeniently: false, Attributes: [var filter] } ||
            !AsciiEquals(filter.Name, "class"))
        {
            return true;
        }

        return Matches(first) != Matches(second);

        bool Matches(string? value) => value is not null && MatchesValue(value, filter, filter.CaseInsensitive ?? false);
    }

    // On its own, so that MatchesAttribute has no closure to allocate for every selector it tests.
    private static bool HasAttributeInNoNamespace(DomElement element, string name) =>
        element.Attributes.Values.Any(attribute =>
            attribute.NamespaceUri is null && AsciiEquals(attribute.QualifiedName, name));

    /// <summary>
    /// HTML §4.16.2 ("Case-sensitivity of selectors"): on an HTML element, the values of these
    /// attributes are matched ASCII case-insensitively by attribute selectors that carry no
    /// <c>i</c> or <c>s</c> flag. So the user-agent rule <c>input[type="hidden"]</c> hides
    /// Acid3's <c>&lt;input type=HIDDEN&gt;</c>, which was drawn as a visible field.
    /// </summary>
    private static readonly HashSet<string> CaseInsensitiveHtmlAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "accept", "accept-charset", "align", "alink", "axis", "bgcolor", "charset", "checked",
        "clear", "codetype", "color", "compact", "declare", "defer", "dir", "direction",
        "disabled", "enctype", "face", "frame", "hreflang", "http-equiv", "lang", "language",
        "link", "media", "method", "multiple", "nohref", "noresize", "noshade", "nowrap",
        "readonly", "rel", "rev", "rules", "scope", "scrolling", "selected", "shape", "target",
        "text", "type", "valign", "valuetype", "vlink",
    };

    /// <remarks>
    /// The rule is for HTML elements in HTML documents. The DOM does not say which kind of document
    /// an element is in, so an element in the HTML namespace, or in none, counts as one.
    /// </remarks>
    private static bool HasCaseInsensitiveValue(DomElement element, string attributeName) =>
        element.NamespaceUri is null or "http://www.w3.org/1999/xhtml" &&
        CaseInsensitiveHtmlAttributes.Contains(attributeName);

    /// <summary>
    /// <c>:dir(ltr|rtl)</c> — HTML §3.2.6.6 "the directionality of an element".
    /// <para>
    /// Previously unmodelled, so it fell through to the lenient default and matched
    /// <em>every</em> element: <c>:dir(ltr)</c> and <c>:dir(rtl)</c> both applied to the whole
    /// document at once, which is how a single shadow-tree rule painted an entire canvas
    /// (<c>css/css-shadow/shadow-directionality-001/002</c>).
    /// </para>
    /// <para>
    /// The directionality is the document-language one, not the CSS <c>direction</c> property:
    /// it comes from the nearest ancestor-or-self carrying a valid <c>dir</c> attribute, and
    /// defaults to <c>ltr</c> at the root. An argument other than <c>ltr</c>/<c>rtl</c> matches
    /// nothing (Selectors 4 §11.2).
    /// </para>
    /// </summary>
    private static bool MatchesDirectionality(DomElement element, string source)
    {
        var wanted = source.Trim().Trim('"', '\'');
        if (!AsciiEquals(wanted, "ltr") && !AsciiEquals(wanted, "rtl"))
            return false;

        return AsciiEquals(Directionality(element), wanted);
    }

    /// <summary>
    /// The element's directionality: its own <c>dir</c> attribute when valid, else the nearest
    /// ancestor's, else <c>ltr</c>. <c>dir="auto"</c> — and a <c>&lt;bdi&gt;</c> with no valid
    /// <c>dir</c>, whose default it is — resolves from the first strong directional character
    /// of the element's text.
    /// </summary>
    private static string Directionality(DomElement element)
    {
        for (DomElement? current = element; current is not null; current = current.ParentElement)
        {
            var declared = current.GetAttribute("dir");

            if (declared is not null && AsciiEquals(declared, "ltr"))
                return "ltr";
            if (declared is not null && AsciiEquals(declared, "rtl"))
                return "rtl";

            var isAuto = declared is not null && AsciiEquals(declared, "auto");
            // <bdi> isolates its contents and defaults to auto directionality; an <input> or
            // <textarea> resolves auto from its value rather than its (empty) child text.
            if (isAuto || (declared is null && IsNamed(current, "bdi")))
                return AutoDirectionality(current);
        }

        return "ltr";
    }

    /// <summary>
    /// Auto directionality: <c>rtl</c> when the first strong directional character of the
    /// element's text is right-to-left, <c>ltr</c> otherwise (including "no strong character").
    /// Text inside a descendant that carries its own <c>dir</c>, and inside
    /// <c>&lt;script&gt;</c>/<c>&lt;style&gt;</c>, is skipped, per the HTML algorithm.
    /// </summary>
    private static string AutoDirectionality(DomElement element)
    {
        if (IsNamed(element, "input", "textarea"))
            return StrongDirectionality(element.GetAttribute("value") ?? string.Empty) ?? "ltr";

        return AutoDirectionalityOfChildren(element) ?? "ltr";
    }

    private static string? AutoDirectionalityOfChildren(DomElement element)
    {
        foreach (var child in element.ChildNodes)
        {
            switch (child)
            {
                case DomText text:
                    if (StrongDirectionality(text.Data) is { } found)
                        return found;
                    break;
                case DomElement childElement when
                    !IsNamed(childElement, "script", "style", "textarea", "bdi") &&
                    childElement.GetAttribute("dir") is null:
                    if (AutoDirectionalityOfChildren(childElement) is { } nested)
                        return nested;
                    break;
            }
        }

        return null;
    }

    /// <summary>
    /// The direction of the first strong (L / R / AL) character of <paramref name="text"/>, or
    /// <see langword="null"/> when it has none.
    /// </summary>
    private static string? StrongDirectionality(string text)
    {
        foreach (var character in text)
        {
            if (IsRightToLeft(character))
                return "rtl";
            if (char.IsLetter(character))
                return "ltr";
        }

        return null;
    }

    /// <summary>
    /// Whether <paramref name="character"/> is strongly right-to-left (Unicode bidi class R or
    /// AL). Approximated by script block rather than by a full bidi-class table, which .NET does
    /// not expose: the RTL scripts occupy contiguous blocks, so the ranges below are exact for
    /// the BMP characters an HTML document can carry in a single UTF-16 unit.
    /// </summary>
    private static bool IsRightToLeft(char character) => character switch
    {
        // Hebrew through Arabic Extended-A — Hebrew, Arabic, Syriac, Thaana, NKo, Samaritan,
        // Mandaic and the Arabic extensions run contiguously with no left-to-right script among
        // them.
        >= '\u0590' and <= '\u08FF' => true,
        // Hebrew and Arabic presentation forms.
        >= '\uFB1D' and <= '\uFDFF' => true,
        >= '\uFE70' and <= '\uFEFF' => true,
        _ => false,
    };

    private static bool MatchesLanguage(DomElement element, string source)
    {
        string? language = null;
        for (DomElement? current = element; current is not null; current = current.ParentElement)
        {
            language = current.GetAttribute("lang") ??
                current.GetAttributeNS(DomNamespaces.Xml, "lang");
            if (!string.IsNullOrWhiteSpace(language))
                break;
        }
        if (string.IsNullOrWhiteSpace(language))
            return false;

        foreach (var rawRange in SplitList(source))
        {
            var range = rawRange.Trim().Trim('"', '\'');
            if (MatchesLanguageRange(language, range))
                return true;
        }
        return false;
    }

    private static bool MatchesLanguageRange(string language, string range)
    {
        var languageParts = language.Split('-', StringSplitOptions.RemoveEmptyEntries);
        var rangeParts = range.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (rangeParts.Length == 0)
            return false;
        if (!rangeParts.Contains("*", StringComparer.Ordinal))
        {
            return rangeParts.Length <= languageParts.Length &&
                rangeParts.Select((part, index) =>
                    part.Equals(languageParts[index], StringComparison.OrdinalIgnoreCase)).All(static match => match);
        }

        var languageIndex = 0;
        for (var rangeIndex = 0; rangeIndex < rangeParts.Length; rangeIndex++)
        {
            if (rangeParts[rangeIndex] == "*")
            {
                if (rangeIndex + 1 >= rangeParts.Length)
                    return true;
                var next = rangeParts[++rangeIndex];
                while (languageIndex < languageParts.Length &&
                       !languageParts[languageIndex].Equals(next, StringComparison.OrdinalIgnoreCase))
                    languageIndex++;
                if (languageIndex >= languageParts.Length)
                    return false;
                languageIndex++;
                continue;
            }
            if (languageIndex >= languageParts.Length ||
                !languageParts[languageIndex].Equals(rangeParts[rangeIndex], StringComparison.OrdinalIgnoreCase))
                return false;
            languageIndex++;
        }
        return true;
    }

    private static bool IsEmpty(DomElement element) => !element.ChildNodes.Any(IsContent);

    /// <summary>
    /// Whether <paramref name="child"/> keeps its parent from being <c>:empty</c>: anything does but a
    /// comment, or a text node without text.
    /// </summary>
    internal static bool IsContent(DomNode child) => child is not (DomComment or DomText { Data.Length: 0 });

    internal static bool IsRoot(DomElement element) =>
        element.ParentNode is DomDocument || element.ParentNode is DomElement parent && parent.LocalName.StartsWith('#');

    // The split of a selector is a function of its text alone, and the same few hundred are asked for once
    // per element: splitting each one again was a fifth of every restyle on html5test.com. The cascade
    // keeps those of its rules (ParsedSelector), so this is for the arguments in them and for everyone who
    // asks by text. Bounded so that a page generating selectors cannot grow it for ever.
    private static readonly BoundedCache<string, SelectorPart[]> SplitCache = new(limit: 8192);

    private static SelectorPart[] SplitParts(string selector)
    {
        if (SplitCache.TryGetValue(selector, out var cached))
            return cached;

        var parts = SplitPartsUncached(selector).ToArray();
        SplitCache.Add(selector, parts);
        return parts;
    }

    private static List<SelectorPart> SplitPartsUncached(string selector)
    {
        selector = NormalizeImpliedDescendantStar(selector);
        var parts = new List<SelectorPart>();
        var current = new StringBuilder();
        var pending = '\0';
        var parentheses = 0;
        var brackets = 0;
        char quote = '\0';

        for (var index = 0; index < selector.Length; index++)
        {
            var character = selector[index];
            if (quote != '\0')
            {
                current.Append(character);
                if (character == '\\' && index + 1 < selector.Length)
                    current.Append(selector[++index]);
                else if (character == quote)
                    quote = '\0';
                continue;
            }
            if (character is '"' or '\'')
            {
                quote = character;
                current.Append(character);
                continue;
            }
            // An escape is copied whole: the space of `#a\ b` is part of the id and the one after
            // `#\20` ends the escape; neither is a descendant combinator.
            if (CssSyntax.IsValidEscape(selector, index))
            {
                var escapeEnd = CssSyntax.ConsumeEscape(selector, index);
                current.Append(selector, index, escapeEnd - index);
                index = escapeEnd - 1;
                continue;
            }
            if (character == '(') parentheses++;
            else if (character == ')') parentheses--;
            else if (character == '[') brackets++;
            else if (character == ']') brackets--;

            if (parentheses > 0 || brackets > 0)
            {
                current.Append(character);
                continue;
            }

            if (character is '>' or '+' or '~')
            {
                AddPart(parts, current, pending);
                pending = character;
            }
            else if (char.IsWhiteSpace(character))
            {
                if (current.Length == 0)
                    continue;
                AddPart(parts, current, pending);
                pending = ' ';
                var lookahead = index + 1;
                while (lookahead < selector.Length && char.IsWhiteSpace(selector[lookahead]))
                    lookahead++;
                if (lookahead < selector.Length && selector[lookahead] is '>' or '+' or '~')
                {
                    pending = selector[lookahead];
                    index = lookahead;
                }
            }
            else
            {
                current.Append(character);
            }
        }
        AddPart(parts, current, pending);
        return parts;
    }

    private static void AddPart(List<SelectorPart> parts, StringBuilder current, char combinator)
    {
        var text = CssSyntax.TrimPreservingEscapes(current.ToString());
        if (text.Length > 0)
            parts.Add(new SelectorPart(combinator, text));
        current.Clear();
    }

    private static List<Pseudo> ExtractPseudos(string compound)
    {
        var result = new List<Pseudo>();
        var brackets = 0;
        char quote = '\0';
        for (var index = 0; index < compound.Length; index++)
        {
            // An escaped character is part of a name: `.sm\:flex` has no pseudo-class in it.
            if (CssSyntax.IsValidEscape(compound, index)) { index = CssSyntax.ConsumeEscape(compound, index) - 1; continue; }
            // Nor has the value of an attribute: the string of `[title="]:x"]` does not close the bracket.
            if (quote != '\0') { if (compound[index] == quote) quote = '\0'; continue; }
            if (brackets > 0 && compound[index] is '"' or '\'') { quote = compound[index]; continue; }
            if (compound[index] == '[') { brackets++; continue; }
            if (compound[index] == ']') { brackets = Math.Max(0, brackets - 1); continue; }
            if (brackets > 0 || compound[index] != ':' ||
                index + 1 < compound.Length && compound[index + 1] == ':')
                continue;

            var nameStart = index + 1;
            var nameEnd = ScanPseudoName(compound, nameStart);
            if (nameEnd == nameStart)
                continue;

            string? argument = null;
            var end = nameEnd;
            if (end < compound.Length && compound[end] == '(')
            {
                var close = FindMatching(compound, end, '(', ')');
                // That scan does not read comments, and `:is(.a/*(*/)` looks unclosed to it. CssSyntax's does. It
                // only comes second, so that a selector the first one can read is read as before.
                if (close < 0) close = CssSyntax.FindMatching(compound, end, '(', ')');
                // CSS Syntax 3, "consume a function": one left open ends where the text does, so its
                // argument is everything that follows, which for `a:is(` is nothing.
                if (close < 0) close = compound.Length;
                argument = compound[(end + 1)..close];
                end = Math.Min(close + 1, compound.Length);
            }
            var name = compound[nameStart..nameEnd];
            result.Add(new Pseudo(Unescape(name), name, argument, index, end - index));
            index = end - 1;
        }
        return result;
    }

    /// <summary>Index just past the pseudo-class name starting at <paramref name="start"/>: its letters, hyphens and escapes.</summary>
    internal static int ScanPseudoName(string text, int start)
    {
        var end = start;
        while (end < text.Length)
        {
            if (CssSyntax.IsValidEscape(text, end)) end = CssSyntax.ConsumeEscape(text, end);
            else if (char.IsLetter(text[end]) || text[end] == '-') end++;
            else break;
        }
        return end;
    }

    private static string RemovePseudos(string compound, IReadOnlyList<Pseudo> pseudos)
    {
        var result = new StringBuilder(compound.Length);
        var position = 0;
        foreach (var pseudo in pseudos)
        {
            result.Append(compound, position, pseudo.Start - position);
            position = pseudo.Start + pseudo.Length;
        }
        result.Append(compound, position, compound.Length - position);
        return result.ToString();
    }

    /// <param name="keepsBlank">Whether an entry of white space or nothing is given as it is, or left out.</param>
    private static IEnumerable<string> SplitList(string source, bool keepsBlank = false)
    {
        var start = 0;
        var parentheses = 0;
        var brackets = 0;
        char quote = '\0';
        for (var index = 0; index < source.Length; index++)
        {
            var character = source[index];
            if (quote != '\0')
            {
                if (character == '\\') index++;
                else if (character == quote) quote = '\0';
                continue;
            }
            if (character is '"' or '\'') quote = character;
            else if (CssSyntax.IsValidEscape(source, index)) index = CssSyntax.ConsumeEscape(source, index) - 1;
            else if (character == '(') parentheses++;
            else if (character == ')') parentheses--;
            else if (character == '[') brackets++;
            else if (character == ']') brackets--;
            else if (character == ',' && parentheses == 0 && brackets == 0)
            {
                var item = CssSyntax.TrimPreservingEscapes(source[start..index]);
                if (item.Length > 0) yield return item;
                else if (keepsBlank) yield return source[start..index];
                start = index + 1;
            }
        }
        var tail = CssSyntax.TrimPreservingEscapes(source[start..]);
        if (tail.Length > 0) yield return tail;
        else if (keepsBlank) yield return source[start..];
    }

    private static void SplitNthArgument(string source, out string nth, out string? selector)
    {
        var lower = source.ToLowerInvariant();
        var depth = 0;
        for (var index = 0; index <= lower.Length - 4; index++)
        {
            if (lower[index] is '(' or '[') depth++;
            else if (lower[index] is ')' or ']') depth--;
            else if (depth == 0 && lower.AsSpan(index, 4).Equals(" of ", StringComparison.Ordinal))
            {
                nth = source[..index].Trim();
                selector = source[(index + 4)..].Trim();
                return;
            }
        }
        nth = source.Trim();
        selector = null;
    }

    private static NthArgument? ParseNth(string argument)
    {
        SplitNthArgument(argument, out var expression, out var selector);
        var compact = expression.Replace(" ", "").ToLowerInvariant();
        if (compact == "odd") return new NthArgument(2, 1, selector);
        if (compact == "even") return new NthArgument(2, 0, selector);
        if (int.TryParse(compact, NumberStyles.Integer, CultureInfo.InvariantCulture, out var exact))
            return new NthArgument(0, exact, selector);
        var n = compact.IndexOf('n');
        if (n < 0)
            return null;
        var aText = compact[..n];
        var a = aText is "" or "+" ? 1 : aText == "-" ? -1 :
            int.TryParse(aText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedA) ? parsedA : 0;
        var b = int.TryParse(compact[(n + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedB) ? parsedB : 0;
        return new NthArgument(a, b, selector);
    }

    // The parent the child-indexed pseudo-classes count an element in. The root element's is the
    // document, which Selectors does not count as a parent here: the root is not :first-child,
    // :last-child, :only-child or :nth-*() of anything, as in Chromium and Firefox (Acid3 test 35).
    private static DomNode? SiblingParent(DomElement element) =>
        element.ParentNode is { } parent and not DomDocument ? parent : null;

    private static bool IsFirstChild(DomElement element) =>
        ReferenceEquals(SiblingParent(element)?.FirstElementChild, element);

    private static bool IsLastChild(DomElement element) =>
        ReferenceEquals(SiblingParent(element)?.LastElementChild, element);

    private static bool IsFirstOfType(DomElement element, bool fromEnd)
    {
        if (SiblingParent(element) is null)
            return false;

        foreach (var sibling in SiblingsBefore(element, fromEnd))
        {
            if (IsSameType(sibling, element))
                return false;
        }

        return true;
    }

    private static bool IsSameType(DomElement left, DomElement right) => AsciiEquals(left.LocalName, right.LocalName);

    /// <summary>
    /// The element siblings that come before <paramref name="element"/>, counting from the first child of
    /// its parent or, with <paramref name="fromEnd"/>, from the last.
    /// </summary>
    /// <remarks>
    /// Read by index from the parent's nodes. <see cref="DomNode.PreviousElementSibling"/> and
    /// <see cref="DomNode.NextElementSibling"/> search those nodes for their own on every call, so that
    /// a walk along them costs the square of the number of siblings, for each element it starts from.
    /// </remarks>
    private static SiblingTraversal SiblingsBefore(DomElement element, bool fromEnd) =>
        new(element.ParentNode?.ChildNodes, element, fromEnd);

    private struct SiblingTraversal(IReadOnlyList<DomNode>? nodes, DomElement target, bool fromEnd)
    {
        private readonly int _step = fromEnd ? -1 : 1;
        private int _index = fromEnd ? (nodes?.Count ?? 0) - 1 : 0;

        public DomElement Current { get; private set; } = null!;

        public SiblingTraversal GetEnumerator() => this;

        public bool MoveNext()
        {
            // The view is live: a state-provider callback can change its count between steps.
            while (nodes is not null && _index >= 0 && _index < nodes.Count)
            {
                var node = nodes[_index];
                _index += _step;
                if (ReferenceEquals(node, target))
                    break;

                if (node is DomElement element)
                {
                    Current = element;
                    return true;
                }
            }

            _index = -1;
            return false;
        }
    }

    private static string ReadName(string source, ref int index)
    {
        index++;
        var start = index;
        index = ConsumeName(source, index);
        return source[start..index];
    }
    
    private static int ConsumeName(string source, int index)
    {
        while (index < source.Length)
        {
            if (source[index] == '\\') index = ConsumeEscape(source, index);
            else if (CssSyntax.IsNameCharacter(source[index]) || source[index] == '|') index++;
            else break;
        }
        return index;
    }
    
    private static int ConsumeEscape(string source, int index) => CssSyntax.ConsumeEscape(source, index);
    
    /// <summary>An attribute selector's value as text: its quotes removed and its escapes decoded.</summary>
    private static string AttributeValue(string token)
    {
        if (token.Length >= 2 && token[0] is '"' or '\'' && token[^1] == token[0])
        {
            // CSS Syntax §4.3.5: an escaped newline inside a string continues the line.
            var content = token[1..^1].Replace("\\\r\n", "").Replace("\\\n", "").Replace("\\\r", "").Replace("\\\f", "");
            return Unescape(content);
        }
        return Unescape(token);
    }

    private static string Unescape(string value)
    {
        var result = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length;)
        {
            if (value[index] != '\\')
            {
                result.Append(value[index++]);
                continue;
            }
            var start = ++index;
            var digits = 0;
            while (index < value.Length && digits < 6 && Uri.IsHexDigit(value[index]))
            {
                index++;
                digits++;
            }
            if (digits > 0)
            {
                // CSS Syntax 3 §4.3.7: zero, a surrogate, or a value above U+10FFFF decodes to
                // U+FFFD. ConvertFromUtf32 throws for the last two, so neither may reach it.
                var codePoint = int.Parse(value[start..index], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (codePoint == 0 || codePoint is >= 0xD800 and <= 0xDFFF || codePoint > 0x10FFFF)
                    result.Append('�');
                else
                    result.Append(char.ConvertFromUtf32(codePoint));
                if (index < value.Length && char.IsWhiteSpace(value[index])) index++;
            }
            else if (index < value.Length)
            {
                result.Append(value[index++]);
            }
        }
        return result.ToString();
    }
    
    private static int FindMatching(string source, int open, char left, char right)
    {
        var depth = 0;
        char quote = '\0';
        for (var index = open; index < source.Length; index++)
        {
            var character = source[index];
            if (quote != '\0')
            {
                if (character == '\\') index++;
                else if (character == quote) quote = '\0';
                continue;
            }
            if (character is '"' or '\'') quote = character;
            else if (CssSyntax.IsValidEscape(source, index)) index = CssSyntax.ConsumeEscape(source, index) - 1;
            else if (character == left) depth++;
            else if (character == right && --depth == 0) return index;
        }
        return -1;
    }
    
    private static string StripPseudoElement(string source)
    {
        // The one-colon spelling stays: `div:before` reaches the div through the pseudo-class switch, which
        // answers leniently for it.
        var index = PseudoElementStart(source, oneColon: false);
        return index >= 0 ? source[..index] : source;
    }

    /// <summary>
    /// The offset of the first pseudo-element of <paramref name="source"/> outside parentheses, brackets and
    /// strings, or <c>-1</c> when there is none.
    /// </summary>
    /// <param name="oneColon">
    /// Whether to find the four that may be written with one colon as well: <c>:before</c>, <c>:after</c>,
    /// <c>:first-line</c> and <c>:first-letter</c>. Selectors 4 never reads one as a pseudo-class.
    /// </param>
    /// <remarks>
    /// One inside them belongs to an argument or a value. Cut at it, <c>a:not(::after)</c> was the unclosed
    /// <c>a:not(</c>, <c>a:not(b::after)</c> was <c>a:not(b</c>, and <c>[title="::"]</c> was half a selector.
    /// </remarks>
    internal static int PseudoElementStart(string source, bool oneColon = true)
    {
        // Hardly any selector has one.
        if (!source.Contains(oneColon ? ":" : "::", StringComparison.Ordinal))
            return -1;

        var parentheses = 0;
        var brackets = 0;
        char quote = '\0';
        for (var index = 0; index < source.Length; index++)
        {
            var character = source[index];
            if (quote != '\0')
            {
                if (character == '\\') index++;
                else if (character == quote) quote = '\0';
                continue;
            }
            if (character is '"' or '\'') quote = character;
            else if (CssSyntax.IsValidEscape(source, index)) index = CssSyntax.ConsumeEscape(source, index) - 1;
            else if (character == '(') parentheses++;
            else if (character == ')') parentheses--;
            else if (character == '[') brackets++;
            else if (character == ']') brackets--;
            else if (character == ':' && parentheses <= 0 && brackets <= 0 && StartsPseudoElement(source, index, oneColon))
                return index;
        }
        return -1;
    }

    /// <summary>
    /// Whether the colon at <paramref name="colon"/> starts a pseudo-element: another one follows it or, with
    /// <paramref name="oneColon"/>, the name of one of the four that may be written with a single colon.
    /// </summary>
    private static bool StartsPseudoElement(string source, int colon, bool oneColon)
    {
        if (colon + 1 < source.Length && source[colon + 1] == ':')
            return true;
        if (!oneColon)
            return false;

        var name = source.AsSpan(colon + 1, ScanPseudoName(source, colon + 1) - colon - 1);
        if (name.Contains('\\'))
            name = Unescape(name.ToString());
        return name.Equals("before", StringComparison.OrdinalIgnoreCase)
            || name.Equals("after", StringComparison.OrdinalIgnoreCase)
            || name.Equals("first-line", StringComparison.OrdinalIgnoreCase)
            || name.Equals("first-letter", StringComparison.OrdinalIgnoreCase);
    }
    
    private static string NormalizeImpliedDescendantStar(string selector)
    {
        var result = new StringBuilder(selector.Length + 4);
        var brackets = 0;
        var parentheses = 0;
        char quote = '\0';
        for (var index = 0; index < selector.Length; index++)
        {
            var character = selector[index];
            // An escaped `*` is a name character, and inserting a space after a hex escape would
            // only lengthen the escape: copy each escape through untouched.
            if (CssSyntax.IsValidEscape(selector, index))
            {
                var escapeEnd = CssSyntax.ConsumeEscape(selector, index);
                result.Append(selector, index, escapeEnd - index);
                index = escapeEnd - 1;
                continue;
            }
            // A bracket in the value of an attribute is text. Counted, that of `[title="]a*"]` ended the
            // attribute selector, and the space below went into the value.
            if (quote != '\0') { if (character == quote) quote = '\0'; }
            else if (brackets > 0 && character is '"' or '\'') quote = character;
            else if (character == '[') brackets++;
            else if (character == ']') brackets--;
            else if (character == '(') parentheses++;
            else if (character == ')') parentheses--;

            if (character == '*' && index > 0 && brackets == 0 && parentheses == 0)
            {
                var previous = selector[index - 1];
                var compound = index + 1 < selector.Length &&
                    selector[index + 1] is '.' or '#' or '[' or ':';
                if (!compound && (char.IsLetterOrDigit(previous) || previous is '_' or '-'))
                    result.Append(' ');
            }
            result.Append(character);
        }
        return result.ToString();
    }
    private static bool IsNameStart(char character) => CssSyntax.IsNameStart(character) || character == '-';
    private static bool AsciiEquals(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool IsNamed(DomElement element, params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            if (AsciiEquals(element.LocalName, name))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="element"/> is a hyperlink: an <c>a</c> or <c>area</c> with an <c>href</c>, or an
    /// SVG <c>a</c> with one in the XLink namespace, where the HTML parser puts the <c>xlink:href</c> of an SVG
    /// element. On an HTML element that is an attribute like any other, and makes no link.
    /// </summary>
    internal static bool IsLink(DomElement element) =>
        IsNamed(element, "a", "area") &&
        (element.HasAttribute("href") ||
         (element is { LocalName: "a", NamespaceUri: DomNamespaces.Svg } &&
          element.GetAttributeNS(DomNamespaces.XLink, "href") is not null));

    /// <summary>
    /// Whether <paramref name="element"/> is in <paramref name="state"/>: as the state provider reports it,
    /// or without one as the element's markup says (<see cref="CssElementStateMarkup"/>).
    /// </summary>
    private bool HasElementState(DomElement element, CssElementState state) =>
        ((stateProvider?.GetElementState(element) ?? CssElementStateMarkup.Read(element)) & state) != 0;

    /// <summary>Whether a renderer's provider says <paramref name="element"/> is a visited link; markup never can.</summary>
    private bool IsVisitedLink(DomElement element) =>
        stateProvider is not null && (stateProvider.GetElementState(element) & CssElementState.Visited) != 0;

    // Every pseudo-class name the CSS/Selectors specs define as valid, plus the
    // four legacy single-colon pseudo-elements (:before/:after/:first-line/
    // :first-letter, which reach the pseudo-class switch because only "::" forms
    // are stripped upstream). Names the matcher already models explicitly are
    // included too so the set doubles as the full "is this a real selector"
    // vocabulary, with NeverMatchedPseudoClasses. A pseudo-class outside both (and not
    // vendor-prefixed, or prefixed by Mozilla or Microsoft) is an invalid selector and its
    // rule must be ignored rather than matched.
    private static readonly HashSet<string> RecognizedPseudoClasses = new(StringComparer.Ordinal)
    {
        // Structural
        "root", "empty", "scope",
        "first-child", "last-child", "only-child",
        "first-of-type", "last-of-type", "only-of-type",
        "nth-child", "nth-last-child", "nth-of-type", "nth-last-of-type",
        // Logical combinators
        // "matches"/"any" are deliberately absent: they have an explicit arm above, because
        // recognizing them here made them match every element.
        "is", "where", "not", "has",
        // Linguistic / directionality
        "lang", "dir",
        // Location / link
        "any-link", "-webkit-any-link", "link", "visited",
        "target", "target-within",
        // User action
        "hover", "active", "focus", "focus-visible", "focus-within",
        // Input / form state
        "enabled", "disabled", "read-only", "read-write", "placeholder-shown",
        "default", "checked", "indeterminate", "valid", "invalid",
        "in-range", "out-of-range", "required", "optional",
        "user-valid", "user-invalid", "autofill", "-webkit-autofill",
        // Tree / element identity
        "defined", "host", "host-context",
        // Display / media / top-layer
        "fullscreen", "-webkit-full-screen", "modal", "popover-open", "open", "paused", "muted",
        // Legacy single-colon pseudo-elements (kept lenient where they end a compound; none is valid in
        // an argument, see IsValidArgument).
        "before", "after", "first-line", "first-letter",
    };

    // Pseudo-classes browsers know that need something no document has here, such as a view transition, a
    // scroll marker, a WebXR session, a scrollbar drawn from ::-webkit-scrollbar rules, a video that plays, a
    // subtitle, or a state a custom element's script put it in. They match nothing, as an unknown name does,
    // but they are valid: `:not(:active-view-transition)` matches every element and `:not(:bogus)` none.
    // The specs have a few more names, such as `:blank` and `:local-link`, that no browser knows. Those are
    // unknown here as well.
    private static readonly HashSet<string> NeverMatchedPseudoClasses = new(StringComparer.Ordinal)
    {
        "active-view-transition", "active-view-transition-type",
        "target-current", "target-before", "target-after",
        "interest-source", "interest-target",
        "navigation-source", "granted", "unbounded", "xr-overlay",
        "horizontal", "vertical", "start", "end", "increment", "decrement",
        "single-button", "double-button", "no-button", "corner-present", "window-inactive",
        "picture-in-picture", "playing", "seeking", "buffering", "stalled", "volume-locked",
        "current", "past", "future", "state",
        "-webkit-full-screen-ancestor", "-webkit-full-page-media", "-webkit-drag",
        "-internal-autofill-selected", "-internal-autofill-previewed",
    };

    // Split each argument list once, after its enclosing compound has been parsed and validated.
    // The parts still defer parsing their compounds, so building a list never expands nested pseudos.
    private sealed class ParsedSelectorList(string selectorList, bool relative)
    {
        private SelectorPart[][]? _parts;

        public SelectorPart[][] Parts => Volatile.Read(ref _parts) ?? ReadParts();

        private SelectorPart[][] ReadParts()
        {
            var parts = SplitList(selectorList)
                .Where(selector => relative || !string.IsNullOrWhiteSpace(selector))
                .Select(SplitParts)
                .ToArray();
            return Interlocked.CompareExchange(ref _parts, parts, null) ?? parts;
        }
    }

    /// <summary>A compound of a selector, and the combinator before it.</summary>
    private sealed class SelectorPart(char combinator, string compound)
    {
        private ParsedCompound? _parsed;

        public char Combinator { get; } = combinator;

        public string Compound { get; } = compound;

        /// <summary>
        /// What <see cref="Compound"/> says, read when an element is first tested against it. Reading it with
        /// the split would follow the arguments of a hostile selector down past the end of the stack.
        /// </summary>
        public ParsedCompound Parsed => _parsed ??= ParseCompound(Compound);
    }

    /// <summary>
    /// A selector for a caller that asks about it for one element after another. It is read for the first of
    /// them, where <see cref="Matches(DomElement, string, DomElement?)"/> looks it up by its text for each.
    /// </summary>
    internal sealed class ParsedSelector(string selector)
    {
        private SelectorPart[]? _parts;

        internal bool Matches(CssSelectorMatcher matcher, DomElement element, Context context) => matcher.MatchesParts(
            element, _parts ??= SplitParts(CssSyntax.TrimPreservingEscapes(selector)), context);
    }

    /// <param name="CaseInsensitive">The selector's <c>i</c> (true) or <c>s</c> (false) flag
    /// (Selectors 4 §6.3), or null for the document language's default.</param>
    /// <param name="InNoNamespace">Whether the name was written with an escape. <c>[xlink\:href]</c> is the
    /// attribute <c>xlink:href</c> in no namespace; SVG's is <c>href</c> in the XLink namespace, and only
    /// its qualified name is the same.</param>
    private readonly record struct AttributeFilter(string Name, string? Operator, string? Value, bool? CaseInsensitive, bool InNoNamespace);
    /// <param name="Name">The name of the pseudo-class, unescaped.</param>
    /// <param name="WrittenName">The name as the selector spells it.</param>
    private readonly record struct Pseudo(string Name, string WrittenName, string? Argument, int Start, int Length);

    // CSS Syntax §4.3.7: up to six hex digits and the space that ends them, or any one character.
    private const string EscapePattern = @"\\(?:[0-9a-fA-F]{1,6}\s?|[\s\S])";

    // An escape outside an attribute selector is matched too, first, so that its bracket opens none.
    //
    // A name may hold escapes (`[x-on\:click]`), and so may a value, which is a string or an identifier:
    // `[class=second\ two]` is the value "second two", as Acid2's second line of face needs. Both runs are
    // atomic, `(?>…)`. `\31` can be split in three ways, and going back over n of them to try each took
    // time in 3^n for a selector that does not close.
    [GeneratedRegex(
        @"(?<escape>" + EscapePattern + @")|" +
        @"\[\s*(?<name>(?>(?:[^\s~|^$*=\]\\]|" + EscapePattern + @")+))\s*" +
        @"(?:(?<op>[~|^$*]?=)\s*" +
        @"(?<value>'(?:[^'\\]|\\[\s\S])*'|""(?:[^""\\]|\\[\s\S])*""|(?>(?:[^\]\s\\'""]|" + EscapePattern + @")+))" +
        @"(?:\s+(?<flag>[iIsS]))?)?\s*\]", RegexOptions.Compiled)]
    private static partial Regex AttributeRegex();
}
