using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Broiler.CSS.Cssom;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>
/// <c>@container</c> size-query evaluation (css-conditional-5 / css-contain-3). A conditional group
/// rule applies its contents only when the element's query container satisfies the size condition.
/// </summary>
/// <remarks>
/// <para>
/// One container answers for every size a query asks about: the nearest that has each axis the query
/// needs. So a width that is asked for together with a height is the width of a <c>size</c> container,
/// also where an <c>inline-size</c> container is nearer. A <c>style()</c> query next to them has a
/// container of its own.
/// </para>
/// <para>
/// An <c>inline-size</c> container has one axis, which is its width, or in a vertical writing mode its
/// height. <c>width</c> and <c>height</c> are the same in every container; which of them
/// <c>inline-size</c> and <c>block-size</c> are is up to the writing mode of the container that is asked,
/// and not to that of the element.
/// </para>
/// <para>
/// The engine resolves a query container's size from the container's own declared
/// <c>width</c>/<c>height</c> (explicit lengths and viewport units, or <c>inherit</c> for the parent's)
/// rather than from layout, because the cascade runs before layout. An <c>inline-size</c> or a
/// <c>block-size</c> is another name for one of them, again by the container's writing mode, and where both
/// are declared the later one in the cascade counts. Explicitly-sized containers (the common modal / dialog
/// / fixed-width cases) evaluate correctly. For a size that needs layout (<c>auto</c>, a percentage) a size
/// feature is <em>false</em>, and its negation therefore true: a browser, which has the size by then,
/// applies one of the two as well.
/// </para>
/// <para>
/// An <c>em</c> in a bound is the font size of the container that is asked, and in a declared size that of the
/// element that declares it, which is another one where the size is inherited. A <c>rem</c> is the font size of the
/// root in both. In a media query, which belongs to no element, they are the initial 16px on any page. The other
/// units that go by a font, such as <c>ch</c>, are those of the default one.
/// </para>
/// <para>
/// What the engine cannot judge is not false but <em>unknown</em>, which is null in the
/// <c>bool?</c> of the methods below: a feature it does not know, a malformed range, a bound it cannot
/// read (one in percent or container units, or in viewport units where there is no viewport), a query
/// function it does not support, a condition outside the grammar, and every size in a query that needs
/// axes no container has, such as width and height where all are <c>inline-size</c> containers. As with
/// <see cref="MediaMatch"/>, a plain bool would let <c>not</c> turn a condition the engine cannot honour
/// into one that matches everything. The operators <c>!</c>, <c>&amp;</c> and <c>|</c> of <c>bool?</c>
/// are three-valued logic: <c>not</c> unknown is unknown, unknown <c>and</c> false is false, unknown
/// <c>or</c> true is true. Chromium is stricter: there a query with anything unknown in it never
/// applies, whatever the rest of it says.
/// </para>
/// <para>
/// A list of conditions has to tell two kinds of unknown apart. A condition the engine cannot judge
/// leaves the rule to the others. For one outside the grammar CSS drops the rule, so the grammar of all of
/// them is checked before any is evaluated.
/// </para>
/// </remarks>
public sealed partial class CssStyleEngine
{
    /// <summary>
    /// Evaluates an <c>@container</c> prelude for (<paramref name="element"/>,
    /// <paramref name="pseudoElement"/>): a list of conditions, one of which has to be true. Returns
    /// <c>false</c> (rule dropped) when none is, and also when one is outside the grammar, whatever the
    /// others say.
    /// </summary>
    private bool EvaluateContainerQuery(string prelude, DomElement element, string? pseudoElement)
    {
        // Nearly every prelude is a single condition, and this runs for each element its rules could match.
        if (!prelude.Contains(','))
            return EvaluateSingleContainerQuery(prelude, element, pseudoElement);

        // On its own, a condition outside the grammar is unknown, and the rule does not apply either.
        var members = CssSyntax.SplitTopLevel(prelude, ',').ToList();
        if (members.Count > 1 && !members.TrueForAll(IsInGrammar))
            return false;

        foreach (var member in members)
        {
            if (EvaluateSingleContainerQuery(member, element, pseudoElement))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Evaluates one member of an <c>@container</c> prelude's list: resolves the query container and tests
    /// the condition against it. Returns <c>false</c> when no container matches or the condition is unknown.
    /// </summary>
    private bool EvaluateSingleContainerQuery(string member, DomElement element, string? pseudoElement)
    {
        var (name, condition) = SplitContainerName(member);
        if (name is not null)
        {
            if (!IsContainerName(name))
                return false;

            // From here on this is the name itself, and not the way it is written.
            name = RendererStyleQueries.UnescapeIdentifier(name);
        }

        // A name alone asks nothing of its container, so any element with the name will do, whatever its
        // container-type.
        if (condition.Length == 0)
            return name is not null && FindStyleQueryContainer(element, pseudoElement, name) is not null;

        // A size container needs container-type: size/inline-size; a STYLE container does not —
        // css-contain-3 makes every element a style query container. So the two are resolved
        // separately and a style-only query still evaluates when no size container exists.
        var sizeContainer = FindQueryContainer(element, pseudoElement, name);
        var styleContainer = FindStyleQueryContainer(element, pseudoElement, name);

        if (sizeContainer is null && styleContainer is null)
            return false;

        // Only here, where nothing is left to negate it, does unknown count as false.
        return AskContainers(condition, name, sizeContainer, styleContainer) ?? false;
    }

    /// <summary>
    /// Evaluates a condition against the containers found for its query. If the size container lacks an
    /// axis that the query needs, all of the query, also for the size it has, is asked again of the next
    /// one further out that lacks none. Every size in it is unknown if there is none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Which axes a query needs shows only as its features are read. A query for only the size that the
    /// container has gets its answer then, and does not pay for a search further out.
    /// </para>
    /// <para>
    /// Not inlined, for two reasons. The search in the caller goes up the tree recursively, and would
    /// take the room for all of this on the stack at every level. And the JIT compiles a second search
    /// next to that one badly: a query for a height that no container has took half as long again.
    /// </para>
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool? AskContainers(
        string condition, string? name, ContainerBox? sizeContainer, DomElement? styleContainer)
    {
        var containers = new QueryContainers { Size = sizeContainer, Style = styleContainer };
        var answer = EvaluateContainerCondition(condition, ref containers);
        if (sizeContainer is null || !LacksAxis(sizeContainer, containers.Needed))
            return answer;

        containers.Size = FindQueryContainer(sizeContainer.Element, null, name, containers.Needed);
        return EvaluateContainerCondition(condition, ref containers);
    }

    /// <summary>
    /// Finds the style query container for (<paramref name="element"/>,
    /// <paramref name="pseudoElement"/>): the nearest ancestor whose <c>container-name</c> includes
    /// <paramref name="name"/>, or simply the nearest ancestor when the query is unnamed. Unlike a
    /// size container this needs no <c>container-type</c> — css-contain-3 §"Style Container
    /// Features" makes every element a style container.
    /// </summary>
    private DomElement? FindStyleQueryContainer(DomElement element, string? pseudoElement, string? name)
    {
        var start = InheritanceParent(element, pseudoElement);
        if (name is null)
            return start;

        for (var ancestor = start; ancestor is not null; ancestor = ParentOf(ancestor))
        {
            var cascade = GetCascadedDeclarationMap(ancestor, null, includeInlineStyle: true);
            var names = ResolveContainerProperty(ancestor, cascade, "container-name", out var source);
            if (ContainerNameMatches(names, name))
                return ancestor;

            // The elements in between inherit the same names.
            ancestor = source;
        }

        return null;
    }

    /// <summary>Splits an optional leading <c>&lt;container-name&gt;</c> off a container condition. A
    /// leading identifier that is not <c>not</c>/<c>and</c>/<c>or</c> and not the start of a
    /// parenthesised query is the name, as it is written; the remainder is the condition, which is empty if
    /// there is only a name.</summary>
    private static (string? Name, string Condition) SplitContainerName(string member)
    {
        var text = CssSyntax.TrimPreservingEscapes(member);
        if (text.Length == 0 || text[0] == '(')
            return (null, text);

        var i = EndOfWord(text, 0);
        var first = text[..i];
        if (IsCombinator(first))
            return (null, text);

        // An identifier immediately followed by '(' is a FUNCTION, not a container name —
        // `@container style(--x: y)` queries an unnamed container, it does not name one "style".
        // Reading it as a name sent the lookup hunting for container-name: style, found nothing,
        // and made every style query false.
        if (i < text.Length && text[i] == '(')
            return (null, text);

        return (first, text[i..].TrimStart());
    }

    /// <summary>The parser trims a value without regard to an escape at its end, and leaves <c>main\</c> of
    /// <c>main\ </c>. This puts the space back that the escape needs.</summary>
    private static string RestoreEscapedSpace(string text) => text.EndsWith('\\') ? text + " " : text;

    /// <summary>The index behind the word at <paramref name="start"/>, which ends before white space or a
    /// parenthesis, but not before one that is part of an escape.</summary>
    private static int EndOfWord(string text, int start)
    {
        var i = start;
        while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '(')
            i = SkipCharacter(text, i);
        return i;
    }

    /// <summary>The index behind the character at <paramref name="index"/>, or behind the escape that
    /// starts there.</summary>
    private static int SkipCharacter(string text, int index) =>
        CssSyntax.IsValidEscape(text, index) ? CssSyntax.ConsumeEscape(text, index) : index + 1;

    /// <summary>
    /// Whether a word is a <c>&lt;container-name&gt;</c>, in a query or in a declaration: an identifier
    /// other than <c>none</c>, <c>and</c>, <c>or</c>, <c>not</c>, <c>default</c> and the CSS-wide keywords,
    /// also if one of them is written with an escape. The name of a layer can be any identifier, these
    /// included.
    /// </summary>
    private static bool IsContainerName(string word) => IsCustomIdentifier(word) && !IsCombinator(word);

    /// <summary>Whether <paramref name="word"/> is an identifier that a page can choose, for which <c>none</c> is taken.</summary>
    private static bool IsCustomIdentifier(string word)
    {
        if (!CssLayerNameMetadata.IsValidSegment(word))
            return false;

        // The CSS-wide keywords are listed, as IsCssWideKeyword trims. Escaped white space is part of the name,
        // so `\ initial` is one. Nor does it know `revert-rule`, which the engine does not support.
        return RendererStyleQueries.UnescapeIdentifier(word).ToLowerInvariant() is not (
            "none" or "default" or
            "initial" or "inherit" or "unset" or "revert" or "revert-layer" or "revert-rule");
    }

    /// <summary>
    /// The axes that the size features of a query need a container to have. The inline axis is not among
    /// them, as every size container has it. It is up to the writing mode of the container which of the two
    /// physical axes that is.
    /// </summary>
    [Flags]
    private enum ContainerAxes
    {
        None = 0,
        Width = 1,
        Height = 2,
        Block = 4,
    }

    /// <summary>
    /// An element that is a size container, with its sizes, each null if it needs layout. An
    /// <c>inline-size</c> container has no block axis.
    /// </summary>
    private sealed record ContainerBox(DomElement Element, double? Width, double? Height, bool HasBlockAxis)
    {
        /// <summary>
        /// Which of the two sizes is on its inline axis, or <see cref="ContainerAxes.None"/> while no query
        /// has asked: see <see cref="InlineAxisOf"/>.
        /// </summary>
        public ContainerAxes InlineAxis { get; set; }

        /// <summary>
        /// The root, whose font size a <c>rem</c> is, or null while no bound with one has been read. What makes it
        /// out of date drops the container too.
        /// </summary>
        public DomElement? Root;
    }

    /// <summary>The containers a query is asked of, and what it turned out to need of them.</summary>
    private struct QueryContainers
    {
        /// <summary>The container for the size features, or null if there is none.</summary>
        public ContainerBox? Size;

        /// <summary>The container for the <c>style()</c> queries, or null if there is none.</summary>
        public DomElement? Style;

        /// <summary>
        /// The axes that the size features have asked for. Where <see cref="Size"/> lacks one of them, the
        /// answer does not count.
        /// </summary>
        public ContainerAxes Needed;
    }

    /// <summary>
    /// Finds the query container for (<paramref name="element"/>, <paramref name="pseudoElement"/>):
    /// the nearest ancestor establishing a size container (<c>container-type: size</c> or
    /// <c>inline-size</c>, alone or with <c>scroll-state</c> and <c>anchored</c>) whose
    /// <c>container-name</c> includes <paramref name="name"/> when one is given. For a pseudo-element the
    /// search includes the originating element itself (the pseudo is its child); for a real element it
    /// starts at the parent. Returns the container's resolved content-box sizes, or <c>null</c> when none
    /// is found. A container that lacks one of the <paramref name="needed"/> axes does not do.
    /// </summary>
    private ContainerBox? FindQueryContainer(
        DomElement element, string? pseudoElement, string? name, ContainerAxes needed = ContainerAxes.None)
    {
        var start = InheritanceParent(element, pseudoElement);
        for (var ancestor = start; ancestor is not null; ancestor = ParentOf(ancestor))
        {
            var cascade = GetCascadedDeclarationMap(ancestor, null, includeInlineStyle: true);
            if (AsQueryContainer(ancestor, cascade, name, needed, out var source) is { } container)
                return container;

            // The elements in between inherit what does not fit.
            ancestor = source;
        }

        return null;
    }

    /// <summary>
    /// <paramref name="element"/>, whose cascade is <paramref name="cascade"/>, as a container that
    /// <see cref="FindQueryContainer"/> looks for, or null if it is none. What does not fit then comes from
    /// <paramref name="source"/>. Not inlined: that search goes up the tree recursively, and would take more
    /// room on the stack at every level.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ContainerBox? AsQueryContainer(
        DomElement element, CascadedDeclarations cascade, string? name, ContainerAxes needed, out DomElement source)
    {
        source = element;
        if (!cascade.Values.ContainsKey("container-type") && !cascade.DeclaresAll)
            return null; // Like most elements, which need no closer look.

        var container = cascade.Container ??= CreateContainer(element, cascade, out source);
        if (container is null)
            return null;

        // Another element can have an axis that this one lacks, even if it has the type from the same source:
        // that is up to the writing mode.
        source = element;
        if (LacksAxis(container, needed))
            return null;

        return name is null ||
            ContainerNameMatches(ResolveContainerProperty(element, cascade, "container-name", out source), name)
            ? container
            : null;
    }

    /// <summary>
    /// The size container that <paramref name="element"/> is by its cascade, <paramref name="cascade"/>, or
    /// null if its type, which comes from <paramref name="source"/>, makes it none.
    /// </summary>
    private ContainerBox? CreateContainer(DomElement element, CascadedDeclarations cascade, out DomElement source)
    {
        var type = ResolveContainerProperty(element, cascade, "container-type", out source);
        var hasBlockAxis = HasKeyword(type, "size");
        if (!hasBlockAxis && !HasKeyword(type, "inline-size"))
            return null;

        return new ContainerBox(element, SizeOf("width"), SizeOf("height"), hasBlockAxis);

        double? SizeOf(string property)
        {
            var size = ResolveContainerProperty(element, cascade, property, out var declaring);
            return ResolveContainerLength(size, declaring);
        }
    }

    /// <summary>
    /// The value of <paramref name="property"/>, which is a container's name, type, width or height, that a
    /// query finds on <paramref name="element"/>, whose cascade is <paramref name="cascade"/>: as
    /// <see cref="SubstitutedValueOf"/> has it, but the parent's for <c>inherit</c>. Another CSS-wide keyword
    /// is returned as it is, which is neither a name nor a type nor a length.
    /// </summary>
    /// <param name="source">
    /// The element it comes from. A search that it does not fit goes on from there, as the elements in between
    /// have the same: to follow <c>inherit</c> from each of them would make a deep tree slow.
    /// </param>
    private string? ResolveContainerProperty(
        DomElement element, CascadedDeclarations cascade, string property, out DomElement source)
    {
        source = element;
        while (true)
        {
            var value = SubstitutedValueOf(source, cascade, property);
            if (!IsKeyword(value, "inherit") || ParentOf(source) is not { } parent)
                return value;

            source = parent;
            cascade = GetCascadedDeclarationMap(parent, null, includeInlineStyle: true);
        }
    }

    /// <summary>Whether <paramref name="keyword"/> is one of those in <paramref name="type"/>, the value of a
    /// <c>container-type</c>.</summary>
    private static bool HasKeyword(ReadOnlySpan<char> type, string keyword)
    {
        // Without separators it is split at white space.
        foreach (var range in type.SplitAny([]))
        {
            if (type[range].Equals(keyword, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="container"/> lacks one of the <paramref name="needed"/> axes. An
    /// <c>inline-size</c> container has only its inline axis, which is the width, or in a vertical writing
    /// mode the height.
    /// </summary>
    private bool LacksAxis(ContainerBox container, ContainerAxes needed)
    {
        if (container.HasBlockAxis)
            return false;

        // The writing mode is looked for only where the answer is up to it.
        return needed switch
        {
            ContainerAxes.None => false,
            ContainerAxes.Width or ContainerAxes.Height => needed != InlineAxisOf(container),
            _ => true,
        };
    }

    /// <summary>
    /// Which of the two sizes of <paramref name="container"/> is on its inline axis: the width, or in a
    /// vertical writing mode the height.
    /// </summary>
    private ContainerAxes InlineAxisOf(ContainerBox container)
    {
        // The answer can be kept here without a look at the generation: what makes it out of date drops the
        // container too.
        if (container.InlineAxis == ContainerAxes.None)
            container.InlineAxis = FlowOf(container.Element).IsVertical ? ContainerAxes.Height : ContainerAxes.Width;
        return container.InlineAxis;
    }

    /// <summary>
    /// Whether a declared <c>container-name</c> includes <paramref name="queryName"/>, in which the escapes
    /// are resolved. CSS compares names as identifiers: with regard to case, and by the characters that an
    /// escape stands for.
    /// </summary>
    private static bool ContainerNameMatches(string? declaredNames, string queryName)
    {
        if (declaredNames is null)
            return false;

        // This is asked of one ancestor after the other, and most of them have other names. Only an escape
        // can keep a name from being found in the text.
        if (!declaredNames.Contains('\\') && !declaredNames.Contains(queryName, StringComparison.Ordinal))
            return false;

        foreach (var word in SplitContainerNames(RestoreEscapedSpace(declaredNames)))
        {
            // The declared word has to be a name as well: `5main` is none, and `\35 main` does not find it.
            if (RendererStyleQueries.UnescapeIdentifier(word) == queryName && IsContainerName(word))
                return true;
        }

        return false;
    }

    /// <summary>The words of a <c>container-name</c>, as they are written. White space ends a word, unless it
    /// is part of an escape.</summary>
    private static List<string> SplitContainerNames(string value)
    {
        var words = new List<string>();
        for (var i = 0; i < value.Length; i++)
        {
            var start = i;
            while (i < value.Length && !char.IsWhiteSpace(value[i]))
                i = SkipCharacter(value, i);

            if (i > start)
                words.Add(value[start..i]);
        }

        return words;
    }

    /// <summary>Resolves a size that a container has from <paramref name="declaring"/>, which is itself or an
    /// element it inherits from, to a content-box pixel length, or <c>null</c> when it needs layout
    /// (<c>auto</c>/percentage) or does not parse.</summary>
    private double? ResolveContainerLength(string? value, DomElement declaring)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var v = value.Trim();
        if (v.Equals("auto", StringComparison.OrdinalIgnoreCase) || v.Contains('%'))
            return null;
        DomElement? root = null;
        var px = ContainerLengthToPixels(v, declaring, ref root);
        return double.IsNaN(px) ? null : Math.Max(0, px);
    }

    /// <summary>
    /// The pixels of a bound or of a declared size, or NaN if the engine cannot read it. Both are read here, so that
    /// the two sides of a comparison agree on the viewport and on the font sizes.
    /// </summary>
    /// <param name="element">The element whose font size an <c>em</c> is.</param>
    /// <param name="root">
    /// The root, whose font size a <c>rem</c> is. If it is null it is looked for once there is a <c>rem</c>: it can be
    /// far up, and with shadow trees on the way that takes some time.
    /// </param>
    private double ContainerLengthToPixels(string length, DomElement element, ref DomElement? root)
    {
        // Only a font size that counts is looked for: that of an element can take the cascades of all around it.
        double? em = null, rem = null;
        for (var index = IndexOfEm(0); index >= 0; index = IndexOfEm(index + 2))
        {
            if (index > 0 && length[index - 1] is 'r' or 'R')
                rem ??= RendererFontSizeOf(root ??= RootOf(element)).Calculated;
            else
                em ??= RendererFontSizeOf(element).Calculated;
        }

        var (width, height) = (_environment.ViewportWidth, _environment.ViewportHeight);
        if (em is null && rem is null)
            return CssLengthParser.ParseToPixels(length, width, height);

        // Where a rem is 100px, 8.2rem come out as 819.9999999999999px, and 820px would be more than that.
        var px = CssLengthParser.ParseToPixels(length, width, height, rootWritingMode: null, em ?? 0, rem ?? 0);
        return Math.Round(px, 6);

        int IndexOfEm(int start) => length.IndexOf("em", start, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Condition evaluation ---------------------------------------------

    /// <summary>
    /// Bounds <c>@container</c> condition nesting. Every recursion step consumes at least one
    /// character of the prelude, so no real query comes close to this; the cap exists because a
    /// .NET stack overflow cannot be caught and kills the process outright, so a future grammar gap
    /// must degrade to "query unknown" (the rule is dropped) rather than take the host down.
    /// </summary>
    private const int MaxContainerConditionDepth = 32;

    /// <summary>
    /// Evaluates a condition. One outside the grammar is unknown as a whole, whatever the queries in it
    /// say: CSS drops a rule with such a condition, and reads one in parentheses as
    /// <c>&lt;general-enclosed&gt;</c>.
    /// </summary>
    private bool? EvaluateContainerCondition(string condition, ref QueryContainers containers, int depth = 0)
    {
        if (depth > MaxContainerConditionDepth)
            return null;

        var tokens = TokenizeContainerCondition(condition);
        if (!IsInGrammar(tokens))
            return null;

        if (tokens.Count == 2)
            return !EvaluateContainerGroup(tokens[1], ref containers, depth);

        // Every query is evaluated, also once the answer is certain: each may need an axis.
        var answer = EvaluateContainerGroup(tokens[0], ref containers, depth);
        for (var i = 2; i < tokens.Count; i += 2)
        {
            var next = EvaluateContainerGroup(tokens[i], ref containers, depth);
            answer = IsKeyword(tokens[i - 1], "or") ? answer | next : answer & next;
        }

        return answer;
    }

    /// <summary>
    /// Whether an <c>@container</c> prelude is valid, which takes every member of its list to be in the grammar.
    /// Without that the rule applies to no element.
    /// </summary>
    private static bool IsValidContainerPrelude(string prelude) =>
        CssSyntax.SplitTopLevel(prelude, ',').All(IsInGrammar);

    /// <summary>
    /// Whether one member of an <c>@container</c> prelude's list is in the grammar: a name, a condition, or
    /// both. A condition the engine cannot judge, such as <c>(foo: 1)</c>, is in it all the same.
    /// </summary>
    private static bool IsInGrammar(string member)
    {
        var (name, condition) = SplitContainerName(member);
        if (name is not null && !IsContainerName(name))
            return false;

        return (name is not null && condition.Length == 0) || IsInGrammar(TokenizeContainerCondition(condition));
    }

    /// <summary>
    /// Whether the tokens of a condition are in the grammar, which is <c>not &lt;query-in-parens&gt;</c>, or
    /// <c>&lt;query-in-parens&gt;</c> joined by only <c>and</c> or only <c>or</c>.
    /// </summary>
    private static bool IsInGrammar(List<string> tokens)
    {
        if (tokens.Count == 2)
            return IsKeyword(tokens[0], "not") && IsQueryInParens(tokens[1]);

        // The queries have the even places, the last one included, and one and the same operator has
        // the places between them.
        if (tokens.Count % 2 == 0)
            return false;

        var op = tokens.Count > 1 && IsKeyword(tokens[1], "or") ? "or" : "and";
        for (var i = 0; i < tokens.Count; i++)
        {
            if (i % 2 == 0 ? !IsQueryInParens(tokens[i]) : !IsKeyword(tokens[i], op))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether a token of <see cref="TokenizeContainerCondition"/> is a <c>&lt;query-in-parens&gt;</c>:
    /// a group in parentheses or a function token, whatever is asked in it. A word is none, not even
    /// the name of a feature: a condition with one, such as that of
    /// <c>(width > 5px and height > 5px)</c>, is outside the grammar.
    /// </summary>
    private static bool IsQueryInParens(string token) => token.StartsWith('(') || IsFunctionToken(token);

    /// <summary>Splits a condition into top-level tokens: parenthesised groups (nesting respected),
    /// function tokens, and the <c>and</c>/<c>or</c>/<c>not</c> keywords between them, in which an escape
    /// is resolved. A token with a parenthesis ends where that is closed; there are no tokens at all if one
    /// never is.</summary>
    private static List<string> TokenizeContainerCondition(string s)
    {
        var tokens = new List<string>();
        var i = 0;
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i]))
            {
                i++;
                continue;
            }

            var start = i;
            i = EndOfWord(s, i);

            // Parentheses are a group of their own, or right behind a word the argument list of a
            // function token. Splitting `style` from its `(...)` would leave the argument looking like
            // a nested condition.
            if (i < s.Length && s[i] == '(')
            {
                i = MatchParen(s, i);
                if (i < 0)
                    return [];
            }

            var token = s[start..i];
            tokens.Add(IsCombinator(token) ? RendererStyleQueries.UnescapeIdentifier(token) : token);
        }

        return tokens;
    }

    /// <summary>Evaluates a single <c>&lt;query-in-parens&gt;</c>.</summary>
    private bool? EvaluateContainerGroup(string group, ref QueryContainers containers, int depth)
    {
        var inner = group.Trim();

        // style(...) is a feature, not a nesting group — check before unwrapping parentheses, or
        // its argument would be mistaken for a nested condition.
        if (TryReadStyleFeature(inner, out var styleFeature))
            return EvaluateStyleFeature(styleFeature, containers.Style);

        // Any other lone query function — anchored(), scroll-state(), a future one — is
        // <general-enclosed> in css-conditional-5 and unknown, exactly like an unsupported
        // feature. It has to be answered here rather than treated as nesting: its argument list is
        // parenthesised but is not a container condition, so recursing re-tokenized the identical
        // single token forever.
        if (IsFunctionToken(inner) || !TryUnwrapGroup(inner, out var unwrapped))
            return null;

        inner = unwrapped;

        if (TryReadStyleFeature(inner, out styleFeature))
            return EvaluateStyleFeature(styleFeature, containers.Style);

        if (IsFunctionToken(inner))
            return null;

        // A nested query (a parenthesised group, or an and/or/not combination) recurses; otherwise
        // this is a single size feature.
        if (IsNestedCondition(inner))
            return EvaluateContainerCondition(inner, ref containers, depth + 1);

        return EvaluateSizeFeature(inner, ref containers);
    }

    /// <summary>
    /// Distinguishes a nested <c>&lt;container-condition&gt;</c> from a single
    /// <c>&lt;size-feature&gt;</c>, given a <c>&lt;query-in-parens&gt;</c> whose wrapping
    /// parentheses have been removed. A condition either opens another group or joins groups with a
    /// top-level <c>and</c>/<c>or</c>/<c>not</c>; a size feature does neither. Testing for a bare
    /// <c>(</c> instead misread the value function in <c>width = calc(100px + 10rem)</c> as
    /// nesting, and re-tokenizing that produced the same token at every level — an unbounded
    /// recursion that took the process down with it.
    /// </summary>
    private static bool IsNestedCondition(string inner)
    {
        // A leading '(' that never closes is malformed, not nesting. Recursing on it would hand the
        // same unbalanced text back to the tokenizer unchanged; treating it as a size feature makes
        // the query unknown, which is how every other unparsable prelude already behaves.
        if (inner.StartsWith('(') && MatchParen(inner, 0) > 0)
            return true;

        foreach (var token in TokenizeContainerCondition(inner))
        {
            if (IsCombinator(token))
                return true;
        }

        return false;
    }

    /// <summary>Whether a word is an operator, which can be written with an escape. Escaped white space is
    /// part of the word, so that <c>not\ </c> is none.</summary>
    private static bool IsCombinator(string token) =>
        ReadIdentifier(token) is { } word &&
        (word.Equals("and", StringComparison.OrdinalIgnoreCase) ||
         word.Equals("or", StringComparison.OrdinalIgnoreCase) ||
         word.Equals("not", StringComparison.OrdinalIgnoreCase));

    /// <summary>Strips the parentheses of a <c>( … )</c> group, or reports false when
    /// <paramref name="text"/> is not one — including when a leading <c>(</c> is closed before the
    /// end, as in <c>(width) and (height)</c>, where stripping both ends would splice two groups
    /// into one malformed condition.</summary>
    private static bool TryUnwrapGroup(string text, out string inner)
    {
        inner = string.Empty;
        if (text.Length == 0 || text[0] != '(' || MatchParen(text, 0) != text.Length)
            return false;

        inner = text[1..^1].Trim();
        return true;
    }

    /// <summary>True when <paramref name="text"/> is exactly one function token — an identifier
    /// followed by a parenthesised argument list that closes at the end of the string.</summary>
    private static bool IsFunctionToken(string text) => TryReadFunction(text, out _, out _);

    /// <summary>Reads a whole-string <c>name(args)</c> function token, and resolves the escapes in the
    /// name. The parenthesis comes right behind the name: <c>not (width)</c> and <c>style (--flag: on)</c>
    /// are a word and a group, and <c>not(width)</c> is a function that happens to be named like the
    /// operator.</summary>
    private static bool TryReadFunction(string text, out string name, out string arguments)
    {
        name = string.Empty;
        arguments = string.Empty;

        var open = EndOfWord(text, 0);
        if (open == text.Length || text[open] != '(' || ReadIdentifier(text[..open]) is not { } identifier ||
            MatchParen(text, open) != text.Length)
            return false;

        name = identifier;
        arguments = text[(open + 1)..^1].Trim();
        return true;
    }

    /// <summary>
    /// Reads a word as an identifier: what it stands for, with its escapes resolved, or null if it is no
    /// identifier.
    /// </summary>
    private static string? ReadIdentifier(string word)
    {
        if (!word.Contains('\\'))
            return IsMediaIdent(word) ? word : null;

        // An escape counts as a letter, whatever it stands for: `\35 main` is an identifier, `5main` is not.
        var letters = new StringBuilder(word.Length);
        for (var i = 0; i < word.Length; i = SkipCharacter(word, i))
            letters.Append(CssSyntax.IsValidEscape(word, i) ? 'x' : word[i]);

        return IsMediaIdent(letters.ToString()) ? RendererStyleQueries.UnescapeIdentifier(word) : null;
    }

    /// <summary>Returns the index just past the <c>)</c> closing the <c>(</c> at
    /// <paramref name="open"/>, or <c>-1</c> when the parentheses never balance. A parenthesis in a
    /// string does not count: a condition cut there would not fit the grammar.</summary>
    private static int MatchParen(string text, int open)
    {
        var close = CssSyntax.FindMatching(text, open, '(', ')');
        return close < 0 ? -1 : close + 1;
    }

    /// <summary>Reads the body of a <c>style(...)</c> query, or reports false when
    /// <paramref name="group"/> is not one.</summary>
    private static bool TryReadStyleFeature(string group, out string feature)
    {
        feature = string.Empty;
        if (!TryReadFunction(group, out var name, out var arguments) ||
            !name.Equals("style", StringComparison.OrdinalIgnoreCase))
            return false;

        feature = arguments;
        return feature.Length > 0;
    }

    /// <summary>
    /// Evaluates a <c>style(--name: value)</c> query against <paramref name="container"/>.
    /// <para>
    /// Only the custom-property form is supported. A registered (<c>@property</c>) or plain custom
    /// property is looked up on the container, its <c>contrast-color()</c> resolved, and compared
    /// to the queried value after whitespace normalisation — css-contain-3 compares computed
    /// values, and for a custom property that is its token stream. A property the container does not
    /// have is a mismatch. Any other query, one naming a non-custom property or giving no value, is
    /// unknown, so that neither it nor its negation applies a declaration on a guess.
    /// </para>
    /// </summary>
    private bool? EvaluateStyleFeature(string feature, DomElement? container)
    {
        if (container is null)
            return null;

        var colon = feature.IndexOf(':');
        if (colon < 0)
            return null;

        var name = feature[..colon].Trim();
        var expected = feature[(colon + 1)..].Trim();
        if (!name.StartsWith("--", StringComparison.Ordinal) || expected.Length == 0)
            return null;

        var actual = ResolveStyleQueryProperty(container, name);
        if (actual is null)
            return false;

        // A registered <color> property computes to an absolute colour, so `white` and
        // `rgb(255, 255, 255)` are the same computed value and must compare equal. Colour
        // comparison first, then the token-stream comparison an unregistered property gets.
        if (CssValueParser.TryParseColor(actual, out var actualColor) &&
            CssValueParser.TryParseColor(expected, out var expectedColor))
        {
            return actualColor == expectedColor;
        }

        return NormalizeStyleQueryValue(actual) == NormalizeStyleQueryValue(expected);
    }

    /// <summary>
    /// The value of a custom property on the container of a style query, or null if it has none.
    /// <para>
    /// This is the property as it is resolved for the container's own style, and deliberately not read
    /// from <c>GetComputedStyle</c>: this runs <em>during</em> style computation, and re-entering the
    /// full computation for an ancestor would recurse. Custom properties are resolved from the cascades
    /// of the container and of its ancestors, which never ask about an element inside it.
    /// </para>
    /// </summary>
    private string? ResolveStyleQueryProperty(DomElement container, string name)
    {
        var value = GetResolvedCustomProperties(container, CollectCustomPropertyRegistrations()).GetValueOrDefault(name);
        return string.IsNullOrWhiteSpace(value) || value == CustomPropertyInvalidMarker
            ? null
            : CssContrastColor.ResolveFunctions(value.Trim());
    }

    /// <summary>Collapses internal whitespace and lower-cases, so <c>rgb(255, 255, 255)</c> and
    /// <c>rgb(255 255 255)</c>-style spacing differences do not defeat the comparison.</summary>
    private static string NormalizeStyleQueryValue(string value)
    {
        var sb = new StringBuilder(value.Length);
        var lastWasSpace = false;
        foreach (var ch in value.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                lastWasSpace = true;
                continue;
            }

            if (lastWasSpace && sb.Length > 0 && ch != ',' && ch != ')')
                sb.Append(' ');
            lastWasSpace = false;
            sb.Append(char.ToLowerInvariant(ch));
        }

        return sb.ToString();
    }

    private bool? EvaluateSizeFeature(string feature, ref QueryContainers containers)
    {
        var f = feature.Trim();

        string name;
        List<(MediaFeatureRange Range, string Value)> bounds;

        // Plain / min- / max- colon form: `width: 200px`, `min-width: 200px`, `max-width: 200px`.
        var colon = f.IndexOf(':');
        if (colon >= 0)
        {
            name = f[..colon].Trim().ToLowerInvariant();
            var prefix = MediaFeatureRange.Plain;
            if (name.StartsWith("min-", StringComparison.Ordinal))
            {
                prefix = MediaFeatureRange.Min;
                name = name[4..];
            }
            else if (name.StartsWith("max-", StringComparison.Ordinal))
            {
                prefix = MediaFeatureRange.Max;
                name = name[4..];
            }

            bounds = [(prefix, f[(colon + 1)..])];
        }
        // Range form with comparison operators: `width > 1px`, `200px <= width`, `1px < width < 5px`.
        else if (!TryParseRangeCondition(f, out name, out bounds))
        {
            // Boolean form: `(width)` is true when the size is known and non-zero.
            return TryGetAxisSize(f.ToLowerInvariant(), ref containers, out var extent)
                ? extent is > 0
                : null;
        }

        // A malformed range has no bounds.
        if (bounds.Count == 0 || !TryGetAxisSize(name, ref containers, out var size))
            return null;

        var container = containers.Size!;
        var matches = true;
        foreach (var (range, value) in bounds)
        {
            // Read every bound, also once one has failed: `(200px < width < 50%)` is unknown.
            if (ParseFeatureLength(value, container) is not { } bound)
                return null;

            // A size that needs layout satisfies no bound: false and not unknown, see the remarks above.
            matches &= size is { } actual &&
                CompareBound(actual, bound, range, equalityEpsilon: 0.5) == MediaMatch.Match;
        }

        return matches;
    }

    /// <summary>
    /// The container's size on the axis the feature <paramref name="name"/> asks about, or null if it
    /// needs layout. Returns false, which makes the feature unknown, for a name the engine does not
    /// evaluate and where there is no container. Notes what axis the container has to have for it.
    /// </summary>
    private bool TryGetAxisSize(string name, ref QueryContainers containers, out double? size)
    {
        size = null;
        if (containers.Size is not { } container)
            return false;

        switch (name)
        {
            case "width":
                containers.Needed |= ContainerAxes.Width;
                size = container.Width;
                return true;
            case "height":
                containers.Needed |= ContainerAxes.Height;
                size = container.Height;
                return true;
            case "inline-size":
                size = IsHorizontal() ? container.Width : container.Height;
                return true;
            case "block-size":
                containers.Needed |= ContainerAxes.Block;
                size = IsHorizontal() ? container.Height : container.Width;
                return true;
            case "aspect-ratio" or "orientation":
                // The engine does not evaluate these two. They take both axes though, which decides what
                // container the rest of the query is asked of.
                containers.Needed |= ContainerAxes.Width | ContainerAxes.Height;
                return false;
            default:
                return false;
        }

        // The writing mode is looked for only where the answer is up to it.
        bool IsHorizontal() =>
            container.Width == container.Height || InlineAxisOf(container) == ContainerAxes.Width;
    }

    /// <summary>
    /// The pixels of a bound for <paramref name="container"/>, or null if the engine cannot read it: a
    /// percentage, a container unit, a viewport unit without a viewport, or no length at all.
    /// </summary>
    private double? ParseFeatureLength(string value, ContainerBox container)
    {
        var v = value.Trim();
        if (v.Length == 0 || v.Contains('%'))
            return null;
        var px = ContainerLengthToPixels(v, container.Element, ref container.Root);
        return double.IsNaN(px) ? null : px;
    }
}
