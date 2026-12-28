using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>By how much a rule is for an element: the best of its selectors that match it.</summary>
internal readonly record struct RuleMatch(int Specificity, int Proximity);

internal sealed class CascadeWinners() : Dictionary<string, CascadeSlot>(StringComparer.OrdinalIgnoreCase)
{
    private const int MaxReusableSlots = 128;
    private const int MaxReusableCandidateCapacity = 512;
    private readonly List<CascadeSlot> _slots = [];
    private int _used;

    public List<int> Candidates { get; } = [];

    public CascadeSlot NewSlot(string name, string value, PendingShorthand? shorthand,
        int rank, int layerIndex, int specificity, int proximity, int order)
    {
        if (_used == _slots.Count)
            _slots.Add(new CascadeSlot());

        var slot = _slots[_used++];
        slot.Initialize(name, value, shorthand, rank, layerIndex, specificity, proximity, order);
        return slot;
    }

    public bool TryReset()
    {
        if (_slots.Count > MaxReusableSlots)
            return false;

        Candidates.Clear();
        if (Candidates.Capacity > MaxReusableCandidateCapacity)
            Candidates.Capacity = 0;

        Clear();
        for (var i = 0; i < _used; i++)
            _slots[i].ClearReferences();
        _used = 0;
        return true;
    }
}

internal sealed class CascadeSlot
{
    public string Name { get; set; } = string.Empty; // Can be a flow-relative name or `all`.
    public string Value { get; set; } = string.Empty;
    public PendingShorthand? Shorthand { get; set; }
    public int Rank { get; private set; }
    public int LayerIndex { get; private set; }
    public int Specificity { get; set; }
    public int Proximity { get; set; }
    public int Order { get; set; }
    public CascadeSlot? NextTier { get; set; }

    public void Initialize(string name, string value, PendingShorthand? shorthand,
        int rank, int layerIndex, int specificity, int proximity, int order)
    {
        Name = name;
        Value = value;
        Shorthand = shorthand;
        Rank = rank;
        LayerIndex = layerIndex;
        Specificity = specificity;
        Proximity = proximity;
        Order = order;
    }

    public void ClearReferences()
    {
        Name = string.Empty;
        Value = string.Empty;
        Shorthand = null;
        NextTier = null;
    }

    public bool IsInline => Specificity == int.MaxValue;

    public bool Beats(CascadeSlot other)
    {
        if (Rank != other.Rank)
            return Rank > other.Rank;

        if (IsInline != other.IsInline)
            return IsInline;

        if (LayerIndex != other.LayerIndex)
            return Rank >= CssDeclarationCascade.FirstImportantRank ? LayerIndex < other.LayerIndex : LayerIndex > other.LayerIndex;

        if (Specificity != other.Specificity)
            return Specificity > other.Specificity;

        if (Proximity != other.Proximity)
            return Proximity < other.Proximity;

        return Order >= other.Order;
    }

    /// <summary>
    /// The slot whose value counts when this one wins: this one, or for <c>revert</c> and
    /// <c>revert-layer</c> the one that it rolls back to, if there is one.
    /// </summary>
    public CascadeSlot RollBack()
    {
        var current = this;
        while (current.NextLower(current.Value) is { } lower)
            current = lower;

        return current;
    }

    /// <summary>
    /// Whether its value may come to a revert keyword only when a <c>var()</c> is substituted, and there is
    /// something below. That keyword is in the text then, in a fallback: no custom property has one for its
    /// value, as <c>--x: revert</c> rolls back <c>--x</c> itself.
    /// </summary>
    public bool MayRevert => NextTier is not null &&
        (Shorthand?.Value ?? Value).Contains("revert", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether it has functions to substitute, and is not declared as <paramref name="property"/>.</summary>
    public bool IsSubstitutedByAnotherNameThan(string property) =>
        !Name.Equals(property, StringComparison.OrdinalIgnoreCase) &&
        (Shorthand is not null || CssSubstitution.ContainsSubstitutionFunction(Value));

    /// <summary>
    /// The slot that this one rolls back to if its declaration has come to <paramref name="value"/> and that
    /// is <c>revert</c> or <c>revert-layer</c>: the next one in the cascade that is in a lower origin, or in
    /// a lower layer. Null if none is, and if the value is anything else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Which of two layers is the lower one does not depend on importance: it is the one whose normal
    /// declarations lose, for their origin, their context or their layer in it. An important
    /// <c>revert-layer</c> therefore takes back the normal declarations of its layer as well, and
    /// everything between the two, which is from higher layers. It is the same with origins and an
    /// important <c>revert</c>. This is what Chromium does.
    /// </para>
    /// <para>
    /// The style attribute is the exception, as it is above the sheets of its context for important
    /// declarations too. Theirs are between its two levels, but in a lower layer, so an important
    /// <c>revert-layer</c> in the attribute does not skip them. They are in the same origin, so an
    /// important <c>revert</c> does.
    /// </para>
    /// </remarks>
    public CascadeSlot? NextLower(string? value)
    {
        if (NextTier is null)
            return null;

        var toLowerOrigin = CssKeywords.IsKeyword(value, "revert");
        if (!toLowerOrigin && !CssKeywords.IsKeyword(value, "revert-layer"))
            return null;

        var slot = NextTier;
        while (slot is not null && !(toLowerOrigin ? slot.IsInLowerOriginThan(this) : slot.IsInLowerLayerThan(this)))
            slot = slot.NextTier;
        return slot;
    }

    // The contexts of an origin have ranks next to each other.
    private bool IsInLowerOriginThan(CascadeSlot other) =>
        CssDeclarationCascade.NormalRankOf(Rank) / CssTreeContexts.Count < CssDeclarationCascade.NormalRankOf(other.Rank) / CssTreeContexts.Count;

    private bool IsInLowerLayerThan(CascadeSlot other)
    {
        var (rank, otherRank) = (CssDeclarationCascade.NormalRankOf(Rank), CssDeclarationCascade.NormalRankOf(other.Rank));
        if (rank != otherRank)
            return rank < otherRank;

        if (IsInline != other.IsInline)
            return other.IsInline;

        return LayerIndex < other.LayerIndex;
    }
}
