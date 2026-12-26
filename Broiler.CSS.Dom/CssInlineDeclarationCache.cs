using System;
using System.Threading;

namespace Broiler.CSS.Dom;

/// <summary>Shares the checked declarations of inline style texts that recur in the same document mode.</summary>
internal sealed class CssInlineDeclarationCache
{
    private const int Capacity = 4096;
    private const int MaxCachedTextLength = 4096;

    private readonly BoundedCache<StyleKey, CachedStyle> _entries =
        new(limit: Capacity);

    // One fingerprint per slot. A miss replaces its slot, so a stream of unique texts usually
    // leaves only fingerprints behind. A hash collision can affect admission but never a cache hit.
    private readonly long[] _recentMisses = new long[Capacity];

    // Publish only admitted styles here. These immutable entries let consecutive calls in either
    // mode compare the text directly, before hashing or probing the shared cache.
    private CachedStyle? _recentStandards;
    private CachedStyle? _recentQuirks;

    internal CssStyleEngine.CheckedDeclaration[] GetOrCheck(string text)
    {
        if (text.Length > MaxCachedTextLength)
            return ParseAndCheck(text);

        var quirksMode = CssDocumentMode.QuirksMode;
        ref var recent = ref (quirksMode ? ref _recentQuirks : ref _recentStandards);
        var latest = Volatile.Read(ref recent);
        if (latest is not null && string.Equals(latest.Text, text, StringComparison.Ordinal))
            return latest.Declarations;

        var key = new StyleKey(text, quirksMode);
        if (_entries.TryGetValue(key, out var cached))
        {
            Volatile.Write(ref recent, cached);
            return cached.Declarations;
        }

        var declarations = ParseAndCheck(text);
        var hash = key.GetHashCode();
        // The extra 1 reserves zero for a slot that has not seen a miss.
        var fingerprint = ((long)hash << 32) | (uint)((text.Length << 1) + (key.QuirksMode ? 2 : 1));
        var slot = hash & (Capacity - 1);
        if (Interlocked.Exchange(ref _recentMisses[slot], fingerprint) == fingerprint)
        {
            var admitted = new CachedStyle(text, declarations);
            _entries.Add(key, admitted);
            Volatile.Write(ref recent, admitted);
        }

        return declarations;
    }

    private sealed class CachedStyle(string text, CssStyleEngine.CheckedDeclaration[] declarations)
    {
        public string Text { get; } = text;
        public CssStyleEngine.CheckedDeclaration[] Declarations { get; } = declarations;
    }

    private readonly record struct StyleKey(string Text, bool QuirksMode)
    {
        private readonly int _hash = HashCode.Combine(Text, QuirksMode);

        public override int GetHashCode() => _hash;
    }

    private static CssStyleEngine.CheckedDeclaration[] ParseAndCheck(string text) =>
        CssStyleEngine.CheckDeclarations(new CssParser().ParseDeclarations(text));
}
