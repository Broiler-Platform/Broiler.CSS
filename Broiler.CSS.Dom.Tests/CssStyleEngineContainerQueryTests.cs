using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <c>@container</c> size-query evaluation in the cascade (css-conditional-5): a query container is
/// resolved by walking ancestors to the nearest size container with every axis the query needs, sized
/// from its declared width/height or inline-size/block-size, and the size condition gates whether the
/// rule's declarations apply. Unresolvable containers/sizes and unsupported features fall through to
/// "not applied", matching the prior behaviour of ignoring the rule.
/// </summary>
public sealed class CssStyleEngineContainerQueryTests
{
    // container(container-type,width[,height]) > target; returns the engine + the target element.
    private static (CssStyleEngine Engine, DomElement Target) BuildScoped(
        string css, string containerType, string containerInlineStyle)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var container = document.CreateElement("div");
        container.SetAttribute("style", $"container-type: {containerType}; {containerInlineStyle}");
        var target = document.CreateElement("div");
        document.AppendChild(html);
        html.AppendChild(container);
        container.AppendChild(target);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, target);
    }

    private static string ColorOf(CssStyleEngine engine, DomElement element) =>
        engine.GetComputedStyle(element).GetPropertyValue("color");

    [Fact]
    public void Matching_Min_Width_Applies_The_Rule()
    {
        var (engine, target) = BuildScoped(
            "@container (min-width: 50px) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "width: 100px;");

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    [Fact]
    public void Non_Matching_Min_Width_Does_Not_Apply()
    {
        var (engine, target) = BuildScoped(
            "div { color: rgb(9, 9, 9); } @container (min-width: 200px) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "width: 100px;");

        // The query fails (100px < 200px), so the outer rule wins.
        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    [Fact]
    public void Range_Syntax_Is_Evaluated()
    {
        var (engine, target) = BuildScoped(
            "@container (width > 1px) { div { color: rgb(1, 2, 3); } }",
            "size", "width: 100px; height: 100px;");

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    // A size feature is written in the media queries' range syntax, for a container 100px wide.
    [Theory]
    [InlineData("width > 99px", true)]
    [InlineData("width > 100px", false)]
    [InlineData("width >= 100px", true)]
    [InlineData("width = 100px", true)]
    [InlineData("width < 100px", false)]
    [InlineData("WIDTH <= 100PX", true)]
    [InlineData("inline-size > 99px", true)]
    [InlineData("99px < width", true)]
    [InlineData("99px > width", false)]
    [InlineData("-5px < width", true)]
    [InlineData("width > calc(50px + 1px)", true)]
    [InlineData("width > calc(min(50px, 200px))", true)]
    [InlineData("50px < width < 150px", true)]
    [InlineData("150px >= width >= 100px", true)]
    [InlineData("100px < width < 150px", false)]
    [InlineData("-5px < width < 150px", true)]
    // Malformed: a two-sided range points one way and has no equality, and there is no prefixed
    // name. The first four were evaluated all the same, and applied.
    [InlineData("50px < width > 50px", false)]
    [InlineData("150px > width < 150px", false)]
    [InlineData("100px = width = 100px", false)]
    [InlineData("50px < width = 100px", false)]
    [InlineData("min-width > 5px", false)]
    [InlineData("width == 100px", false)]
    [InlineData("width >", false)]
    [InlineData("50px < 100px", false)]
    // Not a size this can compare with.
    [InlineData("width > 50%", false)]
    [InlineData("width > min(0, 200px)", false)] // 0 is a number inside a function, and no length
    [InlineData("width > height", false)]
    [InlineData("height > 1px", false)]
    [InlineData("aspect-ratio > 1/2", false)]
    public void Range_Syntax_Follows_The_Media_Query_Grammar(string feature, bool applies)
    {
        var (engine, target) = BuildScoped(
            $"div {{ color: rgb(9, 9, 9); }} @container ({feature}) {{ div {{ color: rgb(1, 2, 3); }} }}",
            "inline-size", "width: 100px;");

        Assert.Equal(applies ? "rgb(1, 2, 3)" : "rgb(9, 9, 9)", ColorOf(engine, target));
    }

    [Fact]
    public void Max_Width_Colon_Form_Is_Evaluated()
    {
        var (engine, target) = BuildScoped(
            "@container (max-width: 200px) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "width: 100px;");

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    [Fact]
    public void Named_Container_Only_Matches_Its_Name()
    {
        var (engine, target) = BuildScoped(
            "div { color: rgb(9, 9, 9); } @container other (min-width: 1px) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "container-name: main; width: 100px;");

        // The container is named "main"; a query for "other" finds no matching container → not applied.
        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    [Fact]
    public void Height_Query_Against_Inline_Size_Container_Does_Not_Apply()
    {
        var (engine, target) = BuildScoped(
            "div { color: rgb(9, 9, 9); } @container (min-height: 1px) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "width: 100px; height: 100px;");

        // inline-size establishes no block-axis containment, so there is no height to ask for → unknown.
        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    [Fact]
    public void Auto_Width_Container_Is_Unresolved_And_Does_Not_Apply()
    {
        var (engine, target) = BuildScoped(
            "div { color: rgb(9, 9, 9); } @container (min-width: 1px) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "width: auto;");

        // An auto width needs layout to resolve, so the query is conservatively false.
        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    [Fact]
    public void Backdrop_Pseudo_Display_None_Via_Container_On_The_Element_Itself()
    {
        // A pseudo-element's query container search includes its originating element, so a dialog that
        // is its own size container can switch its ::backdrop off (WPT dialog-backdrop-remove).
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var dialog = document.CreateElement("dialog");
        dialog.SetAttribute("style", "container-type: size; width: 100px; height: 100px;");
        document.AppendChild(html);
        html.AppendChild(dialog);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "dialog::backdrop { display: block; } @container (width > 1px) { dialog::backdrop { display: none; } }"));

        var backdrop = engine.GetCascadedDeclaredValues(dialog, "::backdrop");
        Assert.Equal("none", backdrop.GetValueOrDefault("display"));
    }

    // ──────────── style() queries (WPT issue #1491, problem 6) ────────────
    // css-contain-3 makes EVERY element a style container — no container-type needed — so these
    // build a plain ancestor rather than a sized one, or several, the outermost first.

    private static (CssStyleEngine Engine, DomElement Target) BuildStyleScoped(
        string css, params string[] containerInlineStyles)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("html");
        document.AppendChild(parent);
        foreach (var containerInlineStyle in containerInlineStyles)
        {
            var container = document.CreateElement("div");
            container.SetAttribute("style", containerInlineStyle);
            parent.AppendChild(container);
            parent = container;
        }

        var target = document.CreateElement("div");
        parent.AppendChild(target);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, target);
    }

    [Fact]
    public void Style_Query_Matches_A_Custom_Property()
    {
        var (engine, target) = BuildStyleScoped(
            "@container style(--flag: on) { div { color: rgb(1, 2, 3); } }",
            "--flag: on;");

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    [Fact]
    public void Style_Query_Does_Not_Match_A_Different_Value()
    {
        var (engine, target) = BuildStyleScoped(
            "div { color: rgb(9, 9, 9); } @container style(--flag: on) { div { color: rgb(1, 2, 3); } }",
            "--flag: off;");

        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    [Fact]
    public void Style_Query_Does_Not_Match_A_Missing_Property()
    {
        var (engine, target) = BuildStyleScoped(
            "div { color: rgb(9, 9, 9); } @container style(--flag: on) { div { color: rgb(1, 2, 3); } }",
            "color: rgb(9, 9, 9);");

        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // The case from the issue: a <color> property set to contrast-color(#000) computes to white,
    // so `style(--contrast-color: white)` matches even though the tokens differ.
    [Fact]
    public void Style_Query_Matches_A_Resolved_Contrast_Color()
    {
        var (engine, target) = BuildStyleScoped(
            "@container style(--contrast-color: white) { div { color: rgb(1, 2, 3); } }",
            "--contrast-color: contrast-color(#000);");

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    // contrast-color(#fff) is BLACK, so the same query must not match — the discriminating half
    // of the pair, without which "matches" could just mean "always true".
    [Fact]
    public void Style_Query_Does_Not_Match_The_Opposite_Contrast_Color()
    {
        var (engine, target) = BuildStyleScoped(
            "div { color: rgb(9, 9, 9); } @container style(--contrast-color: white) { div { color: rgb(1, 2, 3); } }",
            "--contrast-color: contrast-color(#fff);");

        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // A <color> property compares as a colour, not as a token stream.
    [Fact]
    public void Style_Query_Compares_Colors_Not_Spelling()
    {
        var (engine, target) = BuildStyleScoped(
            "@container style(--tint: rgb(255, 255, 255)) { div { color: rgb(1, 2, 3); } }",
            "--tint: white;");

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    // `style` is a function, not a container name: reading it as one sent the lookup hunting for
    // container-name: style, found nothing, and made every style query false.
    [Fact]
    public void Style_Is_Not_Mistaken_For_A_Container_Name()
    {
        var (engine, target) = BuildStyleScoped(
            "@container style(--flag: on) { div { color: rgb(1, 2, 3); } }",
            "--flag: on; container-name: something-else;");

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    [Fact]
    public void Style_Query_Honours_A_Container_Name()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var named = document.CreateElement("div");
        named.SetAttribute("style", "container-name: card; --flag: on;");
        var middle = document.CreateElement("div");
        middle.SetAttribute("style", "--flag: off;");
        var target = document.CreateElement("div");
        document.AppendChild(html);
        html.AppendChild(named);
        named.AppendChild(middle);
        middle.AppendChild(target);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "@container card style(--flag: on) { div { color: rgb(1, 2, 3); } }"));

        // The named container's --flag wins over the nearer unnamed ancestor's.
        Assert.Equal("rgb(1, 2, 3)", engine.GetComputedStyle(target).GetPropertyValue("color"));
    }

    // Custom properties inherit, so a style query resolves through the ancestor chain.
    [Fact]
    public void Style_Query_Sees_An_Inherited_Custom_Property()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        html.SetAttribute("style", "--flag: on;");
        var container = document.CreateElement("div");
        var target = document.CreateElement("div");
        document.AppendChild(html);
        html.AppendChild(container);
        container.AppendChild(target);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "@container style(--flag: on) { div { color: rgb(1, 2, 3); } }"));

        Assert.Equal("rgb(1, 2, 3)", engine.GetComputedStyle(target).GetPropertyValue("color"));
    }

    // The query compares the value the property has on the container. It compared the text it is declared
    // with there, so that `--flag: inherit` matched nothing. The outcomes are Chromium's.
    [Theory]
    [InlineData("", "--flag: inherit;", true)]
    [InlineData("", "--flag: unset;", true)]
    [InlineData("", "--flag: initial;", false)]
    [InlineData("", "--other: on; --flag: var(--other);", true)]
    [InlineData("", "--flag: var(--none, on);", true)]
    [InlineData("", "--flag: var(--none);", false)]
    [InlineData("@property --flag { syntax: \"*\"; inherits: false; }", "color: red;", false)]
    [InlineData("@property --flag { syntax: \"*\"; inherits: false; }", "--flag: inherit;", true)]
    public void Style_Query_Compares_The_Resolved_Value(string registration, string containerInlineStyle, bool matches)
    {
        var (engine, target) = BuildStyleScoped(
            registration + "html { --flag: on; } @container style(--flag: on) { div div { color: rgb(1, 2, 3); } }",
            containerInlineStyle + "color: rgb(9, 9, 9);");

        Assert.Equal(matches ? "rgb(1, 2, 3)" : "rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // A style query on a non-custom property is not supported; it must fall through to
    // "not applied" rather than guess.
    [Fact]
    public void Style_Query_On_A_Standard_Property_Does_Not_Apply()
    {
        var (engine, target) = BuildStyleScoped(
            "div { color: rgb(9, 9, 9); } @container style(display: block) { div { color: rgb(1, 2, 3); } }",
            "display: block;");

        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // ──────── parentheses that are not nesting (WPT issue #1497, problem 1) ────────
    // Every '(' used to be read as a nested condition, so a value function or an unsupported query
    // function re-tokenized to the identical single token at every level. That recursion had no
    // base case, and a .NET stack overflow cannot be caught: it killed the WPT worker outright,
    // which is why one bug gated 68 tests. These cases must terminate — reaching the assertion at
    // all is the substance of the guard.

    [Fact]
    public void Value_Function_In_A_Range_Feature_Does_Not_Recurse()
    {
        var (engine, target) = BuildScoped(
            "div { color: rgb(9, 9, 9); } " +
            "@container (width = calc(100px + 10rem)) { div { color: rgb(1, 2, 3); } }",
            "size", "width: 200px; height: 50px;");

        // calc() arithmetic is not resolved without layout, so the bound is unknown → query false.
        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    [Fact]
    public void Value_Function_In_A_Colon_Feature_Does_Not_Recurse()
    {
        var (engine, target) = BuildScoped(
            "div { color: rgb(9, 9, 9); } " +
            "@container (width: calc(1em + 80px)) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "width: 100px;");

        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // anchored()/scroll-state() are <general-enclosed>: unsupported, so unknown — never nesting.
    [Theory]
    [InlineData("anchored(fallback: --foo)")]
    [InlineData("anchored(fallback: flip-block flip-inline)")]
    [InlineData("scroll-state(scrollable: block-end)")]
    [InlineData("scroll-state((stuck: top) or (snapped: block))")]
    public void Unsupported_Query_Function_Does_Not_Apply(string query)
    {
        var (engine, target) = BuildScoped(
            $"div {{ color: rgb(9, 9, 9); }} @container {query} {{ div {{ color: rgb(1, 2, 3); }} }}",
            "size", "width: 100px; height: 100px;");

        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // A '(' that never closes is malformed, not nesting; it must degrade to "not applied".
    [Fact]
    public void Unbalanced_Prelude_Does_Not_Apply()
    {
        var (engine, target) = BuildScoped(
            "div { color: rgb(9, 9, 9); } @container ((min-width: 1px) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "width: 100px;");

        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // ──────── genuine nesting still recurses ────────

    [Theory]
    [InlineData("((min-width: 50px) and (max-width: 150px))", true)]
    [InlineData("((min-width: 50px) and (max-width: 80px))", false)]
    [InlineData("((min-width: 500px) or (max-width: 150px))", true)]
    [InlineData("((min-width: 500px) or (min-width: 400px))", false)]
    [InlineData("(not (min-width: 500px))", true)]
    [InlineData("(not (min-width: 50px))", false)]
    [InlineData("((min-width: 50px))", true)]
    [InlineData("(((((min-width: 50px)))))", true)]
    public void Nested_Conditions_Still_Evaluate(string query, bool applies)
    {
        var (engine, target) = BuildScoped(
            $"div {{ color: rgb(9, 9, 9); }} @container {query} {{ div {{ color: rgb(1, 2, 3); }} }}",
            "size", "width: 100px; height: 100px;");

        Assert.Equal(applies ? "rgb(1, 2, 3)" : "rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // ──────── what the engine cannot judge is unknown, not false ────────
    // A false condition matches once it is negated; an unknown one must not. Asking a query and its
    // negation tells the three answers apart: one of the two applies, or neither if it is unknown,
    // which is null here.

    [Theory]
    [InlineData("(min-width: 50px)", true)]
    [InlineData("(min-width: 500px)", false)]
    [InlineData("(50px < width < 150px)", true)]
    [InlineData("(150px < width < 200px)", false)]
    [InlineData("(width)", true)]
    // A feature the engine does not know.
    [InlineData("(foo: 1)", null)]
    [InlineData("(min-foo: 1px)", null)]
    [InlineData("(foo > 1px)", null)]
    [InlineData("(foo)", null)]
    [InlineData("(min-width)", null)]
    [InlineData("(orientation: portrait)", null)]
    [InlineData("()", null)]
    // A malformed range.
    [InlineData("(width > )", null)]
    [InlineData("(width == 100px)", null)]
    [InlineData("(50px < 100px)", null)]
    [InlineData("(min-width > 5px)", null)]
    [InlineData("(50px < width > 50px)", null)]
    // A bound it cannot read, also where the other bound has failed already.
    [InlineData("(min-width: 50%)", null)]
    [InlineData("(min-width:)", null)]
    [InlineData("(width > height)", null)]
    [InlineData("(200px < width < 50%)", null)]
    [InlineData("(50% < width < 50px)", null)]
    // A query function it does not support, in parentheses of its own or not.
    [InlineData("scroll-state(stuck: top)", null)]
    [InlineData("(scroll-state(stuck: top))", null)]
    [InlineData("anchored(fallback: --foo)", null)]
    // A feature has parentheses of its own. These were read word by word, and `height` was false.
    [InlineData("(width > 5px and height > 5px)", null)]
    [InlineData("(min-width:50px and max-width:150px)", null)]
    [InlineData("(not height)", null)]
    [InlineData("(not)", null)]
    // There is no list in parentheses.
    [InlineData("((min-width: 500px), (min-width: 50px))", null)]
    [InlineData("((min-width: 500px), (min-width: 900px))", null)]
    // A style query compares a custom property, set or not, with a value.
    [InlineData("style(--flag: on)", true)]
    [InlineData("style(--flag: off)", false)]
    [InlineData("style(--unset: on)", false)]
    [InlineData("style(display: block)", null)]
    [InlineData("style(--flag)", null)]
    [InlineData("style(--flag:)", null)]
    [InlineData("style()", null)]
    [InlineData("(style(display: block))", null)]
    public void Negation_Applies_Only_If_The_Condition_Is_Known_To_Be_False(string query, bool? answer) =>
        AssertAnswer(query, answer);

    // Three-valued logic, on each side of the operator as an unknown first operand is easily lost.
    [Theory]
    [InlineData("(not (foo: 1))", null)]
    [InlineData("(not (not (foo: 1)))", null)]
    [InlineData("((foo: 1) and (min-width: 50px))", null)]
    [InlineData("((min-width: 50px) and (foo: 1))", null)]
    [InlineData("((foo: 1) and (min-width: 500px))", false)]
    [InlineData("((min-width: 500px) and (foo: 1))", false)]
    [InlineData("((foo: 1) and (foo: 1))", null)]
    [InlineData("((foo: 1) or (min-width: 50px))", true)]
    [InlineData("((min-width: 50px) or (foo: 1))", true)]
    [InlineData("((foo: 1) or (min-width: 500px))", null)]
    [InlineData("((min-width: 500px) or (foo: 1))", null)]
    [InlineData("((foo: 1) or (foo: 1))", null)]
    [InlineData("((foo: 1) and (min-width: 50px) and (max-width: 150px))", null)]
    [InlineData("((foo: 1) and (min-width: 50px) and (min-width: 500px))", false)]
    [InlineData("((foo: 1) or (min-width: 500px) or (min-width: 400px))", null)]
    [InlineData("((foo: 1) or (min-width: 500px) or (min-width: 50px))", true)]
    [InlineData("((not (foo: 1)) and (min-width: 50px))", null)]
    [InlineData("((min-width: 50px) and (not ((foo: 1) and (min-width: 500px))))", true)]
    [InlineData("((min-width: 50%) or (width > ))", null)]
    [InlineData("(scroll-state(stuck: top) or (min-width: 50px))", true)]
    [InlineData("(scroll-state(stuck: top) and (min-width: 50px))", null)]
    [InlineData("(style(--flag: on) and style(display: block))", null)]
    [InlineData("(style(--flag: off) and style(display: block))", false)]
    [InlineData("(style(--flag: on) or style(display: block))", true)]
    public void Unknown_Combines_By_Three_Valued_Logic(string query, bool? answer) =>
        AssertAnswer(query, answer);

    // A condition is `not <query-in-parens>`, or <query-in-parens> joined by only `and` or only `or`.
    // CSS drops a rule with any other, and reads one in parentheses as <general-enclosed>. The queries
    // in it were evaluated from left to right all the same.
    [Theory]
    // An operator without a query before or behind it.
    [InlineData("(min-width: 50px) and")]
    [InlineData("(min-width: 500px) and")]
    [InlineData("(min-width: 50px) or")]
    [InlineData("and (min-width: 50px)")]
    [InlineData("(min-width: 50px) and and (max-width: 150px)")]
    [InlineData("(min-width: 50px) and (max-width: 150px) and")]
    // Two queries without an operator.
    [InlineData("(min-width: 50px) (max-width: 150px)")]
    [InlineData("(min-width: 500px) foo (max-width: 150px)")]
    [InlineData("style(--flag: on) style(--flag: on)")]
    // Both operators, without parentheses to say which goes first.
    [InlineData("(min-width: 50px) and (max-width: 150px) or (min-width: 500px)")]
    [InlineData("(min-width: 500px) or (min-width: 50px) and (max-width: 150px)")]
    // `not` is for a single query, and that is the whole condition.
    [InlineData("not (min-width: 500px) and (min-width: 50px)")]
    [InlineData("not (min-width: 500px) or (min-width: 50px)")]
    [InlineData("(min-width: 50px) and not (min-width: 500px)")]
    [InlineData("not not (min-width: 500px)")]
    [InlineData("(min-width: 50px) not")]
    // What is not in parentheses is no query, rather than an unknown one that the others can outweigh.
    [InlineData("(min-width: 50px) or width")]
    [InlineData("(min-width: 500px) and width")]
    [InlineData("(min-width: 500px) and [max-width:150px]")]
    [InlineData("(min-width: 50px) or ,(max-width: 150px)")]
    [InlineData("(min-width: 50px) or 5foo(width)")]
    // A function has its parenthesis right behind its name.
    [InlineData("style (--flag: on)")]
    public void Condition_Outside_The_Grammar_Is_Unknown(string condition)
    {
        AssertAnswer(condition, null);
        AssertAnswer($"({condition})", null);
    }

    // What the grammar does have must not be taken for a misfit.
    [Theory]
    [InlineData("(min-width: 50px) and (max-width: 150px) and (width)", true)]
    [InlineData("(min-width: 50px) and (max-width: 150px) and (min-width: 500px)", false)]
    [InlineData("(min-width: 500px) or (min-width: 400px) or (min-width: 50px)", true)]
    [InlineData("(min-width: 500px) or (min-width: 400px) or (min-width: 300px)", false)]
    [InlineData("(min-width: 500px) or ((min-width: 50px) and (max-width: 150px))", true)]
    [InlineData("(min-width: 50px) and (not (min-width: 500px))", true)]
    [InlineData("not ((min-width: 50px) and (min-width: 500px))", true)]
    [InlineData("NOT (min-width: 500px)", true)]
    [InlineData("(min-width: 50px) And (max-width: 150px) AND (width)", true)]
    [InlineData("(min-width: 500px)or (min-width: 50px)", true)]
    // A parenthesis in a string or an escape is not one of the condition's.
    [InlineData("(min-width: 50px) or style(--flag: \")\")", true)]
    [InlineData("style(--flag: \"(\") or (min-width: 50px)", true)]
    [InlineData("not style(--flag: \") and (\")", true)]
    [InlineData("not style(--flag: \\))", true)]
    // Unknown, but a query: a function, which is what `not(` starts, and a condition outside the grammar.
    [InlineData("(min-width: 50px) or not(min-width: 50px)", true)]
    [InlineData("not(min-width: 500px)", null)]
    [InlineData("(min-width: 50px) or ((min-width: 500px) and)", true)]
    [InlineData("(min-width: 500px) and ((min-width: 50px) and)", false)]
    public void Condition_In_The_Grammar_Has_Its_Answer(string condition, bool? answer)
    {
        Assert.Equal(answer == true, Applies(condition));
        AssertAnswer($"({condition})", answer);
    }

    // The name of the container is no operand either: this is not `@media screen and (...)`.
    [Theory]
    [InlineData("main (min-width: 50px)", true)]
    [InlineData("main not (min-width: 500px)", true)]
    [InlineData("main and (min-width: 50px)", false)]
    [InlineData("main (min-width: 50px) and", false)]
    public void Condition_After_A_Container_Name_Follows_The_Grammar(string prelude, bool applies) =>
        Assert.Equal(applies, Applies(prelude, NamedContainer));

    // ──────── a list of conditions, and a condition that is only a name ────────
    // One true condition is enough. The outcomes are Chromium's, here and below.

    [Theory]
    [InlineData("(min-width: 500px), (min-width: 50px)", true)]
    [InlineData("(min-width: 50px), (min-width: 500px)", true)]
    [InlineData("(min-width: 500px), (min-width: 900px)", false)]
    [InlineData("(min-width: 500px) or (min-width: 50px), (min-width: 900px)", true)]
    [InlineData("(min-width: 50px) and (min-width: 500px) , not (min-width: 50px) , style(--flag: on)", true)]
    // A name is for the condition it is in front of.
    [InlineData("other (min-width: 50px), main (min-width: 50px)", true)]
    [InlineData("main (min-width: 500px), (min-width: 50px)", true)]
    [InlineData("other (min-width: 50px), (min-width: 500px)", false)]
    // Without a query, it is enough that there is a container with the name.
    [InlineData("main", true)]
    [InlineData("other", false)]
    [InlineData("main, other", true)]
    [InlineData("other, main", true)]
    [InlineData("other, another", false)]
    [InlineData("main, (min-width: 500px)", true)]
    [InlineData("MAIN, (min-width: 500px)", false)]
    // An escape that takes in white space does not end the name.
    [InlineData(@"\6d ain, (min-width: 500px)", true)]
    [InlineData(@"\6d ain, (min-width: 50px)", true)]
    [InlineData(@"(min-width: 500px), mai\6e  (min-width: 50px)", true)]
    public void List_Applies_If_One_Of_Its_Conditions_Is_True(string prelude, bool applies) =>
        Assert.Equal(applies, Applies(prelude, NamedContainer));

    // What is unknown leaves the rule to the other conditions of the list.
    [Theory]
    [InlineData("(foo: 1)")]
    [InlineData("not (foo: 1)")]
    [InlineData("()")]
    [InlineData("scroll-state(stuck: top)")]
    [InlineData("main foo(bar)")]
    [InlineData("foo (bar)")]
    [InlineData("foo")]
    [InlineData("--foo")]
    // A condition outside the grammar is only unknown if it is in parentheses, and so is a list.
    [InlineData("((min-width: 50px) and)")]
    [InlineData("((min-width: 500px), (min-width: 50px))")]
    // Not every comma separates two conditions.
    [InlineData("(foo: \"),\")")]
    [InlineData("foo\\,bar")]
    // A name with a space or parentheses in it, which are not the condition's.
    [InlineData(@"foo\ bar (min-width: 50px)")]
    [InlineData(@"foo\ ")]
    [InlineData(@"\(foo\)")]
    [InlineData(@"\28min-width\3a 50px\29")]
    // A function: the escape takes in the space, so that the parenthesis is right behind the name.
    [InlineData(@"mai\6e (min-width: 50px)")]
    [InlineData(@"main\ (min-width: 50px)")]
    [InlineData(@"inheri\74 (min-width: 50px)")]
    [InlineData(@"\35oo(bar)")]
    [InlineData(@"foo\((bar)")]
    public void Unknown_Condition_Leaves_A_List_To_The_Others(string condition)
    {
        Assert.False(Applies(condition, NamedContainer));
        Assert.False(Applies($"{condition}, (min-width: 500px)", NamedContainer));
        Assert.True(Applies($"{condition}, (min-width: 50px)", NamedContainer));
        Assert.True(Applies($"(min-width: 50px), {condition}", NamedContainer));
    }

    // For one condition outside the grammar CSS drops the rule, whatever the others say.
    [Theory]
    [InlineData("")]
    [InlineData("(min-width: 500px) and")]
    [InlineData("and (min-width: 50px)")]
    [InlineData("not")]
    [InlineData("not width")]
    [InlineData("not not (min-width: 500px)")]
    [InlineData("(min-width: 50px) (max-width: 150px)")]
    [InlineData("(min-width: 50px) or (min-width: 500px) and (max-width: 150px)")]
    [InlineData("(min-width: 50px) or width")]
    // Only a query comes behind a name.
    [InlineData("foo bar")]
    [InlineData("main main (min-width: 50px)")]
    [InlineData("main and (min-width: 50px)")]
    [InlineData("main (min-width: 50px) (max-width: 150px)")]
    [InlineData("main (min-width: 50px) and")] // Chromium takes this one for `main`
    // Not every word is a name.
    [InlineData("none")]
    [InlineData("None (min-width: 50px)")]
    [InlineData("inherit")]
    [InlineData("default (min-width: 50px)")]
    [InlineData("5main")]
    [InlineData("\"main\"")]
    [InlineData("main: (min-width: 50px)")]
    // With an escape it is the same word.
    [InlineData(@"n\6fne")]
    [InlineData(@"d\65 fault (min-width: 50px)")]
    [InlineData(@"n\6ft")]
    [InlineData(@"\6fr (min-width: 50px)")]
    [InlineData(@"main \61nd (min-width: 50px)")]
    // No operator: a function, as the escape takes in the space, and the word `and `. A backslash in front
    // of a line break is no escape.
    [InlineData(@"(min-width: 50px) an\64 (min-width: 50px)")]
    [InlineData(@"(min-width: 50px) and\  (min-width: 50px)")]
    [InlineData("not\\\n(min-width: 500px)")]
    [InlineData("main\\\n(min-width: 50px)")]
    [InlineData("main\\\n")]
    public void Condition_Outside_The_Grammar_Drops_The_Whole_List(string condition)
    {
        Assert.False(Applies(condition, NamedContainer));
        Assert.False(Applies($"{condition}, (min-width: 50px)", NamedContainer));
        Assert.False(Applies($"(min-width: 50px), {condition}", NamedContainer));
        Assert.False(Applies($"(min-width: 50px), {condition}, main", NamedContainer));
    }

    // The outer container is `card`, 800px wide. The inner one, which a condition without a name asks, is
    // 100px wide.
    [Theory]
    [InlineData("card (min-width: 500px), (min-width: 500px)", true)]
    [InlineData("(min-width: 500px), card (min-width: 500px)", true)]
    [InlineData("card (max-width: 150px), (max-width: 150px)", true)]
    [InlineData("card (max-width: 150px), (min-width: 500px)", false)]
    [InlineData("card, (min-width: 500px)", true)]
    public void Each_Condition_Of_A_List_Has_Its_Own_Container(string prelude, bool applies) =>
        Assert.Equal(applies, AppliesInNestedContainers(
            prelude,
            "container-type: inline-size; container-name: card; width: 800px;",
            "container-type: inline-size; width: 100px;"));

    // A name alone asks nothing of the container, which needs no container-type for it.
    [Theory]
    [InlineData("main", "container-name: main;", true)]
    [InlineData("main", "container-name: side main;", true)]
    [InlineData("main", "container-type: size; container-name: main;", true)]
    [InlineData("main", "container-name: mainly;", false)]
    [InlineData("MAIN", "container-name: main;", false)]
    [InlineData(@"\6d ain", @"container-name: side m\61in;", true)]
    [InlineData("main", "container-type: inline-size; width: 100px;", false)]
    // Neither is the name of a container: `none` says that it has none, and `inherit` whose it has.
    [InlineData("none", "container-name: none;", false)]
    [InlineData("inherit", "container-name: inherit;", false)]
    public void Name_Alone_Finds_Any_Element_With_The_Name(string prelude, string container, bool applies) =>
        Assert.Equal(applies, Applies(prelude, container));

    // An element is a container for its pseudo-elements, and not for itself.
    [Theory]
    [InlineData("container-name: main;")]
    [InlineData("--name: main; container-name: var(--name);")]
    public void Name_Alone_Finds_The_Element_Itself_For_A_Pseudo_Element(string style)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var target = document.CreateElement("div");
        target.SetAttribute("style", style);
        document.AppendChild(html);
        html.AppendChild(target);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "@container main { div, div::before { color: rgb(1, 2, 3); } }"));

        Assert.False(engine.GetCascadedDeclaredValues(target, null).ContainsKey("color"));
        Assert.Equal("rgb(1, 2, 3)", engine.GetCascadedDeclaredValues(target, "::before").GetValueOrDefault("color"));
    }

    // ──────── the container shorthand ────────
    // <'container-name'> [ / <'container-type'> ]?. A container declared with it was none, as neither of
    // its longhands was set. The outcomes are Chromium's, here and below.

    [Theory]
    [InlineData("container: main", true, false, false)]
    [InlineData("container: main / inline-size", true, true, true)]
    [InlineData("container: main/inline-size", true, true, true)]
    [InlineData("container: main / size", true, true, true)]
    [InlineData("container: side main / inline-size", true, true, true)]
    [InlineData("container: none / inline-size", false, false, true)]
    [InlineData("container: none", false, false, false)]
    [InlineData("Container: main / Inline-Size", true, true, true)]
    [InlineData("container: inline-size", false, false, false)] // which is a name here
    [InlineData("container: MAIN / inline-size", false, false, true)]
    [InlineData(@"container: side \6d ain / inline-size", true, true, true)]
    [InlineData(@"container: mai\6e / inline-size", true, true, true)]
    [InlineData(@"container: main\ / inline-size", false, false, true)] // the name `main `
    [InlineData(@"container: n\6fne / inline-size", false, false, true)]
    // It sets both longhands, so that a type or a name from before is reset.
    [InlineData("container-type: inline-size; container: main", true, false, false)]
    [InlineData("container-name: main; container: none / inline-size", false, false, true)]
    [InlineData("container: main / inline-size; container: initial", false, false, false)]
    [InlineData("container: main / inline-size; container: Unset", false, false, false)]
    [InlineData("container: main / inline-size; container: inherit", false, false, false)] // there is nothing to inherit
    // The longhands do the same to it.
    [InlineData("container: other / size; container-name: main; container-type: inline-size", true, true, true)]
    [InlineData("container: main / inline-size; container-type: normal", true, false, false)]
    [InlineData("container: main / inline-size; container-name: other", false, false, true)]
    // A variable can hold any of it, also the slash. Without a value it resets both.
    [InlineData("--c: main / inline-size; container: var(--c)", true, true, true)]
    [InlineData("--c: main; container: var(--c) / inline-size", true, true, true)]
    [InlineData("--c: inline-size; container: main / var(--c)", true, true, true)]
    [InlineData("container: main / var(--undefined, inline-size)", true, true, true)]
    [InlineData("container: main / var(--undefined)", false, false, false)]
    [InlineData("container: main / inline-size; container: var(--undefined)", false, false, false)]
    [InlineData("--c: inline-size; container-type: var(--c); --n: main; container-name: var(--n)", true, true, true)]
    // An invalid value is no declaration, so that an earlier one stands.
    [InlineData("container: main / foo", false, false, false)]
    [InlineData("container: / inline-size", false, false, false)]
    [InlineData("container: main / inline-size; container: other / foo", true, true, true)]
    [InlineData(@"container: main / inline-size; container: \6fr / size", true, true, true)]
    [InlineData(@"container: main / inline-size; container: other n\6fne", true, true, true)]
    [InlineData("container-name: main; container-type: inline-size; container: / size", true, true, true)]
    public void Shorthand_Declares_A_Name_And_A_Type(string container, bool byName, bool byNameAndSize, bool bySize) =>
        AssertFound(container, byName, byNameAndSize, bySize);

    // Whether a query finds `container`, 100px wide, by the name `main`, by the name and its size, and by its size alone.
    private static void AssertFound(string container, bool byName, bool byNameAndSize, bool bySize)
    {
        container += "; width: 100px;";
        Assert.Equal(byName, Applies("main", container));
        Assert.Equal(byNameAndSize, Applies("main (min-width: 50px)", container));
        Assert.Equal(bySize, Applies("(min-width: 50px)", container));
    }

    // Only the one type has a block axis.
    [Theory]
    [InlineData("container: main / size;", true)]
    [InlineData("container: main / inline-size;", false)]
    public void Shorthand_Tells_Size_From_Inline_Size(string container, bool applies) =>
        Assert.Equal(applies, Applies("(min-height: 50px)", container + "width: 100px; height: 100px;"));

    // The size of a container can be in a variable as well.
    [Theory]
    [InlineData("--w: 100px; width: var(--w); height: var(--w);", true)]
    [InlineData("--w: 50px; width: calc(var(--w) * 2); height: calc(var(--w) * 2);", true)]
    [InlineData("--w: 50px; width: calc(var(--w) * 2); height: var(--w);", false)]
    [InlineData("--w: 50px; width: var(--w); height: calc(var(--w) * 2);", false)]
    [InlineData("--w: 50px; inline-size: calc(var(--w) * 2); block-size: calc(var(--w) * 2);", true)]
    [InlineData("--w: 50px; inline-size: calc(var(--w) * 2); block-size: var(--w);", false)]
    [InlineData("--w: 50px; inline-size: var(--w); block-size: calc(var(--w) * 2);", false)]
    public void Container_Can_Have_Its_Size_From_A_Variable(string size, bool applies) =>
        Assert.Equal(applies, Applies("(width >= 100px) and (height >= 100px)", "container-type: size;" + size));

    // Its size is remembered, and can be that of an element further out, by a variable or by `inherit`. A host
    // whose inline styles are not in the document clears the results of what a change of them reaches.
    [Theory]
    [InlineData("--w", "var(--w)", false)]
    [InlineData("--w", "var(--w)", true)]
    [InlineData("width", "inherit", false)]
    [InlineData("width", "inherit", true)]
    public void Container_Follows_The_Element_It_Has_Its_Size_From(string property, string width, bool byHost)
    {
        var (engine, target) = BuildStyleScoped("@container (min-width: 100px) { div { color: rgb(1, 2, 3); } }",
            $"{property}: 100px;", $"container-type: inline-size; width: {width};");
        var container = target.ParentElement!;
        var outer = container.ParentElement!;
        var inline = outer.GetAttribute("style");
        engine.SetInlineStyleSource(element => ReferenceEquals(element, outer) ? inline : element.GetAttribute("style"));
        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));

        Change($"{property}: 50px;");
        Assert.Equal("rgb(0, 0, 0)", ColorOf(engine, target));

        Change($"{property}: 200px;");
        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));

        void Change(string style)
        {
            inline = style;
            if (byHost)
                engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { outer, container, target });
            else
                outer.SetAttribute("style", style);
        }
    }

    // In a sheet each of its longhands competes with the declarations of that longhand, by the cascade.
    [Theory]
    // By specificity, whichever comes first.
    [InlineData("#card { container: main; } .card { container-type: inline-size; }", true, false, false)]
    [InlineData(".card { container-type: inline-size; } #card { container: main; }", true, false, false)]
    [InlineData("#card { container-type: inline-size; } .card { container: main; }", true, true, true)]
    [InlineData(".card { container: main; } #card { container-type: inline-size; }", true, true, true)]
    [InlineData("#card { container: main / inline-size; } .card { container-type: normal; container-name: other; }", true, true, true)]
    [InlineData(".card { container-type: normal; container-name: other; } #card { container: main / inline-size; }", true, true, true)]
    [InlineData("#card { container-type: normal; } .card { container: main / inline-size; }", true, false, false)]
    [InlineData(".card { container: main / inline-size; } #card { container-name: other; }", false, false, true)]
    // By order, where they have the same.
    [InlineData(".card { container-type: inline-size; } .card { container: main; }", true, false, false)]
    [InlineData(".card { container: main; } .card { container-type: inline-size; }", true, true, true)]
    // By importance and by layer.
    [InlineData(".card { container: main !important; } #card { container-type: inline-size; }", true, false, false)]
    [InlineData(".card { container-type: inline-size !important; } #card { container: main; }", true, true, true)]
    [InlineData("@layer { #card { container-type: inline-size; } } .card { container: main; }", true, false, false)]
    [InlineData("@layer { #card { container: main; } } .card { container-type: inline-size; }", true, true, true)]
    // A keyword takes both back, and an invalid value neither.
    [InlineData("@layer { .card { container: main / inline-size; } } .card { container: revert-layer; }", true, true, true)]
    [InlineData(".card { container: main / inline-size; } #card { container: initial; }", false, false, false)]
    [InlineData(".card { container: main / inline-size; } #card { container: other / foo; }", true, true, true)]
    public void Shorthand_In_A_Sheet_Competes_With_The_Longhands(
        string sheet, bool byName, bool byNameAndSize, bool bySize)
    {
        Assert.Equal(byName, AppliesInCard("main"));
        Assert.Equal(byNameAndSize, AppliesInCard("main (min-width: 50px)"));
        Assert.Equal(bySize, AppliesInCard("(min-width: 50px)"));

        bool AppliesInCard(string prelude)
        {
            var (engine, target) = BuildStyleScoped(
                $"{sheet} @container {prelude} {{ div {{ color: rgb(1, 2, 3); }} }}", "width: 100px;");
            var card = target.ParentElement!;
            card.Id = "card";
            card.SetAttribute("class", "card");
            return ColorOf(engine, target) == "rgb(1, 2, 3)";
        }
    }

    // A computed style has the longhands as well. One that a keyword resets does not come back from the
    // shorthand. It has its initial value, and is not in the cascaded style, like one that is not declared.
    [Theory]
    [InlineData("container: main;", "main", "normal")]
    [InlineData("container: side main / size;", "side main", "size")]
    [InlineData("container: main / size; container-type: initial;", "main", "")]
    [InlineData("container: main / size; container-name: unset;", "", "size")]
    [InlineData("container: main / size; container: revert;", "", "")]
    [InlineData("container: inherit;", "outer", "inline-size")]
    [InlineData("container: main / size; container-type: inherit;", "main", "inline-size")]
    [InlineData("--type: size; container: main / var(--type);", "main", "size")]
    public void Shorthand_Sets_The_Longhands_Of_The_Computed_Style(string container, string name, string type)
    {
        var (engine, element) = BuildStyleScoped("", "container: outer / inline-size;");
        element.SetAttribute("style", container);

        var computed = engine.GetComputedStyle(element);
        Assert.Equal((name.Length > 0 ? name : "none", type.Length > 0 ? type : "normal"),
            (computed.GetPropertyValue("container-name"), computed.GetPropertyValue("container-type")));

        var cascaded = engine.GetCascadedStyle(element, includeInlineStyle: true);
        Assert.Equal((name, type), (cascaded.GetValueOrDefault("container-name", ""), cascaded.GetValueOrDefault("container-type", "")));
    }

    // ──────── names are identifiers ────────
    // CSS compares them with regard to case, and by the characters that an escape stands for. The outcomes
    // are Chromium's.

    [Theory]
    [InlineData("main (min-width: 50px)", "main", true)]
    [InlineData("main (min-width: 500px)", "main", false)]
    [InlineData("MAIN (min-width: 50px)", "MAIN", true)]
    [InlineData("MAIN (min-width: 50px)", "main", false)]
    [InlineData("main (min-width: 50px)", "MAIN", false)]
    [InlineData("main (min-width: 50px)", "Main side MAIN", false)]
    [InlineData("main style(--flag: on)", "MAIN", false)]
    [InlineData("É (min-width: 50px)", "é", false)]
    public void Container_Name_Is_Compared_With_Regard_To_Case(string prelude, string names, bool applies) =>
        Assert.Equal(applies, Applies(prelude, ContainerNamed(names)));

    [Theory]
    [InlineData(@"\6d ain (min-width: 50px)", "main", true)]
    [InlineData("main (min-width: 50px)", @"m\61in", true)]
    [InlineData(@"\6d ain (min-width: 50px)", @"m\000061in", true)]
    [InlineData(@"\main style(--flag: on)", "main", true)]
    [InlineData(@"\6d ain (min-width: 500px)", "main", false)]
    [InlineData(@"\6d ain not (min-width: 500px)", "main", true)]
    [InlineData(@"\4d ain (min-width: 50px)", "main", false)] // Main
    [InlineData("MAIN (min-width: 50px)", @"m\61in", false)]
    // The escape takes in one space, and another one ends the name. Without that it is a function.
    [InlineData(@"mai\6e  (min-width: 50px)", "main", true)]
    [InlineData(@"mai\6e (min-width: 50px)", "main", false)]
    [InlineData(@"mai\6e(min-width: 50px)", "main", false)]
    // White space, a parenthesis or a comma in a name.
    [InlineData(@"my\ card (min-width: 50px)", @"my\20 card", true)]
    [InlineData(@"my\ card (min-width: 50px)", "my card", false)]
    [InlineData(@"\(card\) (min-width: 50px)", @"\28 card\29", true)]
    [InlineData(@"my\,card (min-width: 50px)", @"my\2c card", true)]
    // An escaped space at the end, also of the prelude, or of the value, where the parser trims it.
    [InlineData(@"main\  (min-width: 50px)", @"main\ ", true)]
    [InlineData(@"main\ ", @"side main\20", true)]
    [InlineData(@"main\ ", "main", false)]
    [InlineData(@"main\\", @"main\5c", true)]
    // Among several names.
    [InlineData("main (min-width: 50px)", @"side \6d ain", true)]
    [InlineData("side (min-width: 50px)", @"\6d ain side", true)]
    [InlineData("ain (min-width: 50px)", @"side \6d ain", false)]
    [InlineData("mainside (min-width: 50px)", @"mai\6e side", true)]
    [InlineData("side (min-width: 50px)", @"mai\6e side", false)]
    // With an escape the prelude has a name, but what is declared without one is none.
    [InlineData(@"\35 main (min-width: 50px)", "5main", false)]
    [InlineData(@"\35 main (min-width: 50px)", @"\35 main", true)]
    [InlineData(@"\""main\"" (min-width: 50px)", "\"main\"", false)]
    [InlineData(@"main\, (min-width: 50px)", "main, side", false)]
    public void Container_Name_Is_Compared_Without_Its_Escapes(string prelude, string names, bool applies) =>
        Assert.Equal(applies, Applies(prelude, ContainerNamed(names)));

    [Theory]
    [InlineData("none")]
    [InlineData("None")]
    [InlineData(@"n\6fne")]
    [InlineData("and")]
    [InlineData(@"\61nd")]
    [InlineData("or")]
    [InlineData(@"\6fr")]
    [InlineData("default")]
    [InlineData(@"d\65 fault")]
    [InlineData("initial")]
    [InlineData("inherit")]
    [InlineData(@"\69nherit")]
    [InlineData("unset")]
    [InlineData("revert")]
    [InlineData("revert-layer")]
    [InlineData("revert-rule")]
    [InlineData("Revert-Rule")]
    [InlineData("5main")]
    [InlineData("-5main")]
    [InlineData("-")]
    [InlineData("#main")]
    [InlineData("main:")]
    [InlineData("main.card")]
    [InlineData("\"main\"")]
    public void Word_That_Is_No_Container_Name_Finds_Nothing(string word)
    {
        Assert.False(Applies(word, ContainerNamed(word)));
        Assert.False(Applies($"{word} (min-width: 50px)", ContainerNamed(word)));
        Assert.False(Applies($"{word} not (min-width: 500px)", ContainerNamed(word)));
        Assert.False(Applies($"{word} (min-width: 50px), (min-width: 50px)", ContainerNamed(word)));
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("normal")]
    [InlineData("style")]
    [InlineData("-main")]
    [InlineData("--main")]
    [InlineData("--")]
    [InlineData("_main")]
    [InlineData("größe")]
    [InlineData(@"\35main")]
    [InlineData(@"md\:card")]
    // Escaped white space is part of the word, so these are no keywords.
    [InlineData(@"\ none")]
    [InlineData(@"\ default")]
    [InlineData(@"\ initial")]
    [InlineData(@"\ revert-rule")]
    [InlineData(@"\ and")]
    [InlineData(@"\ or")]
    [InlineData(@"\ not")]
    public void Any_Other_Identifier_Is_A_Container_Name(string name)
    {
        Assert.True(Applies(name, ContainerNamed(name)));
        Assert.True(Applies($"{name} (min-width: 50px)", ContainerNamed(name)));
        Assert.True(Applies($"{name} not (min-width: 500px)", ContainerNamed(name)));
        Assert.False(Applies($"{name} not (min-width: 500px)", NamedContainer));
    }

    // The outer container is `main`, 800px wide, and the inner one `MAIN`, 100px wide.
    [Theory]
    [InlineData("main (min-width: 500px)", true)]
    [InlineData(@"\6d ain (min-width: 500px)", true)]
    [InlineData("MAIN (min-width: 500px)", false)]
    [InlineData("MAIN (min-width: 50px)", true)]
    [InlineData("Main (min-width: 50px)", false)]
    public void Container_Whose_Name_Differs_In_Case_Is_Passed_By(string prelude, bool applies) =>
        Assert.Equal(applies, AppliesInNestedContainers(
            prelude,
            "container-type: inline-size; container-name: main; width: 800px;",
            "container-type: inline-size; container-name: MAIN; width: 100px;"));

    // An operator and the name of a function are identifiers as well.
    [Theory]
    [InlineData(@"n\6ft (min-width: 500px)", true)]
    [InlineData(@"n\6ft (min-width: 50px)", false)]
    [InlineData(@"\4eOT (min-width: 500px)", true)]
    [InlineData(@"no\74  (min-width: 500px)", true)]
    [InlineData(@"main n\6ft (min-width: 500px)", true)]
    [InlineData(@"(min-width: 500px) \6fr (min-width: 50px)", true)]
    [InlineData(@"(min-width: 500px) \61nd (min-width: 50px)", false)]
    [InlineData(@"(min-width: 50px) \61nd (max-width: 150px) a\6e\64  (width)", true)]
    [InlineData(@"((min-width: 500px) \6fr (min-width: 50px))", true)]
    [InlineData(@"st\79le(--flag: on)", true)]
    [InlineData(@"st\79le(--flag: off)", false)]
    [InlineData(@"(st\79le(--flag: on))", true)]
    // The name `not `, and a function named like the operator.
    [InlineData(@"not\  (min-width: 500px)", false)]
    [InlineData(@"no\74 (min-width: 500px)", false)]
    public void Operator_Or_Function_Is_Read_Without_Its_Escapes(string prelude, bool applies) =>
        Assert.Equal(applies, Applies(prelude, NamedContainer));

    // ──────── what the name and the type of a container come to ────────
    // Any value was taken for valid, and a type only by itself. The outcomes are Chromium's, here and below.

    [Theory]
    // A type can have `scroll-state` and `anchored` beside the size, or without one.
    [InlineData("container-name: main; container-type: inline-size scroll-state", true, true, true)]
    [InlineData("container-name: main; container-type: scroll-state size", true, true, true)]
    [InlineData("container-name: main; container-type: Anchored Inline-Size", true, true, true)]
    [InlineData("container-name: main; container-type: anchored scroll-state", true, false, false)]
    [InlineData("container: main / inline-size scroll-state", true, true, true)]
    // An invalid value is no declaration, so that an earlier one stands.
    [InlineData("container-name: main; container-type: inline-size; container-type: foo", true, true, true)]
    [InlineData("container-name: main; container-type: inline-size; container-type: size inline-size", true, true, true)]
    [InlineData("container-name: main; container-name: 5; container-type: inline-size", true, true, true)]
    [InlineData("container-name: main; container-name: other none; container-type: inline-size", true, true, true)]
    [InlineData("container-name: main none; container-type: inline-size", false, false, true)]
    // A var() or an env() has its value.
    [InlineData("--n: main; container-name: var(--n); container-type: inline-size", true, true, true)]
    [InlineData("--n: main; container-name: other var(--n); container-type: inline-size", true, true, true)]
    [InlineData("--m: main; --n: var(--m); container-name: var(--n); container-type: inline-size", true, true, true)]
    [InlineData("container-name: var(--n, main); container-type: inline-size", true, true, true)]
    [InlineData("container-name: env(n, main); container-type: inline-size", true, true, true)]
    [InlineData("--t: inline-size; container-name: main; container-type: var(--t)", true, true, true)]
    [InlineData("--t: scroll-state; container-name: main; container-type: inline-size var(--t)", true, true, true)]
    // If that makes the declaration invalid, the earlier one does not come back.
    [InlineData("--n: 5; container-name: main; container-name: var(--n); container-type: inline-size", false, false, true)]
    [InlineData("--n: none; container-name: main var(--n); container-type: inline-size", false, false, true)]
    [InlineData("container-name: main var(--n); container-type: inline-size", false, false, true)]
    [InlineData("--t: foo; container-name: main; container-type: inline-size; container-type: var(--t)", true, false, false)]
    [InlineData("--t: size; container-name: main; container-type: inline-size var(--t)", true, false, false)]
    // The shorthand is taken apart once a var() in it has its value, and sets neither if it is invalid then.
    [InlineData("container: main var(--c, / inline-size)", true, true, true)]
    [InlineData("--c: main size; container: var(--c)", true, false, false)] // `size` is a name here
    [InlineData("--c: main / size; container: var(--c); container-type: normal", true, false, false)]
    [InlineData("container-type: size; container: var(--c, main)", true, false, false)]
    [InlineData("--n: 5; container: var(--n) / inline-size", false, false, false)]
    public void Container_Is_Found_By_What_Its_Name_And_Type_Come_To(
        string container, bool byName, bool byNameAndSize, bool bySize) =>
        AssertFound(container, byName, byNameAndSize, bySize);

    // The outer container is called `main` and 800px wide, the inner one is 100px wide.
    [Theory]
    // It has what its parent has if it says so, also through a var().
    [InlineData("container-name: inherit; container-type: inline-size;", true)]
    [InlineData("container-name: var(--unset, inherit); container-type: inline-size;", true)]
    [InlineData("container-name: main; container-type: Inherit;", true)]
    [InlineData("container: inherit;", true)]
    [InlineData("container: var(--unset, inherit);", true)]
    [InlineData("--n: other; container-name: inherit; container-type: inline-size;", true)] // the parent's `--n` counts
    // Neither is inherited by itself.
    [InlineData("container-type: inline-size;", false)]
    [InlineData("container-name: unset; container-type: inline-size;", false)]
    [InlineData("container-name: main; container-type: var(--unset, revert);", false)]
    // A custom property is, unless there is another on the container.
    [InlineData("container-name: var(--n); container-type: inline-size;", true)]
    [InlineData("--n: other; container-name: var(--n); container-type: inline-size;", false)]
    public void Container_Can_Take_Its_Name_And_Type_From_Its_Parent(string inner, bool applies) =>
        Assert.Equal(applies, AppliesInNestedContainers(
            "main (max-width: 150px)", "container: var(--n) / size; --n: main; width: 800px;", inner + "width: 100px;"));

    // Its sizes as well. The outer element is 800px wide and 300px high, the container in it 100px each. The
    // outcomes are Chromium's, but for null: that is a size that needs layout.
    [Theory]
    [InlineData("width: inherit;", 800, 100)]
    [InlineData("height: inherit;", 100, 300)]
    [InlineData("width: Inherit; height: INHERIT;", 800, 300)]
    [InlineData("width: var(--unset, inherit); height: var(--unset, inherit);", 800, 300)]
    [InlineData("--w: 200px; width: inherit;", 800, 100)] // the parent's `--w` counts
    [InlineData("width: inherit; width: 200px;", 200, 100)]
    [InlineData("width: 200px; width: inherit !important; width: 100px;", 800, 100)]
    // A logical size is the parent's on the axis that it has in the container.
    [InlineData("inline-size: inherit;", 800, 100)]
    [InlineData("block-size: inherit;", 100, 300)]
    [InlineData("writing-mode: vertical-rl; inline-size: inherit;", 100, 300)]
    [InlineData("writing-mode: vertical-rl; block-size: inherit;", 800, 100)]
    [InlineData("writing-mode: vertical-rl; width: inherit; height: inherit;", 800, 300)]
    // No size is inherited by itself.
    [InlineData("width: unset;", null, 100)]
    [InlineData("height: var(--unset, initial);", 100, null)]
    public void Container_Can_Take_Its_Sizes_From_Its_Parent(string inner, int? width, int? height)
    {
        const string outer = "--w: 800px; width: var(--w); height: 300px;";
        var container = "container-type: size; width: 100px; height: 100px;" + inner;
        AssertSizes(outer, container);

        // By way of an element that takes both itself, in another writing mode.
        AssertSizes(outer, "writing-mode: vertical-rl; inline-size: inherit; block-size: inherit;",
            "writing-mode: horizontal-tb;" + container);

        void AssertSizes(params string[] containers)
        {
            foreach (var length in new[] { 100, 200, 300, 800 })
            {
                Assert.Equal(length == width, AppliesInNestedContainers($"(width = {length}px)", containers));
                Assert.Equal(length == height, AppliesInNestedContainers($"(height = {length}px)", containers));
            }

            // What needs layout is no match, but known.
            Assert.True(AppliesInNestedContainers("((width > 0px) or (not (width > 0px)))", containers));
            Assert.True(AppliesInNestedContainers("((height > 0px) or (not (height > 0px)))", containers));
        }
    }

    // There is none to take where the parent's needs layout.
    [Theory]
    [InlineData("")]
    [InlineData("width: auto;")]
    [InlineData("width: 50%;")]
    [InlineData("width: unset;")]
    [InlineData("width: var(--unset);")]
    public void Container_Takes_No_Size_From_A_Parent_That_Needs_Layout(string outer) =>
        AssertAnswerInNestedContainers("(width > 0px)", false, outer, "container-type: size; width: inherit;");

    // An element that is no container is passed by, however many of them there are.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Element_Without_A_Container_Type_Is_Passed_By(int count) =>
        Assert.True(AppliesInNestedContainers(
            "(width = 100px)", ["container-type: inline-size; width: 100px;", .. Enumerable.Repeat("width: 200px;", count)]));

    // Of three containers inside one another, 300px, 200px and 100px wide, the nearest that fits is found. The
    // search passes one that does not, with those that inherit the same from it, and no other.
    [Theory]
    [InlineData("container: main / size", "container: inherit", "container: inherit", 100, 100)]
    [InlineData("container: main / size", "container: side / size", "container: inherit", 300, 300)]
    [InlineData("container: main / size", "container: main / normal", "container: inherit", 300, 100)]
    [InlineData("container: main / size", "container: inherit", "container-name: side; container-type: inherit", 200, 200)]
    [InlineData("container: main / size", "container: inherit", "container-name: inherit; container-type: normal", 200, 100)]
    public void Nearest_Container_Is_Found_Among_Those_That_Inherit(
        string outer, string middle, string inner, int byNameAndSize, int byName)
    {
        int[] widths = [300, 200, 100];
        string[] styles = [.. new[] { outer, middle, inner }.Zip(widths, static (style, width) => $"{style}; width: {width}px; --flag: {width};")];
        Assert.Equal([byNameAndSize], widths.Where(width => AppliesInNestedContainers($"main (width = {width}px)", styles)));
        Assert.Equal([byName], widths.Where(width => AppliesInNestedContainers($"main style(--flag: {width})", styles)));
    }

    // All of them have their type from the outermost, but only the next one has a height. That is up to its own
    // writing mode, so the search has to ask each. The rule is for the target alone, as a container that has
    // been searched for one itself is known already.
    [Fact]
    public void Container_That_Inherits_Its_Type_Has_The_Axis_Of_Its_Own_Writing_Mode()
    {
        const string horizontal = "container: inherit; writing-mode: horizontal-tb; width: 100px; height: 100px;";
        var (engine, target) = BuildStyleScoped(
            "@container main (height = 200px) { #target { color: rgb(1, 2, 3); } }",
            "container: main / inline-size; width: 300px; height: 300px;",
            "container: inherit; writing-mode: vertical-rl; width: 200px; height: 200px;",
            horizontal,
            horizontal);
        target.Id = "target";

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    // The property a name refers to can come from a rule for a container further out.
    [Fact]
    public void Name_Can_Refer_To_A_Property_From_A_Container_Rule()
    {
        var (engine, card) = BuildStyleScoped(
            "div div { container-name: var(--n); } @container (min-width: 50px) { div { --n: main; } } " +
            "@container main { p { color: rgb(1, 2, 3); } }",
            "container-type: inline-size; width: 100px;");
        var target = card.OwnerDocument!.CreateElement("p");
        card.AppendChild(target);

        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
    }

    // A registered property has its initial value where none is declared. The cascade alone is asked for, which
    // comes to the query before any style of the container has been computed.
    [Theory]
    [InlineData("", true)]
    [InlineData("--n: other;", false)]
    public void Name_Can_Refer_To_A_Registered_Property(string declaration, bool applies)
    {
        var (engine, target) = BuildStyleScoped(
            "@property --n { syntax: \"*\"; inherits: false; initial-value: main; } @container main { div { color: rgb(1, 2, 3); } }",
            declaration + "container-name: var(--n);");

        Assert.Equal(applies, engine.GetCascadedDeclaredValues(target).ContainsKey("color"));
    }

    // Nesting past the engine's limit is a condition it gives up on.
    [Theory]
    [InlineData(20, true)]
    [InlineData(60, null)]
    public void Nesting_Past_The_Limit_Is_Unknown(int depth, bool? answer) =>
        AssertAnswer(new string('(', depth) + "min-width: 50px" + new string(')', depth), answer);

    // Without a container for the axis there is nothing to ask, and neither the condition nor its
    // negation applies. The outcomes are Chromium's.
    [Theory]
    [InlineData("", "(min-width: 500px)", null)]
    [InlineData("", "(width)", null)]
    [InlineData("", "(min-height: 500px)", null)]
    [InlineData("container-type: normal; width: 100px;", "(min-width: 500px)", null)]
    [InlineData("container-type: inline-size; width: 100px; height: 100px;", "(min-width: 500px)", false)]
    [InlineData("container-type: inline-size; width: 100px; height: 100px;", "(min-height: 500px)", null)]
    [InlineData("container-type: inline-size; width: 100px; height: 100px;", "(50px < block-size < 150px)", null)]
    [InlineData("container-type: inline-size; width: 100px; height: 100px;", "(height)", null)]
    [InlineData("container-type: size; width: 100px; height: 100px;", "(min-height: 500px)", false)]
    [InlineData("container-type: size; width: 100px; height: 100px;", "(min-height: 50px)", true)]
    // A container without the height is none for the width in the same query either.
    [InlineData("container-type: inline-size; width: 100px; height: 100px;", "((min-width: 50px) or (min-height: 50px))", null)]
    [InlineData("container-type: inline-size; width: 100px; height: 100px;", "((min-width: 500px) and (min-height: 50px))", null)]
    [InlineData("container-type: inline-size; width: 100px; height: 100px;", "((min-width: 500px) and (orientation: portrait))", null)]
    // Every element is a container for a style query.
    [InlineData("--flag: on;", "style(--flag: off)", false)]
    [InlineData("--flag: on;", "(style(--flag: on) and (min-width: 500px))", null)]
    public void Size_Without_A_Container_Is_Unknown(string container, string query, bool? answer) =>
        AssertAnswer(query, answer, container);

    // A height is asked of the nearest container that has one, past an inline-size container. The
    // outcomes are Chromium's.
    [Theory]
    [InlineData("container-type: size; container-name: card;", "(min-height: 200px)", true)]
    [InlineData("container-type: size; container-name: card;", "not (min-height: 200px)", false)]
    [InlineData("container-type: size; container-name: card;", "(min-width: 500px) and (min-height: 200px)", true)]
    [InlineData("container-type: size; container-name: card;", "not ((min-width: 500px) and (min-height: 200px))", false)]
    [InlineData("container-type: size; container-name: card;", "(min-height: 500px)", false)]
    [InlineData("container-type: size; container-name: card;", "not (min-height: 500px)", true)]
    [InlineData("container-type: size; container-name: card;", "card (min-height: 200px)", true)]
    [InlineData("container-type: size; container-name: card;", "card not (min-height: 500px)", true)]
    [InlineData("container-type: size; container-name: card;", @"c\61rd (min-height: 200px)", true)]
    [InlineData("container-type: size; container-name: other;", "card (min-height: 200px)", false)]
    [InlineData("container-type: size; container-name: other;", "card not (min-height: 500px)", false)]
    [InlineData("container-type: inline-size; container-name: card;", "(min-height: 200px)", false)]
    [InlineData("container-type: inline-size; container-name: card;", "not (min-height: 500px)", false)]
    [InlineData("container-type: inline-size; container-name: card;", "(min-width: 500px) or (min-height: 200px)", false)]
    [InlineData("container-name: card;", "card not (min-height: 500px)", false)]
    [InlineData("container-name: card;", "card not (min-width: 500px)", true)]
    public void Height_Is_Missing_Only_If_No_Container_Further_Out_Has_One(
        string outerStyle, string query, bool applies) =>
        Assert.Equal(applies, AppliesInNestedContainers(
            query,
            outerStyle + "width: 800px; height: 300px;",
            "container-type: inline-size; container-name: card; width: 100px;"));

    // Whether a rule under the query applies to an element in the containers, the outermost first.
    private static bool AppliesInNestedContainers(string prelude, params string[] containers)
    {
        var (engine, target) = BuildStyleScoped(
            $"div {{ color: rgb(9, 9, 9); }} @container {prelude} {{ div {{ color: rgb(1, 2, 3); }} }}",
            containers);
        return ColorOf(engine, target) == "rgb(1, 2, 3)";
    }

    private static void AssertAnswerInNestedContainers(string query, bool? answer, params string[] containers)
    {
        Assert.Equal(answer == true, AppliesInNestedContainers(query, containers));
        Assert.Equal(answer == false, AppliesInNestedContainers($"not {query}", containers));
    }

    private const string SizeContainer = "container-type: size; width: 800px; height: 300px;";
    private const string WidthContainer = "container-type: inline-size; width: 100px;";

    // One container is asked for every size in a query: the nearest that has all the axes it needs. With
    // a height in the query that is the outer one, 800px by 300px, and without one the inner one, which
    // is 100px wide.
    [Theory]
    [InlineData("(min-width: 500px)", false)]
    [InlineData("((min-width: 50px) and (inline-size < 200px))", true)]
    [InlineData("((min-width: 500px) or (min-height: 500px))", true)]
    [InlineData("((min-height: 500px) or (min-width: 500px))", true)]
    [InlineData("((max-width: 200px) or (min-height: 500px))", false)]
    [InlineData("((max-width: 200px) and (min-height: 200px))", false)]
    [InlineData("((min-width: 500px) and (height))", true)]
    [InlineData("((inline-size > 500px) and (200px < BLOCK-SIZE < 400px))", true)]
    [InlineData("((min-width: 500px) and (not ((max-width: 200px) or (not (max-height: 300px)))))", true)]
    // A height counts also if the engine cannot read its bound, and so do the features that take both
    // axes. It does not evaluate those, but the width next to them is the outer container's all the same.
    [InlineData("((min-width: 500px) or (height > 1cap))", true)]
    [InlineData("((min-width: 500px) or (orientation: portrait))", true)]
    [InlineData("((max-width: 200px) and (orientation: portrait))", false)]
    [InlineData("((min-width: 500px) and (orientation: landscape))", null)]
    [InlineData("((min-width: 500px) or (min-aspect-ratio: 9/1))", true)]
    [InlineData("((max-width: 200px) or (aspect-ratio < 1/1))", null)]
    [InlineData("((max-width: 200px) or (orientation))", null)]
    // What is no size feature needs no axis.
    [InlineData("((max-width: 200px) or (foo: 1))", true)]
    [InlineData("((max-width: 200px) or scroll-state(stuck: top))", true)]
    [InlineData("((max-width: 200px) or ((min-height: 200px) and))", true)]
    public void Every_Size_In_A_Query_Is_Asked_Of_One_Container(string query, bool? answer) =>
        AssertAnswerInNestedContainers(query, answer, SizeContainer, WidthContainer);

    // A list is several queries: each condition in it has a container of its own, with the axes it needs
    // itself.
    [Theory]
    [InlineData("(min-width: 500px), (min-height: 500px)", false)]
    [InlineData("(max-width: 200px), (min-height: 500px)", true)]
    [InlineData("(min-height: 500px), (max-width: 200px)", true)]
    [InlineData("(min-width: 500px), (min-height: 200px)", true)]
    public void A_Height_In_A_List_Moves_Only_Its_Own_Condition(string prelude, bool applies) =>
        Assert.Equal(applies, AppliesInNestedContainers(prelude, SizeContainer, WidthContainer));

    // Of several that have the axes and the name, it is the nearest.
    [Theory]
    [InlineData("(min-height: 500px)", false)]
    [InlineData("not (min-height: 500px)", true)]
    [InlineData("b (min-height: 500px)", false)]
    [InlineData("a (min-height: 500px)", true)]
    [InlineData("a not (min-height: 500px)", false)]
    [InlineData("a (min-width: 850px) and (min-height: 500px)", true)]
    [InlineData("a (min-width: 850px)", false)]
    public void The_Nearest_Container_With_The_Name_And_The_Axes_Is_Asked(string query, bool applies) =>
        Assert.Equal(applies, AppliesInNestedContainers(
            query,
            "container-type: size; container-name: a; width: 900px; height: 700px;",
            "container-type: size; container-name: b; width: 800px; height: 300px;",
            "container-type: inline-size; container-name: a b; width: 400px;",
            "container-type: inline-size; container-name: a; width: 100px;"));

    // A style query is asked of the nearest element, also where the sizes next to it are not, and its
    // property is no size feature, whatever its name. Chromium asks one container for all of them.
    [Theory]
    [InlineData("(style(--flag: inner) and (min-height: 200px))", true)]
    [InlineData("(style(--flag: outer) and (min-height: 200px))", false)]
    [InlineData("(style(--flag: inner) and (min-width: 500px) and (min-height: 200px))", true)]
    [InlineData("(style(--flag: inner) and (max-width: 200px))", true)]
    [InlineData("(style(--height: 1px) or (max-width: 200px))", true)]
    public void A_Style_Query_Keeps_Its_Container_Next_To_A_Height(string query, bool answer) =>
        AssertAnswerInNestedContainers(
            query, answer, SizeContainer + "--flag: outer;", WidthContainer + "--flag: inner;");

    // Only a query for a height goes past an inline-size container to find its own. Going up to the root
    // for every query made a deep tree with many container rules slower to style. Whether an ancestor
    // declares a writing mode has to be found out too, but not from its cascade where no rule declares one.
    [Theory]
    [InlineData("(min-width: 500px)", 1)]
    [InlineData("((min-width: 50px) and (max-width: 200px))", 1)]
    [InlineData("(min-height: 200px)", 3)]
    [InlineData("((min-width: 500px) and (min-height: 200px) and (max-height: 400px))", 3)]
    public void No_More_Elements_Are_Searched_Than_The_Query_Needs(string query, int expected)
    {
        AssertSearched(expected, query, SizeContainer, WidthContainer);
        AssertSearched(expected, query,
            "container-type: size; inline-size: 800px; block-size: 300px;",
            "container-type: inline-size; inline-size: 100px;");
    }

    private static void AssertSearched(int expected, string query, string outer, string inner)
    {
        var (_, target) = BuildStyleScoped("", "color: red;", outer, "color: red;", inner);
        target.SetAttribute("id", "target");

        // The search needs the cascade of each element on its way, once, and each asks about its :hover rule.
        var state = new HoverQuestions();
        var engine = new CssStyleEngine(state);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            $":hover {{ color: red; }} @container {query} {{ #target {{ color: rgb(1, 2, 3); }} }}"));
        engine.GetCascadedDeclaredValues(target);

        Assert.Equal(expected, state.Elements.Count(element => !ReferenceEquals(element, target)));
    }

    /// <summary>The elements that a :hover rule was tested against, once for each time it was.</summary>
    private sealed class HoverQuestions : ICssSelectorStateProvider
    {
        public List<DomElement> Elements { get; } = [];

        public CssUserActionState GetUserActionState(DomElement element)
        {
            Elements.Add(element);
            return CssUserActionState.None;
        }
    }

    // ──────── containers that have container queries themselves ────────
    // A query needs the cascade of its container, and where that has rules in an @container as well, it needs the one of
    // the next container first, and so on up to the root.

    // With a call for each, the depth of the tree was limited by the stack. How much of that a call takes is up to the
    // JIT, so this counts the calls. An overflow would end the process.
    [Theory]
    [InlineData("div", "div { container-type: inline-size; width: 100px; } @container (min-width: 1px) { div { color: red; } }", true)]
    [InlineData("div", "div { --a: 1; } @container style(--a: 1) { div { color: red; } }", true)]
    [InlineData("div", "div { container-name: main; } @container main { div { color: red; } }", true)]
    [InlineData("div", "div { container: main / inline-size; width: 100px; } @container none-such, main (width = 100px) { @container (width > 1px) { div { color: red; } } }", true)]
    [InlineData("div", "div { --w: 100px; container-type: inline-size; width: var(--w); } @container (width = 100px) { div { color: red; } }", true)]
    [InlineData("div", "div { container-type: inline-size; height: 9px; writing-mode: vertical-rl; } @container (height = 9px) { div { color: red; margin-inline: 1px; } }", true)]
    // A container of another name or axis is passed by, and so is an element that is none. These have no rules in an
    // @container, and the elements between them have.
    [InlineData("span", "@container (min-width: 1px) { div { color: red; } }", false)]
    [InlineData("span", "span { container: other / inline-size; width: 9px; } @container main (min-width: 1px) { div { color: red; } }", false)]
    [InlineData("span", "span { container-type: inline-size; width: 9px; } @container (min-height: 1px) { div { color: red; } }", false)]
    [InlineData("span", "span { container-type: inherit; } @container (min-width: 1px) { div { color: red; } }", false)]
    public void A_Query_Takes_No_Call_For_Every_Level(string between, string css, bool applies)
    {
        const int Levels = 150;
        var few = MostFrames(depth: 10);
        var many = MostFrames(depth: 10 + Levels);

        // What is inlined can change in between, which makes a difference of some frames.
        Assert.InRange(many - few, -Levels / 4, Levels / 4);

        // The most calls that were open at once when the engine asked for an inline style.
        int MostFrames(int depth)
        {
            var innermost = Nest([.. Enumerable.Range(0, depth).Select(level => level % 2 == 0 ? between : "div")])[^1];
            var engine = new CssStyleEngine();
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
            var frames = 0;
            engine.SetInlineStyleSource(_ =>
            {
                frames = Math.Max(frames, new System.Diagnostics.StackTrace().FrameCount);
                return null;
            });

            Assert.Equal(applies, engine.GetCascadedStyle(innermost, includeInlineStyle: true).ContainsKey("color"));
            return frames;
        }
    }

    // The query of the innermost element has to wait twice, and the one of the element around it once. What they pass by
    // is not computed again for that, and nothing is that is further out than the container.
    [Fact]
    public void An_Ancestor_That_A_Query_Waits_For_Is_Computed_Once()
    {
        var elements = Nest("div", "div", "section", "div", "p", "div");
        var state = new HoverQuestions();
        var engine = new CssStyleEngine(state);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            ":hover { color: green; } section { container-type: inline-size; width: 100px; } " +
            "@container (width = 100px) { div { color: red; } }"));

        Assert.Equal("red", engine.GetCascadedDeclaredValues(elements[^1])["color"]);

        // From the innermost one up, as a :hover rule comes before those that wait.
        Assert.Equal([elements[6], elements[5], elements[4], elements[3]], state.Elements);
    }

    // The container has its width from an element that has to wait itself. Until it has that, it is none to remember.
    [Fact]
    public void A_Container_That_Waits_For_Its_Size_Gets_It()
    {
        var elements = Nest("div", "div", "section", "div");
        elements[2].SetAttribute("style", "width: 100px;");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "section { container-type: inline-size; width: inherit; } @container (width = 100px) { div { color: red; } }"));

        Assert.Equal("red", engine.GetCascadedDeclaredValues(elements[^1]).GetValueOrDefault("color"));
    }

    // Matching a selector can make the host change the style sheets. A cascade that has begun by then goes on with the
    // rules that it has begun with, also one that waits for the other in which it happens, and what its query has passed
    // by stays so. One that begins later has the new rules. To compute the ancestors first, from the root down, would
    // give another answer. Whatever it is, it is not remembered.
    [Theory]
    [InlineData(1, "red")]
    [InlineData(2, "red")]
    [InlineData(3, null)] // That is the section. The query comes to the container behind it after the change.
    public void A_Cascade_That_Waits_Keeps_Its_Rules_When_The_Host_Changes_The_Sheets(int changedAt, string? color)
    {
        var elements = Nest("div", "div", "section", "div");
        var state = new SheetChange();
        var engine = new CssStyleEngine(state);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "@container (width = 100px) { div { color: red; } } :hover { color: green; } " +
            "div { container-type: inline-size; width: 100px; }"));
        state.Asked = element =>
        {
            if (!ReferenceEquals(element, elements[changedAt]))
                return;

            state.Asked = null;
            engine.ClearStyleSheets();
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(
                "div { color: blue; } section { container-type: inline-size; width: 9px; }"));
        };

        Assert.Equal(color, engine.GetCascadedDeclaredValues(elements[^1]).GetValueOrDefault("color"));
        Assert.Null(state.Asked);
        foreach (var element in new[] { elements[1], elements[2], elements[4] })
            Assert.Equal("blue", engine.GetCascadedDeclaredValues(element).GetValueOrDefault("color"));
    }

    private sealed class SheetChange : ICssSelectorStateProvider
    {
        public Action<DomElement>? Asked { get; set; }

        public CssUserActionState GetUserActionState(DomElement element)
        {
            Asked?.Invoke(element);
            return CssUserActionState.None;
        }
    }

    /// <summary>An <c>html</c> with these elements, each in the one before. The first of the result is the <c>html</c>.</summary>
    private static DomElement[] Nest(params string[] names)
    {
        var document = new DomDocument();
        var elements = new List<DomElement> { document.CreateElement("html") };
        document.AppendChild(elements[0]);
        foreach (var name in names)
        {
            var element = document.CreateElement(name);
            elements[^1].AppendChild(element);
            elements.Add(element);
        }

        return [.. elements];
    }

    // ──────── the writing mode of the container ────────
    // In a vertical writing mode the inline axis is the vertical one, so that an inline-size container has
    // a height and no width. The answers are Chromium's.

    private const string VerticalContainer =
        "container-type: inline-size; writing-mode: vertical-rl; width: 100px; height: 100px;";

    [Theory]
    [InlineData("(max-height: 200px)", true)]
    [InlineData("(min-height: 200px)", false)]
    [InlineData("(min-width: 500px)", true)]
    [InlineData("(max-width: 200px)", false)]
    public void Inline_Size_Container_In_A_Vertical_Writing_Mode_Has_A_Height_And_No_Width(string query, bool answer) =>
        AssertAnswerInNestedContainers(query, answer, SizeContainer, VerticalContainer);

    // Without another container there is no width to ask for.
    [Theory]
    [InlineData("(max-height: 200px)", true)]
    [InlineData("(max-width: 200px)", null)]
    [InlineData("((max-height: 200px) or (max-width: 200px))", null)]
    [InlineData("((max-height: 200px) or (orientation: portrait))", null)]
    public void Width_Is_Unknown_In_A_Vertical_Inline_Size_Container(string query, bool? answer) =>
        AssertAnswer(query, answer, VerticalContainer);

    // What a query needs of a container is up to the container: its width and its inline size are one axis
    // in a horizontal writing mode and two in a vertical one. Every length differs, so that the answer
    // tells which container was asked, and on which axis.
    [Theory]
    // The outer one is 800px by 300px and has both axes, the inner one is vertical, 110px by 120px.
    [InlineData("size", "(height = 120px)", true)]
    [InlineData("size", "(width = 800px)", true)]
    [InlineData("size", "(inline-size = 120px)", true)]
    [InlineData("size", "(block-size = 300px)", true)]
    [InlineData("size", "((height = 120px) and (inline-size = 120px))", true)]
    [InlineData("size", "((width = 800px) and (inline-size = 800px))", true)]
    [InlineData("size", "((height = 300px) and (block-size = 300px))", true)]
    [InlineData("size", "((width = 800px) and (height = 300px))", true)]
    [InlineData("size", "((inline-size = 800px) and (block-size = 300px))", true)]
    [InlineData("size", "((height = 120px) or (orientation: portrait))", null)]
    // Both have their inline axis only, which is not the same one.
    [InlineData("inline-size", "(width = 800px)", true)]
    [InlineData("inline-size", "((width = 800px) and (inline-size = 800px))", true)]
    [InlineData("inline-size", "((height = 120px) and (inline-size = 120px))", true)]
    [InlineData("inline-size", "((width = 800px) and (height = 120px))", null)]
    [InlineData("inline-size", "((width = 800px) and (block-size = 300px))", null)]
    [InlineData("inline-size", "(block-size = 110px)", null)]
    public void The_Axes_A_Query_Needs_Are_Those_Of_Each_Containers_Own_Writing_Mode(
        string outerType, string query, bool? answer) =>
        AssertAnswerInNestedContainers(query, answer,
            $"container-type: {outerType}; width: 800px; height: 300px;",
            "container-type: inline-size; writing-mode: vertical-rl; width: 110px; height: 120px;");

    // The other way round, with a horizontal container in a vertical one.
    [Theory]
    [InlineData("(width = 110px)", true)]
    [InlineData("(height = 300px)", true)]
    [InlineData("(inline-size = 110px)", true)]
    [InlineData("((width = 110px) and (inline-size = 110px))", true)]
    [InlineData("((height = 300px) and (inline-size = 300px))", true)]
    [InlineData("((width = 110px) and (height = 300px))", null)]
    public void A_Height_Is_Asked_Of_A_Vertical_Container_Further_Out(string query, bool? answer) =>
        AssertAnswerInNestedContainers(query, answer,
            "container-type: inline-size; writing-mode: vertical-rl; width: 800px; height: 300px;",
            "container-type: inline-size; writing-mode: horizontal-tb; width: 110px; height: 120px;");

    // A size container has all the axes, and its writing mode still says which is which.
    [Theory]
    [InlineData("vertical-rl", "((inline-size = 120px) and (block-size = 110px))")]
    [InlineData("vertical-rl", "((width = 110px) and (height = 120px))")]
    [InlineData("horizontal-tb", "((inline-size = 110px) and (block-size = 120px))")]
    [InlineData("horizontal-tb", "((width = 110px) and (height = 120px))")]
    public void Logical_Sizes_Of_A_Size_Container_Follow_Its_Writing_Mode(string writingMode, string query) =>
        AssertAnswerInNestedContainers(query, true,
            SizeContainer, $"container-type: size; writing-mode: {writingMode}; width: 110px; height: 120px;");

    [Theory]
    [InlineData("(width = 100px)", true)]
    [InlineData("(height = 500px)", true)]
    [InlineData("b (width = 800px)", true)]
    [InlineData("b (height = 500px)", true)]
    [InlineData("c (height = 700px)", true)]
    [InlineData("c (width >= 0px)", false)]
    public void The_Nearest_Container_With_The_Name_And_The_Axis_Is_Asked(string query, bool applies) =>
        Assert.Equal(applies, AppliesInNestedContainers(query,
            "container-type: inline-size; container-name: c; writing-mode: vertical-rl; width: 900px; height: 700px;",
            "container-type: inline-size; container-name: b; writing-mode: horizontal-tb; width: 800px; height: 300px;",
            "container-type: inline-size; container-name: a b; writing-mode: vertical-lr; width: 400px; height: 500px;",
            "container-type: inline-size; container-name: a; writing-mode: horizontal-tb; width: 100px; height: 200px;"));

    // A container that is vertical is asked for its height, one that is horizontal for its width.
    private const string AsksForTheTurnedAxis =
        "@container (height = 120px) { #target { color: rgb(1, 2, 3); } } " +
        "@container (width = 110px) { #target { color: rgb(4, 5, 6); } } ";

    private static (CssStyleEngine Engine, DomElement Target) BuildTurned(string css, params string[] ancestorsAndContainer)
    {
        ancestorsAndContainer[^1] = "container-type: inline-size; width: 110px; height: 120px; " + ancestorsAndContainer[^1];
        var (engine, target) = BuildStyleScoped(css + AsksForTheTurnedAxis, ancestorsAndContainer);
        target.SetAttribute("id", "target");
        engine.UpdateEnvironment(Viewport);
        return (engine, target);
    }

    // Asked twice: of an engine that knows nothing of the ancestors yet, and with their styles computed.
    private static void AssertTurned(CssStyleEngine engine, DomElement target, bool vertical)
    {
        var expected = vertical ? "rgb(1, 2, 3)" : "rgb(4, 5, 6)";
        Assert.Equal(expected, engine.GetCascadedDeclaredValues(target).GetValueOrDefault("color"));
        engine.InvalidateComputedStyleCaches();
        Assert.Equal(expected, ColorOf(engine, target));
    }

    [Theory]
    // What the container declares.
    [InlineData(true, "", "", "writing-mode: vertical-rl;")]
    [InlineData(true, "", "", "writing-mode: vertical-lr;")]
    [InlineData(true, "", "", "writing-mode: sideways-rl;")]
    [InlineData(true, "", "", "writing-mode: sideways-lr;")]
    [InlineData(true, "", "", "WRITING-MODE: Vertical-RL;")]
    [InlineData(true, "", "", "-webkit-writing-mode: vertical-rl;")]
    [InlineData(false, "", "", "writing-mode: horizontal-tb;")]
    [InlineData(false, "", "", "")]
    [InlineData(false, "", "writing-mode: vertical-rl;", "writing-mode: horizontal-tb;")]
    [InlineData(false, "", "writing-mode: vertical-rl;", "writing-mode: initial;")]
    // A legacy keyword is a declaration too, and a horizontal one is not what the parent has.
    [InlineData(true, "", "", "writing-mode: tb;")]
    [InlineData(true, "", "", "writing-mode: tb-rl;")]
    [InlineData(false, "", "writing-mode: vertical-rl;", "writing-mode: lr;")]
    [InlineData(false, "", "writing-mode: vertical-rl;", "writing-mode: lr-tb;")]
    [InlineData(false, "", "writing-mode: vertical-rl;", "writing-mode: rl;")]
    [InlineData(false, "", "writing-mode: vertical-rl;", "writing-mode: RL-TB;")]
    [InlineData(true, "", "writing-mode: tb-rl;", "")]
    [InlineData(false, "writing-mode: vertical-rl;", "writing-mode: lr-tb;", "")]
    [InlineData(false, "--mode: lr-tb;", "writing-mode: vertical-rl;", "writing-mode: var(--mode);")]
    // What pages declare for old Internet Explorer does not count.
    [InlineData(false, "", "", "-ms-writing-mode: tb-rl;")]
    [InlineData(true, "", "writing-mode: vertical-rl;", "-ms-writing-mode: lr-tb;")]
    // Otherwise it is what the parent has, also where the declaration comes to that or is invalid.
    [InlineData(true, "", "writing-mode: vertical-rl;", "")]
    [InlineData(true, "", "WRITING-MODE: Vertical-RL;", "")]
    [InlineData(true, "", "writing-mode: vertical-rl;", "writing-mode: inherit;")]
    [InlineData(true, "", "writing-mode: vertical-rl;", "writing-mode: unset;")]
    [InlineData(true, "", "writing-mode: vertical-rl;", "writing-mode: revert;")]
    [InlineData(true, "", "writing-mode: vertical-rl;", "writing-mode: revert-layer;")]
    [InlineData(true, "", "writing-mode: vertical-rl;", "writing-mode: bogus;")]
    [InlineData(true, "", "writing-mode: vertical-rl;", "writing-mode: var(--missing);")]
    // Of the ancestors, the nearest that declares one counts.
    [InlineData(true, "writing-mode: vertical-rl;", "", "")]
    [InlineData(true, "writing-mode: vertical-rl;", "writing-mode: unset;", "")]
    [InlineData(true, "writing-mode: horizontal-tb;", "writing-mode: vertical-rl;", "")]
    [InlineData(false, "writing-mode: vertical-rl;", "writing-mode: horizontal-tb;", "")]
    [InlineData(false, "writing-mode: vertical-rl;", "writing-mode: initial;", "")]
    // By way of a custom property, which inherits too.
    [InlineData(true, "--mode: vertical-rl;", "", "writing-mode: var(--mode);")]
    [InlineData(true, "--mode: vertical-rl;", "writing-mode: var(--mode);", "")]
    [InlineData(true, "", "", "writing-mode: var(--missing, vertical-rl);")]
    [InlineData(false, "writing-mode: vertical-rl; --mode: horizontal-tb;", "", "writing-mode: var(--mode);")]
    public void The_Writing_Mode_Of_A_Container_Is_Declared_Or_Inherited(
        bool vertical, string outer, string parent, string container)
    {
        var (engine, target) = BuildTurned("", outer, parent, container);
        AssertTurned(engine, target, vertical);
    }

    [Theory]
    [InlineData(true, "html { writing-mode: vertical-rl; }")]
    [InlineData(true, "html { -webkit-writing-mode: vertical-rl; }")]
    [InlineData(false, "html { writing-mode: vertical-rl; } html > div { writing-mode: horizontal-tb; }")]
    [InlineData(true, "@media (min-width: 500px) { html { writing-mode: vertical-rl; } }")]
    [InlineData(false, "@media (max-width: 500px) { html { writing-mode: vertical-rl; } }")]
    // The container is turned by a query of its own, which asks the outer one, 800px wide.
    [InlineData(true, "@container (min-width: 500px) { div { writing-mode: vertical-rl; } }")]
    [InlineData(false, "@container (max-width: 500px) { div { writing-mode: vertical-rl; } }")]
    // The writing mode of the element that asks does not matter.
    [InlineData(false, "#target { writing-mode: vertical-rl; }")]
    public void The_Writing_Mode_Of_A_Container_Can_Come_From_A_Sheet(bool vertical, string css)
    {
        var (engine, target) = BuildTurned(css, SizeContainer, "");
        AssertTurned(engine, target, vertical);
    }

    // The inline style of an ancestor is what the host says it is, and that need not be in its `style`
    // attribute. A host that changes it may clear the results of only the elements that this reaches.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_Inherited_Writing_Mode_Comes_From_The_Inline_Source(bool clearsOnlyWhatIsReached)
    {
        var (engine, target) = BuildTurned("", "", "", "");
        var container = target.ParentElement!;
        var ancestor = container.ParentElement!.ParentElement!;
        var inline = "writing-mode: vertical-rl;";
        engine.SetInlineStyleSource(element =>
            ReferenceEquals(element, ancestor) ? inline : element.GetAttribute("style"));
        AssertTurned(engine, target, vertical: true);

        inline = "writing-mode: horizontal-tb;";
        if (clearsOnlyWhatIsReached)
        {
            engine.InvalidateComputedStyleCaches(
                new HashSet<DomElement> { ancestor, container.ParentElement!, container, target });
        }
        else
        {
            engine.InvalidateComputedStyleCaches();
        }

        AssertTurned(engine, target, vertical: false);
    }

    [Fact]
    public void A_Change_Of_An_Inherited_Writing_Mode_Is_Followed()
    {
        var (engine, target) = BuildTurned("", "", "", "");
        var outer = target.ParentElement!.ParentElement!.ParentElement!;
        AssertTurned(engine, target, vertical: false);

        outer.SetAttribute("style", "writing-mode: vertical-rl;");
        AssertTurned(engine, target, vertical: true);

        outer.SetAttribute("style", "color: red;");
        AssertTurned(engine, target, vertical: false);

        // The first rule for one, in sheets that had none.
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(".turned { writing-mode: vertical-rl; }"));
        AssertTurned(engine, target, vertical: false);

        outer.SetAttribute("class", "turned");
        AssertTurned(engine, target, vertical: true);
    }

    // Which rules apply is up to the render mode, and nothing is cleared where that changes.
    [Fact]
    public void An_Inherited_Writing_Mode_Is_Not_Served_In_Another_Render_Mode()
    {
        var (engine, target) = BuildTurned("@media print { html { writing-mode: vertical-rl; } }", "", "", "");
        Assert.Equal("rgb(4, 5, 6)", ColorOf(engine, target));
        using (CssPagedMedia.Pin(480, 288))
            Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));
        Assert.Equal("rgb(4, 5, 6)", ColorOf(engine, target));
    }

    // The ancestor's writing mode changes while it is read. The host has said so, and the old one must not
    // be remembered.
    [Fact]
    public void A_Writing_Mode_Found_Across_An_Invalidation_Is_Not_Cached()
    {
        var (engine, target) = BuildTurned("", "", "", "");
        var ancestor = target.ParentElement!.ParentElement!.ParentElement!;
        var inline = "color: red;";
        engine.SetInlineStyleSource(element =>
        {
            if (!ReferenceEquals(element, ancestor))
                return element.GetAttribute("style");

            var read = inline;
            if (inline != "writing-mode: vertical-rl;")
            {
                inline = "writing-mode: vertical-rl;";
                engine.InvalidateComputedStyleCaches();
            }

            return read;
        });

        engine.GetCascadedDeclaredValues(target);
        Assert.Equal("writing-mode: vertical-rl;", inline);

        Assert.Equal("rgb(1, 2, 3)", engine.GetCascadedDeclaredValues(target).GetValueOrDefault("color"));
    }

    // To find out whether an ancestor declares a writing mode takes a walk up to the root where none does.
    // Each is asked once, however many containers and queries there are, and in whatever order they come,
    // and all that inherit from it have what it said.
    [Theory]
    [InlineData("", false, false)]
    [InlineData("", false, true)]
    [InlineData("html { writing-mode: vertical-rl; }", true, false)]
    [InlineData("html { writing-mode: vertical-rl; }", true, true)]
    public void Each_Ancestor_Is_Asked_For_Its_Writing_Mode_Once(string css, bool vertical, bool innermostFirst)
    {
        // 20 levels of three containers with an element in each, the next level in the last of them.
        var document = new DomDocument();
        var parent = document.CreateElement("html");
        document.AppendChild(parent);
        var inside = new List<DomElement>();
        for (var level = 0; level < 20; level++)
        {
            var root = parent;
            for (var i = 0; i < 3; i++)
            {
                parent = document.CreateElement("div");
                parent.SetAttribute("style", "container-type: inline-size; width: 110px; height: 120px;");
                root.AppendChild(parent);
                inside.Add(document.CreateElement("p"));
                parent.AppendChild(inside[^1]);
            }
        }

        if (innermostFirst)
            inside.Reverse();

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css +
            "@container (width = 110px) { p { color: rgb(4, 5, 6); } } " +
            "@container (height = 120px) { p { color: rgb(1, 2, 3); } } " +
            "@container (inline-size > 0px) { p { margin: 1px; } }"));
        foreach (var element in inside)
        {
            Assert.Equal(vertical ? "rgb(1, 2, 3)" : "rgb(4, 5, 6)",
                engine.GetCascadedDeclaredValues(element).GetValueOrDefault("color"));
        }

        // The root and the 60 containers.
        Assert.Equal(61, engine.FlowResolutionCount);
    }

    // The size on the inline axis needs layout, as a width does in a horizontal writing mode.
    [Theory]
    [InlineData("(min-height: 50px)", false)]
    [InlineData("(inline-size)", false)]
    [InlineData("(width = 800px)", true)]
    public void Height_That_Needs_Layout_Is_No_Match_In_A_Vertical_Writing_Mode(string query, bool answer)
    {
        const string container = "container-type: inline-size; writing-mode: vertical-rl; width: 100px;";
        AssertAnswerInNestedContainers(query, answer, SizeContainer, container);
        AssertAnswerInNestedContainers(query, answer, SizeContainer, container + "height: 50%;");
    }

    // A style query is asked of the nearest element, also where a width next to it is not.
    [Theory]
    [InlineData("(style(--flag: inner) and (width = 800px))", true)]
    [InlineData("(style(--flag: outer) and (width = 800px))", false)]
    [InlineData("(style(--flag: inner) and (height = 100px))", true)]
    public void A_Style_Query_Keeps_Its_Container_Next_To_A_Width(string query, bool answer) =>
        AssertAnswerInNestedContainers(
            query, answer, SizeContainer + "--flag: outer;", VerticalContainer + "--flag: inner;");

    [Fact]
    public void A_Pseudo_Element_Asks_Its_Element_On_The_Axis_That_One_Has()
    {
        var (engine, target) = BuildStyleScoped(
            "div::before { color: red; } @container (height = 120px) { #target::before { color: rgb(1, 2, 3); } } " +
            "@container (width = 800px) { #target::before { width: 1px; } }",
            SizeContainer);
        target.SetAttribute("id", "target");
        target.SetAttribute("style", "container-type: inline-size; writing-mode: vertical-rl; width: 110px; height: 120px;");

        var before = engine.GetCascadedDeclaredValues(target, "::before");
        Assert.Equal("rgb(1, 2, 3)", before.GetValueOrDefault("color"));
        Assert.Equal("1px", before.GetValueOrDefault("width"));
    }

    // ──────── a size declared with a logical property ────────
    // `inline-size` is another name for the width, or in a vertical writing mode for the height, and
    // `block-size` for the other one. A size declared with them was taken for one that needs layout. The
    // answers are Chromium's.

    [Theory]
    [InlineData("container-type: inline-size; inline-size: 300px;", "(min-width: 200px)", true)]
    [InlineData("container-type: inline-size; inline-size: 300px;", "(max-width: 200px)", false)]
    [InlineData("container-type: inline-size; inline-size: 300px;", "(min-height: 200px)", null)]
    [InlineData("container-type: size; block-size: 300px; width: 10px;", "(min-height: 200px)", true)]
    [InlineData("container-type: size; block-size: 300px; width: 10px;", "(min-width: 200px)", false)]
    [InlineData("container-type: size; block-size: 300px;", "(width = 300px)", false)] // which needs layout
    [InlineData("writing-mode: vertical-rl; container-type: inline-size; inline-size: 300px;", "(min-height: 200px)", true)]
    [InlineData("writing-mode: vertical-rl; container-type: inline-size; inline-size: 300px;", "(max-height: 200px)", false)]
    [InlineData("writing-mode: vertical-rl; container-type: inline-size; inline-size: 300px;", "(min-width: 200px)", null)]
    [InlineData("writing-mode: vertical-rl; container-type: size; block-size: 300px; height: 10px;", "(min-width: 200px)", true)]
    [InlineData("writing-mode: vertical-rl; container-type: size; block-size: 300px; height: 10px;", "(min-height: 200px)", false)]
    [InlineData("writing-mode: vertical-rl; container-type: size; block-size: 300px;", "(height = 300px)", false)]
    public void A_Size_Can_Be_Declared_With_A_Logical_Property(string container, string query, bool? answer) =>
        AssertAnswer(query, answer, container);

    // By the writing mode of the container, whether it declares that or inherits it.
    [Theory]
    [InlineData("horizontal-tb", 120, 110)]
    [InlineData("vertical-rl", 110, 120)]
    [InlineData("vertical-lr", 110, 120)]
    [InlineData("sideways-rl", 110, 120)]
    [InlineData("sideways-lr", 110, 120)]
    public void Declared_Logical_Sizes_Follow_The_Writing_Mode_Of_The_Container(string writingMode, int width, int height)
    {
        const string container = "container-type: size; inline-size: 120px; block-size: 110px;";
        foreach (var containers in new string[][]
        {
            ["", $"{container} writing-mode: {writingMode};"],
            [$"writing-mode: {writingMode};", container],
        })
        {
            AssertAnswerInNestedContainers($"((width = {width}px) and (height = {height}px))", true, containers);
            AssertAnswerInNestedContainers("((inline-size = 120px) and (block-size = 110px))", true, containers);
        }
    }

    // A physical and a logical name for the same size compete in the cascade as if they were one property.
    // Here `physical` and `logical` stand for each pair of them. Null is a size that needs layout.
    [Theory]
    // By order.
    [InlineData("", "physical: 300px; logical: 100px;", 100)]
    [InlineData("", "logical: 100px; physical: 300px;", 300)]
    [InlineData(".card { physical: 300px; } .card { logical: 100px; }", "", 100)]
    [InlineData(".card { logical: 100px; } .card { physical: 300px; }", "", 300)]
    // By specificity, whichever comes first, and by the inline style.
    [InlineData("#card { physical: 300px; } .card { logical: 100px; }", "", 300)]
    [InlineData("#card { logical: 100px; } .card { physical: 300px; }", "", 100)]
    [InlineData("#card { physical: 300px; }", "logical: 100px;", 100)]
    [InlineData("#card { logical: 100px; }", "physical: 300px;", 300)]
    // By importance.
    [InlineData("", "physical: 300px !important; logical: 100px;", 300)]
    [InlineData("", "logical: 100px !important; physical: 300px;", 100)]
    [InlineData(".card { physical: 300px !important; }", "logical: 100px;", 300)]
    [InlineData(".card { logical: 100px !important; }", "physical: 300px;", 100)]
    // By layer.
    [InlineData("@layer { #card { logical: 100px; } } .card { physical: 300px; }", "", 300)]
    [InlineData("@layer { #card { physical: 300px; } } .card { logical: 100px; }", "", 100)]
    [InlineData("@layer { .card { physical: 300px !important; } } .card { logical: 100px !important; }", "", 300)]
    [InlineData("@layer { .card { logical: 100px !important; } } .card { physical: 300px !important; }", "", 100)]
    // By scope, where the nearer one wins.
    [InlineData("@scope (#card) { :scope { physical: 300px; } } @scope (html) { .card { logical: 100px; } }", "", 300)]
    [InlineData("@scope (#card) { :scope { logical: 100px; } } @scope (html) { .card { physical: 300px; } }", "", 100)]
    // What needs layout wins like any other value, and what is invalid does not.
    [InlineData("", "physical: 300px; logical: auto;", null)]
    [InlineData("", "logical: auto; physical: 300px;", 300)]
    [InlineData("", "logical: 100px; physical: auto;", null)]
    [InlineData("", "physical: auto; logical: 100px;", 100)]
    [InlineData("", "physical: 300px; logical: 50%;", null)]
    [InlineData("", "physical: 300px; logical: initial;", null)]
    [InlineData("", "logical: 100px; physical: unset;", null)]
    [InlineData("", "physical: 300px; logical: 100;", 300)]
    [InlineData("", "physical: 300px; logical: bogus;", 300)]
    [InlineData("", "logical: 100px; physical: bogus;", 100)]
    [InlineData("", "physical: 300px; physical: 100% - 10px;", 300)]
    // A variable has won by the time that it turns out to be invalid.
    [InlineData("", "--w: 100px; physical: 300px; logical: var(--w);", 100)]
    [InlineData("", "--w: 100px; logical: var(--w); physical: 300px;", 300)]
    [InlineData("", "--w: 300px; logical: 100px; physical: var(--w);", 300)]
    [InlineData("", "physical: 300px; logical: var(--undefined);", null)]
    [InlineData("", "--w: 100; physical: 300px; logical: var(--w);", null)]
    [InlineData("@layer { .card { logical: var(--w); } } .card { physical: revert-layer; }", "--w: 100px;", 100)]
    // A `revert-layer` takes back both, and rolls back to either.
    [InlineData("@layer { .card { logical: 100px; } } .card { physical: revert-layer; }", "", 100)]
    [InlineData("@layer { .card { physical: 300px; } } .card { logical: revert-layer; }", "", 300)]
    [InlineData("@layer { .card { physical: 300px; } } .card { logical: 100px; } .card { physical: revert-layer; }", "", 300)]
    [InlineData("@layer { .card { logical: 100px; } } .card { physical: 300px; } .card { logical: revert-layer; }", "", 100)]
    [InlineData(".card { logical: 100px; }", "physical: revert-layer;", 100)]
    [InlineData(".card { physical: 300px; }", "logical: revert-layer;", 300)]
    [InlineData("", "physical: 300px; logical: revert-layer;", null)]
    public void A_Physical_And_A_Logical_Size_Compete_As_One_Property(string sheet, string inline, int? size)
    {
        foreach (var (physical, logical, writingMode) in new[]
        {
            ("width", "inline-size", "horizontal-tb"),
            ("height", "block-size", "horizontal-tb"),
            ("height", "inline-size", "vertical-rl"),
            ("width", "block-size", "vertical-rl"),
        })
        {
            foreach (var length in new[] { 300, 100 })
            {
                Assert.Equal(length == size, AppliesInCard($"({physical} = {length}px)"));
                Assert.Equal(length != size, AppliesInCard($"not ({physical} = {length}px)"));
                Assert.Equal(length == size, AppliesInCard($"({logical} = {length}px)"));
            }

            bool AppliesInCard(string prelude)
            {
                var (engine, target) = BuildStyleScoped(
                    $"{Named(sheet)} @container {prelude} {{ div {{ color: rgb(1, 2, 3); }} }}",
                    $"container-type: size; writing-mode: {writingMode}; {Named(inline)}");
                var card = target.ParentElement!;
                card.Id = "card";
                card.SetAttribute("class", "card");
                return ColorOf(engine, target) == "rgb(1, 2, 3)";
            }

            string Named(string css) => css.Replace("physical", physical).Replace("logical", logical);
        }
    }

    // In the other writing mode the same two are different sizes, and neither wins over the other.
    [Theory]
    [InlineData("width: 300px; inline-size: 100px;", "vertical-rl", 300, 100)]
    [InlineData("inline-size: 100px; width: 300px;", "vertical-rl", 300, 100)]
    [InlineData("height: 300px; block-size: 100px;", "vertical-rl", 100, 300)]
    [InlineData("height: 300px; inline-size: 100px;", "horizontal-tb", 100, 300)]
    [InlineData("block-size: 100px; width: 300px;", "horizontal-tb", 300, 100)]
    public void A_Physical_And_A_Logical_Size_On_Two_Axes_Both_Count(
        string sizes, string writingMode, int width, int height) =>
        AssertAnswer($"((width = {width}px) and (height = {height}px))", true,
            $"container-type: size; writing-mode: {writingMode}; {sizes}");

    // The origin and the context of a declaration count as well. Browsers have logical sizes for a dialog in
    // their own sheet, and a component can have one for its host. The page's width wins over both.
    [Theory]
    [InlineData("div { width: 300px; }", "div { inline-size: 100px; }", "", 300)]
    [InlineData("div { width: 300px; }", "", ":host { inline-size: 100px; }", 300)]
    [InlineData("div { width: 300px; }", "", ":host { inline-size: 100px !important; }", 100)]
    [InlineData("div { width: revert-layer; }", "", ":host { inline-size: 100px; }", 100)]
    [InlineData("div { width: revert-layer; }", "div { inline-size: 100px; }", "", 100)]
    public void A_Width_Of_The_Page_Competes_With_Logical_Sizes_From_Elsewhere(
        string page, string userAgent, string shadowTree, int width)
    {
        foreach (var length in new[] { 300, 100 })
        {
            var (engine, target) = BuildStyleScoped(
                $"{page} @container (width = {length}px) {{ div {{ color: rgb(1, 2, 3); }} }}", "container-type: size;");
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(userAgent), CssOrigin.UserAgent);
            engine.AddStyleSheet(
                new CssParser().ParseStyleSheet(shadowTree), target.ParentElement!.AttachShadow(DomShadowRootMode.Open));

            Assert.Equal(length == width, ColorOf(engine, target) == "rgb(1, 2, 3)");
        }
    }

    // Which axis a logical size is on is up to the writing mode, and to find that can take a walk up to the
    // root. The cascade of a container that declares one has done so. For any other, a query whose answer is
    // the same either way does without. The container itself is asked, and here it has one ancestor.
    [Theory]
    [InlineData("width: 300px; height: 200px;", "(width = 300px)", 0)]
    [InlineData("width: 300px; height: 200px;", "((width = 300px) and (height = 200px))", 0)]
    [InlineData("width: 300px; height: 300px;", "((inline-size = 300px) and (block-size = 300px))", 0)]
    [InlineData("width: 300px; height: 200px;", "(inline-size = 300px)", 2)]
    [InlineData("inline-size: 300px; block-size: 200px;", "((inline-size = 300px) and (block-size = 200px))", 2)]
    [InlineData("inline-size: 100px; block-size: 200px; width: 300px;", "(width = 300px)", 1)]
    [InlineData("inline-size: 300px;", "(width = 300px)", 1)]
    [InlineData("width: 100px; inline-size: 300px;", "(width = 300px)", 1)]
    [InlineData("width: 300px; block-size: 200px;", "(height = 200px)", 1)]
    public void The_Writing_Mode_Is_Looked_For_Only_Where_A_Size_Is_Up_To_It(string sizes, string query, int expected)
    {
        var (engine, target) = BuildStyleScoped(
            $"@container {query} {{ div {{ color: rgb(1, 2, 3); }} }}", "container-type: size; " + sizes);

        Assert.Equal("rgb(1, 2, 3)", engine.GetCascadedDeclaredValues(target).GetValueOrDefault("color"));
        Assert.Equal(expected, engine.FlowResolutionCount);
    }

    [Fact]
    public void A_Declared_Logical_Size_Turns_With_An_Inherited_Writing_Mode()
    {
        var (engine, target) = BuildStyleScoped(
            "@container (height = 300px) { div { color: rgb(1, 2, 3); } } " +
            "@container (width = 300px) { div { color: rgb(4, 5, 6); } }",
            "", "container-type: size; inline-size: 300px;");
        var outer = target.ParentElement!.ParentElement!;
        AssertTurned(engine, target, vertical: false);

        outer.SetAttribute("style", "writing-mode: vertical-rl;");
        AssertTurned(engine, target, vertical: true);

        outer.SetAttribute("style", "writing-mode: horizontal-tb;");
        AssertTurned(engine, target, vertical: false);
    }

    // A name that only a style container has names no size container.
    [Theory]
    [InlineData("card (min-width: 50px)")]
    [InlineData("card not (min-width: 500px)")]
    public void Name_Of_A_Style_Container_Finds_No_Size_Container(string query)
    {
        var (engine, target) = BuildStyleScoped(
            $"div {{ color: rgb(9, 9, 9); }} @container {query} {{ div {{ color: rgb(1, 2, 3); }} }}",
            "container-name: card; width: 100px;");

        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // A size that needs layout fails every bound, so that the negation applies. What the engine
    // cannot read is unknown for such a container too.
    [Theory]
    [InlineData("(min-width: 500px)", false)]
    [InlineData("(100px < width < 500px)", false)]
    [InlineData("(width)", false)]
    [InlineData("(foo: 1)", null)]
    [InlineData("(foo)", null)]
    [InlineData("(width > )", null)]
    [InlineData("(min-width: 50%)", null)]
    public void Size_That_Needs_Layout_Is_No_Match_But_Not_Unknown(string query, bool? answer)
    {
        AssertAnswer(query, answer, "container-type: inline-size; width: auto;");
        AssertAnswer(query, answer, "container-type: inline-size; width: 50%;");
        AssertAnswer(query, answer, "container-type: inline-size; inline-size: auto;");
        AssertAnswer(query, answer, "container-type: inline-size; inline-size: 50%;");
        AssertAnswer(query.Replace("width", "height"), answer, "container-type: size; width: 100px;");
    }

    // ──────── a bound in viewport units ────────
    // Such a bound could not be read, whatever the viewport.

    private static readonly CssEnvironment Viewport = new(1000, 800);

    // The answers are Chromium's, here and for every unit below.
    [Theory]
    [InlineData("(min-width: 5vw)", true)]
    [InlineData("(min-width: 50vw)", false)]
    [InlineData("(max-width: 5vw)", false)]
    [InlineData("(width: 10vw)", true)]
    [InlineData("(width > 5VW)", true)]
    [InlineData("(50vw <= width)", false)]
    [InlineData("(5vw < width < 50vw)", true)]
    [InlineData("(50px < width < 5vw)", false)]
    // In a math function.
    [InlineData("(width = calc(5vw + 50px))", true)]
    [InlineData("(width = calc(2 * (10vw - 50px)))", true)]
    [InlineData("(width = min(10vw, 200px))", true)]
    [InlineData("(width = max(5vh, 10vw))", true)]
    [InlineData("(width = clamp(50px, 10vw, 200px))", true)]
    [InlineData("(min-width: calc(50vw - 10px))", false)]
    public void Bound_In_Viewport_Units_Is_Read(string query, bool answer) =>
        AssertAnswer(query, answer, viewport: Viewport);

    // What 1% is in a viewport of 1000 by 800, and in one of 800 by 1000. The small, the large and the
    // dynamic viewport are the same one here.
    [Theory]
    [InlineData("vw", 10, 8)]
    [InlineData("vh", 8, 10)]
    [InlineData("vi", 10, 8)]
    [InlineData("vb", 8, 10)]
    [InlineData("vmin", 8, 8)]
    [InlineData("vmax", 10, 10)]
    public void Every_Viewport_Unit_Is_Read_In_A_Bound(string unit, int landscape, int portrait)
    {
        foreach (var variant in new[] { "", "s", "l", "d" })
        {
            var query = $"(width = 10{variant}{unit})";
            AssertAnswer(query, true, $"container-type: inline-size; width: {10 * landscape}px;", new(1000, 800));
            AssertAnswer(query, true, $"container-type: inline-size; width: {10 * portrait}px;", new(800, 1000));
        }
    }

    // The container's own size is resolved against the same viewport, also in paged media, where a media
    // query has the page area instead.
    [Theory]
    [InlineData("(width = 10vw)", true)]
    [InlineData("(height = 10vh)", true)]
    [InlineData("(min-width: 11vw)", false)]
    [InlineData("(min-height: 11vh)", false)]
    public void Bound_Is_Resolved_Against_The_Viewport_Of_The_Container(string query, bool answer)
    {
        const string container = "container-type: size; width: 10vw; height: 10vh;";
        AssertAnswer(query, answer, container, Viewport);
        using (CssPagedMedia.Pin(480, 288))
            AssertAnswer(query, answer, container, Viewport);
    }

    // Without a viewport such a bound is unknown, also where the other bound has failed already, and where
    // the container's own size is in viewport units too.
    [Theory]
    [InlineData("(min-width: 5vw)")]
    [InlineData("(max-width: 5svh)")]
    [InlineData("(width > 5vmin)")]
    [InlineData("(500px < width < 50vw)")]
    [InlineData("(min-width: calc(5vw + 10px))")]
    [InlineData("(min-width: max(50px, 0vw))")]
    public void Bound_In_Viewport_Units_Is_Unknown_Without_A_Viewport(string query)
    {
        AssertAnswer(query, null, viewport: CssEnvironment.Headless);
        AssertAnswer(query, null, "container-type: inline-size; width: 10vw;", CssEnvironment.Headless);
    }

    // A viewport does not help with a length that is relative to something else. Chromium reads a container
    // unit here, this engine does not.
    [Theory]
    [InlineData("(min-width: 50%)")]
    [InlineData("(min-width: 5cqw)")]
    [InlineData("(min-width: 5cqh)")]
    [InlineData("(min-width: 5cqi)")]
    [InlineData("(min-width: 5cqb)")]
    [InlineData("(min-width: 5cqmin)")]
    [InlineData("(min-width: 5cqmax)")]
    [InlineData("(min-width: calc(5vw + 1%))")]
    [InlineData("(min-width: max(5vw, 1cqw))")]
    [InlineData("(50vw < width < 50%)")]
    public void Percentage_Or_Container_Unit_In_A_Bound_Stays_Unknown(string query) =>
        AssertAnswer(query, null, viewport: Viewport);

    [Fact]
    public void Bound_In_Viewport_Units_Follows_The_Viewport()
    {
        var (engine, target) = BuildScoped(
            "div { color: rgb(9, 9, 9); } @container (min-width: 5vw) { div { color: rgb(1, 2, 3); } }",
            "inline-size", "width: 100px;");
        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));

        engine.UpdateEnvironment(new CssEnvironment(1000, 800)); // 5vw is 50px
        Assert.Equal("rgb(1, 2, 3)", ColorOf(engine, target));

        engine.UpdateEnvironment(new CssEnvironment(3000, 800)); // and 150px
        Assert.Equal("rgb(9, 9, 9)", ColorOf(engine, target));
    }

    // Now that it is read, a size that needs layout fails it, as it fails a bound in pixels.
    [Fact]
    public void Size_That_Needs_Layout_Fails_A_Bound_In_Viewport_Units() =>
        AssertAnswer("(min-width: 5vw)", false, "container-type: inline-size; width: auto;", Viewport);

    private const string FlaggedContainer = "container-type: inline-size; width: 100px; --flag: on;";

    private const string NamedContainer = FlaggedContainer + "container-name: main;";

    private static string ContainerNamed(string names) => $"{FlaggedContainer}container-name: {names};";

    private static void AssertAnswer(
        string query, bool? answer, string container = FlaggedContainer, CssEnvironment? viewport = null)
    {
        Assert.Equal(answer == true, Applies(query, container, viewport));
        Assert.Equal(answer == false, Applies($"not {query}", container, viewport));
    }

    private static bool Applies(
        string prelude, string container = FlaggedContainer, CssEnvironment? viewport = null)
    {
        var (engine, target) = BuildStyleScoped(
            $"div {{ color: rgb(9, 9, 9); }} @container {prelude} {{ div {{ color: rgb(1, 2, 3); }} }}",
            container);
        engine.UpdateEnvironment(viewport ?? CssEnvironment.Headless);
        return ColorOf(engine, target) == "rgb(1, 2, 3)";
    }

    // A style() query grouped with a size query: the group's own parentheses are nesting, but
    // style()'s are its argument list. Matching them by balance rather than by the last character
    // is what keeps the two apart.
    [Fact]
    public void Style_Query_Combined_With_A_Size_Query_Evaluates_Both_Halves()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var container = document.CreateElement("div");
        container.SetAttribute("style", "container-type: size; width: 100px; height: 100px; --flag: on;");
        var target = document.CreateElement("div");
        document.AppendChild(html);
        html.AppendChild(container);
        container.AppendChild(target);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "div { color: rgb(9, 9, 9); } " +
            "@container (style(--flag: on) and (min-width: 50px)) { div { color: rgb(1, 2, 3); } }"));

        Assert.Equal("rgb(1, 2, 3)", engine.GetComputedStyle(target).GetPropertyValue("color"));
    }
}
