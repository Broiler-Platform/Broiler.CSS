using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Broiler.CSS.Cssom;

namespace Broiler.CSS.Dom;

/// <summary>
/// Maintains the cascade layer hierarchy, declaration ordering, and ordinal indices
/// for CSS Cascade 5 (§6.4 Cascade Layers).
/// </summary>
/// <remarks>
/// <para>
/// Layers are ordered by the order in which they first appear in a stylesheet or import.
/// Sublayers within a layer sort hierarchically: for two layers with the same parent,
/// the order they first appear sets their precedence; for layers with different parents,
/// their relative order is determined by their lowest common ancestor.
/// </para>
/// <para>
/// Normal declarations: unlayered styles beat all layers; later layers beat earlier layers.
/// Important declarations: layer precedence is reversed.
/// </para>
/// <para>
/// Names are compared as identifiers, without their escapes and with case. A layer's canonical name is
/// the text that <see cref="CssLayerNameMetadata.NormalizeLayerName"/> gives for every spelling of it.
/// </para>
/// <para>
/// A layer has its place from a conditional group only if the group applies. The style engine knows which
/// ones do; without it, as in <see cref="Build(IReadOnlyList{CssRule})"/>, every condition counts as true.
/// </para>
/// </remarks>
public sealed class CssCascadeLayerOrder
{
    /// <summary>
    /// The sentinel layer index assigned to unlayered style rules, which sorts higher
    /// than any cascade layer for normal declarations.
    /// </summary>
    public const int UnlayeredIndex = int.MaxValue;

    private readonly LayerNode _root = new(string.Empty, string.Empty, null);

    // By canonical name, in which a dot or a `$` that belongs to an identifier has a backslash. So `a\.b` is
    // not the `b` in `a`, and a layer that is named `\$anon_1` is not the anonymous `$anon_1`.
    private readonly Dictionary<string, LayerNode> _nodesByFullName = new(StringComparer.Ordinal);
    private readonly Dictionary<CssAtRule, LayerNode> _ruleToNode = [];
    private readonly List<string> _orderedLayerNames = [];

    private int _anonCounter;
    private bool _isFrozen;

    /// <summary>
    /// The total number of unique cascade layers registered.
    /// </summary>
    public int LayerCount => _nodesByFullName.Count;

    /// <summary>
    /// The canonical names of all registered layers in ascending order of normal cascade priority.
    /// </summary>
    public IReadOnlyList<string> OrderedLayerNames
    {
        get
        {
            EnsureFrozen();
            return _orderedLayerNames;
        }
    }

    /// <summary>
    /// Declares a layer by name (e.g. "base" or "framework.grid") in the given parent context.
    /// Returns the resolved canonical full name (e.g. "base" or "parent.framework.grid"), or an
    /// empty string if <paramref name="name"/> is not a valid layer name.
    /// </summary>
    public string DeclareLayer(string name, string? parentLayer = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        return DeclareLayer(name, ResolveParentNode(parentLayer))?.FullName ?? string.Empty;
    }

    private LayerNode? DeclareLayer(string name, LayerNode parent)
    {
        _isFrozen = false;

        var segments = CssLayerNameMetadata.GetSegments(name);
        if (segments.Length == 0)
            return null;

        var current = parent;
        foreach (var segment in segments)
        {
            if (!current.ChildrenByName.TryGetValue(segment, out var child))
            {
                var fullName = current == _root ? segment : $"{current.FullName}.{segment}";
                child = new LayerNode(segment, fullName, current);
                current.Children.Add(child);
                current.ChildrenByName[segment] = child;
                _nodesByFullName[fullName] = child;
            }
            current = child;
        }

        return current;
    }

    /// <summary>
    /// Declares a new anonymous layer in the given parent context.
    /// Returns a unique internal identifier for the anonymous layer.
    /// </summary>
    public string DeclareAnonymousLayer(string? parentLayer = null) =>
        DeclareAnonymousLayer(ResolveParentNode(parentLayer)).FullName;

    private LayerNode DeclareAnonymousLayer(LayerNode parent)
    {
        _isFrozen = false;

        var anonId = $"$anon_{++_anonCounter}";
        var fullName = parent == _root ? anonId : $"{parent.FullName}.{anonId}";
        var child = new LayerNode(anonId, fullName, parent);

        parent.Children.Add(child);
        _nodesByFullName[fullName] = child;
        return child;
    }

    /// <summary>
    /// Declares layer ordering from an @layer statement prelude (e.g. "reset, base, framework.grid;").
    /// </summary>
    public void DeclareStatement(string prelude, string? parentLayer = null) =>
        DeclareStatement(prelude, ResolveParentNode(parentLayer));

    private void DeclareStatement(string prelude, LayerNode parent)
    {
        if (string.IsNullOrWhiteSpace(prelude))
            return;

        var names = CssLayerNameMetadata.ParseStatementLayerNames(prelude);
        foreach (var name in names)
        {
            DeclareLayer(name, parent);
        }
    }

    /// <summary>
    /// Returns the zero-based layer index for the given layer name, or <see cref="UnlayeredIndex"/>
    /// if <paramref name="name"/> is null, empty, or whitespace. Returns -1 if the layer is unknown.
    /// </summary>
    public int GetLayerIndex(string? name)
    {
        if (CssLayerNameMetadata.IsAnonymous(name))
            return UnlayeredIndex;

        EnsureFrozen();
        var normalized = CssLayerNameMetadata.NormalizeLayerName(name);
        return _nodesByFullName.TryGetValue(normalized, out var node) ? node.DirectRulesIndex : -1;
    }

    /// <summary>
    /// Returns the zero-based layer index for the given @layer block rule, or -1 if it has none: it was
    /// not scanned, or its name or a style rule around it is invalid, and then nothing in the block applies.
    /// </summary>
    public int GetLayerIndex(CssAtRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        EnsureFrozen();
        return _ruleToNode.TryGetValue(rule, out var node) ? node.DirectRulesIndex : -1;
    }

    /// <summary>
    /// Scans a sequence of rules, registering all @layer statement rules, @layer blocks,
    /// and @import layers in their source declaration order. An @layer block with an invalid name is
    /// left out, and so are the layers declared in it or in another group with an invalid prelude. The layers
    /// in an @media or @supports group count whatever its condition is.
    /// </summary>
    /// <remarks>Layers in a style rule that is not valid are left out as well, as browsers drop it with all that is in it.</remarks>
    public void Scan(IEnumerable<CssRule> rules, string? parentLayer = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        Scan(rules, ResolveParentNode(parentLayer), inScope: false, static _ => true, static _ => true);
    }

    /// <summary>
    /// Scans as <see cref="Scan(IEnumerable{CssRule}, string)"/> does, but only what applies: not the
    /// layers in an @media or @supports group whose condition is false, nor that of an @import with such a
    /// condition. <paramref name="mediaApplies"/> and <paramref name="supportsApplies"/> have to be the
    /// ones by which the cascade selects its rules.
    /// </summary>
    internal void Scan(IEnumerable<CssRule> rules, Func<string, bool> mediaApplies, Func<string, bool> supportsApplies) =>
        Scan(rules, _root, inScope: false, mediaApplies, supportsApplies);

    private void Scan(
        IEnumerable<CssRule> rules,
        LayerNode parent,
        bool inScope,
        Func<string, bool> mediaApplies,
        Func<string, bool> supportsApplies)
    {
        _isFrozen = false;

        foreach (var rule in rules)
        {
            if (rule is not CssAtRule atRule)
                continue;

            if (atRule.Name.Equals("layer", StringComparison.OrdinalIgnoreCase))
            {
                if (CssStyleEngine.IsInInvalidRule(atRule))
                    continue;

                if (atRule.HasBlock)
                {
                    var layerNode = CssLayerNameMetadata.IsAnonymous(atRule.Prelude)
                        ? GetOrCreateAnonymousNode(atRule, parent)
                        : DeclareLayer(atRule.Prelude, parent);
                    // The parser drops a block with an invalid name. One in a rule that was not parsed
                    // declares no layer, and neither does what is in it.
                    if (layerNode is null)
                        continue;

                    _ruleToNode[atRule] = layerNode;
                    if (atRule.Rules.Count > 0)
                        Scan(atRule.Rules, layerNode, inScope, mediaApplies, supportsApplies);
                }
                else
                {
                    DeclareStatement(atRule.Prelude, parent);
                }
            }
            else if (atRule.Name.Equals("import", StringComparison.OrdinalIgnoreCase))
            {
                var meta = CssomRuleMetadata.GetImport(atRule);
                if (!ImportApplies(meta))
                    continue;

                if (meta.Layer == CssImportLayer.Anonymous)
                {
                    _ruleToNode[atRule] = GetOrCreateAnonymousNode(atRule, parent);
                }
                else if (meta.Layer == CssImportLayer.Named && meta.LayerName is not null &&
                         DeclareLayer(meta.LayerName, parent) is { } layerNode)
                {
                    _ruleToNode[atRule] = layerNode;
                }
            }
            else if (atRule.HasBlock && atRule.Rules.Count > 0 &&
                     CssStyleEngine.GroupMayApply(atRule, inScope, mediaApplies, supportsApplies))
            {
                // Conditional group rules (@media, @supports, @container) do not form layers,
                // but any @layer rules declared inside them participate in the global layer order.
                Scan(atRule.Rules, parent, inScope || atRule.Name.Equals("scope", StringComparison.OrdinalIgnoreCase), mediaApplies, supportsApplies);
            }
        }

        // supports() holds a condition or a bare declaration. In parentheses, either is a condition.
        bool ImportApplies(CssImportMetadata import) =>
            mediaApplies(import.Media) &&
            (import.Supports is null || supportsApplies($"({import.Supports})"));
    }

    /// <summary>
    /// Freezes the registry and assigns linear ordinal indices to all registered layers.
    /// </summary>
    public void Freeze()
    {
        if (_isFrozen)
            return;

        var nextIndex = 0;
        AssignIndices(_root, ref nextIndex);

        _orderedLayerNames.Clear();
        var allNodes = _nodesByFullName.Values.OrderBy(static node => node.DirectRulesIndex);
        foreach (var node in allNodes)
        {
            _orderedLayerNames.Add(node.FullName);
        }

        _isFrozen = true;
    }

    /// <summary>
    /// Builds a frozen layer order registry by scanning the rules across the given stylesheets for a specific origin.
    /// </summary>
    public static CssCascadeLayerOrder Build(
        IReadOnlyList<(CssStyleSheet Sheet, CssOrigin Origin)> sheets,
        CssOrigin origin = CssOrigin.Author)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        var order = new CssCascadeLayerOrder();

        foreach (var (sheet, sheetOrigin) in sheets)
        {
            if (sheetOrigin == origin)
                order.Scan(sheet.Rules);
        }

        order.Freeze();
        return order;
    }

    /// <summary>
    /// Builds a frozen layer order registry by scanning the given rules.
    /// </summary>
    public static CssCascadeLayerOrder Build(IReadOnlyList<CssRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var order = new CssCascadeLayerOrder();
        order.Scan(rules);
        order.Freeze();
        return order;
    }

    private void EnsureFrozen()
    {
        if (!_isFrozen)
            Freeze();
    }

    private LayerNode ResolveParentNode(string? parentLayer)
    {
        if (string.IsNullOrEmpty(parentLayer))
            return _root;

        // A canonical name is a key as it is. That of an anonymous layer is not a <layer-name>, so nothing
        // would be left of it if it was normalized.
        if (_nodesByFullName.TryGetValue(parentLayer, out var node))
            return node;

        var normalized = CssLayerNameMetadata.NormalizeLayerName(parentLayer);
        return _nodesByFullName.TryGetValue(normalized, out node) ? node : _root;
    }

    private LayerNode GetOrCreateAnonymousNode(CssAtRule atRule, LayerNode parent) =>
        _ruleToNode.TryGetValue(atRule, out var existing) ? existing : DeclareAnonymousLayer(parent);

    private void AssignIndices(LayerNode node, ref int nextIndex)
    {
        // First, assign indices to all sublayers in their declaration order.
        foreach (var child in node.Children)
        {
            AssignIndices(child, ref nextIndex);
        }

        // Direct rules inside this layer sort after all its sublayers.
        if (node != _root)
        {
            node.DirectRulesIndex = nextIndex++;
        }
    }

    private sealed class LayerNode(string name, string fullName, LayerNode? parent)
    {
        public string Name { get; } = name;
        public string FullName { get; } = fullName;
        public LayerNode? Parent { get; } = parent;
        public List<LayerNode> Children { get; } = [];
        public Dictionary<string, LayerNode> ChildrenByName { get; } = new(StringComparer.Ordinal);
        public int DirectRulesIndex { get; set; } = -1;
    }
}
