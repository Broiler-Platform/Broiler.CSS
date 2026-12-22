using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <c>::part()</c> (CSS Shadow Parts 1): how a page styles what a component shows of itself.
/// <para>
/// Every expectation is Chromium's, asked about the same page. Each question goes to the rule index and to
/// the full scan.
/// </para>
/// </summary>
public sealed class CssStyleEnginePartTests
{
    private readonly DomDocument _document = new();
    private readonly List<DomElement> _elements = [];
    private readonly DomShadowRoot _tree;
    private readonly DomShadowRoot _inner;

    // <div class="c">
    //   <x-h id="h1" class="k">
    //     #shadow
    //       <b id="b" part="a b" class="x">
    //       <i id="i" part="a"><u id="u"></i>
    //       <x-i id="n" part="nest" exportparts="q, r: s, a: A2">
    //         #shadow
    //           <em id="q" part="q">  <em id="r" part="r a">  <em id="t" part="t">
    //       <slot>
    //       <input id="c" part="check" type="checkbox" checked>
    //     <s id="light" part="a">
    // <x-h id="h2">
    //   #shadow  <b id="b2" part="a">
    // <p id="p" part="a">
    public CssStyleEnginePartTests()
    {
        var html = _document.CreateElement("html");
        _document.AppendChild(html);
        var body = Add(html, "body");
        var host = Add(Add(body, "div", ("class", "c")), "x-h", ("id", "h1"), ("class", "k"));
        _tree = host.AttachShadow(DomShadowRootMode.Open);
        Add(_tree, "b", ("id", "b"), ("part", "a b"), ("class", "x"));
        Add(Add(_tree, "i", ("id", "i"), ("part", "a")), "u", ("id", "u"));
        var nested = Add(_tree, "x-i", ("id", "n"), ("part", "nest"), ("exportparts", "q, r: s, a: A2"));
        _inner = nested.AttachShadow(DomShadowRootMode.Open);
        Add(_inner, "em", ("id", "q"), ("part", "q"));
        Add(_inner, "em", ("id", "r"), ("part", "r a"));
        Add(_inner, "em", ("id", "t"), ("part", "t"));
        Add(_tree, "slot");
        Add(_tree, "input", ("id", "c"), ("part", "check"), ("type", "checkbox"), ("checked", ""));
        Add(host, "s", ("id", "light"), ("part", "a"));
        Add(Add(body, "x-h", ("id", "h2")).AttachShadow(DomShadowRootMode.Open), "b", ("id", "b2"), ("part", "a"));
        Add(body, "p", ("id", "p"), ("part", "a"));
    }

    private DomElement Add(DomNode parent, string tag, params (string Name, string Value)[] attributes)
    {
        var element = _document.CreateElement(tag);
        foreach (var (name, value) in attributes)
            element.SetAttribute(name, value);
        parent.AppendChild(element);
        _elements.Add(element);
        return element;
    }

    private DomElement this[string id] => _elements.Single(element => element.Id == id);

    private static CssStyleSheet Parse(string css) => new CssParser().ParseStyleSheet(css);

    private string Reached(string selector, DomNode tree, string? pseudoElement = null) =>
        ReachedBy(selector + " { outline-color: green }", tree, pseudoElement);

    private string ReachedBy(string css, DomNode tree, string? pseudoElement = null, DomElement? owner = null)
    {
        var answers = new[] { true, false }.Select(useRuleIndex =>
        {
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            if (owner is null)
                engine.AddStyleSheet(Parse(css), tree);
            else
                engine.AddStyleSheet(Parse(css), owner, tree);
            return string.Join(' ', _elements
                .Where(element => engine.GetCascadedStyle(element, pseudoElement).ContainsKey("outline-color"))
                .Select(element => element.Id));
        }).ToArray();

        Assert.Equal(answers[1], answers[0]);
        return answers[0];
    }

    [Theory]
    [InlineData("x-h::part(a)", "b i b2")]
    [InlineData("::part(a)", "b i b2")]
    [InlineData("*::part(a)", "b i b2")]
    [InlineData("#h1::part(a)", "b i")]
    [InlineData(".c > .k::part(a)", "b i")]
    [InlineData(".c ::part(a)", "b i")]
    [InlineData("x-h::part(a b)", "b")]
    [InlineData("x-h::part(b a)", "b")]
    [InlineData("x-h::PART( a )", "b i b2")]
    [InlineData("x-h::part(\\61)", "b i b2")]
    [InlineData("x-h::part(A)", "")]
    [InlineData("x-h::part(a):not(:hover)", "b i b2")]
    [InlineData("x-h::part(a):is(:not(:hover))", "b i b2")]
    [InlineData("x-h::part(a):is(:not(:hover),)", "b i b2")]
    [InlineData("x-h::part(a):not(:hover,)", "")]
    [InlineData("x-h::part(a):hover", "")]
    [InlineData("x-h::part(a):defined", "b i b2")]
    [InlineData("x-h::part(check):checked", "c")]
    [InlineData("x-h:hover::part(a)", "")]
    // What a component in a component shows, that one has to hand on, and can give another name.
    [InlineData("x-h::part(q)", "q")]
    [InlineData("x-h::part(s)", "r")]
    [InlineData("x-h::part(A2)", "r")]
    [InlineData("x-h::part(r)", "")]
    [InlineData("x-h::part(t)", "")]
    [InlineData("x-i::part(q)", "")]
    [InlineData(":host::part(a)", "")]
    // Without ::part() it reaches into none of them.
    [InlineData("b", "")]
    [InlineData("[part]", "light p")]
    public void A_Page_Styles_The_Parts_Of_Its_Components(string selector, string reached) =>
        Assert.Equal(reached, Reached(selector, _document));

    /// <summary>A component styles the parts of those in it, and with <c>:host</c> its own.</summary>
    [Theory]
    [InlineData("x-i::part(q)", "q")]
    [InlineData("x-i::part(r)", "r")]
    [InlineData("x-i::part(t)", "t")]
    [InlineData("::part(a)", "r")]
    [InlineData(":host x-i::part(q)", "q")]
    [InlineData(":host::part(a)", "b i")]
    [InlineData(":host(.k)::part(a)", "b i")]
    [InlineData(":host-context(.c)::part(a)", "b i")]
    [InlineData(":host::part(nest)", "n")]
    [InlineData(":host::part(check)", "c")]
    [InlineData(":host(.none)::part(a)", "")]
    // What the component in it hands on is not its own.
    [InlineData(":host::part(s)", "")]
    [InlineData(":host::part(q)", "")]
    [InlineData(":host::part(A2)", "")]
    [InlineData("::part(s)", "")]
    [InlineData("x-h::part(a)", "")]
    public void A_Component_Styles_The_Parts_Of_Those_In_It(string selector, string reached) =>
        Assert.Equal(reached, Reached(selector, _tree));

    /// <summary>A component in a component names its own parts as it calls them, not as they are handed on.</summary>
    [Theory]
    [InlineData(":host::part(q)", "q")]
    [InlineData(":host::part(r)", "r")]
    [InlineData(":host::part(a)", "r")]
    [InlineData(":host::part(t)", "t")]
    [InlineData(":host::part(s)", "")]
    [InlineData("::part(q)", "")]
    public void A_Component_In_A_Component_Styles_Its_Own_Parts(string selector, string reached) =>
        Assert.Equal(reached, Reached(selector, _inner));

    /// <summary>A name in <c>::part()</c> is an identifier, whatever the attribute holds.</summary>
    [Theory]
    [InlineData("x-h::part(b)", "u")]
    [InlineData("x-h::part(-a)", "u")]
    [InlineData("x-h::part(--a)", "u")]
    [InlineData("x-h::part(\u00e4)", "u")]
    [InlineData("x-h::part(\\31 a)", "u")]
    [InlineData("x-h::part(\\31 a b)", "u")]
    [InlineData("x-h::part(a\\,)", "u")]
    [InlineData("x-h::part(--)", "u")]
    [InlineData("x-h::part(-\\31 a)", "u")]
    [InlineData("x-h::part(b\t-a)", "u")]
    [InlineData("x-h::part(b/* */)", "u")]
    [InlineData("x-h::part(\"a\")", "")]
    [InlineData("x-h::part(a, b)", "")]
    [InlineData("x-h::part(b,)", "")]
    [InlineData("x-h::part(1a)", "")]
    [InlineData("x-h::part(-1a)", "")]
    [InlineData("x-h::part(-)", "")]
    [InlineData("x-h::part(b)x", "")]
    [InlineData("x-h::part(*)", "")]
    [InlineData("x-h::part(a|b)", "")]
    [InlineData("x-h::part(.a)", "")]
    public void The_Name_Of_A_Part_Is_An_Identifier(string selector, string reached)
    {
        foreach (var element in _elements)
            element.RemoveAttribute("part");
        this["u"].SetAttribute("part", "\"a\" a, b 1a -1a - -- -a --a \u00e4 * a|b .a");

        Assert.Equal(reached, Reached(selector, _document));
    }

    /// <summary>A part shows its state and its boxes, and neither what it is nor where.</summary>
    [Theory]
    [InlineData("x-h::part()")]
    [InlineData("x-h::part")]
    [InlineData("x-h::part(\"a\")")]
    [InlineData("x-h::part(a, b)")]
    [InlineData("x-h::part(1a)")]
    [InlineData("x-h:part(a)")]
    [InlineData("x-h::part(a).x")]
    [InlineData("x-h::part(a) u")]
    [InlineData("x-h::part(a)::part(b)")]
    [InlineData("x-h::part(a):first-child")]
    [InlineData("x-h::part(a):nth-child(1)")]
    [InlineData("x-h::part(a):first-of-type")]
    [InlineData("x-h::part(a):empty")]
    [InlineData("x-h::part(a):root")]
    [InlineData("x-h::part(a):has(u)")]
    [InlineData("x-h::part(a):not(.x)")]
    [InlineData("x-h::part(a):is(.x)")]
    [InlineData("x-h::before::part(a)")]
    [InlineData("x-h > b::part(a)")]
    [InlineData(":is(x-h::part(a))")]
    [InlineData(":not(::part(a))")]
    public void An_Invalid_Part_Reaches_Nothing(string selector) => Assert.Equal("", Reached(selector, _document));

    [Theory]
    [InlineData("x-h::part(a)::before", "b i b2")]
    [InlineData("x-h::part(a):before", "b i b2")]
    [InlineData("x-h::part(a):not(:hover)::before", "b i b2")]
    [InlineData("x-h::part(a):defined::before", "b i b2")]
    [InlineData("x-h::part(check):checked::before", "c")]
    [InlineData("x-h::part(a)", "")]
    [InlineData("x-h::part(a)::before:hover", "")]
    public void The_Box_Of_A_Part(string selector, string reached) =>
        Assert.Equal(reached, Reached(selector, _document, "::before"));

    /// <summary>Of a part the page has the last word, over the component and its <c>style</c> attribute, and with <c>!important</c> the component.</summary>
    [Theory]
    [InlineData("x-h::part(a) { animation-name: page }", "#b.x { animation-name: component }", "page")]
    [InlineData("x-h::part(a) { animation-name: page !important }", "b { animation-name: component !important }", "component")]
    [InlineData("x-h::part(a) { animation-name: page !important }", "#b.x { animation-name: component }", "page")]
    [InlineData("x-h::part(a) { animation-name: page }", "b { animation-name: component !important }", "component")]
    [InlineData("@layer a { ::part(a) { animation-name: page } }", ":host::part(a) { animation-name: component }", "page")]
    [InlineData("::part(a) { animation-name: red } x-h::part(a) { animation-name: page } ::part(b) { animation-name: red }", "", "page")]
    [InlineData("x-h::part(a) { animation-name: page }", "", "page", "animation-name: attribute")]
    [InlineData("", ":host::part(a) { animation-name: component }", "attribute", "animation-name: attribute")]
    public void The_Page_Wins_And_The_Component_With_Important(string pageCss, string componentCss, string expected, string? style = null)
    {
        if (style is not null)
            this["b"].SetAttribute("style", style);
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(pageCss), _document);
        engine.AddStyleSheet(Parse(componentCss), _tree);

        Assert.Equal(expected, engine.GetComputedStyle(this["b"]).GetPropertyValue("animation-name"));
    }

    /// <summary>Of the trees around a part the outermost wins.</summary>
    [Fact]
    public void The_Page_Wins_Over_The_Component_In_Between()
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse("x-h::part(q) { animation-name: page } x-h::part(q) { margin-top: 1px !important }"), _document);
        engine.AddStyleSheet(Parse("#n::part(q) { animation-name: between; margin-top: 2px !important }"), _tree);
        engine.AddStyleSheet(Parse("#q { animation-name: own; margin-top: 3px }"), _inner);

        Assert.Equal("page", engine.GetCascadedStyle(this["q"])["animation-name"]);
        Assert.Equal("2px", engine.GetCascadedStyle(this["q"])["margin-top"]);
    }

    /// <summary>A part is in the scopes its host is in, and <c>:scope::part()</c> names those of the root.</summary>
    [Theory]
    [InlineData("(.c)", "x-h::part(a)", "b i")]
    [InlineData("(.c)", "::part(a)", "b i")]
    [InlineData("(.c)", ":scope x-h::part(a)", "b i")]
    [InlineData("(.c)", "> x-h::part(a)", "b i")]
    [InlineData("(.c)", "x-h::part(q)", "q")]
    [InlineData("(.c)", "x-h::part(s)", "r")]
    [InlineData("(:root)", "x-h::part(a)", "b i b2")]
    [InlineData("(x-h)", ":scope::part(a)", "b i b2")]
    [InlineData("(x-h)", "&::part(a)", "b i b2")]
    [InlineData("(.k)", "&::part(a)", "b i")]
    [InlineData("(.k)", ":scope::part(q)", "q")]
    [InlineData("(.c) to (.none)", "x-h::part(a)", "b i")]
    [InlineData("(x-h)", "::part(a)", "")]
    [InlineData("(x-h)", "x-h::part(a)", "")]
    [InlineData("(.c) to (x-h)", "x-h::part(a)", "")]
    [InlineData("(.c) to (.k)", "::part(a)", "")]
    [InlineData("(x-h) to (:scope)", ":scope::part(a)", "")]
    [InlineData("(b)", "x-h::part(a)", "")]
    [InlineData("(x-i)", "x-h::part(a)", "")]
    [InlineData("(x-h::part(a))", ":scope", "")]
    public void A_Part_Is_In_The_Scopes_Of_Its_Host(string scope, string selector, string reached) =>
        Assert.Equal(reached, ReachedBy($"@scope {scope} {{ {selector} {{ outline-color: green }} }}", _document));

    [Theory]
    [InlineData("(x-i)", ":scope::part(q)", "q")]
    [InlineData("(x-i)", "&::part(q)", "q")]
    [InlineData("(:host)", "x-i::part(q)", "q")]
    [InlineData("(:host)", "::part(q)", "q")]
    [InlineData("(:host)", ":scope x-i::part(q)", "q")]
    [InlineData("", "x-i::part(q)", "q")]
    [InlineData("(:host(.k))", "x-i::part(q)", "q")]
    [InlineData("(x-i)", "::part(q)", "")]
    [InlineData("(:host)", ":host::part(a)", "")]
    [InlineData("(:host) to (x-i)", "x-i::part(q)", "")]
    public void And_Of_Those_In_A_Component(string scope, string selector, string reached) =>
        Assert.Equal(reached, ReachedBy($"@scope {scope} {{ {selector} {{ outline-color: green }} }}", _tree));

    /// <summary>Without a <c>&lt;scope-start&gt;</c> it is in that of a <c>&lt;style&gt;</c> with its host in the parent.</summary>
    [Theory]
    [InlineData("h1", "::part(a)", "")]
    [InlineData("h1", ":scope::part(a)", "b i")]
    [InlineData("n", ":scope::part(q)", "q")]
    [InlineData("h2", ":scope::part(a)", "b2")]
    [InlineData("p", "::part(a)", "")]
    public void And_Of_The_Style_That_Is_Around_It(string parent, string selector, string reached)
    {
        var style = Add(this[parent], "style");

        Assert.Equal(reached, ReachedBy($"@scope {{ {selector} {{ outline-color: green }} }}", style.GetRootNode(), owner: style));
        Assert.Equal("b i b2", ReachedBy("@scope { ::part(a) { outline-color: green } }", _document, owner: Add(this["p"].ParentElement!, "style")));
    }

    [Theory]
    [InlineData("@scope (body) { x-h::part(a) { animation-name: near } } @scope (html) { x-h::part(a) { animation-name: far } }", "near")]
    [InlineData("@scope (html) { x-h::part(a) { animation-name: scoped } } x-h::part(a) { animation-name: unscoped }", "scoped")]
    [InlineData("@scope (.c) { @scope (x-h) { :scope::part(a) { animation-name: both } } }", "both")]
    public void The_Nearest_Scope_Wins(string css, string expected)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(css), _document);

        Assert.Equal(expected, engine.GetCascadedStyle(this["b"])["animation-name"]);
    }

    /// <summary>
    /// A limit in a page's sheet is none of what is inside of a component, which the page does not see.
    /// Chromium looks for it there too, and leaves the <c>b</c> out.
    /// </summary>
    [Theory]
    [InlineData("(.c) to (b)", "x-h::part(a)")]
    [InlineData("(.k) to (:scope > b)", ":scope::part(a)")]
    public void The_Limit_Of_A_Scope_Is_Not_Looked_For_In_A_Component(string scope, string selector) =>
        Assert.Equal("b i", ReachedBy($"@scope {scope} {{ {selector} {{ outline-color: green }} }}", _document));

    /// <summary>Without the tree of its sheet a <c>::part()</c> reaches nothing, as before.</summary>
    [Fact]
    public void Without_Its_Tree_It_Reaches_Nothing()
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse("::part(a), x-h::part(a):not(:hover) { color: green }"));

        Assert.All(_elements, element => Assert.False(engine.GetCascadedStyle(element).ContainsKey("color")));
    }

    [Fact]
    public void A_Change_Of_The_Names_Is_Noticed()
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse("x-h::part(new) { color: green }"), _document);
        bool IsGreen(string id) => engine.GetCascadedStyle(this[id]).ContainsKey("color");
        Assert.False(IsGreen("u"));
        this["u"].SetAttribute("title", "x");

        this["u"].SetAttribute("part", "old new");
        Assert.True(IsGreen("u"));
        Assert.False(IsGreen("t"));

        this["n"].SetAttribute("exportparts", "t:new");
        Assert.True(IsGreen("t"));

        this["u"].RemoveAttribute("part");
        Assert.False(IsGreen("u"));
    }
}
