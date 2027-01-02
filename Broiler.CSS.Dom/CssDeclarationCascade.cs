using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>Files the declarations of an element by what they set, and says which of them win.</summary>
internal static class CssDeclarationCascade
{
    /// <summary>
    /// What <paramref name="winners"/>, the slots of a finished cascade, come to. In a method of its own, as a
    /// container query runs the cascade recursively, up the tree, and this would take room on the stack at
    /// every level.
    /// </summary>
    internal static CascadedDeclarations DeclarationsOf(
        CascadeWinners winners, IReadOnlyList<LogicalName>? logical)
    {
        if (winners.Count == 0)
            return new CascadedDeclarations(SmallPropertyMap.Empty, null, null, logical, DeclaresAll: false);

        var entries = winners.Count <= SmallPropertyMap.MaxCount
            ? new KeyValuePair<string, string>[winners.Count]
            : null;
        var map = entries is null ? new Dictionary<string, string>(winners.Count, StringComparer.OrdinalIgnoreCase) : null;
        var index = 0;
        Dictionary<string, PendingShorthand>? pending = null;
        Dictionary<string, CascadeSlot>? slots = null;
        List<string>? rareNames = null;
        var declaresAll = winners.ContainsKey(CssAllShorthand.All);

        // Counted first, as growing the map step by step allocated several times what it comes to.
        var pendingCount = 0;
        foreach (var head in winners.Values)
        {
            if (head.Shorthand is not null)
                pendingCount++;
        }

        foreach (var (prop, head) in winners)
        {
            var current = head.RollBack();
            if (entries is not null)
                entries[index++] = new(prop, current.Value);
            else
                map!.Add(prop, current.Value);

            if (CssPropertyDefaults.RareInitialValues.ContainsKey(prop))
                (rareNames ??= []).Add(prop);
            if (current.Shorthand is { } shorthand)
                (pending ??= new(pendingCount, StringComparer.OrdinalIgnoreCase)).Add(prop, shorthand);
            if (current.MayRevert || ((logical is not null || declaresAll) && current.IsSubstitutedByAnotherNameThan(prop)))
                (slots ??= new(StringComparer.OrdinalIgnoreCase)).Add(prop, current);
        }

        IReadOnlyDictionary<string, string> values = entries is null ? map! : new SmallPropertyMap(entries);
        return new CascadedDeclarations(values, pending, slots, logical, declaresAll) { RareNames = rareNames ?? (IReadOnlyList<string>)[] };
    }

    /// <summary>
    /// Files the <paramref name="declarations"/> of a rule or of an inline style in <paramref name="winners"/>,
    /// each with all that it sets.
    /// </summary>
    internal static void AddDeclarations(
        CascadeWinners winners,
        CheckedDeclaration[] declarations,
        string? pseudoElement,
        CssRuleSource source,
        int layerIndex,
        RuleMatch match,
        ref int order)
    {
        foreach (ref readonly var item in declarations.AsSpan())
        {
            var (property, value) = (item.Declaration.Name, item.Value);
            if (!CssRuleTargets.IsPropertyAllowedForPseudoElement(pseudoElement, property))
                continue;

            if (!item.IsValid)
            {
                CssEngineDiagnostics.ReportRejected(property, value);
                continue;
            }

            var rank = CascadeRank(source.Origin, item.Declaration.Important, source.Place);
            AddSlot(winners, property, value, null, rank, layerIndex, match.Specificity, match.Proximity, order);
            foreach (var (name, otherValue, shorthand) in item.Others)
                AddSlot(winners, name, otherValue, shorthand, rank, layerIndex, match.Specificity, match.Proximity, order);
            order++;
        }
    }

    /// <summary>
    /// Files the <paramref name="slot"/> that <paramref name="winners"/> has for <paramref name="shorthand"/>, and all below
    /// it, for each of the longhands, too. The shorthand stays there itself.
    /// </summary>
    internal static void FileLonghands(CascadeWinners winners, string shorthand, CascadeSlot? slot)
    {
        for (; slot is not null; slot = slot.NextTier)
        {
            foreach (var (name, value, pending) in CssDeclarationValues.ShorthandLonghands(shorthand, slot.Value))
            {
                // While it is pending, it is one of its own longhands.
                if (name != shorthand)
                    AddSlot(winners, name, value, pending, slot.Rank, slot.LayerIndex, slot.Specificity, slot.Proximity, slot.Order);
            }
        }
    }

    internal static void AddSlot(
        CascadeWinners winners,
        string property,
        string value,
        PendingShorthand? shorthand,
        int rank,
        int layerIndex,
        int specificity,
        int proximity,
        int order,
        string? name = null)
    {
        var isInline = specificity == int.MaxValue;
        if (!winners.TryGetValue(property, out var head))
        {
            winners[property] = winners.NewSlot(name ?? property, value, shorthand, rank, layerIndex, specificity, proximity, order);
            return;
        }

        // Search the linked list for a node with the same tier (Rank, LayerIndex, IsInline).
        CascadeSlot? existingTierNode = null;
        for (var curr = head; curr != null; curr = curr.NextTier)
        {
            if (curr.Rank == rank && curr.LayerIndex == layerIndex && curr.IsInline == isInline)
            {
                existingTierNode = curr;
                break;
            }
        }

        if (existingTierNode is not null)
        {
            bool beats = specificity != existingTierNode.Specificity
                ? specificity > existingTierNode.Specificity
                : proximity != existingTierNode.Proximity
                    ? proximity < existingTierNode.Proximity
                    : order >= existingTierNode.Order;
            if (beats)
            {
                existingTierNode.Name = name ?? property;
                existingTierNode.Value = value;
                existingTierNode.Shorthand = shorthand;
                existingTierNode.Specificity = specificity;
                existingTierNode.Proximity = proximity;
                existingTierNode.Order = order;
            }
            return;
        }

        var newSlot = winners.NewSlot(name ?? property, value, shorthand, rank, layerIndex, specificity, proximity, order);
        if (newSlot.Beats(head))
        {
            newSlot.NextTier = head;
            winners[property] = newSlot;
            return;
        }

        var prev = head;
        while (prev.NextTier is not null && !newSlot.Beats(prev.NextTier))
        {
            prev = prev.NextTier;
        }

        newSlot.NextTier = prev.NextTier;
        prev.NextTier = newSlot;
    }

    /// <summary>
    /// The first two criteria of the cascade (CSS Cascade 5 §6.1), the higher the better: origin and
    /// importance, and between equals the context. There the outermost <paramref name="place"/> wins, and with
    /// <c>!important</c> the innermost.
    /// </summary>
    private static int CascadeRank(CssOrigin origin, bool important, int place) =>
        important
            ? origin switch { CssOrigin.Author => 3, CssOrigin.User => 4, _ => 5 } * CssTreeContexts.Count + place
            : origin switch { CssOrigin.UserAgent => 0, CssOrigin.User => 1, _ => 2 } * CssTreeContexts.Count + (CssTreeContexts.Count - 1 - place);

    internal const int FirstImportantRank = 3 * CssTreeContexts.Count;

    /// <summary>
    /// The rank of a normal declaration from the origin and the context of one with <paramref name="rank"/>.
    /// <see cref="CascadeRank"/> has both in the reverse order for an important one.
    /// </summary>
    internal static int NormalRankOf(int rank) =>
        rank >= FirstImportantRank ? 2 * FirstImportantRank - 1 - rank : rank;
}
