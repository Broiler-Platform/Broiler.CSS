using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <see cref="CssSelectorMatcher.DescribeGaps"/> — which parts of a style rule's selector the cascade
/// does not model as written, answered from the selector's text alone.
/// <para>
/// A page analysis needs this per rule, not per element: <c>input:read-only { background: #eee }</c>
/// greys every field here, because a pseudo-class the matcher does not implement is a guess that
/// matches everything, and the question "which rules of this sheet are guesses" has to be answerable
/// without a document to match against.
/// </para>
/// </summary>
public sealed class CssSelectorGapTests
{
    private static string[] Gaps(string selector) =>
        CssSelectorMatcher.DescribeGaps(selector).Select(gap => $"{gap.Kind} {gap.Text}").ToArray();

    [Theory]
    [InlineData("div")]
    [InlineData("#main > .item:first-child a[href^='http']")]
    [InlineData("li:nth-child(2n+1 of .item):not(.hidden), p:is(.a, .b) ~ span")]
    [InlineData("details[open] > summary, input:checked + label, :root")]
    [InlineData("p::before, p:after, li::marker, ::selection, dialog::backdrop")]
    [InlineData("a:any-link:has(> img)")]
    [InlineData("input:placeholder-shown + label")]
    [InlineData("a[title=\"::x\"], a[title='::x']:before")]
    [InlineData("::slotted(p), .bar > slot[name=tab]::slotted(.note:not(b))::before")]
    [InlineData("a[title=\"]:x\"], a:not([title=\"[\"]:first-child), a[title=']:x']:before")]
    public void A_Modeled_Selector_Has_No_Gaps(string selector) => Assert.Empty(Gaps(selector));

    [Theory]
    [InlineData("video:-webkit-full-screen", "Guessed :-webkit-full-screen")]
    [InlineData("input:read-only", "Guessed :read-only")]
    [InlineData(":host(.dark) p", "Guessed :host(.dark)")]
    [InlineData(":host(::before)", "Invalid :host(::before)")]
    [InlineData(":host(:before)", "Invalid :host(:before)")]
    [InlineData(":host(.a, .b)", "Invalid :host(.a, .b)")]
    [InlineData("::slotted(p:read-only)", "Guessed :read-only")]
    [InlineData("slot:read-only::slotted(p)", "Guessed :read-only")]
    [InlineData("::slotted(p b)", "UnstyledPseudoElement ::slotted(p b)")]
    [InlineData("::slotted(p)::first-line", "UnstyledPseudoElement ::slotted(p)::first-line")]
    [InlineData("::slotted(p):hover", "UnstyledPseudoElement ::slotted(p):hover")]
    [InlineData("p:bogus", "Invalid :bogus")]
    [InlineData("button:-moz-focusring", "Invalid :-moz-focusring")]
    [InlineData("input:-ms-input-placeholder", "Invalid :-ms-input-placeholder")]
    [InlineData("a:not(:-MOZ-any-link)", "Invalid :-MOZ-any-link")]
    [InlineData(":matches(h1, h2)", "Invalid :matches(h1, h2)")]
    [InlineData("a:hover", "Interactive :hover")]
    [InlineData("a:visited", "Interactive :visited")]
    [InlineData("section:target", "Interactive :target")]
    [InlineData("input:user-invalid", "Interactive :user-invalid")]
    [InlineData("input:autofill", "Interactive :autofill")]
    [InlineData("input:-webkit-autofill ~ label", "Interactive :-webkit-autofill")]
    [InlineData("section:target-within", "NotModeled :target-within")]
    [InlineData("a:not(:active-view-transition)", "NotModeled :active-view-transition")]
    [InlineData("input::placeholder", "UnstyledPseudoElement ::placeholder")]
    [InlineData("::-webkit-scrollbar-thumb", "UnstyledPseudoElement ::-webkit-scrollbar-thumb")]
    [InlineData("p::before:hover", "UnstyledPseudoElement ::before:hover")]
    [InlineData("p:before:hover", "UnstyledPseudoElement :before:hover")]
    [InlineData("li:marker", "Invalid :marker")]
    [InlineData("p::before:not([title=\"::x\"])", "UnstyledPseudoElement ::before:not([title=\"::x\"])")]
    [InlineData("::part(label)::before", "UnstyledPseudoElement ::part(label)::before")]
    [InlineData("::part(label)::placeholder", "UnstyledPseudoElement ::part(label)::placeholder")]
    [InlineData("li:before::marker", "UnstyledPseudoElement :before::marker")]
    [InlineData(":is(.btn, .btn::before).x", "UnstyledPseudoElement ::before")]
    [InlineData(":is(.btn, .btn:Before).x", "UnstyledPseudoElement :Before")]
    [InlineData("a:not(:after):after", "UnstyledPseudoElement :after")]
    [InlineData("a:is([title=\"::x\"], :bogus)", "Invalid :bogus")]
    [InlineData("a[title=\"[\"]:bogus", "Invalid :bogus")]
    [InlineData("a[title=\"]:x\"]:hover", "Interactive :hover")]
    public void A_Gap_Is_Named_With_How_The_Cascade_Answers(string selector, string gap) =>
        Assert.Equal([gap], Gaps(selector));

    /// <summary>Cut at the pseudo-element, these were a function left open, <c>a:not(</c>, and reading that threw.</summary>
    [Theory]
    [InlineData("a:not(::after)")]
    [InlineData("a:is(::before)")]
    [InlineData("a:has(::before)")]
    public void A_Pseudo_Element_In_An_Argument_Is_Unstyled(string selector) =>
        Assert.Equal(CssSelectorGapKind.UnstyledPseudoElement, Assert.Single(CssSelectorMatcher.DescribeGaps(selector)).Kind);

    /// <summary>The escaped colon ends an id, so what follows is one colon and a pseudo-class.</summary>
    [Fact]
    public void An_Escaped_Colon_Starts_No_Pseudo_Element() =>
        Assert.Equal(["Interactive :hover"], Gaps(@"#\:r1\::hover"));

    [Fact]
    public void Selector_Arguments_Are_Looked_Into_In_Source_Order()
    {
        Assert.Equal(
            ["Guessed :read-only", "Interactive :focus", "Guessed :indeterminate", "Invalid :bogus"],
            Gaps("input:not(:read-only):is(:focus, .x), li:nth-child(odd of :indeterminate), p:has(> :bogus)"));
    }

    [Fact]
    public void Every_Selector_Of_A_List_Is_Reported()
    {
        Assert.Equal(
            ["Invalid :-moz-focusring", "Guessed :read-only"],
            Gaps("button:-moz-focusring,\n[type=\"button\"]:read-only"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Nothing_Has_No_Gaps(string? selector) => Assert.Empty(CssSelectorMatcher.DescribeGaps(selector));

    /// <summary>
    /// The classification mirrors the pseudo-class switch rather than driving it, so this pins the
    /// mirror to the matcher's own answers, for every name the matcher recognizes and the explicit
    /// arms outside that set: a guessed name is exactly one <see cref="CssSelectorMatcher.TryMatch"/>
    /// declines to answer for, and an invalid, interactive or not-modeled one is a definite "no".
    /// </summary>
    [Fact]
    public void The_Classification_Agrees_With_The_Matcher_For_Every_Recognized_Name()
    {
        var document = new DomDocument();
        var div = document.CreateElement("div");
        div.SetAttribute("lang", "en");
        document.AppendChild(div);
        div.AppendChild(document.CreateElement("span"));
        var matcher = new CssSelectorMatcher();

        var names = CssSelectorMatcher.RecognizedPseudoClassNames
            .Concat(["-webkit-any", "matches", "any", "-moz-any", "-moz-focusring", "-ms-input-placeholder", "-webkit-full-screen", "bogus"])
            .Distinct()
            .ToArray();
        Assert.Contains("read-only", names);

        var disagreements = new List<string>();
        foreach (var name in names)
        {
            var kind = CssSelectorMatcher.ClassifyPseudoClass(name);
            // The legacy single-colon pseudo-elements are the one known difference: the matcher
            // answers them leniently as pseudo-classes, and the cascade never asks it to, because it
            // styles them as pseudo-elements.
            if (name is "before" or "after" or "first-line" or "first-letter")
            {
                Assert.Null(kind);
                continue;
            }

            var selector = "div:" + name + Argument(name);
            var answered = matcher.TryMatch(div, selector, out var matches);
            var expected = kind switch
            {
                CssSelectorGapKind.Guessed => !answered,
                CssSelectorGapKind.Invalid or CssSelectorGapKind.Interactive or CssSelectorGapKind.NotModeled => answered && !matches,
                _ => answered,
            };
            if (!expected)
                disagreements.Add($"{selector}: classified {kind?.ToString() ?? "modeled"}, TryMatch answered={answered} matches={matches}");
        }

        Assert.Empty(disagreements);
    }

    private static string Argument(string name) => name switch
    {
        "nth-child" or "nth-last-child" or "nth-of-type" or "nth-last-of-type" or "nth-col" or "nth-last-col" => "(1)",
        "not" or "is" or "where" or "has" or "-webkit-any" or "matches" or "any" or "-moz-any" or "host" or "host-context" => "(span)",
        "lang" => "(en)",
        "dir" => "(ltr)",
        "state" => "(x)",
        _ => string.Empty,
    };
}
