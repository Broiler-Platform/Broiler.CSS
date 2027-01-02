using System;
using System.Collections.Generic;
using System.Linq;

namespace Broiler.CSS.Dom;

/// <summary>What follows from a declaration alone, whichever element it is for: whether it is valid, the longhands it sets, and what these come to when its functions are substituted.</summary>
internal static class CssDeclarationValues
{
    /// <summary>
    /// The declared <paramref name="value"/> of <paramref name="property"/>, which is no shorthand that is
    /// taken apart, as a style is computed from it: substituted and calculated, and <c>unset</c> if it is
    /// invalid then.
    /// </summary>
    internal static string ResolveLonghand(
        string property, string value, IReadOnlyDictionary<string, string> customProperties) =>
        CssSubstitution.ContainsSubstitutionFunction(value)
            ? SubstituteLonghand(property, value, customProperties) ?? "unset"
            : CalculateLonghand(property, value.Trim());

    /// <summary>A font size stays as it is written until <see cref="CssFontSizes.TakeDeclaredFontSize"/> has seen it.</summary>
    private static string CalculateLonghand(string property, string value) =>
        property.Equals("font-size", StringComparison.OrdinalIgnoreCase) ? value : CssMathFunctions.Calculate(property, value);

    /// <summary>
    /// The value that a property has from <paramref name="slot"/>, as a style is computed from it: substituted
    /// and calculated, and <c>unset</c> if it is invalid then. If the declaration comes to <c>revert</c> or
    /// <c>revert-layer</c>, what is below it in the cascade counts instead.
    /// </summary>
    internal static string ResolveSlot(CascadeSlot slot, IReadOnlyDictionary<string, string> customProperties)
    {
        while (true)
        {
            // It is the whole shorthand that comes to a keyword, and each longhand goes back then.
            var shorthand = slot.Shorthand;
            var declared = shorthand is null
                ? ResolveLonghand(slot.Name, slot.Value, customProperties)
                : SubstituteShorthand(shorthand, customProperties);
            if (slot.NextLower(declared) is { } lower)
            {
                slot = lower;
                continue;
            }

            // An invalid shorthand is unset with its longhands. A valid one resets those it leaves out.
            if (shorthand is not null && declared is not null &&
                !slot.Name.Equals(shorthand.Property, StringComparison.OrdinalIgnoreCase))
            {
                declared = ValueOf(ShorthandLonghands(shorthand.Property, declared), slot.Name);
            }

            return declared ?? "unset";
        }
    }

    internal static string? ValueOf(Longhand[] longhands, string name)
    {
        foreach (var longhand in longhands)
        {
            if (name.Equals(longhand.Name, StringComparison.OrdinalIgnoreCase))
                return longhand.Value;
        }

        return null;
    }

    // What a longhand comes to follows from the text that is left when its functions are substituted. Many elements come
    // to the same one, and to check it for each was a seventh of what it took to style a page with a sheet like Tailwind's.
    private static readonly BoundedCache<(string Property, string Value, bool QuirksMode), string?> SubstitutedCache = new(limit: 8192);

    /// <summary>
    /// The <paramref name="value"/> of <paramref name="property"/>, which is no shorthand that is taken
    /// apart, with its functions substituted and calculated. Null if it is invalid then: with a
    /// <c>var()</c> that finds nothing, if nothing is left, or if it is one that a sheet cannot have.
    /// </summary>
    internal static string? SubstituteLonghand(
        string property,
        string value,
        IReadOnlyDictionary<string, string> customProperties)
    {
        // A reference to an empty property leaves the space around it, which is no part of a value at
        // either end.
        value = CssSubstitution.ResolveKnownCustomProperties(value,
            name => customProperties.GetValueOrDefault(name, CssSubstitution.CustomPropertyInvalidMarker)).Trim();

        var key = (property, value, CssDocumentMode.QuirksMode);
        if (!SubstitutedCache.TryGetValue(key, out var result))
        {
            result = CheckSubstituted(property, value);
            SubstitutedCache.Add(key, result);
        }

        return result;
    }

    /// <summary>
    /// The <paramref name="value"/> that a longhand has once its functions are substituted, calculated, or null if it is
    /// invalid then.
    /// </summary>
    private static string? CheckSubstituted(string property, string value)
    {
        // A flow-relative longhand is read as the physical one that it stands for by now. In quirks mode that can
        // go without a unit, on either side.
        var isUnitless = CssDocumentMode.QuirksMode &&
            CssValueParser.TryParseNumeric(value, out var number) && number.Unit == CssUnit.None;
        var readAs = isUnitless ? CssFlow.Initial.PhysicalNameOf(property) ?? property : property;

        // A {} block had a var() in it to wait for, and is invalid now, also with the text of one: `{ a: "var(--x)" }`.
        return value != CssSubstitution.CustomPropertyInvalidMarker && !value.StartsWith('{') &&
            CssDeclarationValidator.IsAcceptableDeclarationValue(readAs, value)
            ? CalculateLonghand(property, LowerKeywords(property, CssShorthands.SeparateParts(value)))
            : null;
    }

    /// <summary>
    /// The <paramref name="value"/> of <paramref name="property"/>, which is valid, with its keywords and units in lower case.
    /// Layout and scripts compare them with those that they know. A name that a page has chosen stays as it is written.
    /// </summary>
    private static string LowerKeywords(string property, string value) =>
        CssKeywords.IsCssWideKeyword(value) ? value.ToLowerInvariant() : CssPropertyGrammar.LowerKeywords(property, value);

    /// <summary>
    /// The value of <paramref name="shorthand"/> with its functions substituted and calculated, or null if
    /// it is invalid then, as it is with a <c>var()</c> that finds nothing or something that does not fit.
    /// </summary>
    internal static string? SubstituteShorthand(
        PendingShorthand shorthand,
        IReadOnlyDictionary<string, string> customProperties)
    {
        var value = CssSubstitution.ResolveKnownCustomProperties(shorthand.Value,
            name => customProperties.GetValueOrDefault(name, CssSubstitution.CustomPropertyInvalidMarker)).Trim();
        if (value == CssSubstitution.CustomPropertyInvalidMarker)
            return null;

        var quirksMode = CssDocumentMode.QuirksMode;
        if (shorthand.Last is { } last && last.Text == value && last.QuirksMode == quirksMode)
            return last.Value;

        // It is checked as it is written: what a calculation comes out as is brought into range.
        var parts = CssShorthands.SeparateParts(value);
        var result = CssDeclarationValidator.IsAcceptableDeclarationValue(shorthand.Property, parts)
            ? CssMathFunctions.Calculate(shorthand.Property, LowerKeywords(shorthand.Property, parts))
            : null;
        shorthand.Last = new CheckedValue(value, quirksMode, result);
        return result;
    }

    /// <summary>The declarations of <paramref name="block"/>, checked for the current document mode.</summary>
    internal static CheckedDeclaration[] CheckDeclarations(CssDeclarationBlock block) =>
        [.. block.Declarations.Select(CheckDeclaration)];

    private static CheckedDeclaration CheckDeclaration(CssDeclaration declaration)
    {
        // CSS error recovery: an invalid declaration is dropped, so that a valid one before it wins.
        var (property, value) = (declaration.Name, declaration.Value.Text);
        if (!CssDeclarationValidator.IsAcceptableDeclarationValue(property, value))
            return new CheckedDeclaration(declaration, value, IsValid: false, []);

        if (!CssKeywords.IsCustomProperty(property))
            value = LowerKeywords(property, CssShorthands.SeparateParts(value));

        // A shorthand must also compete for the longhands it sets within the
        // cascade, so a higher-precedence shorthand overrides a lower-precedence
        // longhand — most visibly an author `margin: 0` / `padding: 0` resetting the
        // user-agent list indent (`ol, ul { margin-left: 40px }`), or an author
        // `background: lime` overriding a UA `background-color: white` longhand
        // (native `<dialog>` UA chrome) — which the post-cascade expansion cannot do
        // because it keeps any already-present longhand regardless of origin. Seeding
        // each longhand with the shorthand's rank/specificity/proximity/order lets the
        // ordinary cascade comparison resolve shorthand-vs-longhand precedence.
        // Some do so only where one of their longhands is declared: see FileRadius and CssWholeShorthands.
        var others = CssKeywords.IsKeyword(property, "border-radius") || CssWholeShorthands.Contains(property)
            ? []
            : ShorthandLonghands(property, value);
        if (CssInheritance.OtherNameOf(property) is { } otherName && CssDeclarationValidator.IsAcceptableDeclarationValue(otherName, value))
            others = [.. others, new Longhand(otherName, value, null)];

        // To Chromium this one is the plain shorthand, and it competes for the longhands as that does.
        if (property == "-webkit-transition")
            others = [.. others, .. ShorthandLonghands("transition", value)];

        return new CheckedDeclaration(declaration, value, IsValid: true, others);
    }

    // What a declaration expands to depends on the declaration alone. The rule index keeps it for the rules of
    // the sheets (CssCascadeRuleIndex.DeclarationsAt). This is for inline styles, and for shorthands whose var()
    // is substituted, which many elements have alike. Bounded like the matcher's selector splits.
    private static readonly BoundedCache<(string Property, string Value), Longhand[]> LonghandCache = new(limit: 8192);

    /// <summary>
    /// The longhands a declaration of <paramref name="property"/> sets, each with its part of
    /// <paramref name="value"/>, or none when it is not a modelled shorthand. When the value has something to
    /// substitute, they are pending and have no part yet. The shorthand is among them then, with all of its
    /// text: should that turn out invalid, all are unset.
    /// </summary>
    internal static Longhand[] ShorthandLonghands(string property, string value)
    {
        if (LonghandCache.TryGetValue((property, value), out var cached))
            return cached;

        Longhand[] longhands;
        if (!CssSubstitution.ContainsSubstitutionFunction(value))
        {
            longhands = [.. SplitShorthand(property, value).Select(static part => new Longhand(part.Key, part.Value, null))];
        }
        else if (SplitShorthand(property, "unset") is { Count: > 0 } all)
        {
            // All of them, as a keyword is the value of each. What the text gives them would be a guess.
            var shorthand = new PendingShorthand(property, value);
            longhands =
            [
                new Longhand(property, value, shorthand),
                .. all.Keys.Select(name => new Longhand(name, string.Empty, shorthand)),
            ];
        }
        else
        {
            longhands = [];
        }

        LonghandCache.Add((property, value), longhands);
        return longhands;
    }

    /// <summary>
    /// The part of <paramref name="value"/> each longhand of <paramref name="property"/> gets, or none
    /// when it is not a modelled shorthand.
    /// </summary>
    private static Dictionary<string, string> SplitShorthand(string property, string value)
    {
        // Expand the shorthand in isolation: ExpandCssShorthands is additive and only
        // fills longhands, so every key it adds beyond the shorthand itself is exactly
        // one of that shorthand's longhands, with the shorthand's own value split per
        // the property's grammar (box 1–4 values, the background/font component order, …).
        var expanded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [property] = CssMathFunctions.Calculate(property, value),
        };
        CssShorthands.ExpandCssShorthands(expanded);

        // Not in that expansion, as HtmlBridge has it for its own maps: see CssBorderRadius and CssWholeShorthands.
        if (CssKeywords.IsKeyword(property, "border-radius"))
            CssBorderRadius.SplitRadius(expanded, expanded[property]);
        else
            CssWholeShorthands.Split(expanded, property, expanded[property]);

        expanded.Remove(property);
        if (CssKeywords.IsKeyword(property, "transition"))
            CssTransitions.Compute(expanded);

        return expanded;
    }
}
