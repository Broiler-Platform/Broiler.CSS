using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

public sealed partial class CssStyleEngine
{
    /// <summary>
    /// The longhands of those shorthands that the cascade leaves whole, as the renderer takes them apart, each with its shorthands by
    /// every name that these have.
    /// </summary>
    private static readonly (string Longhand, string[] Shorthands)[] LonghandsOfWholeShorthands =
    [
        .. CssBorderRadius.Corners.Select(static corner => (corner, new[] { "border-radius" })),
        // The table also has what only says something about another property, without being a shorthand for it.
        .. CssComputedDefaults.InitialValues.Keys
            .Where(static property => property != "contain-intrinsic-size")
            .Select(static property => (property, CssInheritance.ShorthandsOf(property).Except(["animation-timeline", "content-visibility"]).ToArray()))
            .Where(static entry => entry.Item2.Length > 0),
    ];

    /// <summary>
    /// The properties of <paramref name="element"/>, or of its <paramref name="pseudoElement"/>, that an important declaration has won,
    /// from whatever origin. An animation does not change them (CSS Cascade 5 §6.1), so a renderer that applies one needs them next to
    /// <see cref="GetCascadedStyle"/>, which has the values alone.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The names are those that it has there: a shorthand is among them with its longhands, and a flow-relative longhand is there by the
    /// name of the physical one that it stands for on this element.
    /// </para>
    /// <para>Only few elements have an animation, so nothing is kept for this. Each call runs the cascade of the element.</para>
    /// </remarks>
    public IReadOnlySet<string> GetImportantProperties(
        DomElement element,
        string? pseudoElement = null,
        bool includeInlineStyle = false)
    {
        var important = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (element is null)
            return important;

        ObserveDocument(element);

        var pseudo = NormalizePseudoElement(pseudoElement);
        var inline = includeInlineStyle && pseudo is null && InlineStyleOf(element) is { Length: > 0 } style ? style : null;
        var cascade = new CascadeInProgress();
        cascade.Begin(element, pseudo, inline, RenderMode.Current);
        CompleteCascade(cascade);

        var winners = cascade.Winners;
        foreach (var (property, winner) in winners)
        {
            if (winner.Rank >= CssDeclarationCascade.FirstImportantRank)
                important.Add(property);
        }

        if (important.Count == 0)
            return important;

        foreach (var (longhand, shorthands) in LonghandsOfWholeShorthands)
        {
            if (Array.Exists(shorthands, important.Contains))
                important.Add(longhand);
        }

        // In the cascade, `all` stands for what nothing else declares.
        if (important.Contains(CssAllShorthand.All))
            important.UnionWith(CssComputedDefaults.InitialValues.Keys.Where(property => CssAllShorthand.IsSetByAll(property) && !winners.ContainsKey(property)));

        return important;
    }
}
