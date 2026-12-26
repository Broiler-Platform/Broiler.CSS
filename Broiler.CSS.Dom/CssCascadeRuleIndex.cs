using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>
/// A cascade-ready view of a stylesheet set: every style rule flattened into document order and
/// filed under the simple selector its subject must carry, so an element tests a handful of
/// candidate rules instead of all of them. Multithreading roadmap item #11.
/// </summary>
/// <remarks>
/// <para>
/// The cascade was a linear scan: for every element, every rule of every sheet, selector-matched.
/// The measured shape of that is in <c>docs/architecture/multithreading.md</c> — on a 900-rule,
/// 700-element page the cascade is 96.3% of a 5.0 s render, and holding the <em>matched</em> rule
/// count fixed at four while growing the sheet from 100 to 3 200 rules took the cold cascade from
/// 114.9 ms to 3 543.6 ms and the allocation from 181.7 MB to 5 817.9 MB. Cost was linear in
/// total rules; it should be linear in matched ones.
/// </para>
/// <para>
/// <b>Correctness rests on two properties, both deliberate.</b>
/// </para>
/// <list type="number">
/// <item><description>
/// A key is a <em>necessary</em> condition for a match, never a sufficient one — see
/// <see cref="CssSelectorParser.GetKey"/>. Candidates still go through the full selector matcher
/// unchanged, so the index can only ever be wrong by <em>omitting</em> a rule, and every
/// uncertain case is filed under the universal bucket instead.
/// </description></item>
/// <item><description>
/// Candidates are returned in document order, the order the linear scan visited them in. The
/// cascade's tie-break counter is relative, and a rule that never matched never advanced it, so
/// visiting only the candidates produces the same winners the full scan did.
/// </description></item>
/// </list>
/// <para>
/// <b>Conditional groups are resolved as far as they can be, once.</b> <c>@media</c> and
/// <c>@supports</c> depend on the environment and the feature oracle, both fixed for an index's
/// lifetime, so a group that does not apply is dropped at build time and costs nothing per
/// element. <c>@container</c> depends on the element being styled, so those conditions travel with
/// the entry and are evaluated per candidate — but only for candidates, which is already far fewer
/// evaluations than the scan performed. So does the <c>@scope</c> that a rule is in, whose prelude is
/// read once for all the rules in it.
/// </para>
/// <para>
/// An index is immutable once built, but for what it remembers of the rules it has been asked about
/// (<see cref="TargetsAt"/>, <see cref="DeclarationsAt"/>). The engine rebuilds it when the sheet set or environment
/// changes, and — importantly — <em>not</em> when the DOM mutates: the index is a function of the
/// stylesheets alone, so DOM churn, which invalidates the computed-style caches constantly, must
/// not throw it away.
/// </para>
/// </remarks>
internal sealed class CssCascadeRuleIndex
{
    /// <summary>
    /// One style rule as the cascade will visit it: its origin, its position in document order,
    /// any element-dependent conditional groups enclosing it, and the innermost <c>@scope</c> around it.
    /// </summary>
    internal readonly record struct Entry(
        CssStyleRule Rule,
        CssOrigin Origin,
        DomNode? Tree,
        ContainerCondition? ContainerConditions,
        int LayerIndex,
        CssCascadeScope? Scope);

    /// <summary>A container group and its enclosing chain, shared by all rules in the group.</summary>
    internal sealed class ContainerCondition(string prelude, ContainerCondition? outer)
    {
        public string Prelude { get; } = prelude;
        public ContainerCondition? Outer { get; } = outer;
    }

    private static readonly CssCascadeLayerOrder EmptyLayerOrder = new();

    /// <summary>What a rule is for by one of its selectors: some elements, or a pseudo-element of them.</summary>
    /// <param name="PseudoElement">The pseudo-element, or null for the element itself.</param>
    /// <param name="Element">The selector without it, which the element has to match.</param>
    /// <param name="Specificity">That of the whole selector.</param>
    /// <param name="Slot">
    /// For <c>slot.wide::slotted(p)</c>, which is for a <c>p</c>, the selector of the slot the element has to be
    /// in. Null for a selector without <c>::slotted()</c>.
    /// </param>
    /// <param name="Part">
    /// For <c>x-tabs::part(label)</c>, which is for an element inside of an <c>x-tabs</c>, what it has to be a
    /// part of. Null for a selector without <c>::part()</c>.
    /// </param>
    internal readonly record struct Target(
        string? PseudoElement,
        CssSelectorMatcher.ParsedSelector Element,
        CssSpecificity Specificity,
        CssSelectorMatcher.ParsedSelector? Slot = null,
        PartOf? Part = null);

    /// <summary>The names in a <c>::part()</c>, all of which the element has to have, and the selector of the host before it.</summary>
    internal sealed record PartOf(string[] Names, CssSelectorMatcher.ParsedSelector Host);

    private readonly Entry[] _entries;
    private readonly Target[]?[] _targets;
    private readonly CssStyleEngine.CheckedDeclaration[]?[] _declarations;
    private readonly Dictionary<string, List<int>> _byId;
    private readonly Dictionary<string, List<int>> _byClass;
    private readonly Dictionary<string, List<int>> _byType;
    private readonly List<int> _universal;
    // Layers belong to their tree: the "base" of a component is not that of the page.
    private readonly Dictionary<(CssOrigin Origin, DomNode? Tree), CssCascadeLayerOrder> _layerOrders;
    private readonly Lazy<bool> _declaresFlow;

    private CssCascadeRuleIndex(
        Entry[] entries,
        Dictionary<string, List<int>> byId,
        Dictionary<string, List<int>> byClass,
        Dictionary<string, List<int>> byType,
        List<int> universal,
        Dictionary<(CssOrigin Origin, DomNode? Tree), CssCascadeLayerOrder> layerOrders)
    {
        _entries = entries;
        _targets = new Target[entries.Length][];
        _declarations = new CssStyleEngine.CheckedDeclaration[entries.Length][];
        _byId = byId;
        _byClass = byClass;
        _byType = byType;
        _universal = universal;
        _layerOrders = layerOrders;
        _declaresFlow = new Lazy<bool>(() => Array.Exists(entries, static entry =>
            entry.Rule.Declarations.Declarations.Any(static declaration =>
                declaration.Name.EndsWith("writing-mode", StringComparison.OrdinalIgnoreCase) ||
                declaration.Name.Equals("direction", StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>Total style rules in the index, after conditional-group filtering.</summary>
    internal int RuleCount => _entries.Length;

    /// <summary>Rules no key could narrow, which every element has to test.</summary>
    internal int UniversalRuleCount => _universal.Count;

    /// <summary>
    /// Whether any rule declares a direction or a writing mode, that by the property's own name or a prefixed
    /// one. Where none does, an element can only have them from an inline style, its own or an ancestor's.
    /// Looked up when flow-relative properties or container queries first ask for the flow of an element.
    /// </summary>
    internal bool DeclaresFlow => _declaresFlow.Value;

    /// <summary>
    /// The layer order registry for the given origin, of the sheets that belong to <paramref name="tree"/>, or of
    /// those that came without a tree.
    /// </summary>
    internal CssCascadeLayerOrder GetLayerOrder(CssOrigin origin = CssOrigin.Author, DomNode? tree = null) =>
        _layerOrders.TryGetValue((origin, tree), out var order) ? order : EmptyLayerOrder;

    /// <summary>
    /// Builds an index over the sheets in cascade order. <paramref name="mediaApplies"/> and
    /// <paramref name="supportsApplies"/> decide the environment-fixed conditional groups now, for the
    /// layer order as well as for the rules; <c>@container</c> groups are kept for per-element evaluation.
    /// </summary>
    internal static CssCascadeRuleIndex Build(
        IReadOnlyList<CssStyleEngine.StyleSheetEntry> sheets,
        Func<string, bool> mediaApplies,
        Func<string, bool> supportsApplies,
        CssCascadeLayerOrder? layerOrder = null)
    {
        var entries = new List<Entry>();
        var byId = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        var byClass = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        var byType = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        var universal = new List<int>();

        var layerOrders = new Dictionary<(CssOrigin Origin, DomNode? Tree), CssCascadeLayerOrder>();
        if (layerOrder is not null)
        {
            layerOrders[(CssOrigin.Author, null)] = layerOrder;
        }
        else
        {
            foreach (var (sheet, origin, tree, _) in sheets)
            {
                if (!layerOrders.TryGetValue((origin, tree), out var order))
                {
                    order = new CssCascadeLayerOrder();
                    layerOrders[(origin, tree)] = order;
                }
                order.Scan(sheet.Rules, mediaApplies, supportsApplies);
            }

            foreach (var order in layerOrders.Values)
            {
                order.Freeze();
            }
        }

        // A rule with no selectors at all can never match, and is not filed: under the universal
        // bucket every element would pay for it.
        void File(int entryIndex, CssStyleRule rule, CssCascadeScope? scope)
        {
            foreach (var selector in rule.Selectors.Selectors)
            {
                if (FileUnder(CssSelectorParser.GetKey(selector.Text), entryIndex) ||
                    (scope is not null && CssCascadeScope.IsForRoot(selector) && FileUnderAll(scope.RootKeys, entryIndex)))
                {
                    continue;
                }

                // One unkeyable selector in the list makes the whole rule universal: the rule
                // is visited as a unit, and dropping it from the universal bucket because a
                // *different* selector in the same list was keyable would lose the match.
                universal.Add(entryIndex);
                return;
            }
        }

        bool FileUnderAll(IReadOnlyList<CssSelectorKey> keys, int entryIndex)
        {
            foreach (var key in keys)
            {
                if (!FileUnder(key, entryIndex))
                    return false;
            }

            return true;
        }

        bool FileUnder(CssSelectorKey key, int entryIndex)
        {
            var bucket = key.Kind switch
            {
                CssSelectorKeyKind.Id => byId,
                CssSelectorKeyKind.Class => byClass,
                CssSelectorKeyKind.Type => byType,
                _ => null,
            };

            if (bucket is null)
                return false;

            var list = bucket.TryGetValue(key.Name, out var existing)
                ? existing
                : bucket[key.Name] = [];

            // A selector list may name the same key twice (`.a p, .b p`); one entry per bucket
            // is enough, and duplicates would make the candidate merge do needless work.
            if (list.Count == 0 || list[^1] != entryIndex)
                list.Add(entryIndex);

            return true;
        }

        void Walk(
            IReadOnlyList<CssRule> rules,
            CssOrigin origin,
            DomNode? tree,
            DomElement? owner,
            ContainerCondition? containerConditions,
            int layerIndex,
            CssCascadeScope? scope)
        {
            foreach (var rule in rules)
            {
                switch (rule)
                {
                    case CssStyleRule styleRule:
                        entries.Add(new Entry(
                            styleRule,
                            origin,
                            tree,
                            containerConditions,
                            layerIndex,
                            scope));
                        File(entries.Count - 1, styleRule, scope);
                        break;

                    case CssAtRule atRule when atRule.Name.Equals("media", StringComparison.OrdinalIgnoreCase):
                        if (mediaApplies(atRule.Prelude))
                            Walk(atRule.Rules, origin, tree, owner, containerConditions, layerIndex, scope);
                        break;

                    case CssAtRule atRule when atRule.Name.Equals("supports", StringComparison.OrdinalIgnoreCase):
                        if (supportsApplies(atRule.Prelude))
                            Walk(atRule.Rules, origin, tree, owner, containerConditions, layerIndex, scope);
                        break;

                    case CssAtRule atRule when atRule.Name.Equals("container", StringComparison.OrdinalIgnoreCase):
                    {
                        // Element-dependent: kept, not decided.
                        var nested = new ContainerCondition(atRule.Prelude, containerConditions);
                        Walk(atRule.Rules, origin, tree, owner, nested, layerIndex, scope);
                        break;
                    }

                    case CssAtRule atRule when atRule.Name.Equals("scope", StringComparison.OrdinalIgnoreCase):
                        // Element-dependent too, but for one that applies to no element.
                        if (CssCascadeScope.Create(atRule, scope, tree, owner) is { } innerScope)
                            Walk(atRule.Rules, origin, tree, owner, containerConditions, layerIndex, innerScope);
                        break;

                    case CssAtRule atRule when atRule.Name.Equals("layer", StringComparison.OrdinalIgnoreCase):
                        if (atRule.HasBlock)
                        {
                            var nestedLayerIndex = layerOrders.TryGetValue((origin, tree), out var order)
                                ? order.GetLayerIndex(atRule)
                                : layerIndex;

                            // A block without an index applies to nothing. Its name is invalid, or the
                            // prelude of a group around it.
                            if (nestedLayerIndex >= 0)
                                Walk(atRule.Rules, origin, tree, owner, containerConditions, nestedLayerIndex, scope);
                        }
                        break;
                }
            }
        }

        foreach (var (sheet, origin, tree, owner) in sheets)
            Walk(sheet.Rules, origin, tree, owner, containerConditions: null, CssCascadeLayerOrder.UnlayeredIndex, scope: null);

        return new CssCascadeRuleIndex([.. entries], byId, byClass, byType, universal, layerOrders);
    }

    /// <summary>
    /// Appends the entry indices <paramref name="element"/> could match, in document order, to
    /// <paramref name="candidates"/> (which is cleared first).
    /// </summary>
    /// <remarks>
    /// The buckets are each already in ascending document order, so this is a k-way merge rather
    /// than a sort — and the merge is what restores the visiting order the linear scan had, which
    /// is what keeps the cascade's tie-breaking identical.
    /// </remarks>
    internal void CollectCandidates(DomElement element, List<int> candidates)
    {
        candidates.Clear();

        InlineBuckets inline = default;
        Span<BucketCursor> buckets = inline;
        BucketCursor[]? rented = null;
        var count = 0;
        try
        {
            if (_universal.Count > 0)
                AddBucket(_universal, ref buckets, ref rented, ref count);

            if (_byType.Count > 0 && _byType.TryGetValue(element.LocalName, out var typeBucket))
                AddBucket(typeBucket, ref buckets, ref rented, ref count);

            if (_byId.Count > 0 &&
                element.GetAttribute("id") is { Length: > 0 } id &&
                _byId.TryGetValue(id, out var idBucket))
            {
                AddBucket(idBucket, ref buckets, ref rented, ref count);
            }

            if (_byClass.Count > 0 && element.GetAttribute("class") is { Length: > 0 } classAttribute)
            {
                var lookup = _byClass.GetAlternateLookup<ReadOnlySpan<char>>();
                var remaining = classAttribute.AsSpan();
                while (CssSelectorMatcher.TryReadWhitespaceToken(ref remaining, out var token))
                {
                    if (lookup.TryGetValue(token, out var classBucket))
                        AddBucket(classBucket, ref buckets, ref rented, ref count);
                }
            }

            if (count == 1)
                candidates.AddRange(buckets[0].Entries);
            else if (count > 1)
                Merge(buckets[..count], candidates);
        }
        finally
        {
            if (rented is not null)
                ArrayPool<BucketCursor>.Shared.Return(rented, clearArray: true);
        }
    }

    [InlineArray(8)]
    private struct InlineBuckets
    {
        private BucketCursor _first;
    }

    private struct BucketCursor(List<int> entries)
    {
        public readonly List<int> Entries = entries;
        public int Offset;
        public int Head = entries[0];
    }

    private static void AddBucket(List<int> entries, scoped ref Span<BucketCursor> buckets,
        ref BucketCursor[]? rented, ref int count)
    {
        if (count == buckets.Length)
        {
            var larger = ArrayPool<BucketCursor>.Shared.Rent(count * 2);
            buckets.CopyTo(larger);
            if (rented is not null)
                ArrayPool<BucketCursor>.Shared.Return(rented, clearArray: true);
            rented = larger;
            buckets = larger;
        }

        buckets[count++] = new BucketCursor(entries);
    }

    /// <summary>Merges ascending buckets into document order, dropping duplicates.</summary>
    private static void Merge(Span<BucketCursor> buckets, List<int> candidates)
    {
        // Reserve room once. Most candidates occur in just one bucket.
        var total = 0;
        foreach (ref readonly var bucket in buckets)
            total += bucket.Entries.Count;
        candidates.EnsureCapacity(total);

        var previous = -1;
        while (!buckets.IsEmpty)
        {
            var from = 0;
            var smallest = buckets[0].Head;
            for (var i = 1; i < buckets.Length; i++)
            {
                if (buckets[i].Head < smallest)
                {
                    from = i;
                    smallest = buckets[i].Head;
                }
            }

            ref var cursor = ref buckets[from];
            if (++cursor.Offset < cursor.Entries.Count)
            {
                cursor.Head = cursor.Entries[cursor.Offset];
            }
            else
            {
                // All remaining heads are searched each time, so an exhausted bucket can be
                // removed by swapping in the last one.
                cursor = buckets[^1];
                buckets = buckets[..^1];
            }

            if (smallest != previous)
            {
                candidates.Add(smallest);
                previous = smallest;
            }
        }
    }

    /// <summary>The entry at <paramref name="index"/>, as returned by <see cref="CollectCandidates"/>.</summary>
    internal ref readonly Entry this[int index] => ref _entries[index];

    /// <summary>
    /// What the rule at <paramref name="index"/> is for. Its selectors are read when it is first a candidate,
    /// which many rules never are, and not again for the next element. Looking at their text each time, to
    /// say no to nearly all of them, was a third of the cascade on the style sheets of ten CSS libraries, and
    /// more than half on the one with the longest selector lists.
    /// </summary>
    /// <remarks>Threads that race here read the same rule, so it does not matter whose array is kept.</remarks>
    internal Target[] TargetsAt(int index) =>
        _targets[index] ??= CssStyleEngine.TargetsOf(_entries[index].Rule, isScoped: _entries[index].Scope is not null);

    /// <summary>
    /// The declarations of the rule at <paramref name="index"/>, checked and taken apart. That is done when an
    /// element first matches the rule, and not again for the next one. What it comes to is up to the document mode
    /// besides, and there is an index for each.
    /// </summary>
    /// <remarks>Threads that race here read the same rule, as in <see cref="TargetsAt"/>.</remarks>
    internal CssStyleEngine.CheckedDeclaration[] DeclarationsAt(int index) =>
        _declarations[index] ??= CssStyleEngine.CheckDeclarations(_entries[index].Rule.Declarations);

    /// <summary>How many rules have had their declarations checked: a test's measure of who needed them.</summary>
    internal int CheckedRuleCount => _declarations.Count(static declarations => declarations is not null);
}
