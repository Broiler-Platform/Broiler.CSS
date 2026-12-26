using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <see cref="CssSelectorMatcher.TryMatch"/> — the answer for a caller that must not act on a
/// guess.
/// <para>
/// <see cref="CssSelectorMatcher.Matches"/> is lenient on purpose: a pseudo-class the specs define
/// but this matcher does not implement, and a vendor-prefixed name, match every element, because
/// for the cascade an over-applied declaration beats a dropped one. The pseudo is then removed from
/// the compound, so a lone <c>:defined</c> leaves no filter at all and matches the whole
/// document. A caller collecting the <c>animation-*</c> declarations that apply to one element
/// cannot use that — there, <c>:defined { animation: spin 1s }</c> is not a conservative
/// over-application but an animation attached document-wide — and a plain <see cref="bool"/> gives
/// it no way to tell that answer apart from a real match.
/// </para>
/// <para>The lenient behaviour stays the default; these tests pin both halves.</para>
/// </summary>
public sealed class CssSelectorMatcherStrictTests
{
    private static (CssSelectorMatcher Matcher, DomElement Div, DomElement Span) CreateTree()
    {
        var document = new DomDocument();
        var host = document.CreateElement("section");
        host.Id = "host";
        var div = document.CreateElement("div");
        div.Id = "featured";
        div.ClassName = "item card";
        div.SetAttribute("data-state", "active");
        var span = document.CreateElement("span");
        span.ClassName = "note";

        document.AppendChild(host);
        host.AppendChild(div);
        div.AppendChild(span);
        return (new CssSelectorMatcher(), div, span);
    }

    [Theory]
    [InlineData(":defined")]
    [InlineData("div:defined")]
    [InlineData(":-webkit-whatever")]
    [InlineData("div:-webkit-whatever")]
    [InlineData(":not(:defined)")]
    [InlineData(":is(span, :defined)")]
    public void An_Unmodeled_Pseudo_Class_Has_No_Strict_Answer(string selector)
    {
        var (matcher, div, _) = CreateTree();

        Assert.False(matcher.TryMatch(div, selector, out var matches));
        Assert.False(matches);
    }

    /// <summary>
    /// The default is unchanged, which is what the cascade depends on: every one of these still
    /// matches an element that has nothing to do with the pseudo-class.
    /// </summary>
    [Theory]
    [InlineData(":defined")]
    [InlineData(":-webkit-whatever")]
    public void The_Lenient_Default_Still_Matches_Everything(string selector)
    {
        var (matcher, div, _) = CreateTree();

        Assert.True(matcher.Matches(div, selector));
    }

    /// <summary>
    /// <c>:host</c> matches nothing in a page, as only a component has a host for it (CSS Scoping 1 §3.2.1). The
    /// answers are Chromium's.
    /// </summary>
    [Theory]
    [InlineData(":host", false)]
    [InlineData("div:host", false)]
    [InlineData(":host(.item)", false)]
    [InlineData(":host-context(section)", false)]
    [InlineData(":where(:host)", false)]
    [InlineData(":host > div", false)]
    [InlineData("div:is(:host, .item)", true)]
    [InlineData("div:not(:host)", true)]
    [InlineData("div:not(:host(.item))", true)]
    public void A_Host_Is_A_Strict_No_Match_In_A_Page(string selector, bool expected)
    {
        var (matcher, div, _) = CreateTree();

        Assert.True(matcher.TryMatch(div, selector, out var matches));
        Assert.Equal(expected, matches);
    }

    /// <summary>
    /// The matcher is not told whether a selector is from inside a component. For an element in there <c>:host</c>
    /// is therefore a guess. The host itself is an element of the page around it.
    /// </summary>
    [Theory]
    [InlineData(":host")]
    [InlineData(":host(.item)")]
    [InlineData(":host-context(section)")]
    public void A_Host_Is_A_Guess_Inside_A_Shadow_Tree(string selector)
    {
        var (matcher, host, _) = CreateTree();
        var inside = host.OwnerDocument.CreateElement("b");
        host.AttachShadow(DomShadowRootMode.Open).AppendChild(inside);

        Assert.True(matcher.Matches(inside, selector));
        Assert.False(matcher.TryMatch(inside, selector, out _));
        Assert.True(matcher.TryMatch(host, selector, out var matches));
        Assert.False(matches);
    }

    /// <summary>
    /// The constructs the caller's own fallback answers <c>false</c> for today — compounds,
    /// combinators, <c>*</c>, attribute and functional selectors — all have strict answers, and
    /// they are the right ones.
    /// </summary>
    [Theory]
    [InlineData("div", true)]
    [InlineData("span", false)]
    [InlineData("*", true)]
    [InlineData(".item.card", true)]
    [InlineData(".item.missing", false)]
    [InlineData("#featured", true)]
    [InlineData("[data-state]", true)]
    [InlineData("[data-state=active]", true)]
    [InlineData("[data-state=idle]", false)]
    [InlineData("section > div", true)]
    [InlineData("section > span", false)]
    [InlineData("section div", true)]
    [InlineData("div:has(> span.note)", true)]
    [InlineData("div:has(> p)", false)]
    [InlineData("div:is(.item, #missing)", true)]
    [InlineData("div:not(.missing)", true)]
    [InlineData("div:not(.item)", false)]
    [InlineData("div:nth-child(1)", true)]
    [InlineData("div:nth-child(2)", false)]
    [InlineData("div:first-child", true)]
    [InlineData("div:hover", false)]
    [InlineData("div:visited", false)]
    [InlineData("div:autofill", false)]
    [InlineData("div:not(:autofill)", true)]
    [InlineData("div:-webkit-autofill", false)]
    [InlineData("div:-WebKit-Autofill", false)]
    [InlineData("div:not(:-webkit-autofill)", true)]
    public void A_Modeled_Selector_Has_A_Strict_Answer(string selector, bool expected)
    {
        var (matcher, div, _) = CreateTree();

        Assert.True(matcher.TryMatch(div, selector, out var matches));
        Assert.Equal(expected, matches);
    }

    /// <summary>
    /// An unknown pseudo-class is knowable, not unmodelled: it makes the selector invalid, and the
    /// specs say an invalid selector matches nothing. Inside <c>:not()</c> it does so too, where the
    /// "no" for it used to come out as a match of every element.
    /// </summary>
    [Theory]
    [InlineData(":bogus")]
    [InlineData("div:unknownpseudo")]
    [InlineData(":matches(div)")]
    [InlineData("div:defined:bogus")]
    [InlineData("div:not(:bogus)")]
    [InlineData("div:not(p, p:bogus)")]
    [InlineData("div:not(:matches(p))")]
    [InlineData("div:not(:has(:bogus))")]
    [InlineData("div:not(:nth-child(1 of :bogus))")]
    [InlineData("div:has(span, :bogus)")]
    [InlineData("div:host(:bogus)")]
    [InlineData("div:nth-child(1 of div, :bogus)")]
    public void An_Invalid_Pseudo_Class_Is_A_Strict_No_Match(string selector)
    {
        var (matcher, div, _) = CreateTree();

        Assert.True(matcher.TryMatch(div, selector, out var matches));
        Assert.False(matches);
    }

    /// <summary>
    /// <c>:is()</c> drops a selector that is invalid and leaves the one around it valid. So is one with a
    /// pseudo-class browsers know, even where nothing in a document here can match it.
    /// </summary>
    [Theory]
    [InlineData("div:is(:bogus, div)")]
    [InlineData("div:not(:is(:bogus))")]
    [InlineData("div:not(:active-view-transition)")]
    [InlineData("div:not(:active-view-transition-type(slide))")]
    [InlineData("div:not(:target-current)")]
    [InlineData("div:not(:window-inactive)")]
    public void A_Selector_That_Stays_Valid_Is_A_Strict_Match(string selector)
    {
        var (matcher, div, _) = CreateTree();

        Assert.True(matcher.TryMatch(div, selector, out var matches));
        Assert.True(matches);
    }

    /// <summary>
    /// Mozilla's and Microsoft's pseudo-classes are invalid too, as Chromium knows none of them, and so is
    /// what has one in its argument unless that takes a forgiving list. The answers are Chromium's.
    /// </summary>
    [Theory]
    [InlineData(":-moz-focusring", false)]
    [InlineData("div:-moz-focusring", false)]
    [InlineData("div:-MOZ-FocusRing", false)]
    [InlineData("div:-moz-placeholder", false)]
    [InlineData("div:-moz-locale-dir(ltr)", false)]
    [InlineData("div:-moz-any(div)", false)]
    [InlineData("div:not(:-moz-focusring)", false)]
    [InlineData("div:not(.missing, :-MOZ-FocusRing)", false)]
    [InlineData("div:not(:not(:-moz-focusring))", false)]
    [InlineData("div:has(:-moz-focusring)", false)]
    [InlineData("div:not(:has(:-moz-focusring))", false)]
    [InlineData("div:nth-child(1 of :-moz-focusring)", false)]
    [InlineData("div:is(:-moz-focusring)", false)]
    [InlineData("div:is(:-moz-focusring, .item)", true)]
    [InlineData("div:not(:is(:-moz-focusring))", true)]
    [InlineData("div:not(:where(:-moz-focusring, .missing))", true)]
    [InlineData(":-ms-input-placeholder", false)]
    [InlineData("div:-MS-Input-Placeholder", false)]
    [InlineData("div:-ms-fullscreen", false)]
    [InlineData("div:-ms-lang(en)", false)]
    [InlineData("div:not(:-ms-input-placeholder)", false)]
    [InlineData("div:has(:-ms-input-placeholder)", false)]
    [InlineData("div:is(:-ms-input-placeholder, .item)", true)]
    [InlineData("div:not(:is(:-ms-input-placeholder))", true)]
    // Chromium knows this one. That nothing here matches it may not cost a :not() its answer.
    [InlineData("div:not(:target-current)", true)]
    public void A_Pseudo_Class_Of_Another_Vendors_Is_Invalid(string selector, bool expected)
    {
        var (matcher, div, _) = CreateTree();

        Assert.True(matcher.TryMatch(div, selector, out var matches));
        Assert.Equal(expected, matches);
        Assert.Equal(expected, matcher.Matches(div, selector));
    }

    /// <summary>
    /// A pseudo-element is stripped so that its rule reaches the originating element, which is the
    /// cascade's answer and not the element's own. Strictly, this matcher cannot say.
    /// </summary>
    [Theory]
    [InlineData("div::before")]
    [InlineData("div::first-line")]
    public void A_Pseudo_Element_Has_No_Strict_Answer(string selector)
    {
        var (matcher, div, _) = CreateTree();

        Assert.True(matcher.Matches(div, selector));
        Assert.False(matcher.TryMatch(div, selector, out _));
    }

    /// <summary>
    /// Leniency only costs an answer when it took part in one. A selector is matched from the
    /// subject leftwards, so an element that fails the subject compound never reaches the
    /// unmodelled pseudo-class further left, and "no" is then a fact.
    /// </summary>
    [Fact]
    public void Leniency_That_Never_Ran_Does_Not_Cost_The_Answer()
    {
        var (matcher, _, span) = CreateTree();

        Assert.True(matcher.TryMatch(span, "div:defined > p", out var matches));
        Assert.False(matches);
    }

    /// <summary>
    /// The same holds within the subject compound: its type, id, classes and attributes are tested
    /// before its pseudo-classes, so an element that fails one of those is a fact too, whether the
    /// rest was modelled or not. The pseudo-class used to be tested first and cost the answer.
    /// </summary>
    [Theory]
    [InlineData("div:defined")]
    [InlineData(":defined#featured")]
    [InlineData(".item:defined")]
    [InlineData("[data-state]:-webkit-whatever")]
    [InlineData(":is(div:defined, p:defined)")]
    public void A_Compound_That_Fails_Without_Its_Pseudo_Class_Has_A_Strict_Answer(string selector)
    {
        var (matcher, div, span) = CreateTree();

        Assert.True(matcher.TryMatch(span, selector, out var matches));
        Assert.False(matches);
        Assert.False(matcher.TryMatch(div, selector, out _));
    }

    /// <summary>
    /// Nor does leniency a logical combinator short-circuited past: <c>:is()</c> stops at its
    /// first hit, so the unmodelled branch behind it never decides anything.
    /// </summary>
    [Fact]
    public void Leniency_Behind_A_Satisfied_Branch_Does_Not_Cost_The_Answer()
    {
        var (matcher, div, _) = CreateTree();

        Assert.True(matcher.TryMatch(div, ":is(div, :defined)", out var matches));
        Assert.True(matches);
    }

    /// <summary>The verdict is per call: one unanswerable selector does not poison the next.</summary>
    [Fact]
    public void Each_Call_Starts_Fresh()
    {
        var (matcher, div, _) = CreateTree();

        Assert.False(matcher.TryMatch(div, ":defined", out _));
        Assert.True(matcher.TryMatch(div, "div.item", out var matches));
        Assert.True(matches);
        Assert.False(matcher.TryMatch(div, ":defined", out _));
    }

    /// <summary>
    /// The scope argument is carried through unchanged, so <c>:scope</c> answers strictly too.
    /// </summary>
    [Fact]
    public void The_Scope_Element_Reaches_The_Strict_Path()
    {
        var (matcher, div, span) = CreateTree();

        Assert.True(matcher.TryMatch(div, ":scope", out var matches, div));
        Assert.True(matches);
        Assert.True(matcher.TryMatch(span, ":scope", out matches, div));
        Assert.False(matches);
    }

    [Fact]
    public void Reused_Functional_Arguments_Follow_The_Current_Tree_And_Scope()
    {
        var (matcher, div, span) = CreateTree();
        var em = div.OwnerDocument!.CreateElement("em");
        div.AppendChild(em);
        const string selector = ":is(:bogus, :scope):where(.item, :defined):not(.hidden):has(> span.note + em)";

        Assert.True(matcher.TryMatch(div, selector, out var matches, div));
        Assert.True(matches);
        Assert.True(matcher.TryMatch(div, selector, out matches, span));
        Assert.False(matches);

        span.ClassName = "other";
        Assert.True(matcher.TryMatch(div, selector, out matches, div));
        Assert.False(matches);

        span.ClassName = "note";
        div.ClassName = "item hidden";
        Assert.True(matcher.TryMatch(div, selector, out matches, div));
        Assert.False(matches);

        div.ClassName = "other";
        Assert.False(matcher.TryMatch(div, selector, out _, div));
        div.ClassName = "item";
        Assert.True(matcher.TryMatch(div, selector, out matches, div));
        Assert.True(matches);
    }
}
