using System;
using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>
/// Where the rules of a sheet come from, as seen from the element they are asked about: as far as that decides
/// whether they reach it, and which of them win.
/// </summary>
/// <param name="Tree">The root of the tree the sheet belongs to, or null for one that came without.</param>
/// <param name="Place">
/// The place of that tree among those that can reach the element, from 0 for the outermost
/// (<see cref="CssTreeContexts"/>).
/// </param>
/// <param name="Slot">The slot of that tree the element is in, when that is how the rules reach it.</param>
internal sealed record CssRuleSource(CssOrigin Origin, DomNode? Tree, int Place, DomElement? Slot)
{
    private static readonly CssRuleSource UserAgent = new(CssOrigin.UserAgent, null, 0, null);
    private static readonly CssRuleSource User = new(CssOrigin.User, null, 0, null);
    private static readonly CssRuleSource Author = new(CssOrigin.Author, null, 0, null);

    /// <summary>The source of the sheets of <paramref name="origin"/> that came without their tree, which reach every element.</summary>
    internal static CssRuleSource WithoutTree(CssOrigin origin) => origin switch
    {
        CssOrigin.UserAgent => UserAgent,
        CssOrigin.User => User,
        _ => Author,
    };
}

/// <summary>
/// The shadow trees whose style sheets can reach an element, and the order in which their rules compete.
/// </summary>
/// <remarks>
/// <para>
/// A style sheet in a shadow tree is for the elements of that tree, for its host through <c>:host</c>, and for
/// what the page put into its slots through <c>::slotted()</c> (CSS Scoping 1 §3). So one element can be
/// styled from several trees: the one it is in, those whose slots it is in, and the one it hosts.
/// </para>
/// <para>
/// CSS Cascade 5 §6.1 calls that the context, and it comes right after origin and importance. The outer tree
/// wins with a normal declaration and the inner one with an <c>!important</c> one, before the <c>style</c>
/// attribute, layers and specificity are looked at: a page has the last word on what it hands to a component.
/// </para>
/// </remarks>
internal sealed class CssTreeContexts
{
    /// <summary>
    /// How many places there are, more than components are ever nested. What is deeper shares the last one of
    /// the slots.
    /// </summary>
    internal const int Count = 64;

    private readonly DomElement _element;
    private readonly DomNode _root;
    private readonly List<(DomElement Slot, DomNode Root)> _slots = [];

    // The answer to the last question. The rules of a tree come one after the other.
    private DomNode? _asked;
    private CssRuleSource? _answer;

    internal CssTreeContexts(DomElement element)
    {
        _element = element;
        _root = element.GetRootNode();

        // A slot of a shadow tree is not slotted itself. When it is in the slot of another component, it hands
        // on what is in it, which is then in both.
        if (_root is DomShadowRoot && element.LocalName.Equals("slot", StringComparison.OrdinalIgnoreCase))
            return;

        for (var slot = DomSlotting.FindAssignedSlot(element); slot is not null; slot = DomSlotting.FindAssignedSlot(slot))
            _slots.Add((slot, slot.GetRootNode()));
    }

    /// <summary>
    /// The source of the rules of <paramref name="tree"/>, or null when none of them can reach the element. The
    /// tree the element is in comes first, then those whose slots it is in, and last the one it hosts.
    /// </summary>
    internal CssRuleSource? SourceOf(DomNode tree)
    {
        if (ReferenceEquals(tree, _asked))
            return _answer;

        _asked = tree;
        return _answer = Find(tree);
    }

    private CssRuleSource? Find(DomNode tree)
    {
        if (ReferenceEquals(_root, tree))
            return new CssRuleSource(CssOrigin.Author, tree, Place: 0, Slot: null);

        for (var index = 0; index < _slots.Count; index++)
        {
            if (ReferenceEquals(_slots[index].Root, tree))
                return new CssRuleSource(CssOrigin.Author, tree, Math.Min(index + 1, Count - 2), _slots[index].Slot);
        }

        return ReferenceEquals(_element.InternalShadowRoot, tree)
            ? new CssRuleSource(CssOrigin.Author, tree, Count - 1, Slot: null)
            : null;
    }

    /// <summary>
    /// The element around <paramref name="element"/> in the flat tree (CSS Scoping 1 §3.4), in which a page is
    /// drawn: the slot it is in, or its parent, and from the top of a shadow tree the host.
    /// </summary>
    internal static DomElement? ParentInFlatTree(DomElement element) =>
        DomSlotting.FindAssignedSlot(element) ?? element.ParentElement ?? (element.ParentNode as DomShadowRoot)?.Host;
}
