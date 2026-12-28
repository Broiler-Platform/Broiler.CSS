using System;
using Broiler.CSS.Cssom;

namespace Broiler.CSS.Dom;

/// <summary>Whether what is in a group of rules can apply to any element.</summary>
internal static class CssConditionalGroups
{
    /// <summary>
    /// Whether an @supports rule applies its contents: only when its condition both parses as a
    /// &lt;supports-condition&gt; AND evaluates to true. A malformed condition (a declaration missing its
    /// parentheses, "and"/"or" mixed without grouping, …) is false; so is a well-formed but unsupported
    /// feature query — an unknown property ("unknown: green"), an invalid value ("color: rainbow"), or a
    /// &lt;general-enclosed&gt; block — resolved here through the feature-support oracle
    /// (<see cref="CssFeatureQueries.IsFeatureQuerySupported"/>).
    /// </summary>
    internal static bool SupportsApplies(string prelude) =>
        SupportsConditionSyntax.EvaluatesTrue(prelude, CssFeatureQueries.IsFeatureQuerySupported);

    /// <summary>
    /// Whether what is in <paramref name="group"/> can apply to any element: not in an @media or @supports
    /// group whose condition is false, not in a rule that browsers drop because its prelude is not valid, and
    /// not in one that is no group, such as @keyframes. An @container group applies to some elements and not to
    /// others, while there is one order of the layers and one set of registered properties for all of them.
    /// What it holds always counts for these, and so does what is in @scope and @starting-style.
    /// </summary>
    /// <param name="group">The at-rule.</param>
    /// <param name="inScope">Whether an @scope is around it, which <c>@scope (> .a)</c> needs to be valid.</param>
    /// <param name="mediaApplies">Decides the condition of an @media group.</param>
    /// <param name="supportsApplies">Decides that of an @supports group.</param>
    internal static bool GroupMayApply(
        CssAtRule group, bool inScope, Func<string, bool> mediaApplies, Func<string, bool> supportsApplies) =>
        group.Name.ToLowerInvariant() switch
        {
            "media" => mediaApplies(group.Prelude),
            "supports" => supportsApplies(group.Prelude),
            "container" => CssContainerQuerySyntax.IsValidContainerPrelude(group.Prelude),
            "scope" => CssCascadeScope.IsValidPrelude(group.Prelude, inScope),
            "starting-style" => string.IsNullOrWhiteSpace(group.Prelude),
            "layer" => CssLayerNameMetadata.IsAnonymous(group.Prelude) || CssLayerNameMetadata.IsValidLayerName(group.Prelude),
            _ => false,
        };

    /// <summary>
    /// Whether <paramref name="rule"/> is nested in a style rule that is not valid, at whatever depth. Nothing in
    /// such a rule counts, be it a style rule, an <c>@layer</c> or an <c>@property</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The selectors that the parser makes of nested ones do not tell. An <c>:is()</c> around the parent's drops an
    /// invalid one, so that <c>a:not(.x &amp;)</c> matches every link, and <c>:is(.x, &amp;)</c> every <c>.x</c>.
    /// </para>
    /// <para>
    /// One valid selector is enough to make a rule valid. In a browser all of them have to be, but the cascade
    /// keeps the valid rest of a list (<see cref="CssSelectorGapKind.Invalid"/>), and what is nested in the rule is
    /// treated like the rule itself: for <c>.btn, :bogus { color: red; .dark &amp; { color: blue } }</c> a
    /// <c>.btn</c> is red, and blue in a <c>.dark</c>.
    /// </para>
    /// </remarks>
    internal static bool IsInInvalidRule(CssRule rule)
    {
        for (var parent = rule.ParentRule; parent is not null; parent = parent.ParentRule)
        {
            if (!CssSelectorMatcher.HasValidSelector(parent.SelectorText))
                return true;
        }

        return false;
    }
}
