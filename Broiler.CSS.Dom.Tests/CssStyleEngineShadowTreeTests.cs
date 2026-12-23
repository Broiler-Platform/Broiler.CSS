using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Style sheets that belong to a shadow tree: what <c>::slotted()</c>, <c>:host</c> and ordinary selectors in
/// one reach, and which rule wins where the page has one too (CSS Scoping 1 §3, CSS Cascade 5 §6.1).
/// <para>
/// Every expectation is Chromium's. Each question goes to the rule index and to the full scan it replaced.
/// </para>
/// </summary>
public sealed class CssStyleEngineShadowTreeTests
{
    /// <summary>A page with one component, and names for the elements the tests ask about.</summary>
    private sealed class Page
    {
        private readonly List<(string Name, DomElement Element)> _elements = [];

        public DomDocument Document { get; } = new();

        public DomElement Body { get; }

        public Page()
        {
            var html = Document.CreateElement("html");
            Document.AppendChild(html);
            Body = Document.CreateElement("body");
            html.AppendChild(Body);
        }

        public DomElement this[string name] => _elements.Single(element => element.Name == name).Element;

        /// <summary>Adds an element, with attributes written as <c>class=note slot=tab</c>.</summary>
        public DomElement Add(DomNode parent, string tag, string? name = null, string attributes = "")
        {
            var element = Document.CreateElement(tag);
            foreach (var attribute in attributes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                element.SetAttribute(attribute.Split('=')[0], attribute.Split('=')[1].Replace('+', ' '));
            parent.AppendChild(element);
            if (name is not null)
                _elements.Add((name, element));
            return element;
        }

        /// <summary>The names of the elements that <paramref name="engine"/> gives a green outline.</summary>
        public string Green(CssStyleEngine engine, string? pseudoElement = null) => string.Join(' ', _elements
            .Where(entry => engine.GetCascadedStyle(entry.Element, pseudoElement).GetValueOrDefault("outline-color") == "green")
            .Select(entry => entry.Name));
    }

    // <section class="dark">
    //   <h1>
    //   <x-tabs class="wide big" id="tabs">            host
    //     #shadow
    //       <slot>                                     slot
    //       <div class="bar">                          bar
    //         <slot name="tab"> <i> </slot>            fallback
    //         <b>                                      inner
    //     <p class="note"> <b> </p>                    note, in the first slot, and nested, in none
    //     <p slot="tab">                               tab, in the second
    //     <p slot="none">                              lost, in none
    // <p class="note">                                 outside
    private static (Page Page, DomShadowRoot Tree) Tabs()
    {
        var page = new Page();
        var section = page.Add(page.Body, "section", attributes: "class=dark");
        page.Add(section, "h1");
        var host = page.Add(section, "x-tabs", "host", "class=wide+big id=tabs");
        var tree = host.AttachShadow(DomShadowRootMode.Closed);
        page.Add(tree, "slot", "slot");
        var bar = page.Add(tree, "div", "bar", "class=bar");
        page.Add(page.Add(bar, "slot", attributes: "name=tab"), "i", "fallback");
        page.Add(bar, "b", "inner");
        page.Add(page.Add(host, "p", "note", "class=note"), "b", "nested");
        page.Add(host, "p", "tab", "slot=tab");
        page.Add(host, "p", "lost", "slot=none");
        page.Add(page.Body, "p", "outside", "class=note");
        return (page, tree);
    }

    private static CssStyleSheet Parse(string css) => new CssParser().ParseStyleSheet(css);

    /// <summary>What a component's sheet reaches, asked of the rule index and of the full scan.</summary>
    private static string Reached(string css, string? pseudoElement = null) =>
        ReachedBy((engine, _, tree) => engine.AddStyleSheet(Parse(css), tree), pseudoElement);

    /// <summary>What the sheet of a <c>&lt;style&gt;</c> reaches that is the last child of <paramref name="parent"/>.</summary>
    /// <param name="parent">The name of an element, or <c>top</c> for the top of the shadow tree.</param>
    private static string ReachedFrom(string parent, string css) => ReachedBy((engine, page, tree) =>
    {
        var style = page.Add(parent == "top" ? tree : page[parent], "style");
        engine.AddStyleSheet(Parse(css), style, style.GetRootNode());
    });

    private static string ReachedBy(Action<CssStyleEngine, Page, DomShadowRoot> addSheets, string? pseudoElement = null)
    {
        var answers = new[] { true, false }.Select(useRuleIndex =>
        {
            var (page, tree) = Tabs();
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            addSheets(engine, page, tree);
            return page.Green(engine, pseudoElement);
        }).ToArray();

        Assert.Equal(answers[1], answers[0]);
        return answers[0];
    }

    /// <summary>
    /// <c>::slotted()</c> is for what the page put into a slot, when that matches the argument. What stands
    /// before it is matched from the slot outward, up to the host.
    /// </summary>
    [Theory]
    [InlineData("::slotted(*)", "note tab")]
    [InlineData("::slotted(p)", "note tab")]
    [InlineData("::SLOTTED( p )", "note tab")]
    [InlineData("::slotted(.note)", "note")]
    [InlineData("::slotted(p:not(.note))", "tab")]
    [InlineData("::slotted(:nth-child(2))", "tab")]
    [InlineData("::slotted(b)", "")]
    [InlineData("::slotted(i)", "")]
    [InlineData("::slotted(slot)", "")]
    [InlineData("slot::slotted(p)", "note tab")]
    [InlineData("slot[name=tab]::slotted(p)", "tab")]
    [InlineData("slot:not([name])::slotted(p)", "note")]
    [InlineData("div::slotted(p)", "")]
    [InlineData(".bar ::slotted(p)", "tab")]
    [InlineData(".bar > slot::slotted(p)", "tab")]
    [InlineData("slot + .bar > ::slotted(p)", "tab")]
    [InlineData(":host ::slotted(p)", "note tab")]
    [InlineData(":host > ::slotted(p)", "note")]
    [InlineData(":host(.wide) ::slotted(p)", "note tab")]
    [InlineData(":host(.wide):host(.big) .bar > ::slotted(p)", "tab")]
    [InlineData(":host(.narrow) ::slotted(p)", "")]
    [InlineData(":host-context(.dark) ::slotted(p)", "note tab")]
    [InlineData(":is(:host, .none) > ::slotted(p)", "note")]
    [InlineData(":host:has(.bar) ::slotted(p)", "note tab")]
    [InlineData("* ::slotted(p)", "tab")]
    [InlineData("x-tabs ::slotted(p)", "")]
    [InlineData(".dark ::slotted(p)", "")]
    [InlineData(":host::slotted(p)", "")]
    [InlineData("b, ::slotted(.note), .none", "inner note")]
    [InlineData(".bar { ::slotted(p) { outline-color: green } }", "tab")]
    public void Slotted_Is_For_What_Is_In_A_Slot(string selector, string reached) =>
        Assert.Equal(reached, Reached(selector.EndsWith('}') ? selector : selector + " { outline-color: green }"));

    /// <summary>
    /// It takes one compound selector, and only a pseudo-element with a box of its own may follow it. Anything
    /// else makes the rule invalid.
    /// </summary>
    [Theory]
    [InlineData("::slotted")]
    [InlineData("::slotted()")]
    [InlineData("::slotted(p, b)")]
    [InlineData("::slotted(p,b)")]
    [InlineData("::slotted(p,)")]
    [InlineData("::slotted(x-tabs p)")]
    [InlineData("::slotted(> p)")]
    [InlineData("::slotted(p::before)")]
    [InlineData("::slotted(:bogus)")]
    [InlineData("::slotted(p).note")]
    [InlineData("::slotted(p):first-child")]
    [InlineData("::slotted(p) b")]
    [InlineData("::slotted(p)::slotted(p)")]
    [InlineData("::slotted(p)::part(x)")]
    [InlineData("slot::before::slotted(p)")]
    [InlineData(":slotted(p)")]
    [InlineData(":is(::slotted(p))")]
    [InlineData(":not(::slotted(p))")]
    public void An_Invalid_Slotted_Reaches_Nothing(string selector) =>
        Assert.Equal("", Reached(selector + " { outline-color: green }"));

    [Theory]
    [InlineData("::slotted(p)::before", "::before", "note tab")]
    [InlineData("::slotted(.note):before", "::before", "note")]
    [InlineData(":host(.wide) .bar ::slotted(*)::after", "::after", "tab")]
    [InlineData("::slotted(p)::marker", "::marker", "note tab")]
    [InlineData("::slotted(p)::placeholder", "::placeholder", "note tab")]
    [InlineData("::slotted(p)::first-line", "::first-line", "")]
    [InlineData("::slotted(p)::selection", "::selection", "")]
    [InlineData(":host::before", "::before", "host")]
    [InlineData("slot::before", "::before", "slot")]
    public void A_Pseudo_Element_Of_What_Is_Slotted(string selector, string pseudoElement, string reached)
    {
        // Not outline-color, which ::first-line does not take.
        var css = selector + " { outline-color: green; color: green }";

        Assert.Equal(reached, Reached(css, pseudoElement));
        Assert.Equal("", Reached(css));
    }

    /// <summary>
    /// <c>:host</c> is the element the tree hangs on. From inside it has no name, class or attribute of its own,
    /// so nothing but <c>:host</c> and its kind matches it, and nothing is above it.
    /// </summary>
    [Theory]
    [InlineData(":host", "host")]
    [InlineData(":host(.wide)", "host")]
    [InlineData(":HOST(x-tabs.wide:not(.narrow))", "host")]
    [InlineData(":host(.narrow)", "")]
    [InlineData(":host(.wide):host(.narrow)", "")]
    [InlineData(":host(.dark .wide)", "")]
    [InlineData(":host(.wide, .narrow)", "")]
    [InlineData(":host(.wide,.big)", "")]
    [InlineData(":host(.wide,)", "")]
    [InlineData(":host()", "")]
    [InlineData(":host-context(.dark)", "host")]
    [InlineData(":host-context(.wide)", "host")]
    [InlineData(":host-context(.light)", "")]
    [InlineData(":is(:host(.wide), .bar)", "host bar")]
    [InlineData(":not(:host(.narrow))", "host slot bar fallback inner")]
    [InlineData(":not(:host(.wide))", "slot bar fallback inner")]
    [InlineData(":not(.bar)", "slot fallback inner")]
    [InlineData(":not(.bar, :host(.narrow))", "host slot fallback inner")]
    [InlineData(":not(:host(.narrow).bar)", "slot bar fallback inner")]
    [InlineData(":not(.bar :host(.narrow))", "slot bar fallback inner")]
    [InlineData(":host:not(:is(.bar, :host(.narrow)))", "host")]
    [InlineData(":not(:not(:host))", "host")]
    [InlineData(":host:not(:has(.none))", "host")]
    [InlineData(":host:not(:has(.bar))", "host")]
    [InlineData(":host:is(:has(.bar))", "")]
    [InlineData(":host:has(.bar)", "host")]
    [InlineData(":host:has(p)", "")]
    [InlineData(":has(.bar)", "")]
    [InlineData(":host.wide", "")]
    [InlineData("x-tabs:host", "")]
    [InlineData("#tabs:host", "")]
    [InlineData("[class]:host", "")]
    [InlineData("*:host", "")]
    [InlineData(":host:first-child", "")]
    [InlineData(":host:not(.narrow)", "")]
    [InlineData("section :host", "")]
    [InlineData("h1 + :host", "")]
    [InlineData("h1 ~ :host", "")]
    [InlineData(":host .bar", "bar")]
    [InlineData(":host > b", "")]
    [InlineData(":host(.wide) b", "inner")]
    [InlineData(":host(.narrow) b", "")]
    public void Host_Is_The_Element_The_Tree_Hangs_On(string selector, string reached) =>
        Assert.Equal(reached, Reached(selector + " { outline-color: green }"));

    /// <summary>What a selector has to do with the host depends on all that is nested in it, and is followed only so far.</summary>
    [Fact]
    public void A_Hostile_Selector_For_The_Host_Is_Given_Up()
    {
        static string Nested(int depth) => string.Concat(Enumerable.Repeat(":not(:not(", depth)) + ":host" + new string(')', 2 * depth);

        Assert.Equal("host", Reached(Nested(5) + " { outline-color: green }"));
        Assert.Equal("", Reached(Nested(50) + " { outline-color: green }"));
    }

    /// <summary>An ordinary selector is for the tree's own elements, and sees nothing outside of it.</summary>
    [Theory]
    [InlineData("*", "slot bar fallback inner")]
    [InlineData("p", "")]
    [InlineData("b", "inner")]
    [InlineData(".bar > b", "inner")]
    [InlineData("x-tabs b", "")]
    [InlineData("section b", "")]
    [InlineData(".bar b::before", "")]
    public void Other_Selectors_Are_For_The_Tree(string selector, string reached) =>
        Assert.Equal(reached, Reached(selector + " { outline-color: green }"));

    /// <summary>
    /// An <c>@scope</c> in a component's sheet sees the tree as other rules do. The host can be its root, and then
    /// <c>:scope</c> matches that as <c>:host</c> does (CSS Cascade 6 §"scope-effects"). A <c>$</c> stands for
    /// the declaration.
    /// </summary>
    [Theory]
    [InlineData("@scope (:host) { outline-color: green }", "host")]
    [InlineData("@scope (:host(.wide)) { :scope, > b, .bar > b $ }", "host inner")]
    [InlineData("@scope (:host(.narrow)) { :scope, * $ }", "")]
    [InlineData("@scope (:host-context(.dark)) { * $ }", "slot bar fallback inner")]
    [InlineData("@scope (:host) { :scope > *, :is(:scope, b) $ }", "host slot bar inner")]
    [InlineData("@scope (:host) { :scope.wide, :host, p, * > :scope, :scope + * $ }", "")]
    [InlineData("@scope (:host) { :host:scope:not(.bar, :host(.narrow)):has(.bar) $ }", "host")]
    [InlineData("@scope (:host) { :scope { .bar & b, & > .bar $ } }", "bar")]
    [InlineData("@scope (:host) { :nth-child(1 of :scope b), :nth-child(1 of :scope > div) $ }", "bar inner")]
    [InlineData("@scope (:host) to (.bar) { :scope, * $ }", "host slot")]
    [InlineData("@scope (:host) to (:scope) { :scope, * $ }", "")]
    [InlineData("@scope (:host > .bar) { :scope, :scope > b $ }", "bar inner")]
    [InlineData("@scope (.bar) { :host b $ :not(:scope) > :scope $ }", "bar")]
    [InlineData("@scope (.bar) { :host:has(:scope) b $ }", "inner")]
    [InlineData("@scope (*) { :scope $ }", "slot bar fallback inner")]
    [InlineData("@scope (x-tabs, .dark, body, :root, :scope) { :scope, * $ }", "")]
    [InlineData(":host { @scope (> .bar) { b $ } }", "inner")]
    [InlineData("@scope (:host) { @scope (.bar) { b $ } @scope (:scope) { > slot $ } }", "slot inner")]
    // Without a <scope-start> the host is the root of a constructed sheet, or one whose element is not known.
    [InlineData("@scope { :scope, b $ }", "host inner")]
    [InlineData("@scope to (.bar) { * $ }", "slot")]
    [InlineData("@scope (:host) { @scope { :scope $ } }", "host")]
    [InlineData("@scope (.bar) { @scope { :scope, * $ } }", "")]
    // The nearer root wins, and any over none.
    [InlineData("@scope (.bar) { b $ } @scope (:host) { b { outline-color: red } }", "inner")]
    [InlineData("@scope (:host) { :scope, b $ } :host, b { outline-color: red }", "host inner")]
    // What is in a slot is below the host, and below nothing in the tree.
    [InlineData("@scope { ::slotted(p) $ } ::slotted(p) { outline-color: red }", "note tab")]
    [InlineData("@scope { @scope (:scope) { .bar > ::slotted(p) $ } }", "tab")]
    [InlineData("@scope { > ::slotted(p) $ }", "note")]
    [InlineData("@scope to (p) { ::slotted(p) $ }", "")]
    [InlineData("@scope (.bar) { ::slotted(p) $ } @scope (p) { ::slotted(p), :scope::slotted(p) $ }", "")]
    // Outside of an @scope there is no root, not even the host.
    [InlineData(":scope $ :scope b $ .bar:has(:scope > b) $", "")]
    [InlineData(":not(:scope) > .bar $ :host:not(:scope) $", "host bar")]
    [InlineData("& $ & > .bar $ :host > .bar > b:not(&) $", "inner")]
    public void A_Scope_In_A_Component_Can_Have_The_Host_For_Its_Root(string css, string reached) =>
        Assert.Equal(reached, Reached(css.Replace("$", "{ outline-color: green }")));

    /// <summary>
    /// That of a <c>&lt;style&gt;</c> has the element around it for the root. At the top of the tree this is the
    /// host, as something in a slot is below that, and in an element of the tree it is not.
    /// </summary>
    [Theory]
    [InlineData("top", "@scope { :scope, b $ }", "host inner")]
    [InlineData("top", "@scope to (.bar) { :scope, * $ }", "host slot")]
    [InlineData("top", "@scope { ::slotted(p) $ }", "note tab")]
    [InlineData("top", "@scope (:host) { @scope { :scope $ } }", "host")]
    [InlineData("top", "@scope (.bar) { @scope { :scope, * $ } }", "")]
    [InlineData("bar", "@scope { :scope, * $ }", "bar fallback inner")]
    [InlineData("bar", "@scope { :host :scope > b $ }", "inner")]
    [InlineData("bar", "@scope to (slot) { :scope, * $ }", "bar inner")]
    [InlineData("bar", "@scope { :host, ::slotted(p) $ }", "")]
    [InlineData("bar", "@scope (:host) { @scope { :scope $ } }", "bar")]
    [InlineData("bar", "@scope { @scope (:host) { :scope, * $ } }", "")]
    // One of the page, in what the component has around its tree.
    [InlineData("host", "@scope { :scope, b, p $ }", "host note nested tab lost")]
    [InlineData("note", "@scope { :scope, b, p $ }", "note nested")]
    public void Without_A_Start_A_Scope_Has_The_Parent_Of_Its_Style_For_The_Root(string parent, string css, string reached) =>
        Assert.Equal(reached, ReachedFrom(parent, css.Replace("$", "{ outline-color: green }")));

    /// <summary>
    /// A component does not see what is around it. In Chromium 159 it does here, though not without the second
    /// <c>@scope</c>, and this styles the host and all of the tree.
    /// </summary>
    [Fact]
    public void A_Scope_Around_Such_A_One_Does_Not_Start_Outside_Of_The_Component() =>
        Assert.Equal("", ReachedFrom("top", "@scope (.dark) { @scope { :scope, * { outline-color: green } } }"));

    [Theory]
    [InlineData("@scope (:host) { ::before $ }", "slot bar fallback inner")]
    [InlineData("@scope (:host) { :scope::before $ }", "host")]
    [InlineData("@scope { ::slotted(p)::before $ }", "note tab")]
    public void A_Scope_In_A_Component_Reaches_Pseudo_Elements(string css, string reached)
    {
        css = css.Replace("$", "{ outline-color: green }");

        Assert.Equal(reached, Reached(css, "::before"));
        Assert.Equal("", Reached(css));
    }

    /// <summary>
    /// Here the engine follows the specification, and Chromium 159 does not. In an <c>@scope</c> <c>&amp;</c> is
    /// <c>:where(:scope)</c>, which matches a host there where <c>&amp;</c> does not. And what is in a slot is only
    /// found below a host that is not given as <c>:host</c>.
    /// </summary>
    [Theory]
    [InlineData("@scope (:host) { & $ }", "host")]
    [InlineData("@scope (:host) { ::slotted(p) $ }", "note tab")]
    public void A_Scope_Finds_The_Host_However_It_Is_Named(string css, string reached) =>
        Assert.Equal(reached, Reached(css.Replace("$", "{ outline-color: green }")));

    /// <summary>
    /// A slot of one component can sit in the slot of another. What is in the first is then in both, and the
    /// outer component wins, or with <c>!important</c> the inner one.
    /// </summary>
    [Theory]
    [InlineData("", "::slotted(p) { animation-name: inner }", "inner")]
    [InlineData("", ".in::slotted(p) { animation-name: inner }", "inner")]
    [InlineData("", "::slotted(*), ::slotted(slot) { animation-name: inner }", "inner")]
    [InlineData("", ".out::slotted(p) { animation-name: inner }", null)]
    [InlineData("::slotted(p) { animation-name: outer }", "::slotted(#p) { animation-name: inner }", "outer")]
    [InlineData("::slotted(#p) { animation-name: outer !important }", "::slotted(p) { animation-name: inner !important }", "inner")]
    [InlineData("::slotted(p) { animation-name: outer !important }", "::slotted(p) { animation-name: revert-layer !important }", null)]
    [InlineData("::slotted(p) { animation-name: revert-layer !important }", "::slotted(p) { animation-name: inner }", "inner")]
    public void What_Is_In_A_Slot_Is_In_The_Slots_Around_It_Too(string outerCss, string innerCss, string? expected)
    {
        var page = new Page();
        var outer = page.Add(page.Body, "x-outer");
        var p = page.Add(outer, "p", attributes: "id=p");
        var outerTree = outer.AttachShadow(DomShadowRootMode.Open);
        var inner = page.Add(outerTree, "x-inner");
        var forwarded = page.Add(inner, "slot", attributes: "class=out");
        var innerTree = inner.AttachShadow(DomShadowRootMode.Open);
        page.Add(innerTree, "slot", attributes: "class=in");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(innerCss), innerTree);
        engine.AddStyleSheet(Parse(outerCss), outerTree);

        Assert.Equal(expected, engine.GetCascadedStyle(p).GetValueOrDefault("animation-name"));
        Assert.Empty(engine.GetCascadedStyle(forwarded));
    }

    /// <summary>
    /// The page has the last word on its own elements, whatever the specificity, the layer or the order, and the
    /// component has it with <c>!important</c>.
    /// </summary>
    [Theory]
    [InlineData("p { animation-name: page }", "::slotted(#p) { animation-name: component }", "page")]
    [InlineData("* { animation-name: page }", ":host ::slotted(#p) { animation-name: component }", "page")]
    [InlineData("p { animation-name: page }", "::slotted(p) { animation-name: component !important }", "component")]
    [InlineData("#p { animation-name: page !important }", "::slotted(p) { animation-name: component !important }", "component")]
    [InlineData("#p { animation-name: page !important }", "::slotted(p) { animation-name: component }", "page")]
    [InlineData("@layer a { p { animation-name: page } }", "::slotted(p) { animation-name: component }", "page")]
    [InlineData("@layer a { p { animation-name: page !important } }", "::slotted(p) { animation-name: component !important }", "component")]
    [InlineData("", "::slotted(p) { animation-name: component }", "attribute", "animation-name: attribute")]
    [InlineData("", "::slotted(p) { animation-name: component !important }", "component", "animation-name: attribute")]
    [InlineData("p { animation-name: page }", "::slotted(p) { animation-name: component }", "page", null, true)]
    public void The_Page_Wins_And_The_Component_With_Important(
        string pageCss, string componentCss, string expected, string? style = null, bool pageFirst = false)
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            var page = new Page();
            var host = page.Add(page.Body, "x-host");
            var p = page.Add(host, "p", attributes: "id=p");
            if (style is not null)
                p.SetAttribute("style", style);
            var tree = host.AttachShadow(DomShadowRootMode.Open);
            page.Add(tree, "slot");
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            if (pageFirst)
                engine.AddStyleSheet(Parse(pageCss));
            engine.AddStyleSheet(Parse(componentCss), tree);
            if (!pageFirst)
                engine.AddStyleSheet(Parse(pageCss));

            Assert.Equal(expected, engine.GetComputedStyle(p).GetPropertyValue("animation-name"));
        }
    }

    /// <summary>
    /// An important <c>revert-layer</c> goes on below the normal declarations of its layer. So a component's skips
    /// all that the page declares, and the page's goes on with what the component does. <c>$</c> stands for the
    /// two ways in which a component reaches <c>#x</c>: as its host, and in its slot.
    /// </summary>
    [Theory]
    [InlineData("#x { order: 1 } #x { order: 2 !important }", "$ { order: 3 } $ { order: revert-layer !important }", "0")]
    [InlineData("#x { order: 1 } #x { order: 2 !important }", "@layer a { $ { order: 4 } } $ { order: 3 } $ { order: revert-layer !important }", "4")]
    [InlineData("#x { order: 1 } #x { order: revert-layer !important }", "$ { order: 3 }", "3")]
    [InlineData("@layer a { #x { order: revert-layer !important } } #x { order: 1 }", "$ { order: 3 }", "3")]
    [InlineData("", "$ { order: 3 }", "3", "order: revert-layer !important")]
    [InlineData("#x { order: 2 !important }", "$ { order: 3 }", "2", "order: revert-layer !important")]
    public void An_Important_Revert_Layer_Of_A_Component_Skips_The_Page(
        string pageCss, string componentCss, string expected, string style = "order: 5")
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            foreach (var reach in new[] { ":host", "::slotted(#x)" })
            {
                var page = new Page();
                var host = page.Add(page.Body, "x-host");
                var x = reach == ":host" ? host : page.Add(host, "p");
                x.Id = "x";
                x.SetAttribute("style", style);
                var tree = host.AttachShadow(DomShadowRootMode.Open);
                page.Add(tree, "slot");
                var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
                engine.AddStyleSheet(Parse(pageCss));
                engine.AddStyleSheet(Parse(componentCss.Replace("$", reach)), tree);

                Assert.Equal(expected, engine.GetComputedStyle(x).GetPropertyValue("order"));
            }
        }
    }

    /// <summary>
    /// Between the rules of one component specificity decides as ever. <c>::slotted()</c> and <c>:host()</c> add
    /// that of their argument.
    /// </summary>
    [Theory]
    [InlineData("::slotted(.x) { color: green } ::slotted(p) { color: red }")]
    [InlineData("slot::slotted(p) { color: green } ::slotted(p) { color: red }")]
    [InlineData("::slotted(p.x) { color: red } slot::slotted(.x) { color: green }")]
    [InlineData("::slotted(:is(p, #none)) { color: green } ::slotted(.x) { color: red }")]
    [InlineData(":host(.h) ::slotted(p) { color: green } :host ::slotted(p) { color: red }")]
    [InlineData("@layer b, a; @layer a { ::slotted(p) { color: green } } @layer b { ::slotted(.x) { color: red } }")]
    public void Specificity_Decides_Between_The_Rules_Of_A_Component(string css)
    {
        var page = new Page();
        var host = page.Add(page.Body, "x-host", attributes: "class=h");
        var p = page.Add(host, "p", attributes: "class=x");
        var tree = host.AttachShadow(DomShadowRootMode.Open);
        page.Add(tree, "slot");
        var engine = new CssStyleEngine();
        // The page's layers have the same names in the other order, and are none of the component's business.
        engine.AddStyleSheet(Parse("@layer a, b;"));
        engine.AddStyleSheet(Parse(css), tree);

        Assert.Equal("green", engine.GetCascadedStyle(p)["color"]);
    }

    /// <summary>
    /// An element in one component's slot can host another. The rules of the component around it win over its
    /// own <c>:host</c>, and with <c>!important</c> its own do.
    /// </summary>
    [Theory]
    [InlineData("", "around")]
    [InlineData(" !important", "own")]
    public void The_Component_Around_A_Host_Wins_Over_Its_Own(string important, string expected)
    {
        var page = new Page();
        var around = page.Add(page.Body, "x-around");
        var host = page.Add(around, "x-host", attributes: "id=h");
        var aroundTree = around.AttachShadow(DomShadowRootMode.Open);
        page.Add(aroundTree, "slot");
        var ownTree = host.AttachShadow(DomShadowRootMode.Open);
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse($"::slotted(*) {{ animation-name: around{important} }}"), aroundTree);
        engine.AddStyleSheet(Parse($":host(#h) {{ animation-name: own{important} }}"), ownTree);

        Assert.Equal(expected, engine.GetCascadedStyle(host)["animation-name"]);
    }

    /// <summary><c>:host-context()</c> looks outward from the host, and through the slot the host is in.</summary>
    [Fact]
    public void Host_Context_Looks_Out_Through_The_Slot_Of_The_Host()
    {
        var page = new Page();
        var around = page.Add(page.Body, "x-around");
        var host = page.Add(around, "x-host", "host");
        var aroundTree = around.AttachShadow(DomShadowRootMode.Open);
        page.Add(page.Add(aroundTree, "div", attributes: "class=dark"), "slot", attributes: "name=dark");
        page.Add(aroundTree, "slot");
        var tree = host.AttachShadow(DomShadowRootMode.Open);
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(":host-context(.dark) { outline-color: green }"), tree);
        Assert.Equal("", page.Green(engine));

        host.SetAttribute("slot", "other");
        host.SetAttribute("slot", "dark");
        Assert.Equal("host", page.Green(engine));
    }

    /// <summary>The same sheet in two components: each is for what is in its own slots.</summary>
    [Fact]
    public void A_Component_Leaves_The_Children_Of_Another_Alone()
    {
        var page = new Page();
        var first = page.Add(page.Body, "x-host", "first");
        var second = page.Add(page.Body, "x-host", "second");
        page.Add(first, "p", "in the first");
        page.Add(second, "p", "in the second");
        var tree = first.AttachShadow(DomShadowRootMode.Open);
        page.Add(tree, "slot");
        page.Add(second.AttachShadow(DomShadowRootMode.Open), "slot");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse("::slotted(*), :host { outline-color: green }"), tree);

        Assert.Equal("first in the first", page.Green(engine));
    }

    /// <summary>
    /// A sheet that was registered without a tree is taken for one of the page: <c>::slotted()</c> reaches
    /// nothing in it, as in a browser, and <c>:host</c> no element of the page. It can be a component's all the
    /// same, so for what is inside a shadow tree <c>:host</c> is a guess that matches.
    /// </summary>
    [Theory]
    [InlineData("::slotted(p)", "")]
    [InlineData("slot::slotted(*)", "")]
    [InlineData("b", "inner nested")]
    [InlineData(":host", "slot bar fallback inner")]
    [InlineData(":host(.none)", "slot bar fallback inner")]
    public void Without_Its_Tree_A_Sheet_Is_Taken_For_The_Pages(string selector, string reached)
    {
        var (page, _) = Tabs();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(selector + " { outline-color: green }"));

        Assert.Equal(reached, page.Green(engine));
    }

    /// <summary>
    /// What that guess is for: a component has its variables on <c>:host</c>, and what is in it uses them. A host
    /// that asks for the styles in there with the component's sheets alone, and without their tree, gets them.
    /// </summary>
    [Fact]
    public void Without_Their_Tree_The_Variables_Of_A_Component_Still_Reach_What_Is_In_It()
    {
        var (page, _) = Tabs();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(":host { --accent: green } b { color: var(--accent, red) }"));

        Assert.Equal("green", engine.GetComputedStyle(page["inner"]).GetPropertyValue("color"));
        Assert.Equal("red", engine.GetComputedStyle(page["nested"]).GetPropertyValue("color"));
    }

    /// <summary>An engine that remembers its answers notices when an element comes into a slot, or leaves it.</summary>
    [Fact]
    public void A_Change_In_The_Page_Or_In_The_Tree_Is_Noticed()
    {
        var (page, tree) = Tabs();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(".open > ::slotted(p), :host(.on) > ::slotted(.note) { outline-color: green }"), tree);
        Assert.Equal("", page.Green(engine));

        page["bar"].ClassName = "open";
        Assert.Equal("tab", page.Green(engine));

        page["lost"].SetAttribute("slot", "tab");
        Assert.Equal("tab lost", page.Green(engine));

        page["host"].ClassName = "on";
        Assert.Equal("note tab lost", page.Green(engine));

        page["fallback"].ParentElement!.SetAttribute("name", "none");
        Assert.Equal("note", page.Green(engine));

        page["host"].AppendChild(page["outside"]);
        Assert.Equal("note outside", page.Green(engine));
    }

    [Fact]
    public void An_At_Property_Of_A_Component_Registers_Nothing()
    {
        var (page, tree) = Tabs();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse("@property --gap { syntax: '<length>'; inherits: false; initial-value: 7px } b { width: var(--gap, 3px) }"), tree);

        Assert.Equal("3px", engine.GetComputedStyle(page["inner"]).GetPropertyValue("width"));
    }

    /// <summary>
    /// A sheet of the page that comes with the document stops at the border of a component, as one of the
    /// component does at its own. Nothing in the page is a host or in a slot to it.
    /// </summary>
    [Theory]
    [InlineData("*", "host note nested tab lost outside")]
    [InlineData("b", "nested")]
    [InlineData("section b", "nested")]
    [InlineData("x-tabs > .bar", "")]
    [InlineData("p:first-child", "note")]
    [InlineData(":root .note", "note outside")]
    [InlineData(":host", "")]
    [InlineData(":not(:host)", "host note nested tab lost outside")]
    [InlineData("::slotted(p)", "")]
    public void A_Page_Sheet_With_Its_Document_Stops_At_A_Component(string selector, string reached)
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            var (page, _) = Tabs();
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(Parse(selector + " { outline-color: green }"), page.Document);

            Assert.Equal(reached, page.Green(engine));
        }
    }

    /// <summary>
    /// Styles are inherited in the flat tree, in which a page is drawn (CSS Scoping 1 §3.4): in a slot from the
    /// slot, whatever is around it in the component, and at the top of a shadow tree from the host.
    /// </summary>
    [Theory]
    [InlineData("slotted", "color", "green", "x-host { color: red }", "slot { color: green }")]
    [InlineData("slotted", "color", "green", "x-host { color: red }", "div { color: green }")]
    [InlineData("slotted", "color", "green", "x-host { color: red }", ":host { color: blue } slot { color: green }")]
    [InlineData("slotted", "color", "green", "", ":host { color: green }")]
    [InlineData("slotted", "color", "red", "p { color: red }", "slot { color: green }")]
    [InlineData("in slotted", "color", "green", "x-host { color: red }", "slot { color: green }")]
    [InlineData("inner", "color", "green", "x-host { color: green } b { color: red }", "")]
    [InlineData("inner", "color", "red", "* { color: green } x-host { color: red }", "")]
    [InlineData("fallback", "color", "green", "x-host { color: red }", "slot { color: green }")]
    [InlineData("slotted", "color", "green", "p { color: var(--c, red) }", "slot { --c: green }")]
    [InlineData("inner", "color", "green", "x-host { --c: green }", "b { color: var(--c, red) }")]
    [InlineData("slotted", "font-size", "60px", "p { font-size: 2em }", "slot { font-size: 30px }")]
    [InlineData("in inner", "font-size", "20px", "html { font-size: 10px }", "b { font-size: 50px } s { font-size: 2rem }")]
    [InlineData("slotted", "margin-top", "3px", "x-host { margin-top: 1px } p { margin-top: inherit }", "slot { margin-top: 3px }")]
    [InlineData("slotted", "color", "green", "@container (min-width: 1px) { p { color: green } }", "div { container-type: inline-size; width: 9px }")]
    [InlineData("slotted", "color", "green", "", "div { container-type: inline-size; width: 9px } @container (min-width: 1px) { ::slotted(p) { color: green } }")]
    [InlineData("in inner", "color", "green", "x-host { container-type: inline-size; width: 9px }", "@container (min-width: 1px) { s { color: green } }")]
    [InlineData("in inner", "color", "green", "x-host { container-name: a; --x: 1 }", "@container a style(--x: 1) { s { color: green } }")]
    [InlineData("deep inside", "color", "green", "x-host { writing-mode: vertical-rl }", "s { container-type: inline-size; height: 9px } @container (min-height: 1px) { em { color: green } }")]
    [InlineData("in slotted", "color", "green", "p { container-type: inline-size; height: 9px } @container (min-height: 1px) { i { color: green } }", "div { writing-mode: vertical-rl }")]
    [InlineData("in slotted", "color", "green", "@property --c { syntax: '<color>'; inherits: false; initial-value: green } i { color: var(--c, red) }", "")]
    [InlineData("slotted", "color", "green", "@container a style(--x: 1) { p { color: green } }", "div { container-name: a; --x: 1 }")]
    [InlineData("in slotted", "color", "green", "p { container-name: inherit; --x: 1 } @container a style(--x: 1) { i { color: green } }", "slot { container-name: a; --x: 2 }")]
    [InlineData("in slotted", "color", "green", "p { container-type: inherit; width: 9px } @container (width: 9px) { i { color: green } }", "slot { container-type: inline-size; width: 8px }")]
    [InlineData("in inner", "color", "green", "x-host { container-name: a; --x: 2 }", "b { container-name: inherit; --x: 1 } @container a style(--x: 1) { s { color: green } }")]
    [InlineData("in inner", "color", "green", "x-host { container-type: inline-size; width: 8px }", "b { container-type: inherit; width: 9px } @container (width: 9px) { s { color: green } }")]
    [InlineData("slotted", "margin-right", "3px", "p { margin-inline-start: 3px }", "div { direction: rtl }")]
    [InlineData("slotted", "margin-left", "3px", "x-host { direction: rtl } p { margin-inline-start: 3px }", "slot { direction: ltr }")]
    [InlineData("in inner", "margin-top", "3px", "x-host { writing-mode: vertical-rl }", "s { margin-inline-start: 3px }")]
    [InlineData("slotted", "margin-inline-start", "3px", "p { margin-right: 3px }", "div { direction: rtl }")]
    [InlineData("in inner", "margin-inline-start", "3px", "x-host { writing-mode: vertical-rl }", "s { margin-top: 3px }")]
    public void What_Is_Inherited_Comes_Through_The_Slot(string name, string property, string value, string pageCss, string componentCss)
    {
        var page = new Page();
        var host = page.Add(page.Body, "x-host");
        page.Add(page.Add(host, "p", "slotted"), "i", "in slotted");
        var tree = host.AttachShadow(DomShadowRootMode.Open);
        page.Add(page.Add(tree, "div"), "slot");
        page.Add(page.Add(page.Add(tree, "b", "inner"), "s", "in inner"), "em", "deep inside");
        page.Add(page.Add(tree, "slot", attributes: "name=empty"), "u", "fallback");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(pageCss), page.Document);
        engine.AddStyleSheet(Parse(componentCss), tree);

        Assert.Equal(value, engine.GetComputedStyle(page[name]).GetPropertyValue(property));
    }

    private sealed class VisitedLinks : ICssSelectorStateProvider
    {
        public CssElementState GetElementState(DomElement element) => CssElementState.Visited;
    }

    /// <summary>What is in a slot that is in a visited link is in that link.</summary>
    [Fact]
    public void A_Slot_In_A_Visited_Link()
    {
        var page = new Page();
        var host = page.Add(page.Body, "x-host");
        var p = page.Add(host, "p");
        var tree = host.AttachShadow(DomShadowRootMode.Open);
        page.Add(page.Add(tree, "a", attributes: "href=x"), "slot");
        var engine = new CssStyleEngine(new VisitedLinks());
        engine.AddStyleSheet(Parse("a ::slotted(p) { color: red } a:visited ::slotted(p) { color: green }"), tree);

        Assert.Equal("green", engine.GetCascadedStyle(p)["color"]);
    }

    /// <summary>
    /// Only then: an engine that was given no sheet with its tree has every element inherit from its parent, as
    /// before, and so has one whose sheets were taken away again.
    /// </summary>
    [Fact]
    public void Without_A_Tree_Everything_Inherits_As_Before()
    {
        var (page, tree) = Tabs();
        var engine = new CssStyleEngine();
        string? Color(string name) => engine.GetComputedStyle(page[name]).GetPropertyValue("color");

        engine.AddStyleSheet(Parse("x-tabs { color: red } slot { color: green }"));
        Assert.Equal("red", Color("note"));
        Assert.NotEqual("red", Color("bar"));

        engine.AddStyleSheet(Parse("i { color: blue }"), tree);
        Assert.Equal("green", Color("note"));
        Assert.Equal("red", Color("bar"));

        engine.ClearStyleSheets();
        engine.AddStyleSheet(Parse("x-tabs { color: red } slot { color: green }"));
        Assert.Equal("red", Color("note"));
    }

    /// <summary>What decides on the slot of an element decides on what it inherits, without a rule that names a slot.</summary>
    [Fact]
    public void An_Element_That_Changes_Its_Slot_Inherits_From_The_New_One()
    {
        var (page, tree) = Tabs();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(".bar { color: green }"), tree);
        string? Color(string name) => engine.GetComputedStyle(page[name]).GetPropertyValue("color");
        Assert.NotEqual("green", Color("note"));

        page["note"].SetAttribute("title", "x");
        page["note"].SetAttribute("slot", "tab");
        Assert.Equal("green", Color("note"));

        page["fallback"].ParentElement!.SetAttribute("name", "other");
        Assert.NotEqual("green", Color("note"));
    }

    /// <summary>
    /// The scope builder hands the tree on, and registers the sheets again when only that changes. The same goes
    /// for a sheet that also comes with its element.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Scope_Builder_Passes_The_Tree_On(bool withOwner)
    {
        var (page, tree) = Tabs();
        var builder = new CssStyleScopeBuilder(new CssStyleEngine());
        var source = new CssStyleScopeBuilder.StyleSource("::slotted(p) { outline-color: green }", CssOrigin.Author)
        {
            Owner = withOwner ? page.Add(tree, "style") : null,
        };

        Assert.Equal("", page.Green(builder.Sync([source], CssEnvironment.Headless)));
        Assert.Equal("note tab", page.Green(builder.Sync([source with { Tree = tree }], CssEnvironment.Headless)));
        Assert.Equal("", page.Green(builder.Sync([source with { Tree = page.Document }], CssEnvironment.Headless)));
        Assert.Equal("", page.Green(builder.Sync([source], CssEnvironment.Headless)));
    }
}
