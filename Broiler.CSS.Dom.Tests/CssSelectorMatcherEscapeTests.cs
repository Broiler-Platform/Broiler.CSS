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
    /// An escaped character is part of the name it is in, whatever it means without the backslash. The
    /// matcher read the <c>\:</c> of Tailwind's <c>.sm\:flex</c> as the start of a pseudo-class, the
    /// <c>\[</c> of <c>.w-\[10px\]</c> as that of an attribute selector and the <c>\)</c> of
    /// <c>:is(.a\)b)</c> as the end of the function. None of them matched, and <c>:not(.sm\:flex)</c>
    /// matched the elements it is there to leave out.
    /// </summary>
    [Theory]
    [InlineData(@".sm\:flex", "sm:flex", true)]
    [InlineData(@".sm\:flex", "sm flex", false)]
    [InlineData(@".hover\:underline:not(.x)", "hover:underline", true)]
    [InlineData(@".\32 xl\:flex", "2xl:flex", true)]
    [InlineData(@".a\3a b", "a:b", true)]
    [InlineData(@".w-\[10px\]", "w-[10px]", true)]
    [InlineData(@".w-\[10px\][class]", "w-[10px]", true)]
    [InlineData(@".w-\[10px\][title]", "w-[10px]", false)]
    [InlineData(@".\[a\:b\]", "[a:b]", true)]
    [InlineData(@".a\[:not(.x)", "a[", true)] // The bracket opens nothing that could hold the pseudo-class.
    [InlineData(@".min-h-\[calc\(100vh-4rem\)\]", "min-h-[calc(100vh-4rem)]", true)]
    [InlineData(@".\[\&\>p\]\:mt-0", "[&>p]:mt-0", true)]
    [InlineData(@".before\:content-\[\'\'\]", "before:content-['']", true)]
    [InlineData(@":is(.sm\:flex, .md\:flex)", "md:flex", true)]
    [InlineData(@":is(.a\)b).c", "a)b c", true)]
    [InlineData(@":not(.sm\:flex)", "sm:flex", false)]
    [InlineData(@":not(.w-\[10px\])", "w-[10px]", false)]
    [InlineData(@":not(.a\)b)", "a)b", false)]
    [InlineData(@"svg\:rect.x", "x", false)]
    public void An_Escaped_Character_Belongs_To_The_Class_Name(string selector, string className, bool expected)
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        element.ClassName = className;
        document.AppendChild(element);

        Assert.True(new CssSelectorMatcher().TryMatch(element, selector, out var matches));
        Assert.Equal(expected, matches);
        Assert.Empty(CssSelectorMatcher.DescribeGaps(selector));
    }

    /// <summary>
    /// The same for an attribute's name, as Livewire and Alpine write them: <c>[wire\:loading]</c> looked
    /// for an attribute whose name has the backslash in it.
    /// </summary>
    [Theory]
    [InlineData(@"[wire\:loading]", true)]
    [InlineData(@"[x-on\:click\.prevent=""go""]", true)]
    [InlineData(@"[x-on\:click\.prevent=""stop""]", false)]
    [InlineData(@"[x-on\:click]", false)]
    [InlineData(@"[\64 ata-x]", true)]
    [InlineData(@":not([wire\:loading])", false)]
    public void An_Attribute_Name_May_Hold_Escapes(string selector, bool expected)
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        element.SetAttribute("wire:loading", "");
        element.SetAttribute("x-on:click.prevent", "go");
        element.SetAttribute("data-x", "");
        document.AppendChild(element);

        Assert.True(new CssSelectorMatcher().TryMatch(element, selector, out var matches));
        Assert.Equal(expected, matches);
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

        var plain = CreateLink("link");
        plain.SetAttribute("xlink:href", "#");

        AssertAnswer(true, plain, @"[xlink\:href]");
    }

    /// <summary>
    /// A type selector may begin with an escape: <c>\:a</c> is the type <c>:a</c>, which no link is. The
    /// scan for the type skipped a leading backslash and read on after it, so that <c>\:a</c> matched every
    /// link, <c>\61</c> every element and <c>\64 iv</c> none.
    /// </summary>
    [Theory]
    [InlineData(@"\61", "a", true)]
    [InlineData(@"\61", "b", false)]
    [InlineData(@"\61 .link", "a", true)]
    [InlineData(@"\64 iv", "div", true)]
    [InlineData(@"\:a", "a", false)]
    [InlineData(@"\:a", ":a", true)]
    [InlineData(@":is(\:a, \[a)", "a", false)]
    public void A_Type_Selector_May_Begin_With_An_Escape(string selector, string tag, bool expected) =>
        AssertAnswer(expected, CreateLink("link", tag), selector);

    [Theory]
    [InlineData(@"a:f\69rst-child", true)]
    [InlineData(@"a:n\ot(.missing)", true)]
    [InlineData(@"a:n\ot(.link)", false)]
    public void A_Pseudo_Class_Name_May_Hold_Escapes(string selector, bool expected) =>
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
    /// An escape can be read in only one way. The pattern that reads attribute selectors could split
    /// <c>\31</c> in three, and tried every combination before it gave up on a selector like this one:
    /// 16 escapes took it six seconds, and each one more close to three times as long.
    /// </summary>
    [Theory]
    [InlineData("[a={0}")]
    [InlineData("[a={0} x y]")]
    [InlineData("[{0}")]
    [InlineData("[{0} x y]")]
    public async Task Many_Escapes_In_A_Malformed_Attribute_Selector_Are_Read_Quickly(string format)
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        document.AppendChild(element);
        var selector = string.Format(format, string.Concat(Enumerable.Repeat(@"\31", 5_000)));

        var matching = Task.Run(() => new CssSelectorMatcher().Matches(element, selector), TestContext.Current.CancellationToken);

        await matching.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    // The link of <section><a class="{className}"></a><p></p></section>, or another element in its place.
    private static DomElement CreateLink(string className, string tag = "a")
    {
        var document = new DomDocument();
        var section = document.CreateElement("section");
        var link = document.CreateElement(tag);
        link.ClassName = className;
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
        Assert.True(new CssSelectorMatcher().TryMatch(element, selector, out var matches));
        Assert.Equal(expected, matches);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(selector + " { color: green; }"));
        Assert.Equal(expected, engine.GetComputedStyle(element).GetPropertyValue("color") == "green");

        Assert.Empty(CssSelectorMatcher.DescribeGaps(selector));
    }
}
