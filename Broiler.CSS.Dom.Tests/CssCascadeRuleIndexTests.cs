using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Covers the cascade rule index (multithreading roadmap item #11), mostly by differential
/// testing: the linear scan the index replaced is kept in <see cref="LinearRuleScan"/>, so every case here asserts that the indexed cascade and
/// the exhaustive one agree. An optimisation whose claim is "same answers, less work" is worth
/// exactly as much as the evidence for the first half.
/// </summary>
public sealed class CssCascadeRuleIndexTests
{
    private static (DomDocument Document, DomElement Html, DomElement Body) NewDocument()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(html);
        html.AppendChild(body);
        return (document, html, body);
    }

    private static CssStyleEngine EngineWith(string css, bool useRuleIndex, CssEnvironment? environment = null)
    {
        var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
        if (environment is { } env)
            engine.UpdateEnvironment(env);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return engine;
    }

    // Else the tests here would compare the index with itself.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void The_Linear_Scan_Takes_No_Rule_From_The_Index(bool useRuleIndex, int checkedRules)
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith("body { color: red } p { color: blue }", useRuleIndex);

        Assert.Equal(useRuleIndex, engine.UseRuleIndex);
        Assert.Equal("red", engine.GetComputedStyle(body).GetPropertyValue("color"));
        Assert.Equal(checkedRules, engine.CheckedRuleCount);
    }

    /// <summary>
    /// Asserts the indexed and exhaustive cascades agree for every element in the document that
    /// <paramref name="build"/> populates, and for its pseudo-elements.
    /// </summary>
    private static void AssertCascadesAgree(string css, Action<DomElement> build, CssEnvironment? environment = null)
    {
        var (_, _, indexedBody) = NewDocument();
        build(indexedBody);
        var indexed = EngineWith(css, useRuleIndex: true, environment);

        var (_, _, scannedBody) = NewDocument();
        build(scannedBody);
        var scanned = EngineWith(css, useRuleIndex: false, environment);

        var indexedElements = indexedBody.Descendants().OfType<DomElement>().ToList();
        var scannedElements = scannedBody.Descendants().OfType<DomElement>().ToList();
        Assert.Equal(scannedElements.Count, indexedElements.Count);
        Assert.NotEmpty(indexedElements);

        for (var i = 0; i < indexedElements.Count; i++)
        {
            foreach (var pseudoElement in new[] { null, "::before", "::after", "::marker" })
            {
                var expected = scanned.GetCascadedStyle(scannedElements[i], pseudoElement);
                var actual = indexed.GetCascadedStyle(indexedElements[i], pseudoElement);

                Assert.Equal(
                    expected.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList(),
                    actual.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList());
            }
        }
    }

    private static DomElement Add(DomElement parent, string tag, string? id = null, string? className = null)
    {
        var element = parent.OwnerDocument!.CreateElement(tag);
        if (id is not null)
            element.Id = id;
        if (className is not null)
            element.ClassName = className;
        parent.AppendChild(element);
        return element;
    }

    [Fact]
    public void Id_Class_And_Type_Keyed_Rules_Cascade_As_They_Did()
    {
        AssertCascadesAgree(
            """
            div { color: red; margin: 1px; }
            .c { color: green; }
            #x { color: blue; }
            span { color: purple; }
            .other { color: pink; }
            #absent { color: black; }
            """,
            body =>
            {
                Add(body, "div", id: "x", className: "c");
                Add(body, "div", className: "c");
                Add(body, "span");
                Add(body, "p");
            });
    }

    [Fact]
    public void Source_Order_Still_Breaks_A_Specificity_Tie()
    {
        // The index visits only candidates, so if it visited them in bucket order rather than
        // document order the loser of a tie would win. This is the case that catches that.
        AssertCascadesAgree(
            ".c { color: red; } div { color: black; } .c { color: green; }",
            body => Add(body, "div", className: "c"));
    }

    [Fact]
    public void A_Rule_Reachable_Through_Two_Keys_Is_Applied_Once()
    {
        AssertCascadesAgree(
            ".a, .b { color: red; } .a.b { color: green; }",
            body => Add(body, "div", className: "a b"));
    }

    [Fact]
    public void Descendant_And_Child_Combinators_Key_On_The_Subject()
    {
        AssertCascadesAgree(
            """
            #main .row > td.cell { color: green; }
            .row td { color: red; }
            body div span { color: blue; }
            """,
            body =>
            {
                var main = Add(body, "div", id: "main");
                var row = Add(main, "div", className: "row");
                Add(row, "td", className: "cell");
                Add(row, "td");
                Add(Add(body, "div"), "span");
            });
    }

    [Theory]
    [InlineData("[data-x] { color: green; }")]
    [InlineData("*[hidden] { color: green; }")]
    [InlineData(":not(.c) { color: green; }")]
    [InlineData(":is(.c, .d) { color: green; }")]
    [InlineData("* { color: green; }")]
    [InlineData(":root { color: green; }")]
    public void Selectors_With_No_Narrowing_Key_Still_Reach_Every_Element(string css)
    {
        // These are the ones a too-clever key extractor loses: each can match an element that
        // carries no id, class or tag the index could have filed it under.
        AssertCascadesAgree(
            css + " div { margin: 1px; }",
            body =>
            {
                var div = Add(body, "div");
                div.SetAttribute("data-x", "1");
                div.SetAttribute("hidden", "");
                Add(body, "span", className: "c");
            });
    }

    [Fact]
    public void A_Pseudo_Element_Rule_Keys_On_The_Element_It_Is_Attached_To()
    {
        AssertCascadesAgree(
            "div::before { color: green; } .c::after { color: red; }",
            body => Add(body, "div", className: "c"));
    }

    [Fact]
    public void Rules_Inside_A_Matching_Media_Query_Are_Indexed()
    {
        AssertCascadesAgree(
            "@media (min-width: 100px) { div { color: green; } } div { margin: 1px; }",
            body => Add(body, "div"),
            new CssEnvironment(800, 600));
    }

    [Fact]
    public void Rules_Inside_A_Non_Matching_Media_Query_Are_Dropped()
    {
        AssertCascadesAgree(
            "@media (min-width: 2000px) { div { color: green; } } div { color: red; }",
            body => Add(body, "div"),
            new CssEnvironment(800, 600));
    }

    [Fact]
    public void Rules_Inside_A_Supports_Condition_Follow_The_Condition()
    {
        AssertCascadesAgree(
            """
            @supports (color: green) { div { color: green; } }
            @supports (unknown-property: 1) { div { color: red; } }
            """,
            body => Add(body, "div"));
    }

    [Fact]
    public void Nested_Conditional_Groups_Follow_Every_Enclosing_Condition()
    {
        AssertCascadesAgree(
            "@media (min-width: 100px) { @supports (color: green) { .c { color: green; } } }",
            body => Add(body, "div", className: "c"),
            new CssEnvironment(800, 600));
    }

    [Fact]
    public void Shared_Container_Chains_Agree_With_The_Linear_Cascade()
    {
        AssertCascadesAgree(
            """
            .leaf, .leaf::before { color: blue; }
            @container (width > 200px) {
                @container (width < 400px) {
                    .leaf, .leaf::before { color: red; }
                    .leaf, .leaf::before { padding-top: 1px; }
                }
                .leaf, .leaf::before { margin-top: 2px; }
                @container (width > 400px) {
                    .leaf, .leaf::before { color: green; }
                }
            }
            """,
            body =>
            {
                foreach (var width in new[] { 100, 300, 500 })
                {
                    var container = Add(body, "div");
                    container.SetAttribute("style", $"container-type: inline-size; width: {width}px;");
                    var leaf = Add(container, "div", className: "leaf");
                    leaf.SetAttribute("style", "container-type: inline-size; width: 450px;");
                }
            });
    }

    // Which scopes an element is in is asked per element, as a container query is. Both of the nested .c are
    // scoping roots, and the inner one has rules of its own.
    [Theory]
    [InlineData("@scope (.c) { color: red; > span { color: green } } @scope (#x) { span { color: blue } }")]
    [InlineData("@scope (div, #x) to (.c .c) { :scope { color: red } span { color: green } * { margin: 1px } }")]
    [InlineData(".c { @scope (& .c) { &::before { order: 1 } :scope, p { color: red } } } p { color: blue }")]
    [InlineData("@scope (#x) { .c { color: red; @scope (> span) { color: green } } @media all { & { margin: 1px } } }")]
    [InlineData("@scope (:not(.c)) { :scope { color: red } } @scope () { :scope { color: blue } } @scope { * { color: blue } }")]
    [InlineData("@scope (body) { @scope (:scope > div) { :scope:not(p) { color: red } } @layer l { :where(:scope) .c { margin: 1px } } }")]
    [InlineData("& { color: red } & > body > .c { color: green } p:not(&), &:not(.c) { margin: 1px }")]
    public void Rules_In_Scopes_Apply_As_They_Did(string css)
    {
        AssertCascadesAgree(css, body =>
        {
            var outer = Add(body, "div", id: "x", className: "c");
            Add(outer, "span");
            var inner = Add(outer, "div", className: "c");
            Add(inner, "span", className: "c");
            Add(inner, "p");
            Add(body, "span");
        });
    }

    [Fact]
    public void A_Sheet_Added_After_The_First_Cascade_Rebuilds_The_Index()
    {
        // The index is memoized against the sheet set; a stale one would silently ignore a sheet
        // added after the first query, which is exactly what a document that loads CSS late does.
        var (_, _, body) = NewDocument();
        var div = Add(body, "div", className: "c");

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("div { color: red; }"));
        Assert.Equal("red", engine.GetCascadedStyle(div)["color"]);

        engine.AddStyleSheet(new CssParser().ParseStyleSheet(".c { color: green; }"));
        Assert.Equal("green", engine.GetCascadedStyle(div)["color"]);
    }

    [Fact]
    public void Clearing_The_Sheets_Empties_The_Index()
    {
        var (_, _, body) = NewDocument();
        var div = Add(body, "div");

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("div { color: red; }"));
        Assert.Equal("red", engine.GetCascadedStyle(div)["color"]);

        engine.ClearStyleSheets();
        Assert.False(engine.GetCascadedStyle(div).ContainsKey("color"));
    }

    [Fact]
    public void Changing_The_Viewport_Re_Resolves_Media_Queries()
    {
        var (_, _, body) = NewDocument();
        var div = Add(body, "div");

        var engine = new CssStyleEngine();
        engine.UpdateEnvironment(new CssEnvironment(800, 600));
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("@media (min-width: 1000px) { div { color: green; } }"));
        Assert.False(engine.GetCascadedStyle(div).ContainsKey("color"));

        engine.UpdateEnvironment(new CssEnvironment(1200, 600));
        Assert.Equal("green", engine.GetCascadedStyle(div)["color"]);
    }

    [Fact]
    public void The_Index_Agrees_With_The_Scan_Across_A_Generated_Sheet_And_Document()
    {
        // The shape the measurement used: many rules, few matches. Generated rather than
        // hand-written so the agreement is asserted over hundreds of selector/element pairs
        // instead of the handful anyone would think to write down.
        var css = new System.Text.StringBuilder();
        for (var i = 0; i < 300; i++)
        {
            css.Append(CultureInvariant($".gen-{i} {{ padding: {i}px; }}"));
            css.Append(CultureInvariant($"#id-{i} {{ margin: {i}px; }}"));
            css.Append(CultureInvariant($"div.gen-{i} span {{ color: rgb({i % 256}, 0, 0); }}"));
            css.Append(CultureInvariant($"[data-gen=\"{i}\"] {{ border-width: {i}px; }}"));
            css.Append(CultureInvariant($".gen-{i}::before, #id-{i}:after, .gen-{i}::before:hover {{ order: {i}; }}"));
        }

        AssertCascadesAgree(css.ToString(), body =>
        {
            for (var i = 0; i < 60; i++)
            {
                var div = Add(body, "div", id: $"id-{i * 5}", className: $"gen-{i * 3} shared");
                div.SetAttribute("data-gen", (i * 7).ToString(System.Globalization.CultureInfo.InvariantCulture));
                Add(div, "span", className: $"gen-{i}");
            }
        });
    }

    private static string CultureInvariant(FormattableString text) =>
        FormattableString.Invariant(text);

    [Fact]
    public void The_Index_Files_Keyed_Rules_Away_From_The_Universal_Bucket()
    {
        // The performance claim, stated as a property rather than a timing: of these six rules
        // only the two that could match anything are left for every element to test.
        var index = CssCascadeRuleIndex.Build(
            [new(new CssParser().ParseStyleSheet(
                """
                div { color: red; }
                .c { color: green; }
                #x { color: blue; }
                #main .row > td.cell { color: black; }
                [data-x] { color: pink; }
                :is(.a, .b) { color: grey; }
                """), CssOrigin.Author)],
            _ => true,
            _ => true);

        Assert.Equal(6, index.RuleCount);
        Assert.Equal(2, index.UniversalRuleCount);
    }

    /// <summary>
    /// The parser makes <c>.dark :is(.nav .item)</c> of a nested <c>.dark &amp;</c>. What matches an <c>:is()</c> around
    /// one selector matches that selector, so its key will do, and no other element has to test the rule. Several
    /// selectors have no key in common, and what matches a <c>:not()</c> lacks the key.
    /// </summary>
    [Theory]
    [InlineData(".nav .item { .dark & { color: red; } }", 0)]
    [InlineData(".nav { .item { & + & { color: red; } } }", 0)]
    [InlineData(":is(.nav .item):first-child { color: red; }", 0)]
    [InlineData(":where(ul > li) { color: red; }", 0)]
    [InlineData(":is(.dark :is(.nav #x)) { color: red; }", 0)]
    [InlineData(":is(.nav .item, p) { color: red; }", 1)]
    [InlineData(":not(.nav .item) { color: red; }", 1)]
    [InlineData(":is([hidden]) { color: red; }", 1)]
    public void An_Is_Around_One_Selector_Is_Filed_As_That_Selector(string css, int universalRules)
    {
        var index = CssCascadeRuleIndex.Build(
            [new(new CssParser().ParseStyleSheet(css), CssOrigin.Author)],
            _ => true,
            _ => true);

        Assert.Equal(universalRules, index.UniversalRuleCount);
        AssertCascadesAgree(
            css + " .nav .item { margin: 1px; }",
            body =>
            {
                var list = Add(Add(body, "div", className: "nav dark"), "ul");
                Add(list, "li", id: "x", className: "item");
                Add(list, "li", className: "item").SetAttribute("hidden", "");
                Add(body, "p", className: "item");
            });
    }

    /// <summary>
    /// Most rules for a scoping root name no class or id: declarations directly in an <c>@scope</c> have a
    /// <c>:where(:scope)</c>. What they reach has to match the <c>&lt;scope-start&gt;</c>, so they are filed
    /// under what that names. Only the last three are left for every element: one with a selector that is not
    /// for the root, and those of an <c>@scope</c> that can start anywhere.
    /// </summary>
    [Fact]
    public void The_Index_Files_Rules_For_A_Scoping_Root_Under_The_Scope_Start()
    {
        var index = CssCascadeRuleIndex.Build(
            [new(new CssParser().ParseStyleSheet(
                """
                @scope (.card, #main > .c) {
                  color: red;
                  :scope:hover, &::before, .dark :scope { color: green; }
                  > p { color: blue; }
                  :scope, * { color: black; }
                }
                @scope (.card, [data-x]) { color: pink; :scope { color: grey; } }
                """), CssOrigin.Author)],
            _ => true,
            _ => true);

        Assert.Equal(6, index.RuleCount);
        Assert.Equal(3, index.UniversalRuleCount);

        var (_, _, body) = NewDocument();
        var candidates = new List<int>();
        index.CollectCandidates(Add(body, "div", className: "card"), candidates);
        Assert.Equal([0, 1, 3, 4, 5], candidates);
        index.CollectCandidates(Add(body, "div", className: "c"), candidates);
        Assert.Equal([0, 1, 3, 4, 5], candidates);
        index.CollectCandidates(Add(body, "p"), candidates);
        Assert.Equal([2, 3, 4, 5], candidates);
    }

    /// <summary>The other half of the claim: a rule is read once, and a selector that reaches nothing is not kept.</summary>
    [Fact]
    public void A_Rule_Is_Read_Once_And_Says_What_It_Is_For()
    {
        var index = CssCascadeRuleIndex.Build(
            [new(new CssParser().ParseStyleSheet(
                "div, .c::before, p:AFTER, a::before:hover, x-button::part(label)::first-line, li::marker { color: red; }"), CssOrigin.Author)],
            _ => true,
            _ => true);

        var targets = index.TargetsAt(0);

        Assert.Equal([null, "::before", "::after", "::marker"], targets.Select(target => target.PseudoElement));
        Assert.Equal(["0,0,1", "0,1,1", "0,0,2", "0,0,2"], targets.Select(target =>
            $"{target.Specificity.Ids},{target.Specificity.Classes},{target.Specificity.Types}"));
        Assert.Same(targets, index.TargetsAt(0));
    }

    /// <summary>What it sets is found out once as well, and with it which of its declarations count.</summary>
    [Fact]
    public void A_Rule_Is_Read_Once_And_Says_What_It_Sets()
    {
        var index = CssCascadeRuleIndex.Build(
            [new(new CssParser().ParseStyleSheet(
                "div { color: red; margin-inline: 1px 2px; position: wobble; -webkit-box-sizing: border-box; margin-block: bogus; }"), CssOrigin.Author)],
            _ => true,
            _ => true);
        Assert.Equal(0, index.CheckedRuleCount);

        var declarations = index.DeclarationsAt(0);

        Assert.Equal(
            [
                "color: red ()",
                "margin-inline: 1px 2px (margin-inline-start: 1px, margin-inline-end: 2px)",
                "position: wobble invalid",
                "-webkit-box-sizing: border-box (box-sizing: border-box)",
                "margin-block: bogus invalid",
            ],
            declarations.Select(static item => $"{item.Declaration.Name}: {item.Declaration.Value.Text} " +
                (item.IsValid ? $"({string.Join(", ", item.Others.Select(static other => $"{other.Name}: {other.Value}"))})" : "invalid")));
        Assert.Same(declarations, index.DeclarationsAt(0));
        Assert.Equal(1, index.CheckedRuleCount);
    }

    /// <summary>
    /// Only for the rules that match an element, and for those once: neither the next element asks again nor the
    /// next style, also when the document has changed.
    /// </summary>
    [Fact]
    public void Only_The_Declarations_Of_A_Rule_That_Matches_Are_Checked()
    {
        var (_, _, body) = NewDocument();
        var first = Add(body, "div", className: "c");
        var second = Add(body, "div", className: "c");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "div { color: red; } .c { margin: 1px; } .c.d { margin: 2px; } .c::before { margin: 3px; } .absent { margin: 4px; }"));
        Assert.Equal(0, engine.CheckedRuleCount);

        engine.GetCascadedStyle(first);
        Assert.Equal(2, engine.CheckedRuleCount);
        engine.GetComputedStyle(second);
        engine.GetSparseComputedStyle(second);
        Assert.Equal(2, engine.CheckedRuleCount);

        engine.GetCascadedStyle(first, "::before");
        Assert.Equal(3, engine.CheckedRuleCount);
        second.SetAttribute("class", "c d");
        Assert.Equal("2px", engine.GetCascadedStyle(second)["margin-top"]);
        Assert.Equal(4, engine.CheckedRuleCount);
    }

    [Fact]
    public void An_Element_Only_Sees_Rules_Its_Own_Keys_Reach()
    {
        var index = CssCascadeRuleIndex.Build(
            [new(new CssParser().ParseStyleSheet(
                """
                div { color: red; }
                .c { color: green; }
                #x { color: blue; }
                span { color: purple; }
                #other { color: black; }
                .absent { color: pink; }
                """), CssOrigin.Author)],
            _ => true,
            _ => true);

        var (_, _, body) = NewDocument();
        var div = Add(body, "div", id: "x", className: "c");

        var candidates = new List<int>();
        index.CollectCandidates(div, candidates);

        // div, .c and #x — not span, #other or .absent.
        Assert.Equal([0, 1, 2], candidates);
    }

    [Fact]
    public void Candidates_Come_Back_In_Document_Order()
    {
        var index = CssCascadeRuleIndex.Build(
            [new(new CssParser().ParseStyleSheet(
                """
                #x { color: blue; }
                * { color: grey; }
                .c { color: green; }
                div { color: red; }
                """), CssOrigin.Author)],
            _ => true,
            _ => true);

        var (_, _, body) = NewDocument();
        var div = Add(body, "div", id: "x", className: "c");

        var candidates = new List<int>();
        index.CollectCandidates(div, candidates);

        Assert.Equal([0, 1, 2, 3], candidates);
    }

    [Fact]
    public void Candidate_Merging_Preserves_Order_With_Repeated_Classes_And_Many_Buckets()
    {
        var classes = Enumerable.Range(0, 20).Select(number => $"c{number}").ToArray();
        var css = string.Concat(classes.Select(name => $".{name} {{ color: red; }}"));
        css += ".c0, .c19 { color: blue; }";
        var index = CssCascadeRuleIndex.Build(
            [new(new CssParser().ParseStyleSheet(css), CssOrigin.Author)], _ => true, _ => true);
        var (_, _, body) = NewDocument();
        var div = Add(body, "div", className: "\tc19\f" + string.Join("\r\n", classes.Reverse()) + "\tc0 ");

        var candidates = new List<int>();
        index.CollectCandidates(div, candidates);

        Assert.Equal(Enumerable.Range(0, 21), candidates);
    }

    [Fact]
    public void Class_Buckets_And_Matcher_Use_The_Same_ASCII_Whitespace()
    {
        AssertCascadesAgree(
            ".one { color: blue; } .two { margin-left: 1px; } .one\u00a0two { padding-left: 2px; }",
            body =>
            {
                Add(body, "div", className: "one\u00a0two");
                Add(body, "div", className: "\fone\r\ntwo\t");
            });
    }
}
