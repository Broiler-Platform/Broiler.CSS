using System;
using System.Collections.Generic;
using Broiler.CSS.Cssom;

namespace Broiler.CSS.Dom;

/// <summary>
/// Resolves and expands leading <c>@import</c> rules according to CSS Cascade 5 §2.
/// </summary>
public static class CssImportResolver
{
    /// <summary>
    /// Default maximum nesting depth for recursive <c>@import</c> resolution.
    /// </summary>
    public const int DefaultMaxDepth = 32;

    /// <summary>
    /// Resolves leading <c>@import</c> rules in <paramref name="sheet"/> using the provided
    /// <paramref name="loader"/>, returning a new <see cref="CssStyleSheet"/> with imports expanded.
    /// If no <c>@import</c> rules are present, returns <paramref name="sheet"/> unchanged.
    /// </summary>
    public static CssStyleSheet ResolveImports(
        CssStyleSheet sheet,
        ICssStyleSheetLoader loader,
        string? baseUrl = null,
        int maxDepth = DefaultMaxDepth)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(loader);

        var resolvedRules = ResolveImports(sheet.Rules, loader, baseUrl, maxDepth);
        if (ReferenceEquals(resolvedRules, sheet.Rules))
            return sheet;

        return new CssStyleSheet(resolvedRules, sheet.Diagnostics);
    }

    /// <summary>
    /// Resolves leading <c>@import</c> rules in <paramref name="rules"/> using the provided
    /// <paramref name="loader"/>, returning the expanded rule list.
    /// </summary>
    public static IReadOnlyList<CssRule> ResolveImports(
        IReadOnlyList<CssRule> rules,
        ICssStyleSheetLoader loader,
        string? baseUrl = null,
        int maxDepth = DefaultMaxDepth)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(loader);

        if (rules.Count == 0)
            return rules;

        var hasImports = false;
        for (var i = 0; i < rules.Count; i++)
        {
            if (rules[i] is CssAtRule at && at.Name.Equals("import", StringComparison.OrdinalIgnoreCase))
            {
                hasImports = true;
                break;
            }
        }

        if (!hasImports)
            return rules;

        var chain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(baseUrl))
            chain.Add(baseUrl);

        return ResolveImportsCore(rules, loader, baseUrl, depth: 0, maxDepth, chain);
    }

    private static List<CssRule> ResolveImportsCore(
        IReadOnlyList<CssRule> rules,
        ICssStyleSheetLoader loader,
        string? referrerUrl,
        int depth,
        int maxDepth,
        HashSet<string> chain)
    {
        var result = new List<CssRule>(rules.Count);
        var importsAllowed = true;
        var sawImport = false;

        foreach (var rule in rules)
        {
            if (rule is CssAtRule atRule)
            {
                var isCharset = atRule.Name.Equals("charset", StringComparison.OrdinalIgnoreCase);
                var isLayerStatement = atRule.Name.Equals("layer", StringComparison.OrdinalIgnoreCase) && !atRule.HasBlock;
                var isImport = atRule.Name.Equals("import", StringComparison.OrdinalIgnoreCase);

                if (isCharset)
                {
                    result.Add(rule);
                    continue;
                }

                if (isLayerStatement)
                {
                    if (sawImport)
                        importsAllowed = false;
                    result.Add(rule);
                    continue;
                }

                if (isImport)
                {
                    if (importsAllowed)
                    {
                        sawImport = true;
                        ExpandSingleImport(atRule, loader, referrerUrl, depth, maxDepth, chain, result);
                    }
                    // Misplaced @import after other rules: invalid per CSS Cascade 5 §2; ignored.
                    continue;
                }

                // Any other at-rule (@media, @supports, @layer with block, etc.) ends the import sequence.
                importsAllowed = false;
                result.Add(rule);
            }
            else
            {
                // Style rules end the import sequence.
                importsAllowed = false;
                result.Add(rule);
            }
        }

        return result;
    }

    private static void ExpandSingleImport(
        CssAtRule atRule,
        ICssStyleSheetLoader loader,
        string? referrerUrl,
        int depth,
        int maxDepth,
        HashSet<string> chain,
        List<CssRule> result)
    {
        var import = CssomRuleMetadata.GetImport(atRule);

        // CSS Cascade 5 §2: supports() condition must be evaluated before fetching.
        // If false, the stylesheet must not be fetched. Nor does the import declare its layer.
        if (import.Supports is not null && !EvaluatesSupports(import.Supports))
            return;

        var layerName = import.Layer switch
        {
            CssImportLayer.Named => import.LayerName,
            CssImportLayer.Anonymous => string.Empty,
            _ => null,
        };

        IReadOnlyList<CssRule>? rules = LoadImport(import, loader, referrerUrl, depth, maxDepth, chain);
        if (rules is null)
        {
            // Without its sheet, a named layer still takes its place in the layer order.
            if (string.IsNullOrEmpty(layerName))
                return;
            rules = [CreateLayerStatement(layerName)];
        }
        else if (layerName is not null)
        {
            rules = [new CssAtRule("layer", layerName, blockText: string.Empty, declarations: null, rules, default)];
        }

        // The media query goes around the layer: @media … { @layer … { … } }, or @media … { @layer …; }.
        if (!string.IsNullOrWhiteSpace(import.Media))
            rules = [new CssAtRule("media", import.Media.Trim(), blockText: string.Empty, declarations: null, rules, default)];
        result.AddRange(rules);
    }

    /// <summary>
    /// The rules of the sheet that <paramref name="import"/> asks for, with its own imports expanded,
    /// or <see langword="null"/> when it cannot be had.
    /// </summary>
    private static List<CssRule>? LoadImport(
        CssImportMetadata import,
        ICssStyleSheetLoader loader,
        string? referrerUrl,
        int depth,
        int maxDepth,
        HashSet<string> chain)
    {
        if (string.IsNullOrWhiteSpace(import.Href))
            return null;

        if (depth >= maxDepth)
            return null;

        var targetUrl = ResolveUrl(import.Href, referrerUrl);
        if (!chain.Add(targetUrl))
            return null; // Cycle detected.

        try
        {
            var cssText = loader.LoadStyleSheet(import.Href, referrerUrl);
            if (cssText is null)
                return null; // Unavailable, blocked by CSP, etc.

            var importedSheet = new CssParser().ParseStyleSheet(cssText);
            var rules = ResolveImportsCore(importedSheet.Rules, loader, targetUrl, depth + 1, maxDepth, chain);

            // Filter out any top-level @charset from imported sheets.
            rules.RemoveAll(static rule =>
                rule is CssAtRule at && at.Name.Equals("charset", StringComparison.OrdinalIgnoreCase));
            return rules;
        }
        finally
        {
            chain.Remove(targetUrl);
        }
    }

    private static CssAtRule CreateLayerStatement(string layerName) =>
        new("layer", layerName, blockText: null, declarations: null, rules: null, default);

    private static bool EvaluatesSupports(string rawCondition)
    {
        if (string.IsNullOrWhiteSpace(rawCondition))
            return false;

        var cleaned = CssSyntax.RemoveComments(rawCondition).Trim();
        if (cleaned.Length == 0)
            return false;

        if (CssFeatureQueries.EvaluatesSupportsCondition(cleaned))
            return true;

        if (!cleaned.StartsWith('(') || !cleaned.EndsWith(')'))
            return CssFeatureQueries.EvaluatesSupportsCondition($"({cleaned})");

        return false;
    }

    private static string ResolveUrl(string href, string? referrerUrl)
    {
        if (string.IsNullOrWhiteSpace(referrerUrl))
            return href;

        if (Uri.TryCreate(referrerUrl, UriKind.Absolute, out var baseUri))
        {
            if (Uri.TryCreate(baseUri, href, out var resolvedUri))
                return resolvedUri.AbsoluteUri;
        }
        else
        {
            if (href.Contains("://", StringComparison.Ordinal) || href.StartsWith('/'))
                return href;

            var lastSlash = referrerUrl.LastIndexOf('/');
            if (lastSlash >= 0)
                return referrerUrl[..(lastSlash + 1)] + href;
        }

        return href;
    }
}
