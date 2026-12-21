using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

public sealed class CssSelectorMatcherEscapeTests
{
    /// <summary>
    /// CSS Syntax 3 §4.3.7 in selectors: zero, a surrogate, or a value above U+10FFFF decodes to
    /// U+FFFD. The matcher used to pass every escape to <see cref="char.ConvertFromUtf32"/>, so a
    /// surrogate or out-of-range escape in a stylesheet threw during matching.
    /// </summary>
    [Theory]
    [InlineData(@".\D800", "�")]
    [InlineData(@".\110000", "�")]
    [InlineData(@".\0", "�")]
    [InlineData(@".\000041b", "Ab")]
    public void Class_Selector_Escapes_Decode_And_Replace_Invalid_Code_Points(string selector, string className)
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        element.ClassName = className;
        document.AppendChild(element);

        Assert.True(new CssSelectorMatcher().Matches(element, selector));
    }

    /// <summary>
    /// An escape keeps the whitespace it escapes: <c>#\ </c> is the id <c>" "</c> (Acid3 test 28),
    /// and the space of <c>#a\ b</c> is part of the id, not a descendant combinator. The first used to
    /// be lost to a plain <c>Trim()</c>, the second to a splitter that cut the selector at the space.
    /// </summary>
    [Theory]
    [InlineData(@"#\ ", " ")]
    [InlineData(@"#\  ", " ")]
    [InlineData(@"#a\ b", "a b")]
    [InlineData(@"#\20 x", " x")]
    [InlineData(@"#\20 ", " ")]
    [InlineData(@"div#\ ", " ")]
    [InlineData(@"body > #\ ", " ")]
    [InlineData(@":is(#\ )", " ")]
    [InlineData(@":not(#\ )", "x")]
    public void Escaped_Whitespace_Belongs_To_The_Id(string selector, string id)
    {
        var document = new DomDocument();
        var body = document.CreateElement("body");
        var element = document.CreateElement("div");
        element.Id = id;
        document.AppendChild(body);
        body.AppendChild(element);

        Assert.True(new CssSelectorMatcher().Matches(element, selector));
    }

    [Fact]
    public void An_Escaped_Space_Is_Not_A_Descendant_Combinator()
    {
        // <div id="a"><b></b></div>: `#a\ b` is the id "a b", so it matches neither element.
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        parent.Id = "a";
        var child = document.CreateElement("b");
        document.AppendChild(parent);
        parent.AppendChild(child);
        var matcher = new CssSelectorMatcher();

        Assert.False(matcher.Matches(child, @"#a\ b"));
        Assert.False(matcher.Matches(parent, @"#a\ b"));
        Assert.True(matcher.Matches(child, @"#a b"));
    }

    /// <summary>
    /// An escaped delimiter is part of the name it is in. The colon of <c>.sm\:flex</c> was read as the
    /// start of a pseudo-class, the brackets of <c>.w-\[10px\]</c> as an attribute selector and the
    /// parenthesis of <c>:is(.a\)b)</c> as the end of the function, so that no rule for such a class ever
    /// applied. What follows the name unescaped is still a pseudo-class or an attribute selector.
    /// </summary>
    [Theory]
    [InlineData(@".sm\:flex", "sm:flex")]
    [InlineData(@".hover\:underline", "hover:underline")]
    [InlineData(@".\:x", ":x")]
    [InlineData(@".a\:\:b", "a::b")]
    [InlineData(@".dark > a.sm\:flex:first-child", "sm:flex")]
    [InlineData(@".w-\[10px\]", "w-[10px]")]
    [InlineData(@".w-\[10px\][title].link", "w-[10px] link")]
    [InlineData(@".a\[b:first-child", "a[b")]
    [InlineData(@".a\]b[title]:first-child", "a]b")]
    [InlineData(@".\[\&\>p\]\:mt-4", "[&>p]:mt-4")]
    [InlineData(@".before\:content-\[\'\'\]", "before:content-['']")]
    [InlineData(@"a:is(.a\)b)", "a)b")]
    [InlineData(@"a:is(.a\)b):first-child", "a)b")]
    [InlineData(@"a:is(.missing, :where(.a\)b))", "a)b")]
    [InlineData(@"a:nth-child(1 of .a\)b)", "a)b")]
    [InlineData(@"a:not(.sm\:flex, .w-\[10px\], .a\)b)", "link")]
    public void An_Escaped_Delimiter_Is_Part_Of_The_Name(string selector, string className) =>
        AssertAnswer(true, CreateLink(className), selector);

    [Theory]
    [InlineData(@".sm\:flex", "sm flex")]
    [InlineData(@".w-\[10px\]", "w- 10px")]
    [InlineData(@".sm\:flex:not(:first-child)", "sm:flex")]
    [InlineData(@".w-\[10px\][missing]", "w-[10px]")]
    [InlineData(@"a:is(.a\)b).missing", "a)b")]
    [InlineData(@"a:not(.sm\:flex)", "sm:flex")]
    [InlineData(@"a:not(.w-\[10px\])", "w-[10px]")]
    [InlineData(@"a:not(.a\)b)", "a)b")]
    public void A_Selector_With_An_Escaped_Delimiter_Can_Fail(string selector, string className) =>
        AssertAnswer(false, CreateLink(className), selector);

    /// <summary>The name of an attribute may hold escapes too, and has to be decoded to be compared.</summary>
    [Theory]
    [InlineData(@"[wire\:loading]", "wire:loading", true)]
    [InlineData(@"[xlink\3a href]", "xlink:href", true)]
    [InlineData(@"[\@click='go']", "@click", true)]
    [InlineData(@"[\[b\]=go]", "[b]", true)]
    [InlineData(@"[wire\:loading]", "wire", false)]
    [InlineData(@"a:not([wire\:loading])", "wire:loading", false)]
    public void An_Attribute_Name_Decodes_Its_Escapes(string selector, string attribute, bool expected)
    {
        var link = CreateLink("link");
        link.SetAttribute(attribute, "go");

        AssertAnswer(expected, link, selector);
    }

    /// <summary>
    /// SVG's <c>xlink:href</c> is <c>href</c> in the XLink namespace, and <c>[xlink\:href]</c> an attribute
    /// in no namespace with a colon in its name. They have the same qualified name, but do not match.
    /// </summary>
    [Fact]
    public void An_Escaped_Attribute_Name_Is_In_No_Namespace()
    {
        var link = CreateLink("link");
        link.SetAttributeNS("http://www.w3.org/1999/xlink", "xlink:href", "#");

        AssertAnswer(false, link, @"[xlink\:href]");
        AssertAnswer(true, link, @"a:not([xlink\:href])");
    }

    /// <summary>
    /// A type selector may begin with an escape: <c>\:a</c> is the type <c>:a</c>, which no link is. The
    /// scan used to skip a leading backslash and read on after it. That left <c>\61</c> without a type,
    /// and with its colon no longer taken for a pseudo-class, <c>\:a</c> would match every link.
    /// </summary>
    [Theory]
    [InlineData(@"o\:p", "o:p", true)]
    [InlineData(@"\61", "a", true)]
    [InlineData(@"\61 .link", "a", true)]
    [InlineData(@"\61", "b", false)]
    [InlineData(@"\:a", "a", false)]
    [InlineData(@":is(\:a, \[a)", "a", false)]
    public void A_Type_Selector_Decodes_Its_Escapes(string selector, string tag, bool expected) =>
        AssertAnswer(expected, CreateLink("link", tag), selector);

    [Theory]
    [InlineData(@"a:f\69rst-child", true)]
    [InlineData(@"a:n\ot(.missing)", true)]
    [InlineData(@"a:n\ot(.link)", false)]
    public void A_Pseudo_Class_Name_Decodes_Its_Escapes(string selector, bool expected) =>
        AssertAnswer(expected, CreateLink("link"), selector);

    /// <summary>
    /// <c>:first-child\:x</c> is one pseudo-class, which does not exist, and not <c>:first-child</c> with
    /// <c>\:x</c> left over for the class before it.
    /// </summary>
    [Fact]
    public void An_Escape_Does_Not_End_The_Name_Of_A_Pseudo_Class()
    {
        const string Selector = @".link:first-child\:x";

        Assert.True(new CssSelectorMatcher().TryMatch(CreateLink("link:x"), Selector, out var matches));
        Assert.False(matches);
        Assert.Equal(
            [new CssSelectorGap(@":first-child\:x", CssSelectorGapKind.Invalid)],
            CssSelectorMatcher.DescribeGaps(Selector));
    }

    /// <summary>
    /// An escape is only taken whole. The attribute pattern could split <c>\abcdef1</c> seven ways and,
    /// before it gave a selector up, tried every split of every escape: nine of them took eight seconds.
    /// </summary>
    [Theory]
    [InlineData("[title=")]
    [InlineData("[")]
    public async Task An_Attribute_Selector_Full_Of_Escapes_Is_Given_Up_At_Once(string start)
    {
        var link = CreateLink("link");
        var selector = start + string.Concat(Enumerable.Repeat(@"\abcdef1", 100)) + " x]";
        var cancellation = TestContext.Current.CancellationToken;

        var matching = Task.Run(() => new CssSelectorMatcher().Matches(link, selector), cancellation);

        Assert.False(await matching.WaitAsync(TimeSpan.FromSeconds(10), cancellation));
    }

    // The link of <section class="dark"><a class="{className}" title=""></a><p></p></section>, or another
    // element in its place.
    private static DomElement CreateLink(string className, string tag = "a")
    {
        var document = new DomDocument();
        var section = document.CreateElement("section");
        section.ClassName = "dark";
        var link = document.CreateElement(tag);
        link.ClassName = className;
        link.SetAttribute("title", string.Empty);
        document.AppendChild(section);
        section.AppendChild(link);
        section.AppendChild(document.CreateElement("p"));
        return link;
    }

    /// <summary>
    /// Asserts that the matcher answers <paramref name="expected"/> and knows it, that a rule with the
    /// selector applies accordingly, and that nothing in the selector is reported as not modeled.
    /// </summary>
    private static void AssertAnswer(bool expected, DomElement element, string selector)
    {
        var matcher = new CssSelectorMatcher();
        Assert.Equal(expected, matcher.Matches(element, selector));
        Assert.True(matcher.TryMatch(element, selector, out var matches));
        Assert.Equal(expected, matches);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(selector + " { color: green; }"));
        Assert.Equal(expected, engine.GetComputedStyle(element).GetPropertyValue("color") == "green");

        Assert.Empty(CssSelectorMatcher.DescribeGaps(selector));
    }
}
