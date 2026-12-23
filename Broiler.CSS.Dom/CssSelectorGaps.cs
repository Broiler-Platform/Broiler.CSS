using System;
using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>How the cascade answers for a part of a selector it does not model as written.</summary>
public enum CssSelectorGapKind
{
    /// <summary>
    /// A pseudo-class the specs define and the matcher does not implement, or a vendor-prefixed one
    /// (<c>:defined</c>, <c>:-webkit-whatever</c>): it matches EVERY element, so its rule applies
    /// where a browser would apply it only to some.
    /// </summary>
    Guessed,

    /// <summary>
    /// A pseudo-class no spec defines, one browsers removed or never had, or one of Mozilla's or Microsoft's own
    /// (<c>:bogus</c>, <c>:matches()</c>, <c>:blank</c>, <c>:-moz-focusring</c>, <c>:-ms-input-placeholder</c>), or one
    /// its argument makes invalid (<c>:host(::before)</c>): it matches nothing. A browser drops the whole
    /// rule; the cascade here drops only the selector it is in, so the rest of a selector list still applies.
    /// What is nested in the rule applies with that rest, and is dropped if no selector of the list is valid.
    /// </summary>
    Invalid,

    /// <summary>
    /// A pseudo-class that needs a user, a script, a history or a URL (<c>:hover</c>, <c>:focus</c>,
    /// <c>:visited</c>, <c>:target</c>, <c>:user-invalid</c>, <c>:popover-open</c>, <c>:modal</c>,
    /// <c>:fullscreen</c>, …): nothing is hovered, focused, visited, targeted, interacted with, shown as a
    /// popover or on the full screen, or opened as a modal dialog in a still render, so it matches nothing — as
    /// in a browser nobody has touched, on a URL with no fragment. Where a page is being used, the matcher's
    /// state provider reports what is hovered, pressed and focused
    /// (<see cref="ICssSelectorStateProvider.GetUserActionState"/>)
    /// and which element is the target, which controls the user has interacted with and which links are
    /// visited (<see cref="ICssSelectorStateProvider.GetElementState"/>), or without one the document's
    /// markup does (<see cref="CssUserActionStateMarkup"/>, <see cref="CssElementStateMarkup"/>), and
    /// these pseudo-classes match that. <c>:autofill</c> and its older spelling <c>:-webkit-autofill</c>
    /// stay here: nothing fills a form in.
    /// </summary>
    Interactive,

    /// <summary>
    /// A pseudo-class the matcher answers "no" for, where a browser could match it:
    /// <c>:active-view-transition</c>, <c>:target-current</c>, <c>:window-inactive</c>, <c>:playing</c>,
    /// <c>:state()</c> and the like, which need something no document has here, and <c>:target-within</c>, which
    /// no browser implements.
    /// </summary>
    NotModeled,

    /// <summary>
    /// A pseudo-element the cascade does not style (<c>::file-selector-button</c>, <c>::-webkit-scrollbar</c>, or a
    /// supported one followed by more, such as <c>::before:hover</c> or <c>::before::marker</c>): its rule
    /// reaches nothing. One in the list of an <c>:is()</c> or
    /// <c>:where()</c> only takes its own selector out of the list, as in a browser:
    /// <c>:is(.btn, .btn::before)</c> matches <c>.btn</c>.
    /// </summary>
    UnstyledPseudoElement,
}

/// <summary>A part of a selector the cascade does not model as written, and how it answers for it.</summary>
/// <param name="Text">The part as written: <c>:read-only</c>, <c>:host(.dark)</c>, <c>::-webkit-scrollbar</c>.</param>
/// <param name="Kind">How the cascade answers for it.</param>
public readonly record struct CssSelectorGap(string Text, CssSelectorGapKind Kind);

public sealed partial class CssSelectorMatcher
{
    /// <summary>
    /// The parts of <paramref name="selectorList"/> — one selector, or a comma-separated list such as a
    /// style rule's prelude — that the cascade does not model as written, in source order, with how it
    /// answers for each. An empty list means every pseudo-class and pseudo-element in it is modeled.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For a tool asking which rules of a style sheet a page cannot count on here, without a document
    /// to match against: the answer depends on the selector's text alone. <see cref="TryMatch"/> is the
    /// per-element question; this is the per-rule one, and a <see cref="CssSelectorGapKind.Guessed"/>
    /// part is exactly what makes <see cref="TryMatch"/> decline to answer.
    /// </para>
    /// <para>
    /// The selector arguments of <c>:is()</c>, <c>:where()</c>, <c>:not()</c>, <c>:has()</c>,
    /// <c>:-webkit-any()</c> and the <c>of S</c> of the <c>:nth-*()</c> pseudo-classes are looked into.
    /// A pseudo-element is judged as the cascade judges it: by all of the selector from the first one on
    /// that is not in an argument or an attribute's value, which must be one
    /// <see cref="CssStyleEngine.NormalizePseudoElement"/> knows. <c>::slotted()</c> and <c>::part()</c> are none, and
    /// looked into like the pseudo-classes above. The legacy single-colon
    /// <c>:before</c>, <c>:after</c>, <c>:first-line</c> and <c>:first-letter</c> are pseudo-elements
    /// the cascade styles where nothing follows them. None is valid in an argument, in either spelling,
    /// and every one there is reported. Parts the compound scanner skips without a pseudo-class (a
    /// namespace prefix, the column combinator) are not.
    /// </para>
    /// <para>
    /// <c>:host</c> and <c>:host-context()</c> are a guess only for the elements of a shadow tree, in a sheet
    /// the engine was given without the tree it belongs to
    /// (<see cref="CssStyleEngine.AddStyleSheet(CssStyleSheet, DomNode)"/>). In the sheet of a page they match
    /// nothing, as in a browser. The text does not tell, so they are reported.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<CssSelectorGap> DescribeGaps(string? selectorList)
    {
        var gaps = new List<CssSelectorGap>();
        if (!string.IsNullOrWhiteSpace(selectorList))
        {
            foreach (var selector in SplitList(selectorList))
                DescribeGaps(selector, gaps, depth: 0);
        }

        return gaps;
    }

    private static void DescribeGaps(string selector, List<CssSelectorGap> gaps, int depth)
    {
        // Selector arguments nest; a page's selectors do not nest deeply, and a hostile one is cut off.
        if (depth > 32)
            return;

        var pseudoElement = PseudoElementStart(selector);
        var subject = pseudoElement >= 0 ? selector[..pseudoElement] : selector;
        foreach (var part in SplitParts(subject))
        {
            foreach (var pseudo in ExtractPseudos(part.Compound))
            {
                var name = pseudo.Name.ToLowerInvariant();
                if (ClassifyPseudoClass(name) is { } kind)
                {
                    if (kind is CssSelectorGapKind.Guessed or CssSelectorGapKind.NotModeled && MakesSelectorInvalid(pseudo, depth))
                        kind = CssSelectorGapKind.Invalid;
                    var text = pseudo.Argument is null ? ":" + pseudo.WrittenName : $":{pseudo.WrittenName}({pseudo.Argument})";
                    gaps.Add(new CssSelectorGap(text, kind));
                    continue;
                }

                foreach (var argument in SelectorArguments(name, pseudo.Argument))
                    DescribeGaps(argument, gaps, depth + 1);
            }
        }

        if (pseudoElement >= 0 && depth == 0)
        {
            var text = selector[pseudoElement..].Trim();
            if (TryReadSlotted(text, 0, out var slotted, out var end) &&
                CssStyleEngine.TryReadBehindSlotted(text[end..], out _))
                DescribeGaps(slotted, gaps, depth + 1);
            else if (TryReadPart(text, 0, out _, out end) && CssStyleEngine.TryReadBehindPart(text[end..], out var state, out _))
                DescribeGaps(state, gaps, depth + 1);
            else if (CssStyleEngine.NormalizePseudoElement(text) is null)
                gaps.Add(new CssSelectorGap(text, CssSelectorGapKind.UnstyledPseudoElement));
        }
        else if (pseudoElement >= 0)
        {
            // A pseudo-element is not valid inside a selector argument (`:is(::before)`), and nothing
            // matches it there.
            gaps.Add(new CssSelectorGap(selector[pseudoElement..].Trim(), CssSelectorGapKind.UnstyledPseudoElement));
        }
    }

    /// <summary>
    /// The selectors in the argument of a functional pseudo-class that takes any, and what is in the place of one
    /// that is missing beside a comma.
    /// </summary>
    private static IEnumerable<string> SelectorArguments(string name, string? argument)
    {
        if (string.IsNullOrWhiteSpace(argument))
            return [];

        switch (name)
        {
            case "is" or "where" or "not" or "has" or "-webkit-any" or "host" or "host-context":
                return SplitList(argument, keepsBlank: true);
            case "nth-child" or "nth-last-child":
            {
                var of = argument.IndexOf(" of ", StringComparison.OrdinalIgnoreCase);
                return of >= 0 ? SplitList(argument[(of + 4)..], keepsBlank: true) : [];
            }
            default:
                return [];
        }
    }

    /// <summary>
    /// How the pseudo-class switch in <see cref="MatchesPseudoClasses"/> answers for
    /// <paramref name="name"/> (lower-case), or <see langword="null"/> for one it models.
    /// </summary>
    /// <remarks>
    /// This mirrors that switch rather than driving it, so a name given an arm there must leave the
    /// guessed default here too. The mirror is pinned against the matcher's own answers by
    /// <c>CssSelectorGapTests</c>, which asks <see cref="TryMatch"/> about every recognized name.
    /// </remarks>
    internal static CssSelectorGapKind? ClassifyPseudoClass(string name) => name switch
    {
        "first-child" or "last-child" or "only-child" or "first-of-type" or "last-of-type" or "only-of-type"
            or "nth-child" or "nth-last-child" or "nth-of-type" or "nth-last-of-type"
            or "empty" or "root" or "scope" or "not" or "is" or "where" or "-webkit-any" or "has"
            or "lang" or "dir" or "open" or "enabled" or "disabled" or "checked" or "valid" or "invalid"
            or "required" or "optional" or "link" or "any-link" or "-webkit-any-link" or "placeholder-shown"
            or "indeterminate" or "default" or "read-only" or "read-write" or "in-range" or "out-of-range"
            or "paused" or "muted" => null,
        // The legacy single-colon pseudo-elements: the cascade styles them as pseudo-elements.
        "before" or "after" or "first-line" or "first-letter" => null,
        "matches" or "any" or "-moz-any" => CssSelectorGapKind.Invalid,
        "hover" or "active" or "focus" or "focus-visible" or "focus-within" or "visited" or "target"
            or "autofill" or "-webkit-autofill" or "user-valid" or "user-invalid" or "popover-open" or "modal"
            or "fullscreen" or "-webkit-full-screen" => CssSelectorGapKind.Interactive,
        "target-within" => CssSelectorGapKind.NotModeled,
        _ when NeverMatchedPseudoClasses.Contains(name) => CssSelectorGapKind.NotModeled,
        _ when IsGuessed(name) => CssSelectorGapKind.Guessed,
        _ => CssSelectorGapKind.Invalid,
    };

    /// <summary>Every pseudo-class name the matcher recognizes, for the tests that pin the mirrors.</summary>
    internal static IReadOnlyCollection<string> RecognizedPseudoClassNames =>
        [.. RecognizedPseudoClasses, .. NeverMatchedPseudoClasses];
}
