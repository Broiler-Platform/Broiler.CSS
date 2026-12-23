using System;

namespace Broiler.CSS.Dom;

// Declaration validation: which values the cascade drops, so that an earlier valid declaration
// wins (CSS Syntax error recovery). What each property takes is in CssPropertyGrammar.
// CssDeclarationValidator is the public way in.
public sealed partial class CssStyleEngine
{
    // ---- Declaration value validation / error recovery --------------------

    /// <summary>
    /// CSS error recovery: returns <c>false</c> for a value that is invalid for the given
    /// property, so that the declaration is dropped and a previously cascaded valid value
    /// wins (CSS Syntax §4 / CSS 2.1 §4.1.8). What a property takes is in
    /// <see cref="CssPropertyGrammar"/>. One that is not there takes any value but an empty
    /// one, and a custom property an empty one too.
    /// Nothing is valid for <c>-ms-</c>, <c>-moz-</c> and <c>-o-writing-mode</c>, nor
    /// for <c>all</c> and <c>pointer-events</c> with a prefix, and a <c>{}</c> block
    /// (<see cref="CssParser.HasStrayBlock"/>) only for a custom property. A malformed
    /// <c>var()</c> or <c>env()</c> (<see cref="SubstitutionSyntax"/>) is valid for no
    /// property, and <c>#var(--x)</c>, which is none, only for a custom one.
    /// The supplied value must already have its <c>!important</c> flag stripped (the
    /// engine tracks importance separately).
    /// </summary>
    /// <remarks>
    /// Exposed to consumers (e.g. the HtmlBridge inline-style ingestion path)
    /// through <see cref="CssDeclarationValidator"/> so they no longer maintain a
    /// parallel, narrower copy of these rules.
    /// </remarks>
    internal static bool IsAcceptableDeclarationValue(string property, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value is not null && IsCustomProperty(property);

        // Chromium ignores these names, whatever they are given. Here they would count for writing-mode, as
        // the cascade and its consumers file each prefixed name under the plain one: pages carry
        // `-ms-writing-mode: tb-rl` for old Internet Explorer next to the standard property. And `-webkit-all`
        // would count for `all`, and `-webkit-pointer-events: none` for everything in the element. Every
        // declaration is asked, and few start like that.
        if (property.StartsWith('-') && (IsKeyword(property, "-ms-writing-mode") ||
            IsKeyword(property, "-moz-writing-mode") || IsKeyword(property, "-o-writing-mode") ||
            (!IsCustomProperty(property) && (property.EndsWith("-all", StringComparison.OrdinalIgnoreCase) ||
                property.EndsWith("-pointer-events", StringComparison.OrdinalIgnoreCase)))))
        {
            return false;
        }

        var v = value.Trim().ToLowerInvariant();

        // CSS-wide keywords are always valid.
        if (IsCssWideKeyword(v))
            return true;

        // A malformed var() or env() is invalid here and now, and an earlier declaration counts. So it does for a
        // `#var(--x)`, which has nothing to substitute, unless the property is a custom one.
        var substitutions = SubstitutionSyntax.Check(v);
        if (substitutions == Substitutions.Malformed ||
            (substitutions == Substitutions.CustomOnly && !IsCustomProperty(property)))
        {
            return false;
        }

        // The parser drops such a declaration, but it has not seen what a var() puts together or a script sets. It
        // also keeps a block for the mere text of a var() in it, as in `{ a: "var(--x)" }`.
        if (!IsCustomProperty(property) &&
            (CssParser.HasStrayBlock(v) || (substitutions == Substitutions.None && v.StartsWith('{'))))
        {
            return false;
        }

        // Custom-property references and env() are validated after substitution,
        // not during raw cascade, so keep them for the later resolution step.
        if (substitutions == Substitutions.Valid)
            return true;

        // It takes nothing but these keywords.
        if (IsKeyword(property, All))
            return false;

        return CssPropertyGrammar.Allows(property, v) ?? true;
    }
}
