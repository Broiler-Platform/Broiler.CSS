using System;

namespace Broiler.CSS.Dom;

/// <summary>
/// Shared CSS declaration-value validator implementing the CSS error-recovery
/// rules (CSS Syntax §4 / CSS 2.1 §4.1.8): a declaration whose value is invalid
/// for its property is dropped so a previously cascaded valid value wins.
/// </summary>
/// <remarks>
/// This is the single canonical entry point for value validation. The cascade
/// uses it, and consumers such as the HtmlBridge inline-style ingestion path validate
/// against exactly the same table (<see cref="CssPropertyGrammar"/>), instead of
/// maintaining a parallel, narrower copy that can drift.
/// </remarks>
public static class CssDeclarationValidator
{
    /// <summary>
    /// Returns <c>false</c> for a value that is invalid for the given property.
    /// A property that is not known accepts any non-empty value, and a custom
    /// property an empty one too. CSS-wide keywords
    /// (<c>inherit</c>/<c>initial</c>/<c>unset</c>/<c>revert</c>) and deferred
    /// substitutions (<c>var()</c>/<c>env()</c>) are always accepted and resolved
    /// later, unless one of the functions is malformed, as in <c>var(x)</c>. No property
    /// takes that, a custom one included.
    /// The other exceptions are <c>-ms-</c>, <c>-moz-</c> and <c>-o-writing-mode</c>, and
    /// <c>all</c> and <c>pointer-events</c> with a prefix, which Chromium ignores: no value
    /// is accepted for them, so that none is filed under the plain name
    /// (<see cref="CssPropertyNames.StripVendorPrefix"/>).
    /// Only a custom property may have a <c>#var(--x)</c>, which is no <c>var()</c>, or a
    /// <c>{}</c> block, as in <c>red { }</c>. Any other accepts such a block as its whole
    /// value, and only while there is a substitution to make in it.
    /// </summary>
    /// <param name="property">The CSS property name (case-insensitive).</param>
    /// <param name="value">
    /// The declaration value with its <c>!important</c> flag already stripped;
    /// importance is tracked separately by callers.
    /// </param>
    public static bool IsAcceptableDeclarationValue(string property, string value) => TryAccept(property, value, out _);

    /// <inheritdoc cref="IsAcceptableDeclarationValue(string, string)"/>
    /// <param name="lowered">
    /// The value with its keywords in lower case (<see cref="CssPropertyGrammar.Allows(string, string, out string)"/>). One with a
    /// substitution to make is as it is.
    /// </param>
    internal static bool TryAccept(string property, string value, out string lowered)
    {
        ArgumentNullException.ThrowIfNull(property);
        lowered = value;
        if (string.IsNullOrWhiteSpace(value))
            return value is not null && CssKeywords.IsCustomProperty(property);

        // Chromium ignores these names, whatever they are given. Here they would count for writing-mode, as
        // the cascade and its consumers file each prefixed name under the plain one: pages carry
        // `-ms-writing-mode: tb-rl` for old Internet Explorer next to the standard property. And `-webkit-all`
        // would count for `all`, and `-webkit-pointer-events: none` for everything in the element. Every
        // declaration is asked, and few start like that.
        if (property.StartsWith('-') && (CssKeywords.IsKeyword(property, "-ms-writing-mode") ||
            CssKeywords.IsKeyword(property, "-moz-writing-mode") || CssKeywords.IsKeyword(property, "-o-writing-mode") ||
            (!CssKeywords.IsCustomProperty(property) && (property.EndsWith("-all", StringComparison.OrdinalIgnoreCase) ||
                property.EndsWith("-pointer-events", StringComparison.OrdinalIgnoreCase)))))
        {
            return false;
        }

        var v = value.Trim().ToLowerInvariant();

        // CSS-wide keywords are always valid.
        if (CssKeywords.IsCssWideKeyword(v))
        {
            lowered = v;
            return true;
        }

        // A malformed var() or env() is invalid here and now, and an earlier declaration counts.
        var substitutions = SubstitutionSyntax.Check(v);
        if (substitutions == Substitutions.Malformed)
            return false;

        // The parser drops such a declaration, but it has not seen what a var() puts together or a script sets. It
        // also keeps a block for the mere text of a var() in it, as in `{ a: "var(--x)" }`.
        if (!CssKeywords.IsCustomProperty(property) &&
            (CssParser.HasStrayBlock(v) || (substitutions == Substitutions.None && v.StartsWith('{'))))
        {
            return false;
        }

        // Custom-property references and env() are validated after substitution,
        // not during raw cascade, so keep them for the later resolution step.
        if (substitutions == Substitutions.Valid)
            return true;

        // It takes nothing but these keywords.
        if (CssKeywords.IsKeyword(property, CssAllShorthand.All))
            return false;

        // A property that is not in the table takes anything but a `#var(--x)`, which only a custom one can have.
        return CssPropertyGrammar.Allows(property, value, out lowered) ??
            (substitutions == Substitutions.None || CssKeywords.IsCustomProperty(property));
    }
}
