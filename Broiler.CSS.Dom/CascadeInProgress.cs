using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>The cascade of an element, or of its pseudo-element, while it is computed, and how far it has come.</summary>
/// <remarks>
/// A container query can need the cascade of an ancestor that is not known yet, which can have container queries that
/// need the one further up, and so on to the root. With a call for each, that took 1,600 bytes of the stack or more for
/// every level of the tree. So a cascade whose query has to wait for that of an ancestor is put aside until that is
/// there, and goes on with the same rule then. The host and its style sheets are read in the same order as with the
/// calls, and only the ancestors that a query comes to are looked at. To compute them all before, from the root down,
/// would give another result where the host changes the sheets in between.
/// </remarks>
internal sealed class CascadeInProgress
{
    private const int MaxReusableAnswers = 128;

    public DomElement Element { get; private set; } = null!;
    public string? PseudoElement { get; private set; }

    /// <summary>The inline style of the element, if it has any and it is in the cascade.</summary>
    public string? Inline { get; private set; }

    public RenderMode Mode { get; private set; }

    /// <summary>What the rules have come to so far.</summary>
    public CascadeWinners Winners { get; } = new();

    /// <summary>Starts with the cascade of an element, or of its pseudo-element.</summary>
    public void Begin(DomElement element, string? pseudoElement, string? inline, RenderMode mode)
    {
        Element = element;
        PseudoElement = pseudoElement;
        Inline = inline;
        Mode = mode;
    }

    /// <summary>
    /// Clears everything for another cascade. Returns false if this one has grown so large that it is not to be kept.
    /// </summary>
    public bool TryReset()
    {
        if (!Winners.TryReset() || _answers.Capacity > MaxReusableAnswers || ContainerResults.Count > MaxReusableAnswers)
            return false;

        Begin(null!, null, null, default);
        Memos = null;
        RuleIndex = null;
        Contexts = null;
        Scopes = null;
        NextCandidate = 0;
        Order = 0;
        ContainerResults.Clear();
        EndQuery();
        IsInQuery = false;
        return true;
    }

    // ---- Where the result goes ----------------------------------------------

    /// <summary>The memos to keep the result in, or null for a cascade of which nothing is kept.</summary>
    public StyleMemos? Memos { get; set; }

    /// <summary>The generation of the cache in which the cascade has begun.</summary>
    public int Generation { get; set; }

    /// <summary>
    /// The generation in which the element was asked for its inline style and had none, or null if it was not asked or
    /// has one. The result is that of the cascade with inline style, too.
    /// </summary>
    public int? GenerationOfInline { get; set; }

    // ---- How far it has come ------------------------------------------------

    /// <summary>The rules, as they were when the cascade came to them, or null before.</summary>
    public CssCascadeRuleIndex? RuleIndex { get; set; }

    /// <summary>The next one of <see cref="CascadeWinners.Candidates"/> to look at.</summary>
    public int NextCandidate { get; set; }

    /// <summary>The order of the next declaration.</summary>
    public int Order;

    public CssTreeContexts? Contexts { get; set; }
    public CssCascadeScope.Lookup? Scopes { get; set; }

    /// <summary>What the container queries have come to, for the other rules in them.</summary>
    public Dictionary<CssCascadeRuleIndex.ContainerCondition, bool> ContainerResults { get; } = [];

    // ---- The ancestors that a container query asks for ----------------------

    // What the query has got so far, in the order in which it has asked. It is evaluated from the start again after it
    // had to wait, and gets the same then, also where the host has changed the style sheets since. Only a custom property
    // or a writing mode that it has looked for before it had to wait is looked for anew if that change has cleared it.
    private readonly List<(DomElement Ancestor, CascadedDeclarations Declared)> _answers = [];
    private int _nextAnswer;
    private DomElement? _awaitedAncestor;

    /// <summary>
    /// The cascade of an ancestor that the query has to wait for, or null. What the query comes to does not count
    /// while there is one.
    /// </summary>
    public CascadeInProgress? Awaited { get; private set; }

    /// <summary>
    /// Whether this is computed inside of the query that asks for it. As that takes room on the stack, a query in here
    /// has to wait for everything that is not known.
    /// </summary>
    public bool IsInQuery { get; set; }

    /// <summary>What the query has got for <paramref name="ancestor"/> before it had to wait, or null.</summary>
    public CascadedDeclarations? AnswerFor(DomElement ancestor)
    {
        // It can ask less than the first time, as an ancestor that it has found to be a container remembers that.
        while (_nextAnswer < _answers.Count)
        {
            var (asked, declared) = _answers[_nextAnswer++];
            if (ReferenceEquals(asked, ancestor))
                return declared;
        }

        return null;
    }

    /// <summary>Notes that the query has got <paramref name="declared"/> for <paramref name="ancestor"/>.</summary>
    public void AddAnswer(DomElement ancestor, CascadedDeclarations declared)
    {
        _answers.Add((ancestor, declared));
        _nextAnswer = _answers.Count;
    }

    /// <summary>Has the query wait for <paramref name="cascade"/>, that of <paramref name="ancestor"/>.</summary>
    public void WaitFor(DomElement ancestor, CascadeInProgress cascade)
    {
        _awaitedAncestor = ancestor;
        Awaited = cascade;
    }

    /// <summary>Ends the waiting with <paramref name="declared"/>, which <see cref="Awaited"/> has come to.</summary>
    public void GoOn(CascadedDeclarations declared)
    {
        _answers.Add((_awaitedAncestor!, declared));
        _nextAnswer = 0;
        _awaitedAncestor = null;
        Awaited = null;
    }

    /// <summary>Forgets what the query has got, as it is done.</summary>
    public void EndQuery()
    {
        _answers.Clear();
        _nextAnswer = 0;
    }
}
