using System;
using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The cascade as it was before <see cref="CssCascadeRuleIndex"/>: every rule of every sheet is matched with every
/// element. It is slow and simple, and what the index is compared with.
/// </summary>
internal static class LinearRuleScan
{
    extension(CssStyleEngine engine)
    {
        /// <summary>Whether the engine selects rules by its index, as it does by itself, or by this scan.</summary>
        internal bool UseRuleIndex
        {
            get => engine.RuleScan is null;
            set => engine.RuleScan = value ? null : Collect;
        }
    }

    private static void Collect(
        CssStyleEngine engine, DomElement element, string? pseudoElement, CascadeWinners winners, ref int order)
    {
        // A snapshot, as matching a selector can call back into the host, which may register other sheets.
        var (sheets, matcher) = engine.SnapshotForScan();
        var layerOrders = new Dictionary<(CssOrigin, DomNode?), CssCascadeLayerOrder>();
        foreach (var entry in sheets)
        {
            if (!layerOrders.TryGetValue((entry.Origin, entry.Tree), out var layerOrder))
                layerOrders[(entry.Origin, entry.Tree)] = layerOrder = new CssCascadeLayerOrder();
            layerOrder.Scan(entry.Sheet.Rules, engine.MediaApplies, CssConditionalGroups.SupportsApplies);
        }

        foreach (var layerOrder in layerOrders.Values)
            layerOrder.Freeze();

        CssTreeContexts? contexts = null;
        var scopes = new CssCascadeScope.Lookup(matcher, element);
        foreach (var entry in sheets)
        {
            var source = entry.Tree is null
                ? CssRuleSource.WithoutTree(entry.Origin)
                : (contexts ??= new CssTreeContexts(element)).SourceOf(entry.Tree);
            if (source is null)
                continue;

            var scan = new Scan(engine, element, pseudoElement, winners, scopes, source, entry.Owner, layerOrders[(entry.Origin, entry.Tree)]);
            scan.Collect(entry.Sheet.Rules, CssCascadeLayerOrder.UnlayeredIndex, scope: null, ref order);
        }
    }

    /// <summary>What stays the same for all rules of a sheet.</summary>
    private sealed record Scan(
        CssStyleEngine Engine,
        DomElement Element,
        string? PseudoElement,
        CascadeWinners Winners,
        CssCascadeScope.Lookup Scopes,
        CssRuleSource Source,
        DomElement? Owner,
        CssCascadeLayerOrder LayerOrder)
    {
        public void Collect(IReadOnlyList<CssRule> rules, int layerIndex, CssCascadeScope? scope, ref int order)
        {
            foreach (var rule in rules)
            {
                switch (rule)
                {
                    case CssStyleRule styleRule:
                        var targets = CssRuleTargets.TargetsOf(styleRule, isScoped: scope is not null);
                        if (Engine.BestMatch(Element, PseudoElement, targets, Scopes.RootsOf(scope, Source), Source) is { } match)
                        {
                            CssDeclarationCascade.AddDeclarations(Winners, CssDeclarationValues.CheckDeclarations(styleRule.Declarations),
                                PseudoElement, Source, layerIndex, match, ref order);
                        }

                        break;

                    case CssAtRule atRule when Is(atRule, "media"):
                        if (Engine.MediaApplies(atRule.Prelude))
                            Collect(atRule.Rules, layerIndex, scope, ref order);
                        break;

                    case CssAtRule atRule when Is(atRule, "supports"):
                        if (CssConditionalGroups.SupportsApplies(atRule.Prelude))
                            Collect(atRule.Rules, layerIndex, scope, ref order);
                        break;

                    case CssAtRule atRule when Is(atRule, "container"):
                        // One whose container or size is not known does not apply (CssContainerQueries).
                        if (Engine.ContainerQueries.EvaluateContainerQuery(atRule.Prelude, Element, PseudoElement))
                            Collect(atRule.Rules, layerIndex, scope, ref order);
                        break;

                    case CssAtRule atRule when Is(atRule, "scope"):
                        if (CssCascadeScope.Create(atRule, scope, Source.Tree, Owner) is { } innerScope)
                            Collect(atRule.Rules, layerIndex, innerScope, ref order);
                        break;

                    // A block without an index has an invalid name, and nothing in it applies.
                    case CssAtRule { HasBlock: true } atRule when Is(atRule, "layer"):
                        if (LayerOrder.GetLayerIndex(atRule) is >= 0 and var nestedLayerIndex)
                            Collect(atRule.Rules, nestedLayerIndex, scope, ref order);
                        break;
                }
            }
        }

        private static bool Is(CssAtRule rule, string name) => rule.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
    }
}
