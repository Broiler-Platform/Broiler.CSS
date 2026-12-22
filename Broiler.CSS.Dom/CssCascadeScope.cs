using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.CSS.Cssom;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>
/// An <c>@scope</c> in the cascade (CSS Cascade 6 §"scoped-styles"). Every element that its
/// <c>&lt;scope-start&gt;</c> matches is the root of a scope. That holds the root and all below it, except for
/// what the <c>&lt;scope-end&gt;</c> matches and all below that. The rules in the <c>@scope</c> are for the
/// elements in one of its scopes.
/// </summary>
internal sealed class CssCascadeScope
{
    /// <summary>The root of a scope that an element is in.</summary>
    /// <param name="Element">What <c>:scope</c> stands for in the rules of the <c>@scope</c>. Null outside of any.</param>
    /// <param name="Proximity">
    /// How many generations it is above the element. Between rules of equal specificity the fewest win, and no
    /// scope counts as infinitely many (CSS Cascade 6 §"cascade-proximity").
    /// </param>
    internal readonly record struct Root(DomElement? Element, int Proximity);

    private static readonly Root[] Unscoped = [new(null, int.MaxValue)];

    private readonly CssCascadeScope? _outer;
    private readonly DomNode? _tree;

    // One of these is null: without a <scope-start> the root is up to the element that the sheet comes from.
    private readonly DomElement? _owner;
    private readonly CssSelectorMatcher.ParsedSelector[]? _start;
    private readonly CssSelectorMatcher.ParsedSelector[] _end;

    private CssCascadeScope(
        CssCascadeScope? outer,
        DomNode? tree,
        DomElement? owner,
        CssSelectorMatcher.ParsedSelector[]? start,
        CssSelectorMatcher.ParsedSelector[] end,
        CssSelectorKey[] rootKeys)
    {
        _outer = outer;
        _tree = tree;
        _owner = owner;
        _start = start;
        _end = end;
        RootKeys = rootKeys;
    }

    /// <summary>
    /// The keys of the <c>&lt;scope-start&gt;</c>'s selectors. Every scoping root has one of them. Without a
    /// <c>&lt;scope-start&gt;</c> there is no telling: the element of the sheet can move.
    /// </summary>
    internal IReadOnlyList<CssSelectorKey> RootKeys { get; }

    /// <summary>
    /// Reads the prelude of <paramref name="rule"/>, an <c>@scope</c> that is itself in <paramref name="outer"/>
    /// or in none, in a sheet of <paramref name="tree"/> or of the page. Null if its rules apply to nothing: the
    /// prelude is not valid, or has no <c>&lt;scope-start&gt;</c> in a sheet of the page that came without its
    /// <paramref name="owner"/>.
    /// </summary>
    /// <remarks>
    /// Without a <c>&lt;scope-start&gt;</c> the root is the parent of the owner, the <c>style</c> or <c>link</c>
    /// element that the sheet comes from. When that is not known, a sheet of a shadow tree has the host for its
    /// root, which is right for one at the top of the tree and for a constructed one. In a page the whole
    /// document would be wrong for nearly every sheet: it is written for the few elements around it, and would
    /// style all of them.
    /// </remarks>
    internal static CssCascadeScope? Create(CssAtRule rule, CssCascadeScope? outer, DomNode? tree, DomElement? owner)
    {
        if (!TryReadPrelude(rule.Prelude, isNested: outer is not null, out var start, out var end))
            return null;

        var limits = Array.ConvertAll(end, static selector => new CssSelectorMatcher.ParsedSelector(SpellOutRoot(selector)));
        if (start is null && owner is not null)
            return new CssCascadeScope(outer, tree, owner, start: null, limits, [CssSelectorKey.Universal]);
        if (start is null && tree is not DomShadowRoot)
            return null;

        var isRelative = outer is not null && start is not null;
        start ??= [":host"];
        return new CssCascadeScope(
            outer,
            tree,
            owner: null,
            Array.ConvertAll(start, selector => new CssSelectorMatcher.ParsedSelector(isRelative ? SpellOutRoot(selector) : selector)),
            limits,
            Array.ConvertAll(start, CssSelectorParser.GetKey));
    }

    /// <summary>
    /// Whether <paramref name="prelude"/> is valid for an <c>@scope</c>, one that <paramref name="isNested"/> in
    /// another or not. The rule can be valid and still have no root that the engine knows of, for which see
    /// <see cref="Create"/>.
    /// </summary>
    internal static bool IsValidPrelude(string prelude, bool isNested) =>
        TryReadPrelude(prelude, isNested, out _, out _);

    // The selectors of the <scope-start>, or null if there is none, and those of the <scope-end>.
    private static bool TryReadPrelude(string prelude, bool isNested, out string[]? start, out string[] end)
    {
        start = null;
        end = [];
        if (!CssomRuleMetadata.TryParseScopePrelude(prelude, out var scope))
            return false;

        if (scope.Start is not null)
            start = SplitList(scope.Start);
        if (scope.End is not null)
            end = SplitList(scope.End);

        // One selector that is not valid is enough, as neither is a forgiving list. Outside of another @scope
        // there is nothing for a <scope-start> to be relative to.
        return Array.TrueForAll([.. start ?? [], .. end], static selector => CssSelectorMatcher.IsValidArgument(selector, depth: 0)) &&
            (isNested || start is null || !Array.Exists(start, static selector => selector[0] is '>' or '+' or '~'));

        static string[] SplitList(string list) =>
            [.. CssSyntax.SplitTopLevel(list, ',').Select(CssSyntax.TrimPreservingEscapes)];
    }

    /// <summary>
    /// <paramref name="selector"/>, one of a rule in an <c>@scope</c>, with the <c>:scope</c> that it is relative
    /// to. The implied one has no specificity, so that of the rule stays what it was.
    /// </summary>
    internal static string SpellOutRoot(string selector) =>
        CssSelectorParser.IsRelativeToScope(selector) ? ":scope " + selector : selector;

    /// <summary>
    /// Whether <paramref name="selector"/>, one of a rule in an <c>@scope</c>, is for a scoping root and nothing
    /// else, as that of the declarations directly in the <c>@scope</c> is. It is not seen if the last compound
    /// says so in another way than to start with <c>:scope</c> or <c>&amp;</c>. <c>:scope::part(label)</c> and
    /// <c>:scope::slotted(*)</c> are for elements inside of the root.
    /// </summary>
    internal static bool IsForRoot(CssSelector selector)
    {
        if (selector.Subject is not { } subject)
            return false;

        var text = selector.Text.AsSpan(subject.Start, subject.Length);
        return (text.StartsWith(":where(:scope)", StringComparison.Ordinal) ||
                (text.StartsWith(":scope", StringComparison.OrdinalIgnoreCase) &&
                 (text.Length == ":scope".Length || text[":scope".Length] is ':' or '.' or '#' or '['))) &&
            !CssSelectorMatcher.IsForElementInside(text.ToString());
    }

    /// <summary>
    /// The scopes that <paramref name="element"/> is in. They are looked for when the first rule of an
    /// <c>@scope</c> asks, and kept for its other rules.
    /// </summary>
    internal sealed class Lookup(CssSelectorMatcher matcher, DomElement element)
    {
        private Dictionary<CssCascadeScope, Root[]>? _roots;

        /// <summary>
        /// The roots of the scopes of <paramref name="scope"/> that the element is in, the nearest first. A part
        /// of a component is in those its host is in: that is all <paramref name="source"/>, the tree the
        /// <c>@scope</c> is in, sees of it.
        /// </summary>
        internal Root[] RootsOf(CssCascadeScope? scope, CssRuleSource source) => scope is null
            ? Unscoped
            : Find(scope, source.IsForPartsOnly && source.PartOf is { } shown ? shown.Host : element);

        private Root[] Find(CssCascadeScope scope, DomElement from)
        {
            _roots ??= [];
            if (!_roots.TryGetValue(scope, out var roots))
                _roots.Add(scope, roots = scope.FindRoots(matcher, from, scope._outer is { } outer ? Find(outer, from) : Unscoped));
            return roots;
        }
    }

    /// <summary>The roots of the scopes that <paramref name="element"/> is in, the nearest first.</summary>
    /// <param name="outerRoots">
    /// Those of the <c>@scope</c> around this one. A root here is in the scope of one of them, which is the
    /// <c>:scope</c> of the <c>&lt;scope-start&gt;</c>.
    /// </param>
    private Root[] FindRoots(CssSelectorMatcher matcher, DomElement element, Root[] outerRoots)
    {
        List<Root>? roots = null;
        var aroundOwner = _owner is null ? null : ElementAround(_owner);
        var candidate = element;
        for (var proximity = 0; candidate is not null; proximity++, candidate = ParentOf(candidate))
        {
            foreach (var outer in outerRoots)
            {
                if (proximity <= outer.Proximity &&
                    (_start is null
                        ? ReferenceEquals(candidate, aroundOwner)
                        : MatchesAny(_start, matcher, candidate, outer.Element)))
                {
                    if (!IsBeyondLimit(matcher, element, candidate))
                        (roots ??= []).Add(new Root(candidate, proximity));
                    break;
                }
            }
        }

        return roots is null ? [] : [.. roots];
    }

    /// <summary>
    /// The parent of <paramref name="owner"/>, or the host of the shadow tree that it is at the top of. Asked for
    /// each time, as the owner can have moved: that clears the styles, but not the rule index with the scopes.
    /// </summary>
    private static DomElement? ElementAround(DomElement owner) =>
        owner.ParentElement ?? (owner.ParentNode as DomShadowRoot)?.Host;

    /// <summary>Whether a limit of the scope of <paramref name="root"/> is <paramref name="element"/> or above it.</summary>
    /// <remarks>
    /// The root itself can be one, which leaves nothing in the scope. In CSS Cascade 6 limits are below the
    /// root, but that is how browsers take <c>@scope (.a) to (:scope)</c>.
    /// </remarks>
    private bool IsBeyondLimit(CssSelectorMatcher matcher, DomElement element, DomElement root)
    {
        for (var current = element; _end.Length > 0 && current is not null; current = ParentOf(current))
        {
            if (MatchesAny(_end, matcher, current, root))
                return true;
            if (ReferenceEquals(current, root))
                return false;
        }

        return false;
    }

    private bool MatchesAny(
        CssSelectorMatcher.ParsedSelector[] selectors, CssSelectorMatcher matcher, DomElement element, DomElement? scope)
    {
        var context = new CssSelectorMatcher.Context(scope, _tree);
        foreach (var selector in selectors)
        {
            if (selector.Matches(matcher, element, context))
                return true;
        }

        return false;
    }

    // From an element in a slot this goes to the host, and not through the tree that the slot is in.
    private DomElement? ParentOf(DomElement element) =>
        new CssSelectorMatcher.Context(Scope: null, _tree).ParentOf(element);
}
