using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// Cache invalidation for the style engine: what clears the memoized results, on a host's word or on a
// change to a document, and what keeps a result that such a change overtook from being stored.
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
    /// depends on, even if an answer of the host does.
    /// </remarks>
    public void InvalidateComputedStyleCaches() => InvalidateAll();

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
        if (elements.Count == 0)
            return;

        lock (_sync)
        {
            _cacheGeneration++;
            foreach (var element in elements)
            {
                RemoveCachedResults(element, pseudo: null, mode: default);
                if (!_cacheVariants.Remove(element, out var variants))
                    continue;

                foreach (var (pseudo, mode) in variants)
                    RemoveCachedResults(element, pseudo, mode);
            }
        }
    }

    private void RemoveCachedResults(DomElement element, string? pseudo, RenderMode mode)
    {
        _cache.TryRemove((element, pseudo, mode), out _);
        _sparseCache.TryRemove((element, pseudo, mode), out _);
        _declaredCascadeCache.TryRemove((element, pseudo, false, mode), out _);
        _declaredCascadeCache.TryRemove((element, pseudo, true, mode), out _);
        _cascadedStyleCache.TryRemove((element, pseudo, false, mode), out _);
        _cascadedStyleCache.TryRemove((element, pseudo, true, mode), out _);

        if (pseudo is not null)
            return;

        _customPropertyCache.TryRemove((element, mode), out _);
        _textColorCache.TryRemove((element, mode), out _);
        _darkSchemeCache.TryRemove((element, mode), out _);
        _fontSizeCache.TryRemove((element, mode), out _);
        _flows.Remove((element, mode));
    }

    // ---- Mutation-driven invalidation -------------------------------------

    private void ObserveDocument(DomElement element)
    {
        if (element.OwnerDocument is not { } document)
            return;

        bool firstObservation;
        lock (_sync)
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
        if (CanAffectStyle(record))
            InvalidateAll();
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
    private bool CanAffectStyle(DomMutationRecord record)
    {
        if (WhatRulesSee() is not { } rules)
            return true;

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

        return IsKeyword(name, "style") ||
            IsKeyword(name, "dir") ||
            // What the renderer has from attributes: ResolveCurrentColorForRenderer, RendererFontSizeOf and
            // SettleInheritedSpacing ask for it.
            IsKeyword(name, "color") || IsKeyword(name, "bordercolor") || IsKeyword(name, "cellspacing") ||
            (IsKeyword(name, "size") && IsKeyword(element.LocalName, "font")) ||
            IsReadForFormControlSize(element, name) ||
            _attributesReadByAttr.ContainsKey(name) ||
            // What an element inherits from is up to the slot it is in.
            (_followsFlatTree && (IsKeyword(name, "slot") || IsKeyword(name, "name"))) ||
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
            if (TagLower(ancestor) is "textarea" or "option" or "button")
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
    // of the sheets alone, like the rule index. Guarded by _sync, as is the flag.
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
        lock (_sync)
        {
            if (!_hasMemoizedResults)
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
        lock (_sync)
            return generation == _sheetGeneration ? _whatRulesSee = seen : null;
    }

    private void InvalidateAll()
    {
        // The generation bump is under _sync (reentrant: callers such as AddStyleSheet already hold
        // it). Bump first, inside the lock, and clear the memos inside it too: the caches are
        // concurrent now and would not need the lock for their own sake, but the generation-guarded
        // stores in GetCascadedStyle / GetCascadedDeclarationMap compare and publish under this same
        // lock, and a clear that slipped between their compare and their store would leave a stale
        // entry behind for good.
        lock (_sync)
        {
            _cacheGeneration++;
            if (!_hasMemoizedResults)
                return;

            _hasMemoizedResults = false;
            _cache.Clear();
            _declaredCascadeCache.Clear();
            _cascadedStyleCache.Clear();
            _sparseCache.Clear();
            _customPropertyCache.Clear();
            _textColorCache.Clear();
            _darkSchemeCache.Clear();
            _fontSizeCache.Clear();
            _flows.Clear();
            _cacheVariants.Clear();
        }
    }

    // ---- The generation guard ----------------------------------------------

    // The generation guard every memo in this engine publishes through (see the _sync note in the
    // primary partial): capture _cacheGeneration before computing, and store only if no InvalidateAll
    // ran in between. The compare and the store take _sync, the lock InvalidateAll bumps and clears under,
    // so an invalidation lands either before the store (which then rejects the result) or after it
    // (which then clears the entry), never between the two.
    private int CaptureCacheGeneration()
    {
        lock (_sync)
            return _cacheGeneration;
    }

    private void StoreIfCurrent<TValue>(
        IDictionary<(DomElement Element, string? Pseudo, RenderMode Mode), TValue> cache,
        (DomElement Element, string? Pseudo, RenderMode Mode) key, TValue value, int generation) =>
        StoreIfCurrent(cache, key, value, generation, key.Element, key.Pseudo, key.Mode);

    private void StoreIfCurrent<TValue>(
        IDictionary<(DomElement Element, string? Pseudo, bool IncludeInline, RenderMode Mode), TValue> cache,
        (DomElement Element, string? Pseudo, bool IncludeInline, RenderMode Mode) key, TValue value, int generation) =>
        StoreIfCurrent(cache, key, value, generation, key.Element, key.Pseudo, key.Mode);

    private void StoreIfCurrent<TValue>(
        IDictionary<(DomElement Element, RenderMode Mode), TValue> cache,
        (DomElement Element, RenderMode Mode) key, TValue value, int generation) =>
        StoreIfCurrent(cache, key, value, generation, key.Element, null, key.Mode);

    private void StoreIfCurrent<TKey, TValue>(IDictionary<TKey, TValue> cache, TKey key, TValue value,
        int generation, DomElement element, string? pseudo, RenderMode mode)
        where TKey : notnull
    {
        lock (_sync)
        {
            if (generation != _cacheGeneration)
                return;

            if (pseudo is not null || mode != default)
            {
                if (!_cacheVariants.TryGetValue(element, out var variants))
                    _cacheVariants[element] = variants = [];

                variants.Add((pseudo, mode));
            }

            cache[key] = value;
            _hasMemoizedResults = true;
        }
    }
}
