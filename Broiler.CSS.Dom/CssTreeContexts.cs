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
    private static readonly CssRuleSource UserAgent = new(CssOrigin.UserAgent, null, CssTreeContexts.Own, null);
    private static readonly CssRuleSource User = new(CssOrigin.User, null, CssTreeContexts.Own, null);
    private static readonly CssRuleSource Author = new(CssOrigin.Author, null, CssTreeContexts.Own, null);

    /// <summary>As what parts of which hosts the element shows itself to the tree, which <c>::part()</c> asks for.</summary>
    internal IReadOnlyList<CssExposedParts> Parts { get; init; } = [];

    /// <summary>Whether the rules can reach the element through <c>::part()</c> alone: it is in a component of the tree.</summary>
    internal bool IsForPartsOnly { get; init; }

    /// <summary>The source of the sheets of <paramref name="origin"/> that came without their tree, which reach every element.</summary>
    internal static CssRuleSource WithoutTree(CssOrigin origin) => origin switch
    {
        CssOrigin.UserAgent => UserAgent,
        CssOrigin.User => User,
        _ => Author,
    };
}

/// <summary>The names under which an element inside of <paramref name="Host"/> is one of its parts.</summary>
internal sealed record CssExposedParts(DomElement Host, IReadOnlySet<string> Names);

/// <summary>
/// The trees whose style sheets can reach an element, and the order in which their rules compete.
/// </summary>
/// <remarks>
/// <para>
/// A style sheet in a shadow tree is for the elements of that tree, for its host through <c>:host</c>, and for
/// what the page put into its slots through <c>::slotted()</c> (CSS Scoping 1 §3). One in any tree is through
/// <c>::part()</c> for what a component in it shows of itself (CSS Shadow Parts 1). So one element can be
/// styled from several trees: those around the component it is a part of, the one it is in, those whose slots
/// it is in, and the one it hosts.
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
    /// the slots, or of the trees around.
    /// </summary>
    internal const int Count = 64;

    /// <summary>The place of the tree the element is in, behind those around it.</summary>
    internal const int Own = 16;

    private readonly DomElement _element;
    private readonly DomNode _root;
    private readonly List<(DomElement Slot, DomNode Root)> _slots = [];

    // From the component the element is in outward.
    private List<CssExposedParts>? _parts;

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
    /// trees around the one the element is in come first, the outermost before the others, then that one, then
    /// those whose slots it is in, and last the one it hosts.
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
        // From inside its own tree a part is one of `:host`.
        if (ReferenceEquals(_root, tree))
            return new CssRuleSource(CssOrigin.Author, tree, Own, Slot: null) { Parts = PartsFor(tree) };

        for (var index = 0; index < _slots.Count; index++)
        {
            if (ReferenceEquals(_slots[index].Root, tree))
                return new CssRuleSource(CssOrigin.Author, tree, Math.Min(Own + 1 + index, Count - 2), _slots[index].Slot);
        }

        if (ReferenceEquals(_element.InternalShadowRoot, tree))
            return new CssRuleSource(CssOrigin.Author, tree, Count - 1, Slot: null);

        for (var index = 0; index < Parts.Count; index++)
        {
            if (ReferenceEquals(Parts[index].Host.GetRootNode(), tree))
                return new CssRuleSource(CssOrigin.Author, tree, Math.Max(Own - 1 - index, 0), Slot: null) { Parts = PartsFor(tree), IsForPartsOnly = true };
        }

        return null;
    }

    /// <summary>
    /// The parts <paramref name="tree"/> can name: those of a host in it, and with <c>:host</c> its own. What a
    /// component in it hands on is none of its own there, as in Chromium: <c>x-i::part(q)</c> names that.
    /// </summary>
    private List<CssExposedParts> PartsFor(DomNode tree) => Parts.FindAll(parts =>
        ReferenceEquals(parts.Host.GetRootNode(), tree) ||
        ReferenceEquals(_root, tree) && ReferenceEquals(parts.Host.InternalShadowRoot, tree));

    private List<CssExposedParts> Parts => _parts ??= FindParts();

    /// <summary>
    /// As what the element shows itself outside of the component it is in, by its <c>part</c> attribute, and
    /// outside of those around that, as far as each hands it on with <c>exportparts</c>.
    /// </summary>
    private List<CssExposedParts> FindParts()
    {
        var found = new List<CssExposedParts>();
        if (_root is not DomShadowRoot tree || _element.GetAttribute("part") is not { } attribute)
            return found;

        var names = new HashSet<string>(attribute.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        while (names.Count > 0 && tree.Host is { } host)
        {
            found.Add(new CssExposedParts(host, names));
            if (host.GetRootNode() is not DomShadowRoot around)
                break;

            names = Exported(names, host.GetAttribute("exportparts"));
            tree = around;
        }

        return found;
    }

    /// <summary>What <c>exportparts="a, b: c"</c> makes of <paramref name="names"/>: a stays a, and b becomes c.</summary>
    private static HashSet<string> Exported(HashSet<string> names, string? exportParts)
    {
        var exported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in exportParts?.Split(',') ?? [])
        {
            if (entry.Split(':', StringSplitOptions.TrimEntries) is [var inner, .. { Length: <= 1 } renamed] && names.Contains(inner))
                exported.Add(renamed is [var outer] ? outer : inner);
        }

        return exported;
    }

    /// <summary>
    /// The element around <paramref name="element"/> in the flat tree (CSS Scoping 1 §3.4), in which a page is
    /// drawn: the slot it is in, or its parent, and from the top of a shadow tree the host.
    /// </summary>
    internal static DomElement? ParentInFlatTree(DomElement element) =>
        DomSlotting.FindAssignedSlot(element) ?? element.ParentElement ?? (element.ParentNode as DomShadowRoot)?.Host;
}
