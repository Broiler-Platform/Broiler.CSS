using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Broiler.CSS;

public abstract class CssRule
{
}

/// <summary>
/// A style rule. The parser flattens nested ones (CSS Nesting 1): each follows the rule it was nested in and
/// has an absolute selector. Declarations that come after a nested rule or group, or directly in a nested
/// group such as <c>@media</c>, are a rule of their own in that place, with the selector of the rule they
/// belong to.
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

public sealed class CssAtRule(string name, string prelude, string? blockText, CssDeclarationBlock? declarations,
    IEnumerable<CssRule>? rules, CssSourceRange range) : CssRule
{
    private readonly ReadOnlyCollection<CssRule> _rules = (rules ?? []).ToList().AsReadOnly();

    public string Name { get; } = name;

    public CssSourceRange Range { get; } = range;

    public string Prelude { get; } = prelude;

    public string? BlockText { get; } = blockText;

    public CssDeclarationBlock? Declarations { get; } = declarations;

    public IReadOnlyList<CssRule> Rules => _rules;

    public bool HasBlock => BlockText is not null;
}
