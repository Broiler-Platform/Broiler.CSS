using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>What a style rule is for: some elements, or a pseudo-element of them.</summary>
internal static class CssRuleTargets
{
    // ---- Pseudo-element targeting -----------------------------------------

    /// <summary>
    /// What <paramref name="rule"/> is for by each of its selectors, without those that reach nothing.
    /// </summary>
    /// <remarks>
    /// By a selector that names a pseudo-element, in either spelling, a rule is for that one and not for the
    /// element, and only if the selector ends there. With more behind it, it is for something the cascade
    /// does not style: <c>a::before:hover</c>, or <c>x-button::part(label)::before</c>, which is for the box
    /// of an element in the button's shadow tree and gave the button one. A pseudo-element in an argument or
    /// a value is not the selector's own: <c>a[title="::x"]</c> is for the link, and so is
    /// <c>:is(.btn, .btn::before).x</c>, to which <c>.btn, .btn::before { &amp;.x { … } }</c> is desugared.
    /// <para>
    /// <c>::slotted()</c> and <c>::part()</c> are written like pseudo-elements and are none:
    /// <c>slot.wide::slotted(p)</c> is for the <c>p</c> elements in that slot, <c>slot.wide::slotted(p)::before</c>
    /// for the box of each, and <c>x-tabs::part(label):hover</c> for a label inside of the tabs that is hovered.
    /// </para>
    /// </remarks>
    /// <param name="isScoped">Whether the rule is in an <c>@scope</c>, where <c>:scope</c> may be implied.</param>
    internal static CssCascadeRuleIndex.Target[] TargetsOf(CssStyleRule rule, bool isScoped)
    {
        if (CssConditionalGroups.IsInInvalidRule(rule))
            return [];

        var targets = new List<CssCascadeRuleIndex.Target>(rule.Selectors.Selectors.Count);
        foreach (var selector in rule.Selectors.Selectors)
        {
            var text = CssSyntax.TrimPreservingEscapes(selector.Text);
            var start = CssSelectorMatcher.PseudoElementStart(text);
            if (start < 0)
                targets.Add(new(null, Read(text), selector.Specificity));
            else if (NormalizePseudoElement(text[start..]) is { } pseudoElement)
                targets.Add(new(pseudoElement, Read(OriginatingSelector(text[..start])), selector.Specificity));
            else if (CssSelectorMatcher.TryReadSlotted(text, start, out var slotted, out var end) &&
                TryReadBehindSlotted(text[end..], out pseudoElement))
                targets.Add(new(pseudoElement, new(slotted), selector.Specificity, Slot: Read(OriginatingSelector(text[..start]))));
            else if (CssSelectorMatcher.TryReadPart(text, start, out var names, out end) &&
                TryReadBehindPart(text[end..], out var state, out pseudoElement))
                targets.Add(new(pseudoElement, new(state), selector.Specificity, Part: new(names, Read(OriginatingSelector(text[..start])))));
        }

        return [.. targets];

        CssSelectorMatcher.ParsedSelector Read(string text) => new(isScoped ? CssCascadeScope.SpellOutRoot(text) : text);
    }

    /// <summary>
    /// Whether <paramref name="text"/> may stand behind a <c>::slotted()</c>: nothing, or a pseudo-element that is
    /// a box of its own (CSS Pseudo 4 §4). <c>::first-line</c>, <c>::first-letter</c> and <c>::selection</c> are not.
    /// </summary>
    internal static bool TryReadBehindSlotted(string text, out string? pseudoElement)
    {
        pseudoElement = NormalizePseudoElement(text);
        return text.Length == 0 || pseudoElement is "::before" or "::after" or "::marker" or "::placeholder" or "::backdrop";
    }

    /// <summary>
    /// Whether <paramref name="text"/> may stand behind a <c>::part()</c>: the pseudo-classes of a state, such as
    /// <c>:hover</c>, and then what may stand behind a <c>::slotted()</c>.
    /// </summary>
    internal static bool TryReadBehindPart(string text, out string state, out string? pseudoElement)
    {
        var start = CssSelectorMatcher.PseudoElementStart(text);
        state = start < 0 ? text : text[..start];
        pseudoElement = null;
        if (state.Length > 0 && !CssSelectorMatcher.AsksOnlyForState(state))
            return false;

        if (state.Length == 0)
            state = "*";
        return start < 0 || TryReadBehindSlotted(text[start..], out pseudoElement);
    }

    /// <summary>
    /// The selector for a pseudo-element's originating element: <paramref name="prefix"/>, what
    /// precedes the pseudo-element, with a universal selector where its compound was empty.
    /// </summary>
    /// <remarks>
    /// A pseudo-element belongs to the compound it ends, so <c>.nose div :after</c> is
    /// <c>.nose div *::after</c>: an after box for every element inside a div inside the nose. Cutting
    /// the pseudo-element off and trimming left <c>.nose div</c>, which gave a div the box as well;
    /// Acid2 then drew a black bar across the face under its nose.
    /// </remarks>
    private static string OriginatingSelector(string prefix)
    {
        var origin = CssSyntax.TrimPreservingEscapes(prefix);
        if (origin.Length == 0)
            return "*";

        var endedWithWhitespace = origin.Length < prefix.TrimStart().Length;
        var endedWithCombinator = origin[^1] is '>' or '+' or '~' && !IsEscaped(origin, origin.Length - 1);
        return endedWithWhitespace || endedWithCombinator ? origin + " *" : origin;
    }

    private static bool IsEscaped(string text, int index)
    {
        var backslashes = 0;
        while (index - backslashes - 1 >= 0 && text[index - backslashes - 1] == '\\')
            backslashes++;
        return backslashes % 2 == 1;
    }

    internal static bool IsPropertyAllowedForPseudoElement(string? pseudoElement, string propertyName) =>
        pseudoElement switch
        {
            null => true,
            "::first-line" or "::first-letter" => IsFirstLineOrLetterProperty(propertyName),
            // The text of a placeholder runs like what is typed in its place, whatever the page says (CSS Pseudo 4).
            "::placeholder" => propertyName is not ("direction" or "text-orientation" or "writing-mode"),
            _ => true,
        };

    private static bool IsFirstLineOrLetterProperty(string propertyName) =>
        propertyName.StartsWith("--", StringComparison.Ordinal)
        || propertyName is "all"
        or "color"
        or "background-color"
        or "font"
        or "font-family"
        or "font-size"
        or "font-style"
        or "font-variant"
        or "font-weight"
        or "line-height"
        or "letter-spacing"
        or "word-spacing"
        or "text-decoration"
        or "text-transform";

    /// <inheritdoc cref="CssStyleEngine.NormalizePseudoElement"/>
    internal static string? NormalizePseudoElement(string? pseudoElement)
    {
        if (string.IsNullOrWhiteSpace(pseudoElement))
            return null;

        pseudoElement = pseudoElement.Trim();
        if (pseudoElement.Equals("::before", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals(":before", StringComparison.OrdinalIgnoreCase))
            return "::before";
        if (pseudoElement.Equals("::after", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals(":after", StringComparison.OrdinalIgnoreCase))
            return "::after";
        if (pseudoElement.Equals("::first-line", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals(":first-line", StringComparison.OrdinalIgnoreCase))
            return "::first-line";
        if (pseudoElement.Equals("::first-letter", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals(":first-letter", StringComparison.OrdinalIgnoreCase))
            return "::first-letter";
        if (pseudoElement.Equals("::selection", StringComparison.OrdinalIgnoreCase))
            return "::selection";
        if (pseudoElement.Equals("::backdrop", StringComparison.OrdinalIgnoreCase))
            return "::backdrop";
        if (pseudoElement.Equals("::marker", StringComparison.OrdinalIgnoreCase))
            return "::marker";
        // The second is its old name, which many style sheets still have next to the other.
        if (pseudoElement.Equals("::placeholder", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals("::-webkit-input-placeholder", StringComparison.OrdinalIgnoreCase))
            return "::placeholder";

        return null;
    }
}
