using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A pseudo-element in the argument of a functional pseudo-class, where Selectors 4 allows none.
/// <para>
/// The matcher cut a compound at its first <c>::</c>, wherever that was. <c>a:not(::after)</c> was read
/// as <c>a:not(</c>, which threw, and <c>a:not(b::after)</c> as <c>a:not(b</c>, which matched.
/// </para>
/// </summary>
public sealed class CssSelectorMatcherPseudoElementTests
{
    // <html><a class="link a(b a'b" title="::x"><b></b></a></html>
    private static DomElement CreateLink()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var link = document.CreateElement("a");
        link.ClassName = "link a(b a'b";
        link.SetAttribute("title", "::x");
        document.AppendChild(html);
        html.AppendChild(link);
        link.AppendChild(document.CreateElement("b"));
        return link;
    }

    /// <summary>
    /// <c>:is()</c> and <c>:where()</c> drop the argument, which leaves them nothing to match; any other
    /// function makes the whole selector invalid, even beside a selector that is valid or inside another
    /// <c>:not()</c>. Either way "no" is the specs' answer, as it is for <c>:bogus</c>, and not a guess.
    /// </summary>
    [Theory]
    [InlineData("a:is(::before)")]
    [InlineData("a:is(::before, ::after)")]
    [InlineData("a:is(a::before)")]
    [InlineData(":where(::-webkit-scrollbar)")]
    [InlineData("a:not(::after)")]
    [InlineData("a:not(b::after)")]
    [InlineData("a:not(.missing, ::after)")]
    [InlineData("*:not(::selection)")]
    [InlineData("html:not(::marker) a")]
    [InlineData("a:has(::before)")]
    [InlineData("a:has(> b::before)")]
    [InlineData("a:has(b, ::before)")]
    [InlineData("a:nth-child(1 of a, ::before)")]
    [InlineData("a:not(:not(::before))")]
    [InlineData("a:not(:has(::before))")]
    [InlineData("a:not(:nth-child(1 of ::before))")]
    [InlineData("a:is(:before)")]
    [InlineData("a:is(.link:before, :AFTER)")]
    [InlineData("a:not(:before)")]
    [InlineData("a:not(.missing, b:first-line)")]
    [InlineData("a:has(b:first-letter)")]
    [InlineData("a:nth-child(1 of a, :before)")]
    [InlineData("a:nth-of-type(n::before)")]
    [InlineData(":host(::before)")]
    [InlineData("a:-webkit-whatever(b::before)")]
    [InlineData("a:not(:host(::before))")]
    [InlineData(@"a:n\ot(::before)")]
    public void A_Pseudo_Element_In_An_Argument_Matches_Nothing(string selector)
    {
        var matcher = new CssSelectorMatcher();
        var link = CreateLink();

        Assert.False(matcher.Matches(link, selector));
        Assert.True(matcher.TryMatch(link, selector, out var matches));
        Assert.False(matches);
    }

    /// <summary>
    /// What <c>:is()</c> and <c>:where()</c> drop does not count against the selectors beside it, nor
    /// against a <c>:not()</c> around them: <c>:not(:is(::before))</c> is <c>:not(:is())</c>.
    /// </summary>
    [Theory]
    [InlineData("a:is(::before, a)")]
    [InlineData("a:is(a, ::before)")]
    [InlineData("a:where(.link::before, .link)")]
    [InlineData("a:is(:not(::before), .link)")]
    [InlineData("a:not(:is(::before))")]
    [InlineData("a:is(:before, a)")]
    [InlineData("a:not(:is(:before))")]
    public void Is_And_Where_Answer_From_The_Arguments_That_Are_Left(string selector)
    {
        Assert.True(new CssSelectorMatcher().TryMatch(CreateLink(), selector, out var matches));
        Assert.True(matches);
    }

    /// <summary>
    /// One colon starts a pseudo-element before one of the four names, however that is written, and before no
    /// other name. In a value or in the name of a class it starts nothing.
    /// </summary>
    [Theory]
    [InlineData("a:is(:first-child)", true)]
    [InlineData("a:not(:first-of-type)", false)]
    [InlineData("a:not([title=\":before\"])", true)]
    [InlineData(@"a:not(.x\:before)", true)]
    [InlineData(@"a:not(b:b\65 fore)", false)]
    [InlineData("a:is(:before(x), b)", false)]
    public void Only_The_Four_Names_Make_One_Colon_A_Pseudo_Element(string selector, bool expected)
    {
        Assert.True(new CssSelectorMatcher().TryMatch(CreateLink(), selector, out var matches));
        Assert.Equal(expected, matches);
    }

    /// <summary>It is left on the compound, unlike two colons, so an element of another type is a plain "no".</summary>
    [Fact]
    public void One_Colon_Has_A_Strict_No_For_Another_Element()
    {
        Assert.True(new CssSelectorMatcher().TryMatch(CreateLink().ParentElement!, "a:before", out var matches));
        Assert.False(matches);
    }

    /// <summary>
    /// CSS Syntax 3, "consume a function": one left open ends where the text does, and its argument is
    /// everything up to there. The last character used to be taken for the missing parenthesis, which
    /// made the argument one short and, for <c>a:is(</c>, minus one long.
    /// </summary>
    [Theory]
    [InlineData("a:is(", false)]
    [InlineData("a:where(", false)]
    [InlineData("a:not(", false)]
    [InlineData("a:has(", false)]
    [InlineData("a:not(:not(", false)]
    [InlineData("a:is(a", true)]
    [InlineData("a:is(b", false)]
    [InlineData("a:not(.missing", true)]
    [InlineData("a:not(.link", false)]
    [InlineData("a:has(b", true)]
    [InlineData("a:not(:is(.missing)", true)]
    [InlineData("a:not(:is(.link)", false)]
    public void An_Unclosed_Function_Ends_With_The_Selector(string selector, bool expected)
    {
        var matcher = new CssSelectorMatcher();
        var link = CreateLink();

        Assert.Equal(expected, matcher.Matches(link, selector));
        Assert.True(matcher.TryMatch(link, selector, out var matches));
        Assert.Equal(expected, matches);
    }

    /// <summary><c>:not()</c> takes at least one selector, so an empty one is invalid, inside another too.</summary>
    [Theory]
    [InlineData("a:not()")]
    [InlineData("a:not( )")]
    [InlineData("a:not(:not())")]
    public void An_Empty_Not_Is_Invalid(string selector) =>
        Assert.False(new CssSelectorMatcher().Matches(CreateLink(), selector));

    /// <summary>
    /// So is a list that a selector is missing in, beside a comma, except that of <c>:is()</c> and <c>:where()</c>.
    /// The answer used to be that of the other selectors.
    /// </summary>
    [Theory]
    [InlineData("a:not(p,)", false)]
    [InlineData("a:not(,p)", false)]
    [InlineData("a:not(p, , i)", false)]
    [InlineData("a:has(b,)", false)]
    [InlineData("a:has(,> b)", false)]
    [InlineData("a:nth-child(1 of a,)", false)]
    [InlineData("a:nth-last-child(1 of ,a)", false)]
    [InlineData("a:not(:not(a,))", false)]
    [InlineData("a:is(a,)", true)]
    [InlineData("a:where(, p,, a)", true)]
    [InlineData("a:not(:is(p,))", true)]
    [InlineData("a:not(:is(:not(p,)))", true)]
    [InlineData("a:not([title=\",\"])", true)]
    // A no-break space is no white space in CSS, but the name of an element.
    [InlineData("a:not(\u00a0,p,\u00a0)", true)]
    public void A_List_With_A_Selector_Missing_Is_Invalid(string selector, bool expected)
    {
        Assert.True(new CssSelectorMatcher().TryMatch(CreateLink(), selector, out var matches));
        Assert.Equal(expected, matches);
    }

    /// <summary>Two colons in an attribute's value are text, not a pseudo-element.</summary>
    [Theory]
    [InlineData("a[title=\"::x\"]", true)]
    [InlineData("a[title='::x'].link", true)]
    [InlineData("a[title=\"::y\"]", false)]
    [InlineData("a:is([title=\"::x\"])", true)]
    [InlineData("a:not([title=\"::x\"])", false)]
    public void Two_Colons_In_A_String_Are_Not_A_Pseudo_Element(string selector, bool expected)
    {
        Assert.True(new CssSelectorMatcher().TryMatch(CreateLink(), selector, out var matches));
        Assert.Equal(expected, matches);
    }

    /// <summary>
    /// A pseudo-element that ends the compound still reaches the originating element, whatever is in the
    /// arguments, brackets, strings and escapes before it, and still has no strict answer. Not
    /// <c>::before</c> here: left on, it would match leniently as the pseudo-class <c>:before</c>.
    /// </summary>
    [Theory]
    [InlineData("a:not(.missing)::marker")]
    [InlineData("a:is(::before, a)::marker")]
    [InlineData("a[title=\"::x\"]::marker")]
    [InlineData("a:not([title=\"(\"])::marker")]
    [InlineData(@".a\(b::marker")]
    [InlineData(@":is(.a\(b)::marker")]
    public void A_Pseudo_Element_That_Ends_The_Compound_Is_Still_Stripped(string selector)
    {
        var matcher = new CssSelectorMatcher();
        var link = CreateLink();

        Assert.True(matcher.Matches(link, selector));
        Assert.False(matcher.TryMatch(link, selector, out _));
    }

    /// <summary>
    /// The one-colon spelling is dropped only in an argument. Where it ends the compound it still reaches
    /// the originating element, and still has no strict answer.
    /// </summary>
    [Theory]
    [InlineData("a:before")]
    [InlineData("a:is(.link):after")]
    public void One_Colon_That_Ends_The_Compound_Still_Reaches_The_Element(string selector)
    {
        var matcher = new CssSelectorMatcher();
        var link = CreateLink();

        Assert.True(matcher.Matches(link, selector));
        Assert.False(matcher.TryMatch(link, selector, out _));
    }

    /// <summary>
    /// An escaped parenthesis or quote does not leave a function unclosed, which is how the matcher's scan
    /// used to read it: what follows the function is not part of its argument.
    /// </summary>
    [Theory]
    [InlineData(@"a:is(.a\(b)", true)]
    [InlineData(@"a:not(.a\(b)", false)]
    [InlineData(@"a:is(.a\(b).link", true)]
    [InlineData(@"a:is(.a\'b).missing", false)]
    [InlineData(@"a:not(.a\'b):first-child", false)]
    [InlineData(@"a:is(:not(.a\'b)):where(b)", false)]
    public void An_Escape_Does_Not_Leave_A_Function_Unclosed(string selector, bool expected)
    {
        Assert.True(new CssSelectorMatcher().TryMatch(CreateLink(), selector, out var matches));
        Assert.Equal(expected, matches);
    }

    /// <summary>
    /// Nor does one in a comment, which the matcher's own scan does not read. Taken for unclosed, the
    /// <c>:not()</c> here would swallow the class after it and match.
    /// </summary>
    [Theory]
    [InlineData("a:not(.missing/*(*/).missing")]
    [InlineData("a:not(.missing/*'*/).missing")]
    public void A_Comment_Does_Not_Leave_A_Function_Unclosed(string selector) =>
        Assert.False(new CssSelectorMatcher().Matches(CreateLink(), selector));

    /// <summary>
    /// Whether an argument is valid depends on all that is nested in it, but a stack overflow cannot be
    /// caught, so a hostile selector is followed only so far.
    /// </summary>
    [Fact]
    public void Deeply_Nested_Arguments_Do_Not_Overflow_The_Stack()
    {
        const int Depth = 20_000;
        var link = CreateLink();
        var selector = string.Concat(Enumerable.Repeat(":has(", Depth)) + "b" + new string(')', Depth);

        var matches = true;
        var thread = new Thread(() => matches = new CssSelectorMatcher().Matches(link, selector), maxStackSize: 1024 * 1024);
        thread.Start();
        thread.Join();

        Assert.False(matches);
    }
}
