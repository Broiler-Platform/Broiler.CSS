using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// Cache invalidation for the style engine: what clears the memoized results (CssStyleCache), on a host's
// word or on a change to a document.
public sealed partial class CssStyleEngine
{
    /// <summary>
    /// Clears all memoized cascade/computed-style results. For a host that changes what the engine asks
    /// it for: the inline source supplied via <see cref="SetInlineStyleSource"/>, or an answer of its
    /// <see cref="ICssSelectorStateProvider"/>.
    /// </summary>
    /// <remarks>
    /// The engine follows the documents it styles by itself, but only for what it reads there. It keeps
    /// its results through a change that no rule, no <c>attr()</c>, no form control's size and no direction
    /// depends on, even if an answer of the host does. After a change of a <c>class</c> or a <c>style</c> it
    /// may keep them for the elements that no rule reaches from there.
    /// </remarks>
    public void InvalidateComputedStyleCaches() => _cache.InvalidateAll();

    /// <summary>
    /// Clears the memoized results of <paramref name="elements"/>, and of no other element: for a host
    /// that knows how far a change reaches. Every element whose style can depend on the change must be
    /// in the set — those a selector reaches through it, and those that inherit from them.
    /// </summary>
    /// <remarks>
    /// A pointer that moves from one table row to the next changes the state of a few elements, and a
    /// sheet that styles <c>tr:hover &gt; td</c> restyles them and their descendants. Clearing every
    /// element's results for it made the next query of any element in the document resolve it again.
    /// The generation still moves, so a result being computed while the change happened is not stored.
    /// </remarks>
    public void InvalidateComputedStyleCaches(IReadOnlySet<DomElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        if (elements.Count > 0)
            _cache.ForgetResultsOf(elements);
    }

    // ---- Mutation-driven invalidation -------------------------------------

    /// <summary>
    /// Raised when a change to a document has cleared memoized results: with the elements whose results are gone, or
    /// with null for those of every element. For a host that keeps something it has made of the styles, and can keep
    /// it for the other elements.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is raised by the change, on the thread that makes it and before that returns, and a handler already gets new
    /// styles. The engine hears only of changes to documents that it has styled. It does not raise this for a change
    /// that no style can depend on, so what a host has from elsewhere, such as an attribute, is not covered.
    /// </para>
    /// <para>
    /// Nor is it raised for what a host does to the engine itself, which clears the results of every element:
    /// another sheet, environment or inline style source, and <see cref="InvalidateComputedStyleCaches()"/>.
    /// </para>
    /// </remarks>
    public event Action<IReadOnlyCollection<DomElement>?>? StylesCleared;

    private void ObserveDocument(DomElement element)
    {
        if (element.OwnerDocument is not { } document)
            return;

        bool firstObservation;
        lock (_cache.Sync)
            firstObservation = _observedDocuments.Add(document);

        // Subscribe outside the lock (event add is itself synchronized); the Add guard ensures
        // exactly one subscription per document even under concurrent first-time observation.
        if (firstObservation)
            MutationRelay.Connect(document, this);
    }

    /// <summary>
    /// Tells an engine of a document's changes without the document keeping the engine alive.
    /// </summary>
    /// <remarks>
    /// Subscribed to the document itself, an engine lived as long as the document did. A renderer builds
    /// a new one for each render tree of a document that changes: each stayed behind with its rule index,
    /// and until the next change with every style it had resolved, and was told of every later change.
    /// </remarks>
    private sealed class MutationRelay(DomDocument document, CssStyleEngine engine)
    {
        private readonly WeakReference<CssStyleEngine> _engine = new(engine);

        public static void Connect(DomDocument document, CssStyleEngine engine) =>
            document.Mutated += new MutationRelay(document, engine).OnMutated;

        private void OnMutated(DomMutationRecord record)
        {
            if (_engine.TryGetTarget(out var target))
                target.OnDocumentMutated(record);
            else
                document.Mutated -= OnMutated;
        }
    }

    private void OnDocumentMutated(DomMutationRecord record)
    {
        IReadOnlyCollection<DomElement>? cleared = null;
        if (WhatRulesSee() is { } rules)
        {
            if (!CanAffectStyle(record, rules))
                return;

            if (ReachOf(record, rules) is { } root)
                cleared = _cache.InvalidateWithin(root);
        }

        if (cleared is null)
            _cache.InvalidateAll();

        StylesCleared?.Invoke(cleared);
    }

    /// <summary>
    /// The element that, with all that is in it, has every style that <paramref name="record"/> can change, or null
    /// if that is not known to be less than the document.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is for the two attributes that scripts write most. An inline style is for its element, and what is in
    /// that inherits from it or asks it as a container. What a selector says about a class or an attribute reaches
    /// down and to the siblings, with <c>:nth-child(1 of .a)</c> to those before it too. Only <c>:has()</c> reaches
    /// up. An <c>@scope</c> goes by the same selectors.
    /// </para>
    /// <para>
    /// No other attribute is here, because a pseudo-class can look for it anywhere: a form has the controls that
    /// name its <c>id</c>, and a radio button asks the others of its <c>name</c>. In a flat tree a change also
    /// reaches through slots and parts, which this does not follow.
    /// </para>
    /// </remarks>
    private DomElement? ReachOf(DomMutationRecord record, CascadeInvalidationSet rules)
    {
        if (_followsFlatTree || record.Type != DomMutationType.Attributes || record.AttributeNamespace is not null ||
            record.Target is not DomElement element)
        {
            return null;
        }

        var isStyle = CssKeywords.IsKeyword(record.AttributeName, "style");
        if (isStyle && !rules.AffectsStyle(record.AttributeName, record.OldValue, record.NewValue))
            return element;

        return (isStyle || CssKeywords.IsKeyword(record.AttributeName, "class")) && !rules.NamesPseudoClass("has")
            ? element.ParentNode as DomElement
            : null;
    }

    /// <summary>
    /// Whether <paramref name="record"/>, a change to a document this engine has styled, could make a
    /// memoized result wrong.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Scripts keep writing <c>data-*</c> and <c>aria-*</c> attributes, classes that only other scripts look
    /// for, and text. No rule sees most of that, and clearing everything for it made the next query of any
    /// element resolve it and its ancestors again.
    /// </para>
    /// <para>
    /// Every uncertainty is a yes, as in <see cref="CascadeInvalidationSet"/>: a result that is resolved
    /// again for nothing costs time, and one that is kept wrongly shows a stale page. So a change that
    /// adds, removes or moves an element is one: it can change what a selector matches all over the tree.
    /// </para>
    /// </remarks>
    private bool CanAffectStyle(DomMutationRecord record, CascadeInvalidationSet rules)
    {
        return record.Type switch
        {
            DomMutationType.Attributes when record.Target is DomElement element =>
                AttributeCanAffectStyle(element, record, rules),
            DomMutationType.CharacterData => TextCanAffectStyle(record, rules),
            DomMutationType.ChildList when IsTextOnly(record.AddedNodes) && IsTextOnly(record.RemovedNodes) =>
                TextCanAffectStyle(record, rules),
            _ => true,
        };

        // Only text and comments came or went: every element is where it was.
        static bool IsTextOnly(IReadOnlyList<DomNode>? nodes) =>
            nodes is null || nodes.All(static node => node is DomCharacterData);
    }

    private bool AttributeCanAffectStyle(DomElement element, DomMutationRecord record, CascadeInvalidationSet rules)
    {
        // The set knows attributes by name, and :lang() finds xml:lang by its namespace, whatever its prefix.
        if (record.AttributeNamespace is not null || record.AttributeName is not { } name)
            return true;

        return CssKeywords.IsKeyword(name, "style") ||
            CssKeywords.IsKeyword(name, "dir") ||
            // What the renderer has from attributes: ResolveCurrentColorForRenderer, RendererFontSizeOf and
            // SettleInheritedSpacing ask for it.
            CssKeywords.IsKeyword(name, "color") || CssKeywords.IsKeyword(name, "bordercolor") || CssKeywords.IsKeyword(name, "cellspacing") ||
            (CssKeywords.IsKeyword(name, "size") && CssKeywords.IsKeyword(element.LocalName, "font")) ||
            CssFormControlSizes.IsReadForFormControlSize(element, name) ||
            _attributesReadByAttr.ContainsKey(name) ||
            // What an element inherits from is up to the slot it is in.
            (_followsFlatTree && (CssKeywords.IsKeyword(name, "slot") || CssKeywords.IsKeyword(name, "name"))) ||
            rules.AffectsStyle(name, record.OldValue, record.NewValue);
    }

    /// <summary>Whether a change of text or comments, with every element left in its place, could change a style.</summary>
    private static bool TextCanAffectStyle(DomMutationRecord record, CascadeInvalidationSet rules)
    {
        var parent = record.Type == DomMutationType.CharacterData ? record.Target.ParentNode : record.Target;

        // The direction of an element with dir="auto" is that of the first letter in it.
        if (rules.NamesPseudoClass("dir") || (rules.NamesPseudoClass("empty") && ChangesEmptiness(record, parent)))
            return true;

        // The text in a control is its value, or that of the select around it, and a button is sized by it.
        for (var ancestor = parent as DomElement; ancestor is not null; ancestor = ancestor.ParentElement)
        {
            if (CssMarkup.TagLower(ancestor) is "textarea" or "option" or "button")
                return true;
        }

        return false;
    }

    /// <summary>Whether a change of text gave <paramref name="parent"/> its only content, or took that away.</summary>
    private static bool ChangesEmptiness(DomMutationRecord record, DomNode? parent)
    {
        var changed = record.Type == DomMutationType.CharacterData ? [record.Target] : record.AddedNodes ?? [];
        var hadContent = record.Type == DomMutationType.CharacterData
            ? record.Target is DomText && record.OldValue is { Length: > 0 }
            : record.RemovedNodes?.Any(CssSelectorMatcher.IsContent) ?? false;

        return changed.Any(CssSelectorMatcher.IsContent) != hadContent &&
            parent is not null && !parent.ChildNodes.Except(changed).Any(CssSelectorMatcher.IsContent);
    }

    // What the rules of the registered sheets can see of a change, once it has paid to find out. A function
    // of the sheets alone, like the rule index. Guarded by CssStyleCache.Sync, as is the flag.
    private CascadeInvalidationSet? _whatRulesSee;
    private bool _sheetsHaveMetAChange;

    private void ForgetWhatRulesSee()
    {
        _whatRulesSee = null;
        _sheetsHaveMetAChange = false;
    }

    /// <summary>
    /// What the rules can see of a change, or <see langword="null"/> when that is not worth asking: with
    /// nothing memoized, or for the first change since the sheets were registered.
    /// </summary>
    /// <remarks>
    /// Scanning the sheets of a large framework takes a few milliseconds. A renderer's engine styles a
    /// document once and is dropped, and until it is collected it hears of the changes that follow. The
    /// first of them clears its results unasked, and it never gets to a second with anything to lose.
    /// </remarks>
    private CascadeInvalidationSet? WhatRulesSee()
    {
        List<CssStyleSheet> sheets;
        int generation;
        lock (_cache.Sync)
        {
            if (!_cache.HasResults)
                return null;
            if (_whatRulesSee is not null)
                return _whatRulesSee;
            if (!_sheetsHaveMetAChange)
            {
                _sheetsHaveMetAChange = true;
                return null;
            }

            sheets = _sheets.ConvertAll(static entry => entry.Sheet);
            generation = _sheetGeneration;
        }

        // Scanned outside the lock, and kept only if the sheets are still the same.
        var seen = CascadeInvalidationSet.Build(sheets);
        lock (_cache.Sync)
            return generation == _sheetGeneration ? _whatRulesSee = seen : null;
    }
}
