using System;

namespace Broiler.CSS.Dom;

/// <summary>
/// Shared CSS declaration-value validator implementing the CSS error-recovery
/// rules (CSS Syntax §4 / CSS 2.1 §4.1.8): a declaration whose value is invalid
/// for its property is dropped so a previously cascaded valid value wins.
/// </summary>
/// <remarks>
/// This is the single canonical entry point for closed-keyword value validation.
/// It projects the cascade engine's own <see cref="CssStyleEngine"/> logic so
/// consumers such as the HtmlBridge inline-style ingestion path validate against
/// exactly the same table the cascade uses, instead of maintaining a parallel,
/// narrower copy that can drift.
/// </remarks>
public static class CssDeclarationValidator
{
    /// <summary>
    /// Returns <c>false</c> for values that are clearly invalid for the given
    /// property. Properties with a closed set of keyword values are validated,
    /// and so are <c>width</c>, <c>height</c>, their minimum and maximum,
    /// <c>list-style</c> with its longhands, <c>border-spacing</c>, and the
    /// flow-relative properties, such as <c>margin-inline-start</c>. Of other
    /// lengths only some mistakes are found. Most other properties accept any
    /// non-empty value, and a custom property an empty one too. CSS-wide keywords
    /// (<c>inherit</c>/<c>initial</c>/<c>unset</c>/<c>revert</c>) and deferred
    /// substitutions (<c>var()</c>/<c>env()</c>) are always accepted and resolved
    /// later, unless one of the functions is malformed, as in <c>var(x)</c>. No property
    /// takes that, a custom one included.
    /// The other exceptions are <c>-ms-</c>, <c>-moz-</c> and <c>-o-writing-mode</c>, and
    /// <c>all</c>, <c>pointer-events</c> and the properties of lists and tables with a
    /// prefix, which Chromium ignores: no value is accepted for them, so that none is filed
    /// under the plain name (<see cref="CssPropertyNames.StripVendorPrefix"/>).
    /// Only a custom property may have a <c>{}</c> block, as in <c>red { }</c>. Any other
    /// accepts one as its whole value, and only while there is a substitution to make in it.
    /// </summary>
    /// <param name="property">The CSS property name (case-insensitive).</param>
    /// <param name="value">
    /// The declaration value with its <c>!important</c> flag already stripped;
    /// importance is tracked separately by callers.
    /// </param>
    public static bool IsAcceptableDeclarationValue(string property, string value)
    {
        ArgumentNullException.ThrowIfNull(property);
        return CssStyleEngine.IsAcceptableDeclarationValue(property, value);
    }
}
