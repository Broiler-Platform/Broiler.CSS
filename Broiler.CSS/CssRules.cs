using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;

namespace Broiler.CSS;

public abstract class CssRule
{
    /// <summary>
    /// The style rule that this rule is nested in, also with a group such as <c>@media</c> in between, or null if
    /// there is none.
    /// </summary>
    /// <remarks>
    /// Browsers drop a style rule that is not valid with all that is nested in it. The parser does not know which
    /// pseudo-classes there are, and so leaves that to whoever applies the rules. The selector it gives a nested
    /// rule does not show it: <c>a:not(.x &amp;)</c> in a rule for <c>.nav :bogus</c> becomes
    /// <c>a:not(.x :is(.nav :bogus))</c>, which is valid and matches every link. Whoever makes a new rule of a parsed
    /// one has to hand this on.
    /// </remarks>
    public CssParentRule? ParentRule { get; init; }
}

/// <summary>A style rule, as the rules that are nested in it know it.</summary>
public sealed class CssParentRule(string selectorText, CssParentRule? parentRule)
{
    /// <summary>
    /// Its selectors as they are written, but for comments. A <c>&amp;</c> in them is for its own parent rule.
    /// </summary>
    public string SelectorText { get; } = selectorText;

    /// <summary>The style rule that it is nested in itself, or null if there is none.</summary>
    public CssParentRule? ParentRule { get; } = parentRule;
}

/// <summary>
/// A style rule. The parser flattens nested ones (CSS Nesting 1): each follows the rule it was nested in, its
/// <see cref="CssRule.ParentRule"/>, and has an absolute selector. Declarations that come after a nested rule, or
/// directly in a nested group such as <c>@media</c>, are a rule of their own in that place, with the selector of
/// the rule they belong to.
/// </summary>
public sealed class CssStyleRule(CssSelectorList selectors, CssDeclarationBlock declarations, CssSourceRange range) : CssRule
{
    public CssSelectorList Selectors { get; } = selectors;

    /// <summary>
    /// Where the rule is in its source, from its selector to its closing brace. For declarations that are a
    /// rule of their own, from the first of them to the last.
    /// </summary>
    public CssSourceRange Range { get; } = range;

    public CssDeclarationBlock Declarations { get; } = declarations;
}

public sealed class CssAtRule : CssRule
{
    private readonly ReadOnlyCollection<CssRule> _rules;
    private readonly ReadOnlyMemory<char>? _sourceBlock;
    private string? _blockText;

    public CssAtRule(string name, string prelude, string? blockText, CssDeclarationBlock? declarations,
        IEnumerable<CssRule>? rules, CssSourceRange range)
        : this(name, prelude, declarations, rules, range)
    {
        _blockText = blockText;
    }

    internal CssAtRule(string name, string prelude, CssDeclarationBlock? declarations,
        IEnumerable<CssRule>? rules, CssSourceRange range, ReadOnlyMemory<char> sourceBlock)
        : this(name, prelude, declarations, rules, range)
    {
        _sourceBlock = sourceBlock;
    }

    private CssAtRule(string name, string prelude, CssDeclarationBlock? declarations,
        IEnumerable<CssRule>? rules, CssSourceRange range)
    {
        Name = name;
        Prelude = prelude;
        Range = range;
        Declarations = declarations;
        _rules = (rules ?? []).ToList().AsReadOnly();
    }

    public string Name { get; }

    public CssSourceRange Range { get; }

    public string Prelude { get; }

    /// <summary>
    /// The text of its block, or null if it has none. At-rules in a block of declarations, such as the margin
    /// boxes of an <c>@page</c>, are only in here.
    /// </summary>
    public string? BlockText
    {
        get
        {
            var text = Volatile.Read(ref _blockText);
            if (text is not null || _sourceBlock is not { } block)
                return text;

            text = block.ToString();
            return Interlocked.CompareExchange(ref _blockText, text, null) ?? text;
        }
    }

    public CssDeclarationBlock? Declarations { get; }

    public IReadOnlyList<CssRule> Rules => _rules;

    public bool HasBlock => _sourceBlock.HasValue || _blockText is not null;
}
