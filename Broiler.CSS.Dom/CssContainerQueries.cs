using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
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
/// What the engine cannot judge is not false but <em>unknown</em>, which is null in the
/// <c>bool?</c> of the methods below: a feature it does not know, a malformed range, a bound it cannot
/// read (one in percent or container units, or in viewport units where there is no viewport), a query
/// function it does not support, a condition outside the grammar, and every size in a query that needs
/// axes no container has, such as width and height where all are <c>inline-size</c> containers. As with
/// <see cref="CssMediaQueries.MediaMatch"/>, a plain bool would let <c>not</c> turn a condition the engine cannot honour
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
internal sealed class CssContainerQueries(CssStyleEngine engine)
{
    // How many queries on this thread wait for the cascade of an ancestor. That can have queries of its own, which
    // ask the next ancestor.
    [ThreadStatic]
    private static int _waitingQueries;

    /// <summary>After how many queries that wait for each other all ancestors have their cascades first.</summary>
    private const int WaitingQueriesPerWalk = 16;

    /// <summary>
    /// Evaluates an <c>@container</c> prelude for (<paramref name="element"/>,
    /// <paramref name="pseudoElement"/>): a list of conditions, one of which has to be true. Returns
    /// <c>false</c> (rule dropped) when none is, and also when one is outside the grammar, whatever the
    /// others say.
    /// </summary>
    /// <remarks>
    /// A query asks for the cascades of only those ancestors that it needs, and each of these can do the same. In a
    /// deep tree where every level has a query, that would take more and more of the stack, up to an overflow. So
    /// from a certain depth on, the cascades of all ancestors are computed first, from the outermost down.
    /// </remarks>
    internal bool EvaluateContainerQuery(string prelude, DomElement element, string? pseudoElement)
    {
        _waitingQueries++;
        try
        {
            // Every so often and not once: a host that changes the sheets in the meantime has the memo cleared, and
            // what is asked next goes up the tree again.
            if (_waitingQueries % WaitingQueriesPerWalk == 0)
                CascadeAncestors(element, pseudoElement);

            return IsAnyConditionTrue(prelude, element, pseudoElement);
        }
        finally
        {
            _waitingQueries--;
        }
    }

    /// <summary>
    /// Has the cascades of all ancestors of (<paramref name="element"/>, <paramref name="pseudoElement"/>) memoized, each
    /// after those further out, so that its queries find what they need.
    /// </summary>
    private void CascadeAncestors(DomElement element, string? pseudoElement)
    {
        var ancestors = new List<DomElement>();
        for (var ancestor = engine.InheritanceParent(element, pseudoElement); ancestor is not null; ancestor = engine.ParentOf(ancestor))
            ancestors.Add(ancestor);

        for (var index = ancestors.Count - 1; index >= 0; index--)
            engine.GetCascadedDeclarationMap(ancestors[index], null, includeInlineStyle: true);
    }

    /// <summary>Does what <see cref="EvaluateContainerQuery"/> does, whatever the depth.</summary>
    private bool IsAnyConditionTrue(string prelude, DomElement element, string? pseudoElement)
    {
        // Nearly every prelude is a single condition, and this runs for each element its rules could match.
        if (!prelude.Contains(','))
            return EvaluateSingleContainerQuery(prelude, element, pseudoElement);

        // On its own, a condition outside the grammar is unknown, and the rule does not apply either.
        var members = CssSyntax.SplitTopLevel(prelude, ',').ToList();
        if (members.Count > 1 && !members.TrueForAll(CssContainerQuerySyntax.IsInGrammar))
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
        var (name, condition) = CssContainerQuerySyntax.SplitContainerName(member);
        if (name is not null)
        {
            if (!CssContainerQuerySyntax.IsContainerName(name))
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
        var start = engine.InheritanceParent(element, pseudoElement);
        if (name is null)
            return start;

        for (var ancestor = start; ancestor is not null; ancestor = engine.ParentOf(ancestor))
        {
            var cascade = engine.GetCascadedDeclarationMap(ancestor, null, includeInlineStyle: true);
            var names = ResolveContainerProperty(ancestor, cascade, "container-name", out var source);
            if (CssContainerQuerySyntax.ContainerNameMatches(names, name))
                return ancestor;

            // The elements in between inherit the same names.
            ancestor = source;
        }

        return null;
    }

    /// <summary>The containers a query is asked of, and what it turned out to need of them.</summary>
    internal struct QueryContainers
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
        var start = engine.InheritanceParent(element, pseudoElement);
        for (var ancestor = start; ancestor is not null; ancestor = engine.ParentOf(ancestor))
        {
            var cascade = engine.GetCascadedDeclarationMap(ancestor, null, includeInlineStyle: true);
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
            CssContainerQuerySyntax.ContainerNameMatches(ResolveContainerProperty(element, cascade, "container-name", out source), name)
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

        double? SizeOf(string property) =>
            ResolveContainerLength(ResolveContainerProperty(element, cascade, property, out _));
    }

    /// <summary>
    /// The value of <paramref name="property"/>, which is a container's name, type, width or height, that a
    /// query finds on <paramref name="element"/>, whose cascade is <paramref name="cascade"/>: as
    /// <see cref="CssStyleEngine.SubstitutedValueOf"/> has it, but the parent's for <c>inherit</c>. Another CSS-wide keyword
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
            var value = engine.SubstitutedValueOf(source, cascade, property);
            if (!CssKeywords.IsKeyword(value, "inherit") || engine.ParentOf(source) is not { } parent)
                return value;

            source = parent;
            cascade = engine.GetCascadedDeclarationMap(parent, null, includeInlineStyle: true);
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
    internal ContainerAxes InlineAxisOf(ContainerBox container)
    {
        // The answer can be kept here without a look at the generation: what makes it out of date drops the
        // container too.
        if (container.InlineAxis == ContainerAxes.None)
            container.InlineAxis = engine.FlowOf(container.Element).IsVertical ? ContainerAxes.Height : ContainerAxes.Width;
        return container.InlineAxis;
    }

    /// <summary>Resolves a size that a container declares to a content-box pixel length, or <c>null</c>
    /// when it needs layout (<c>auto</c>/percentage) or does not parse.</summary>
    private double? ResolveContainerLength(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var v = value.Trim();
        if (v.Equals("auto", StringComparison.OrdinalIgnoreCase) || v.Contains('%'))
            return null;
        var px = CssLengthParser.ParseToPixels(v, engine.Environment.ViewportWidth, engine.Environment.ViewportHeight);
        return double.IsNaN(px) ? null : Math.Max(0, px);
    }

    /// <summary>
    /// Evaluates a condition. One outside the grammar is unknown as a whole, whatever the queries in it
    /// say: CSS drops a rule with such a condition, and reads one in parentheses as
    /// <c>&lt;general-enclosed&gt;</c>.
    /// </summary>
    private bool? EvaluateContainerCondition(string condition, ref QueryContainers containers, int depth = 0)
    {
        if (depth > CssContainerQuerySyntax.MaxContainerConditionDepth)
            return null;

        var tokens = CssContainerQuerySyntax.TokenizeContainerCondition(condition);
        if (!CssContainerQuerySyntax.IsInGrammar(tokens))
            return null;

        if (tokens.Count == 2)
            return !EvaluateContainerGroup(tokens[1], ref containers, depth);

        // Every query is evaluated, also once the answer is certain: each may need an axis.
        var answer = EvaluateContainerGroup(tokens[0], ref containers, depth);
        for (var i = 2; i < tokens.Count; i += 2)
        {
            var next = EvaluateContainerGroup(tokens[i], ref containers, depth);
            answer = CssKeywords.IsKeyword(tokens[i - 1], "or") ? answer | next : answer & next;
        }

        return answer;
    }

    /// <summary>Evaluates a single <c>&lt;query-in-parens&gt;</c>.</summary>
    private bool? EvaluateContainerGroup(string group, ref QueryContainers containers, int depth)
    {
        var inner = group.Trim();

        // style(...) is a feature, not a nesting group — check before unwrapping parentheses, or
        // its argument would be mistaken for a nested condition.
        if (CssContainerQuerySyntax.TryReadStyleFeature(inner, out var styleFeature))
            return EvaluateStyleFeature(styleFeature, containers.Style);

        // Any other lone query function — anchored(), scroll-state(), a future one — is
        // <general-enclosed> in css-conditional-5 and unknown, exactly like an unsupported
        // feature. It has to be answered here rather than treated as nesting: its argument list is
        // parenthesised but is not a container condition, so recursing re-tokenized the identical
        // single token forever.
        if (CssContainerQuerySyntax.IsFunctionToken(inner) || !CssContainerQuerySyntax.TryUnwrapGroup(inner, out var unwrapped))
            return null;

        inner = unwrapped;

        if (CssContainerQuerySyntax.TryReadStyleFeature(inner, out styleFeature))
            return EvaluateStyleFeature(styleFeature, containers.Style);

        if (CssContainerQuerySyntax.IsFunctionToken(inner))
            return null;

        // A nested query (a parenthesised group, or an and/or/not combination) recurses; otherwise
        // this is a single size feature.
        if (CssContainerQuerySyntax.IsNestedCondition(inner))
            return EvaluateContainerCondition(inner, ref containers, depth + 1);

        return EvaluateSizeFeature(inner, ref containers);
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

        return CssContainerQuerySyntax.NormalizeStyleQueryValue(actual) == CssContainerQuerySyntax.NormalizeStyleQueryValue(expected);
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
    internal string? ResolveStyleQueryProperty(DomElement container, string name)
    {
        var value = engine.GetResolvedCustomProperties(container, engine.CollectCustomPropertyRegistrations()).GetValueOrDefault(name);
        return string.IsNullOrWhiteSpace(value) || value == CssSubstitution.CustomPropertyInvalidMarker
            ? null
            : CssContrastColor.ResolveFunctions(value.Trim());
    }

    private bool? EvaluateSizeFeature(string feature, ref QueryContainers containers)
    {
        var f = feature.Trim();

        string name;
        List<(CssMediaQueries.MediaFeatureRange Range, string Value)> bounds;

        // Plain / min- / max- colon form: `width: 200px`, `min-width: 200px`, `max-width: 200px`.
        var colon = f.IndexOf(':');
        if (colon >= 0)
        {
            name = f[..colon].Trim().ToLowerInvariant();
            var prefix = CssMediaQueries.MediaFeatureRange.Plain;
            if (name.StartsWith("min-", StringComparison.Ordinal))
            {
                prefix = CssMediaQueries.MediaFeatureRange.Min;
                name = name[4..];
            }
            else if (name.StartsWith("max-", StringComparison.Ordinal))
            {
                prefix = CssMediaQueries.MediaFeatureRange.Max;
                name = name[4..];
            }

            bounds = [(prefix, f[(colon + 1)..])];
        }
        // Range form with comparison operators: `width > 1px`, `200px <= width`, `1px < width < 5px`.
        else if (!CssMediaQueries.TryParseRangeCondition(f, out name, out bounds))
        {
            // Boolean form: `(width)` is true when the size is known and non-zero.
            return TryGetAxisSize(f.ToLowerInvariant(), ref containers, out var extent)
                ? extent is > 0
                : null;
        }

        // A malformed range has no bounds.
        if (bounds.Count == 0 || !TryGetAxisSize(name, ref containers, out var size))
            return null;

        var matches = true;
        foreach (var (range, value) in bounds)
        {
            // Read every bound, also once one has failed: `(200px < width < 50%)` is unknown.
            if (ParseFeatureLength(value) is not { } bound)
                return null;

            // A size that needs layout satisfies no bound: false and not unknown, see the remarks above.
            matches &= size is { } actual &&
                CssMediaQueries.CompareBound(actual, bound, range, equalityEpsilon: 0.5) == CssMediaQueries.MediaMatch.Match;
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
    /// The pixels of a bound, or null if the engine cannot read it: a percentage, a container unit, a
    /// viewport unit without a viewport, or no length at all. The viewport is the one
    /// <see cref="ResolveContainerLength"/> takes, so that the two sides of a comparison agree on it.
    /// </summary>
    private double? ParseFeatureLength(string value)
    {
        var v = value.Trim();
        if (v.Length == 0 || v.Contains('%'))
            return null;
        var px = CssLengthParser.ParseToPixels(v, engine.Environment.ViewportWidth, engine.Environment.ViewportHeight);
        return double.IsNaN(px) ? null : px;
    }
}
