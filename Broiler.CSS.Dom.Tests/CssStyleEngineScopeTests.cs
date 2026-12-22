using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <c>@scope</c> in the cascade (CSS Cascade 6 §"scoped-styles"): which elements its rules style, and which of
/// two rules wins. Unless a comment says otherwise, Chromium 159 gives each of these answers.
/// </summary>
public sealed class CssStyleEngineScopeTests
{
    /// <summary>
    /// The ids of the elements that <paramref name="css"/> declares <c>color: red</c> for, in this document:
    /// <code>
    /// &lt;html id="html"&gt;&lt;body id="body"&gt;
    ///   &lt;div id="wrap" class="wrap"&gt;
    ///     &lt;a id="x" class="btn x"&gt;&lt;i id="y" class="y"&gt;&lt;b id="z" class="z"&gt;&lt;/b&gt;&lt;/i&gt;&lt;/a&gt;
    ///   &lt;/div&gt;
    ///   &lt;a id="out" class="btn x"&gt;&lt;/a&gt;
    /// </code>
    /// </summary>
    private static string Styled(string css, string? pseudoElement = null) => Red(NewPage(), EngineWith(css), pseudoElement);

    /// <summary>
    /// The same for the sheet of a <c>&lt;style&gt;</c> in this document, the last child of the element with the id
    /// <paramref name="parent"/>. The rule index answers it and the full scan that it replaced, and that with the
    /// tree of the sheet and without.
    /// </summary>
    private static string StyledFrom(string parent, string css)
    {
        var answers = new[] { (true, true), (true, false), (false, true), (false, false) }.Select(answer =>
        {
            var (useRuleIndex, givesTree) = answer;
            var html = NewPage();
            var style = Add(Find(html, parent), "style", "", "");
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(css), style, givesTree ? html.OwnerDocument : null);
            return Red(html, engine);
        }).ToArray();

        Assert.All(answers, answer => Assert.Equal(answers[0], answer));
        return answers[0];
    }

    private static DomElement NewPage()
    {
        var html = NewRoot();
        var body = Add(html, "body", "body", "");
        var wrap = Add(body, "div", "wrap", "wrap");
        var y = Add(Add(wrap, "a", "x", "btn x"), "i", "y", "y");
        Add(y, "b", "z", "z");
        Add(body, "a", "out", "btn x");
        return html;
    }

    private static string Red(DomElement html, CssStyleEngine engine, string? pseudoElement = null) =>
        string.Join(' ', html.Descendants().OfType<DomElement>().Prepend(html)
            .Where(element => element.LocalName != "style" &&
                engine.GetCascadedDeclaredValues(element, pseudoElement).GetValueOrDefault("color") == "red")
            .Select(static element => element.Id));

    private static DomElement Find(DomElement html, string id) =>
        html.Descendants().OfType<DomElement>().Prepend(html).Single(element => element.Id == id);

    /// <summary>
    /// What <paramref name="css"/> computes <paramref name="property"/> to for the innermost of five elements,
    /// each in the one before: <c>div#a1.a</c>, <c>div#b1.b</c>, <c>div#a2.a</c>, <c>div#b2.b</c>, <c>div#c.c</c>.
    /// </summary>
    private static string? OfInnermost(string css, string property = "color") =>
        EngineWith(css).GetComputedStyle(NewInnermost()).GetPropertyValue(property);

    private static DomElement NewInnermost()
    {
        var element = Add(NewRoot(), "body", "body", "");
        foreach (var id in new[] { "a1", "b1", "a2", "b2", "c" })
            element = Add(element, "div", id, id[..1]);

        return element;
    }

    private static DomElement NewRoot()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        html.Id = "html";
        document.AppendChild(html);
        return html;
    }

    private static DomElement Add(DomElement parent, string name, string id, string classes)
    {
        var element = parent.OwnerDocument.CreateElement(name);
        element.Id = id;
        element.ClassName = classes;
        parent.AppendChild(element);
        return element;
    }

    private static CssStyleEngine EngineWith(string css, ICssSelectorStateProvider? stateProvider = null)
    {
        var engine = new CssStyleEngine(stateProvider);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return engine;
    }

    // The cascade skipped the rules of every @scope. The last one is how daisyUI joins buttons.
    [Theory]
    [InlineData("@scope (.x) { color: red }", "x out")]
    [InlineData("@scope (.wrap) { .btn { color: red } }", "x")]
    [InlineData(".wrap { @scope (.x) { color: red } }", "x")]
    [InlineData(".wrap{@scope(&){& :where(:scope>:first-child){color:red}}}", "x")]
    public void The_Rules_Of_A_Scope_Apply(string css, string styled) => Assert.Equal(styled, Styled(css));

    // A selector is relative to the scoping root, unless it says where that is. What it matches is in the scope
    // either way, but only then may the rest of it be outside.
    [Theory]
    [InlineData(":scope { color: red }", "x out")]
    [InlineData("& { color: red }", "x out")]
    [InlineData(".x { color: red }", "")]
    [InlineData("* { color: red }", "y z")]
    [InlineData(".y, :scope { color: red }", "x y out")]
    [InlineData("> * { color: red }", "y")]
    [InlineData("> .z, > :scope { color: red }", "")]
    [InlineData(".y > .z { color: red }", "z")]
    [InlineData(":scope > .z, & > .y { color: red }", "y")]
    [InlineData(".wrap .y { color: red }", "")]
    [InlineData(".wrap :scope .y { color: red }", "y")]
    [InlineData(".wrap & { color: red }", "x")]
    [InlineData(".wrap .y:not(:scope) { color: red }", "y")]
    [InlineData(".wrap [id]:not([title=':scope']) { color: red }", "")]
    [InlineData("+ .x, :scope ~ .x, body:has(:scope) { color: red }", "")]
    [InlineData("@media all { > .y, .wrap :scope > .z { color: red } }", "y")]
    // :scope is the root in an argument too.
    [InlineData(".wrap:has(:scope) .y { color: red }", "y")]
    [InlineData(".wrap:has(> :scope > .y) .z { color: red }", "z")]
    [InlineData(":is(:scope > .y, .wrap) .z { color: red }", "z")]
    [InlineData(".y:not(:scope > *) { color: red }", "")]
    [InlineData(":nth-child(1 of :scope) { color: red }", "x out")]
    public void A_Scoped_Rule_Is_Relative_To_The_Scoping_Root(string rules, string styled) =>
        Assert.Equal(styled, Styled($"@scope (.x) {{ {rules} }}"));

    [Theory]
    [InlineData("::before { color: red }", "y z")]
    [InlineData(":scope::before, .x:before { color: red }", "x out")]
    [InlineData("&:before { color: red }", "x out")]
    [InlineData("> .y::before, .wrap .z::before { color: red }", "y")]
    [InlineData(":scope, .y, .z::after { color: red }", "")]
    public void A_Scoped_Rule_Can_Be_For_A_Pseudo_Element(string rules, string styled) =>
        Assert.Equal(styled, Styled($"@scope (.x) {{ {rules} }}", "::before"));

    // The limit is no longer in the scope. Its selector is relative like those of the rules.
    [Theory]
    [InlineData("@scope (.wrap) to (.y) { :scope, * { color: red } }", "wrap x")]
    [InlineData("@scope (.wrap) to (.y > *) { :scope, * { color: red } }", "wrap x y")]
    [InlineData("@scope (.wrap) to (> .y) { :scope, * { color: red } }", "wrap x y z")]
    [InlineData("@scope (.x) to (> .y) { :scope, * { color: red } }", "x out")]
    [InlineData("@scope (.x) to (.nope, .z) { :scope, * { color: red } }", "x y out")]
    [InlineData("@scope (.x) to (.wrap .z) { :scope, * { color: red } }", "x y z out")]
    [InlineData("@scope (.x) to (.wrap :scope .z) { :scope, * { color: red } }", "x y out")]
    [InlineData("@scope (.x) to (:not(:scope)) { :scope, * { color: red } }", "x out")]
    // `&` is the scoping root there, and not what the style rule is for.
    [InlineData(".wrap { @scope (.x) to (& > .y) { :scope, * { color: red } } }", "x")]
    [InlineData(".wrap { @scope (.x) to (& > .x) { :scope, * { color: red } } }", "x y z")]
    // A root that is its own limit has nothing in its scope. `.x` alone is something below the root.
    [InlineData("@scope (.x) to (:scope) { :scope, * { color: red } }", "")]
    [InlineData("@scope (.x) to (.x) { :scope, * { color: red } }", "x y z out")]
    public void A_Scope_Ends_At_Its_Limits(string css, string styled) => Assert.Equal(styled, Styled(css));

    // Each .a is the root of a scope of its own. It takes one of them that reaches the element.
    [Theory]
    [InlineData("@scope (.a) to (:scope > .b) { .c { color: green } }", false)]
    [InlineData("@scope (.a) to (#a2 > .b) { .c { color: green } }", true)]
    [InlineData("@scope (.a) to (.a) { .c { color: green } }", true)]
    [InlineData("@scope (.a) to (.b .b) { .c { color: green } }", true)]
    [InlineData("@scope (.a) to (.b) { .c { color: green } }", false)]
    public void Every_Root_Has_Its_Own_Limits(string css, bool applies) =>
        Assert.Equal(applies, OfInnermost(css) == "green");

    // The root of an inner scope is in the outer one, whose root is the :scope of its <scope-start>, and what is
    // beyond the limit of the outer one is in neither.
    [Theory]
    [InlineData("@scope (.wrap) { @scope (.y) { color: red } }", "y")]
    [InlineData("@scope (.y) { @scope (.wrap) { :scope, * { color: red } } }", "")]
    [InlineData("@scope (.wrap) { @scope (> .x, > .y) { color: red } }", "x")]
    [InlineData("@scope (.x) { @scope (.x) { color: red } }", "")]
    [InlineData("@scope (.x) { @scope (&) { color: red } }", "x out")]
    [InlineData("@scope (.x) { @scope (:scope) { > .y { color: red } } }", "y")]
    [InlineData("@scope (.x) { @scope (.wrap .y) { color: red } }", "")]
    [InlineData("@scope (.x) { @scope (.wrap :scope .y) { color: red } }", "y")]
    [InlineData("@scope (.x) { @scope (.wrap:has(:scope)) { :scope, * { color: red } } }", "")]
    [InlineData("@scope (.wrap) { @scope (.x) to (:scope > .y) { :scope, * { color: red } } }", "x")]
    [InlineData("@scope (.wrap) to (.z) { @scope (.y) { :scope, * { color: red } } }", "y")]
    [InlineData("@scope (.wrap) to (.y) { @scope (.y) { color: red } }", "")]
    [InlineData("@scope (.wrap) { @media all { @scope (.x) { @scope (.z) { color: red } } } }", "z")]
    public void A_Scope_In_Another_Is_Within_It(string css, string styled) => Assert.Equal(styled, Styled(css));

    [Theory]
    [InlineData(".wrap { @scope (> .y) { color: red } }", "")]
    [InlineData(".x { @scope (.wrap &) { color: red } }", "x")]
    [InlineData(".wrap, #out { @scope (&, .y) { color: red } }", "wrap y out")]
    [InlineData(".x { &#out { @media all { @scope (&) { color: red } } } }", "out")]
    [InlineData(".x::before { @scope (&) { color: red } }", "")]
    public void A_Scope_In_A_Style_Rule_Starts_From_What_That_Matches(string css, string styled) =>
        Assert.Equal(styled, Styled(css));

    // That goes for a style rule in another @scope too (CSS Nesting 1 §"nesting-at-scope"). Here Chromium 159
    // differs. It takes no notice of a style rule between two scopes, and styles #wrap, nothing, #y and #x.
    [Theory]
    [InlineData("@scope (.wrap) { .x { @scope (&) { color: red } } }", "x")]
    [InlineData("@scope (.wrap) { .x { @scope (> .y) { color: red } } }", "y")]
    [InlineData("@scope (.wrap) { .nope { @scope (.y) { color: red } } }", "")]
    [InlineData("@scope (.x) { .y { @scope (.wrap &) { color: red } } }", "y")]
    public void A_Scope_In_A_Style_Rule_In_A_Scope_Does_As_Well(string css, string styled) =>
        Assert.Equal(styled, Styled(css));

    // What is nested in a scoped rule refers to what that matches, with the scoping root it is relative to.
    [Theory]
    [InlineData(".y { .z { color: red } }", "z")]
    [InlineData(".wrap { .y { color: red } }", "")]
    [InlineData(".y { .wrap & { color: red } }", "y")]
    [InlineData(".y { :not(&) { color: red } }", "x z out")]
    [InlineData(".wrap { :scope, .y:not(:scope) { color: red } }", "")]
    [InlineData(".wrap:not(:scope) { :scope { color: red } }", "x")]
    [InlineData("> .y, .q { .z { color: red } }", "z")]
    [InlineData(".wrap, :scope > .q { .y { color: red } }", "")]
    [InlineData(".y { @media all { color: red } }", "y")]
    public void A_Rule_Nested_In_A_Scoped_One_Is_Scoped(string rules, string styled) =>
        Assert.Equal(styled, Styled($"@scope (.x) {{ {rules} }}"));

    // One bad selector, or anything the grammar does not have, and a browser drops the whole rule.
    [Theory]
    [InlineData("()")]
    [InlineData(".x")]
    [InlineData("(.x) .y")]
    [InlineData("(.x) to(.z)")]
    [InlineData("(.x) to ()")]
    [InlineData("(> .x)")]
    [InlineData("(.x::before)")]
    [InlineData("(.y, .x:after)")]
    [InlineData("(.x, :bogus)")]
    [InlineData("(.x,)")]
    [InlineData("(.x:not(.y,))")]
    [InlineData("(.x) to (.z::before)")]
    [InlineData("(.x) to (.z, :not(:bogus))")]
    public void A_Scope_With_A_Bad_Prelude_Styles_Nothing(string prelude) =>
        Assert.Equal("out", Styled($"@scope {prelude} {{ color: red; * {{ color: red }} }} #out {{ color: red }}"));

    // A list that forgives what is not valid does so here, and a selector in a string is none.
    [Theory]
    [InlineData("(:is(.x, :bogus, ::before))", "x out")]
    [InlineData("(.x:not([title='::before']))", "x out")]
    public void What_Is_Fine_In_A_Selector_Is_Fine_In_A_Prelude(string prelude, string styled) =>
        Assert.Equal(styled, Styled($"@scope {prelude} {{ color: red }}"));

    // Without a <scope-start> the root is the parent of the <style> or <link> that the sheet comes from.
    [Theory]
    [InlineData("wrap", "@scope { .btn { color: red } }", "x")]
    [InlineData("wrap", "@scope { :scope, .y { color: red } }", "wrap y")]
    [InlineData("wrap", "@scope { color: red; & > .btn { color: red } }", "wrap x")]
    [InlineData("body", "@scope { > a { color: red } }", "out")]
    [InlineData("html", "@scope { :scope, .z { color: red } }", "html z")]
    [InlineData("x", "@scope { * { color: red } }", "y z")]
    [InlineData("x", "@scope { .wrap .y, .wrap :scope .z { color: red } }", "z")]
    [InlineData("out", "@scope { :scope, * { color: red } }", "out")]
    [InlineData("x", "@scope to (.z) { :scope, * { color: red } }", "x y")]
    [InlineData("x", "@scope to (> .y) { :scope, * { color: red } }", "x")]
    [InlineData("x", "@scope to (:scope) { :scope, * { color: red } }", "")]
    [InlineData("x", "@layer l { @media all { @supports (color: red) { @scope { .y { color: red } } } } }", "y")]
    [InlineData(
        "x", ".wrap { container-type: inline-size; width: 300px } @container (min-width: 200px) { @scope { .y { color: red } } }", "y")]
    // Which elements a style rule around it is for makes no difference.
    [InlineData("wrap", ".x { @scope { :scope, .y { color: red } } }", "wrap y")]
    [InlineData("x", ".nope { @scope { &, .y { color: red } } }", "x y")]
    public void Without_A_Start_The_Root_Is_The_Parent_Of_The_Style(string parent, string css, string styled) =>
        Assert.Equal(styled, StyledFrom(parent, css));

    [Theory]
    [InlineData("x", "@scope (.wrap) { @scope { :scope, * { color: red } } }", "x y z")]
    [InlineData("x", "@scope (.x) { @scope { :scope, * { color: red } } }", "x y z")]
    [InlineData("wrap", "@scope (.x) { @scope { :scope, * { color: red } } }", "")]
    [InlineData("x", "@scope (.wrap) to (.x) { @scope { :scope, * { color: red } } }", "")]
    [InlineData("x", "@scope (.wrap) to (.z) { @scope { :scope, * { color: red } } }", "x y")]
    [InlineData("x", "@scope to (.z) { @scope { :scope, * { color: red } } }", "x y")]
    [InlineData("wrap", "@scope { @scope (.x) { :scope, * { color: red } } }", "x y z")]
    [InlineData("wrap", "@scope { @scope (> .x, > .y) { :scope { color: red } } }", "x")]
    [InlineData("x", "@scope { @scope (.wrap) { :scope, * { color: red } } }", "")]
    public void And_Has_To_Be_In_The_Scope_Around(string parent, string css, string styled) =>
        Assert.Equal(styled, StyledFrom(parent, css));

    // It is looked up when a style is asked for. The sheet stays the same, and so does the rule index.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_Scope_Moves_With_The_Style(bool useRuleIndex)
    {
        var html = NewPage();
        var style = Add(Find(html, "wrap"), "style", "", "");
        var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("@scope { :scope, .z { color: red } }"), style, html.OwnerDocument);
        Assert.Equal("wrap z", Red(html, engine));

        Find(html, "out").AppendChild(style);
        Assert.Equal("out", Red(html, engine));

        Find(html, "y").AppendChild(style);
        Assert.Equal("y z", Red(html, engine));

        Find(html, "y").RemoveChild(style);
        Assert.Equal("", Red(html, engine));
    }

    [Theory]
    [InlineData("b2", "a1", "@scope { .c { color: green } }", "@scope { .c { color: red } }")]
    [InlineData("a1", "b2", "@scope { .c { color: red } }", "@scope { .c { color: green } }")]
    [InlineData("a1", "b2", "@scope { .c { color: green } }", ".c { color: red }")]
    [InlineData("c", "b2", "@scope { color: red }", "@scope { .c { color: green } }")]
    [InlineData("a1", "b2", "@scope { div.c { color: green } }", "@scope { .c { color: red } }")]
    [InlineData("b2", "b2", "@scope { .c { color: red } }", "@scope { .c { color: green } }")]
    public void Its_Distance_Counts_As_That_Of_Any_Other(string first, string second, string firstCss, string secondCss)
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            var innermost = NewInnermost();
            var html = innermost.OwnerDocument.DocumentElement!;
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            foreach (var (parent, css) in new[] { (first, firstCss), (second, secondCss) })
                engine.AddStyleSheet(new CssParser().ParseStyleSheet(css), Add(Find(html, parent), "style", "", ""), html.OwnerDocument);

            Assert.Equal("green", engine.GetComputedStyle(innermost).GetPropertyValue("color"));
        }
    }

    // A sheet that came without its <style> or <link> has no such root. Nor has a constructed one of a document
    // in Chromium.
    [Theory]
    [InlineData("@scope { :scope, * { color: red } }")]
    [InlineData("@scope to (.y) { color: red; * { color: red } }")]
    [InlineData("@scope (.wrap) { @scope { :scope, * { color: red } } }")]
    public void Without_A_Start_And_Its_Style_It_Styles_Nothing(string css) => Assert.Equal("", Styled(css));

    // Outside of an @scope :scope is the root element, also for the prelude of one.
    [Theory]
    [InlineData(":scope { color: red }", "html")]
    [InlineData(":where(:scope) > body, :not(:scope):has(> #x) { color: red }", "body wrap")]
    [InlineData("@scope (:scope > body > .x) { color: red }", "out")]
    [InlineData("@scope (&) { > body { color: red } }", "body")]
    [InlineData("@scope (html) { :scope, > body { color: red } }", "html body")]
    [InlineData(".x { @scope (:scope &) { color: red } }", "x out")]
    [InlineData(".x { @scope (:scope) { color: red } }", "")]
    public void Outside_Of_A_Scope_The_Scoping_Root_Is_The_Root_Element(string css, string styled) =>
        Assert.Equal(styled, Styled(css));

    // So is `&` where there is no style rule either. Every element used to match it.
    [Theory]
    [InlineData("& { color: red }", "html")]
    [InlineData("& > body, .x:not(&), .y & { color: red }", "body x out")]
    [InlineData("@media all { & { color: red } } @layer l { @supports (color: red) { & > body { color: red } } }", "html body")]
    [InlineData("& { > body { color: red } &:not(.x) { color: red } .wrap & { color: red } }", "html body")]
    [InlineData("&:has(> #wrap), :is(&, #wrap) > .x { color: red }", "x")]
    [InlineData("&html, &-x, &* { color: red }", "")]
    // It has no weight.
    [InlineData(":where(html) { color: blue } & { color: red }", "html")]
    [InlineData("& { color: red } :where(html) { color: blue }", "")]
    [InlineData("html { color: blue } & { color: red }", "")]
    public void Outside_Of_A_Style_Rule_The_Nesting_Selector_Is_The_Root_Element(string css, string styled) =>
        Assert.Equal(styled, Styled(css));

    // Conditional groups and layers work in an @scope, and it in them.
    [Theory]
    [InlineData("@scope (.x) { @media print { .y { color: red } } @media all { .z { color: red } } }", "z")]
    [InlineData("@media print { @scope (.x) { color: red } } @media all { @scope (.y) { color: red } }", "y")]
    [InlineData("@scope (.x) { @supports (nonsense: 1) { .y { color: red } } @supports (color: red) { .z { color: red } } }", "z")]
    [InlineData(
        ".wrap { container-type: inline-size; width: 300px } @scope (.x) { " +
        "@container (min-width: 400px) { .y { color: red } } @container (min-width: 200px) { .z { color: red } } }", "z")]
    [InlineData("@layer l { @scope (.x) { color: red } } @scope (.y) { @layer l { :scope { color: red } } }", "x y out")]
    public void Groups_And_Scopes_Can_Be_In_Each_Other(string css, string styled) => Assert.Equal(styled, Styled(css));

    // Between rules of equal specificity the one whose scoping root is nearer to the element wins, wherever it is
    // in the sheet, and any scoping root is nearer than none.
    [Theory]
    [InlineData("@scope (.b) { .c { color: green } } @scope (.a) { .c { color: red } }")]
    [InlineData("@scope (.a) { .c { color: red } } @scope (.b) { .c { color: green } }")]
    [InlineData("@scope (#a1) { .c { color: red } } @scope (.b) { .c { color: green } } @scope (.a) { .c { color: red } }")]
    [InlineData("@scope (.a) { .c { color: green } } .c { color: red }")]
    [InlineData("@scope (.c) { color: green } @scope (.b) { :where(.c) { color: red } } * { color: red }")]
    // Specificity comes first, and the order of appearance last.
    [InlineData("@scope (.b) { .c { color: red } } @scope (.a) { div.c { color: green } }")]
    [InlineData("@scope (.b) { :where(.c) { color: red } } .c { color: green }")]
    [InlineData("@scope (.b) { .c { color: red } } @scope (.b) { .c { color: green } }")]
    [InlineData("@scope (.c) { color: red; :scope { color: green } color: red }")]
    // Importance and layers come before both. Among important declarations the nearest still wins.
    [InlineData("@scope (.b) { .c { color: green !important } } @scope (.a) { .c { color: red !important } }")]
    [InlineData("@scope (.b) { .c { color: red } } @scope (.a) { .c { color: green !important } }")]
    [InlineData("@layer l, m; @scope (.b) { @layer l { .c { color: red } } } @layer m { .c { color: green } }")]
    // Only the innermost @scope counts.
    [InlineData("@scope (.b) { .c { color: green } } @scope (.b) { @scope (.a) { .c { color: red } } }")]
    [InlineData("@scope (.a) { @scope (.b) { .c { color: green } } } @scope (.a) { .c { color: red } }")]
    // It is the nearest root that the selector matches with: #b1 for the first of these, and #a2 for the second.
    [InlineData("@scope (.b) { .a .c { color: red } } @scope (.a) { .b .c { color: green } }")]
    [InlineData("@scope (.b) to (:scope > .c) { .c { color: red } } @scope (.a) { .c { color: green } }")]
    // In a list the heaviest selector counts, and the nearer of two that weigh the same.
    [InlineData("@scope (.b) { .c.c { color: red } } @scope (.a) { .c, .b .b .c { color: green } }")]
    [InlineData("@scope (.a) { .a .c, .b .c { color: green } } @scope (#a1) { .b .c { color: red } }")]
    public void The_Nearer_Scoping_Root_Wins(string css) => Assert.Equal("green", OfInnermost(css));

    [Theory]
    [InlineData("@scope (.b) { .c { margin: 1px } } @scope (.a) { .c { margin-left: 2px } }", "margin-left", "1px")]
    [InlineData("@scope (.b) { .c { margin-left: 1px } } @scope (.a) { .c { margin: 2px } }", "margin-left", "1px")]
    [InlineData("@scope (.b) { .c { --x: 1px } } @scope (.a) { .c { --x: 2px; width: var(--x) } }", "width", "1px")]
    public void Proximity_Counts_For_Shorthands_And_Custom_Properties(string css, string property, string expected) =>
        Assert.Equal(expected, OfInnermost(css, property));

    // What is defined by a name in an @scope is for the whole document (CSS Cascade 6 §"scope-scope").
    [Fact]
    public void A_Property_Registered_In_A_Scope_Is_Registered_Everywhere() =>
        Assert.Equal("5px", OfInnermost(
            "@scope (.nope) { @property --x { syntax: '<length>'; inherits: false; initial-value: 5px } } .c { width: var(--x) }", "width"));

    // The visited style of a link is a cascade of its own, in which it is a scoping root for :visited.
    [Fact]
    public void A_Visited_Link_Can_Be_A_Scoping_Root()
    {
        var link = Add(Add(NewRoot(), "body", "body", ""), "a", "a", "");
        link.SetAttribute("href", "#");
        const string css = "@scope (:link) { color: blue } @scope (:visited) { color: purple }";

        Assert.Equal("purple", EngineWith(css, new EveryLinkVisited()).GetCascadedStyle(link)["color"]);
        Assert.Equal("blue", EngineWith(css).GetCascadedStyle(link)["color"]);
    }

    private sealed class EveryLinkVisited : ICssSelectorStateProvider
    {
        public CssElementState GetElementState(DomElement element) => CssElementState.Visited;
    }
}
