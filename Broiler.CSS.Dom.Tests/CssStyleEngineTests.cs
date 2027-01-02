using System.Globalization;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

public sealed class CssStyleEngineTests
{
    [Theory]
    [InlineData("screen and (min-width: 600px)", 800, 600, true)]
    [InlineData("screen and (max-width: 600px)", 800, 600, false)]
    [InlineData("not screen and (min-height: 700px)", 800, 600, true)]
    public void MatchesMediaQuery_Uses_Engine_Environment(
        string query,
        int viewportWidth,
        int viewportHeight,
        bool expected)
    {
        Assert.Equal(
            expected,
            CssStyleEngine.MatchesMediaQuery(
                query,
                new CssEnvironment(viewportWidth, viewportHeight)));
    }

    // ---- the paged formatting context -------------------------------------

    // A document being formatted for print is print media, and the `width`/`height` features then
    // describe the page area rather than whatever surface the renderer allocated. Nothing pinned
    // means continuous media, so every existing caller is unaffected.
    [Fact]
    public void A_Paged_Context_Is_Print_Media_And_Sizes_By_The_Page_Area()
    {
        var screenSized = new CssEnvironment(1024, 768);

        Assert.False(CssStyleEngine.MatchesMediaQuery("print", screenSized));
        Assert.True(CssStyleEngine.MatchesMediaQuery("screen", screenSized));

        // 1024 wide, so this does not match — until the page area answers instead.
        Assert.False(CssStyleEngine.MatchesMediaQuery("(max-width: 800px)", screenSized));

        using (CssPagedMedia.Pin(480, 288))
        {
            Assert.True(CssStyleEngine.MatchesMediaQuery("print", screenSized));
            Assert.False(CssStyleEngine.MatchesMediaQuery("screen", screenSized));

            // 480 x 288 is the page area, not the 1024 x 768 the environment still carries.
            Assert.True(CssStyleEngine.MatchesMediaQuery("(max-width: 800px)", screenSized));
            Assert.True(CssStyleEngine.MatchesMediaQuery(
                "(min-width: 4in) and (max-width: 5in) and (min-height: 2in) and (max-height: 3in)",
                screenSized));
        }

        // ...and the context is restored, so a sibling render is unaffected.
        Assert.False(CssStyleEngine.MatchesMediaQuery("print", screenSized));
    }

    // `not print` has to stay correct on both surfaces — it is the spelling a document uses to
    // exclude itself from one of them.
    [Fact]
    public void Not_Print_Is_Correct_On_Either_Surface()
    {
        var environment = new CssEnvironment(800, 600);

        Assert.True(CssStyleEngine.MatchesMediaQuery("not print", environment));

        using (CssPagedMedia.Pin(480, 288))
            Assert.False(CssStyleEngine.MatchesMediaQuery("not print", environment));
    }

    // A nested browsing context is its own formatting context: the embedder's page area is not the
    // frame's viewport. css-page/media-queries-002-print and -003-print embed a 100 x 100 frame
    // that asserts exactly this.
    [Fact]
    public void Suspending_Restores_The_Frames_Own_Viewport()
    {
        var frame = new CssEnvironment(100, 100);

        using (CssPagedMedia.Pin(480, 288))
        {
            Assert.False(CssStyleEngine.MatchesMediaQuery(
                "(width: 100px) and (height: 100px)", frame));

            using (CssPagedMedia.Suspend())
            {
                Assert.True(CssStyleEngine.MatchesMediaQuery(
                    "(width: 100px) and (height: 100px)", frame));
                Assert.False(CssStyleEngine.MatchesMediaQuery("print", frame));
            }

            // The enclosing paged context comes back when the frame is done.
            Assert.True(CssStyleEngine.MatchesMediaQuery("print", frame));
        }
    }

    // An empty <media-query-list> is `all`: `@media { … }` (whitespace after the
    // at-keyword is optional) and `<style media="">` apply unconditionally.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void MatchesMediaQuery_Empty_List_Means_All(string query) =>
        Assert.True(CssStyleEngine.MatchesMediaQuery(query, new CssEnvironment(800, 600)));

    // `layer` is excluded from <media-type> (css-cascade-5 reserves it for
    // `@import … layer`), so both spellings are malformed → `not all`. The
    // negated form is the interesting one: an *unknown* media type makes `not`
    // match, and a malformed one must not.
    [Theory]
    [InlineData("layer")]
    [InlineData("not layer")]
    [InlineData("only layer")]
    [InlineData("not and")]
    [InlineData("not or")]
    [InlineData("not only")]
    [InlineData("not not")]
    public void MatchesMediaQuery_Reserved_Media_Type_Is_Malformed(string query) =>
        Assert.False(CssStyleEngine.MatchesMediaQuery(query, new CssEnvironment(800, 600)));

    // A well-formed but non-matching media type stays negatable.
    [Theory]
    [InlineData("print", false)]
    [InlineData("not print", true)]
    [InlineData("tv", false)]
    [InlineData("not tv", true)]
    [InlineData("only screen", true)]
    [InlineData("only (min-width: 1px)", false)]
    public void MatchesMediaQuery_Unknown_Media_Types_Remain_Valid(string query, bool expected) =>
        Assert.Equal(expected, CssStyleEngine.MatchesMediaQuery(query, new CssEnvironment(800, 600)));

    // An unrecognised feature is <general-enclosed>: its value is *unknown*,
    // which is false and stays false through `not` — it must never be negated
    // into a match. Same for anything that simply does not parse.
    [Theory]
    [InlineData("(totally-unknown-feature: 3)")]
    [InlineData("not (totally-unknown-feature: 3)")]
    [InlineData("(min-width)")]
    [InlineData("not (min-width)")]
    [InlineData("(pointer: banana)")]
    [InlineData("not (pointer: banana)")]
    [InlineData("(min-width: notalength)")]
    [InlineData("not (min-width: notalength)")]
    [InlineData("screen and print")]
    [InlineData("not screen and print")]
    [InlineData("screen and ")]
    public void MatchesMediaQuery_Unknown_Or_Malformed_Terms_Never_Match(string query) =>
        Assert.False(CssStyleEngine.MatchesMediaQuery(query, new CssEnvironment(800, 600)));

    [Theory]
    [InlineData("(orientation: landscape)", 800, 600, true)]
    [InlineData("(orientation: portrait)", 800, 600, false)]
    [InlineData("not (orientation: portrait)", 800, 600, true)]
    [InlineData("(orientation: portrait)", 600, 800, true)]
    [InlineData("(pointer: coarse)", 800, 600, false)]
    [InlineData("not (pointer: coarse)", 800, 600, true)]
    [InlineData("(hover: hover)", 800, 600, true)]
    [InlineData("(forced-colors: none)", 800, 600, true)]
    [InlineData("(prefers-color-scheme: dark)", 800, 600, false)]
    [InlineData("(min-resolution: 2dppx)", 800, 600, false)]
    [InlineData("(max-resolution: 2dppx)", 800, 600, true)]
    [InlineData("(width: 800px)", 800, 600, true)]
    [InlineData("(width: 801px)", 800, 600, false)]
    [InlineData("(min-aspect-ratio: 1/1)", 800, 600, true)]
    [InlineData("(max-aspect-ratio: 1/1)", 800, 600, false)]
    [InlineData("(color)", 800, 600, true)]
    [InlineData("(monochrome)", 800, 600, false)]
    [InlineData("not (monochrome)", 800, 600, true)]
    [InlineData("print, screen", 800, 600, true)]
    [InlineData("print, tv", 800, 600, false)]
    public void MatchesMediaQuery_Evaluates_Media_Features(
        string query,
        int viewportWidth,
        int viewportHeight,
        bool expected)
    {
        Assert.Equal(
            expected,
            CssStyleEngine.MatchesMediaQuery(
                query,
                new CssEnvironment(viewportWidth, viewportHeight)));
    }

    // Media Queries 4 §2.4 range syntax. The strict comparisons are the point: they
    // have no `min-`/`max-` spelling, so `(width > 800px)` is not `(min-width: 800px)`
    // and a viewport exactly on the bound must tell them apart.
    [Theory]
    [InlineData("(width > 0px)", 800, 600, true)]
    [InlineData("(width > 800px)", 800, 600, false)]
    [InlineData("(width >= 800px)", 800, 600, true)]
    [InlineData("(width < 800px)", 800, 600, false)]
    [InlineData("(width <= 800px)", 800, 600, true)]
    [InlineData("(width = 800px)", 800, 600, true)]
    [InlineData("(width = 801px)", 800, 600, false)]
    [InlineData("(height > 500px)", 800, 600, true)]
    // The feature may sit on either side; moving it flips the comparison.
    [InlineData("(0px < width)", 800, 600, true)]
    [InlineData("(800px < width)", 800, 600, false)]
    [InlineData("(800px <= width)", 800, 600, true)]
    [InlineData("(1000px > width)", 800, 600, true)]
    // A negative length is a value, not the feature's name.
    [InlineData("(-5px < width)", 800, 600, true)]
    [InlineData("(-5px > width)", 800, 600, false)]
    // Two-sided form.
    [InlineData("(400px < width < 1000px)", 800, 600, true)]
    [InlineData("(800px < width < 1000px)", 800, 600, false)]
    [InlineData("(800px <= width <= 1000px)", 800, 600, true)]
    [InlineData("(1000px > width > 400px)", 800, 600, true)]
    // Non-length features take the range syntax too.
    [InlineData("(aspect-ratio > 1/1)", 800, 600, true)]
    [InlineData("(resolution >= 1x)", 800, 600, true)]
    [InlineData("(resolution > 1x)", 800, 600, false)]
    // Composes with the rest of the grammar.
    [InlineData("screen and (width > 0px)", 800, 600, true)]
    [InlineData("not (width > 0px)", 800, 600, false)]
    [InlineData("not (width > 5000px)", 800, 600, true)]
    public void MatchesMediaQuery_Evaluates_Range_Syntax(
        string query,
        int viewportWidth,
        int viewportHeight,
        bool expected)
    {
        Assert.Equal(
            expected,
            CssStyleEngine.MatchesMediaQuery(
                query,
                new CssEnvironment(viewportWidth, viewportHeight)));
    }

    // A malformed range is `not all`, and — like every other unknown term — must stay
    // false under a leading `not` rather than being negated into a match. The
    // `min-`/`max-` cases are the ones worth pinning: range syntax has no prefixed
    // spelling, so `min-width` there is a feature name the grammar does not have,
    // not a request for an inclusive comparison.
    [Theory]
    [InlineData("(min-width > 5px)")]
    [InlineData("not (min-width > 5px)")]
    [InlineData("(max-width < 5px)")]
    [InlineData("(1px < width > 2px)")]
    [InlineData("not (1px < width > 2px)")]
    [InlineData("(1px = width = 2px)")]
    [InlineData("(width >)")]
    [InlineData("(> 5px)")]
    [InlineData("(5px < 10px)")]
    [InlineData("(1px < width < 2px < 3px)")]
    [InlineData("(orientation > landscape)")]
    [InlineData("-5px")]
    [InlineData("not -5px")]
    public void MatchesMediaQuery_Malformed_Range_Never_Matches(string query) =>
        Assert.False(CssStyleEngine.MatchesMediaQuery(query, new CssEnvironment(800, 600)));

    // Media Queries 5 §3: `@custom-media` names a query list that `(--name)` stands for.
    [Fact]
    public void CustomMedia_Reference_Resolves_To_Its_Definition()
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(
            "@custom-media --wide (width > 400px); " +
            "@media (--wide) { body { background-color: lime; } }");
        engine.UpdateEnvironment(new CssEnvironment(800, 600));

        Assert.Equal("lime", engine.GetComputedStyle(body).GetPropertyValue("background-color"));
    }

    // A definition is document-global, not order-dependent: it applies to a reference
    // that appears above it.
    [Fact]
    public void CustomMedia_Definition_Applies_To_An_Earlier_Reference()
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(
            "@media (--wide) { body { background-color: lime; } } " +
            "@custom-media --wide (width > 400px);");
        engine.UpdateEnvironment(new CssEnvironment(800, 600));

        Assert.Equal("lime", engine.GetComputedStyle(body).GetPropertyValue("background-color"));
    }

    [Fact]
    public void CustomMedia_Reference_That_Does_Not_Match_Applies_Nothing()
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(
            "@custom-media --narrow (width < 400px); " +
            "@media (--narrow) { body { background-color: red; } }");
        engine.UpdateEnvironment(new CssEnvironment(800, 600));

        Assert.NotEqual("red", engine.GetComputedStyle(body).GetPropertyValue("background-color"));
    }

    // `false` leaves background-color at its initial value rather than at no value
    // at all, which is what the cascade backfills for a property nothing set.
    [Theory]
    [InlineData("true", "lime")]
    [InlineData("false", "rgba(0, 0, 0, 0)")]
    public void CustomMedia_Accepts_The_True_And_False_Keywords(string keyword, string expected)
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(
            $"@custom-media --flag {keyword}; " +
            "@media (--flag) { body { background-color: lime; } }");
        engine.UpdateEnvironment(new CssEnvironment(800, 600));

        Assert.Equal(expected, engine.GetComputedStyle(body).GetPropertyValue("background-color"));
    }

    // An undefined name is unknown, not false, so `not (--undefined)` must not match
    // either — the same rule <general-enclosed> follows. A definition that reaches
    // itself is a cycle, which the spec also makes invalid; without a guard it would
    // recurse until the stack ran out.
    [Theory]
    [InlineData("@media (--nope) { body { background-color: red; } }")]
    [InlineData("@media not (--nope) { body { background-color: red; } }")]
    [InlineData("@custom-media --loop (--loop); @media (--loop) { body { background-color: red; } }")]
    [InlineData("@custom-media --a (--b); @custom-media --b (--a); " +
                "@media (--a) { body { background-color: red; } }")]
    public void CustomMedia_Undefined_Or_Cyclic_Never_Matches(string css)
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(css);
        engine.UpdateEnvironment(new CssEnvironment(800, 600));

        Assert.NotEqual("red", engine.GetComputedStyle(body).GetPropertyValue("background-color"));
    }

    // css/css-conditional/at-media-whitespace-optional-001: `@media{ … }` has an
    // empty query list, so its rules cascade like any unconditional rule.
    [Fact]
    public void MediaRule_With_Empty_Prelude_Applies()
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith("@media{ body { background-color: lime; } }");

        Assert.Equal("lime", engine.GetComputedStyle(body).GetPropertyValue("background-color"));
    }

    // css/mediaqueries/mq-invalid-media-type-layer-002: `@media not layer` is a
    // syntax error, not a negated unknown media type, so its rules never apply.
    [Fact]
    public void MediaRule_With_Layer_Media_Type_Never_Applies()
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(
            "@media not layer { body { background-color: red; } } " +
            "@media layer { body { background-color: red; } }");

        Assert.NotEqual("red", engine.GetComputedStyle(body).GetPropertyValue("background-color"));
    }

    // A rule of a user-action pseudo-class applies to the element the state provider reports in that
    // state, and the cascade follows the state once the caches are invalidated.
    [Fact]
    public void User_Action_Rules_Apply_Where_The_State_Provider_Reports_The_State()
    {
        var (_, _, body) = NewDocument();
        var link = body.OwnerDocument!.CreateElement("a");
        var other = body.OwnerDocument.CreateElement("a");
        body.AppendChild(link);
        body.AppendChild(other);

        var state = new MutableUserActionState();
        var engine = EngineWith(
            "a { color: blue; } a:hover { color: red; } a:focus-visible { outline-style: solid; } body:focus-within { background-color: lime; }",
            state);

        Assert.Equal("blue", engine.GetComputedStyle(link).GetPropertyValue("color"));

        state.Hovered = link;
        state.Focused = link;
        engine.InvalidateComputedStyleCaches();

        Assert.Equal("red", engine.GetComputedStyle(link).GetPropertyValue("color"));
        Assert.Equal("solid", engine.GetComputedStyle(link).GetPropertyValue("outline-style"));
        Assert.Equal("lime", engine.GetComputedStyle(body).GetPropertyValue("background-color"));
        Assert.Equal("blue", engine.GetComputedStyle(other).GetPropertyValue("color"));
    }

    // ---- Acid3 test 28: `#\  { … }` hides <div id=" ">FAIL</div> -----------

    // The rule's selector is backslash, space, then the space before the block: the id " ". Its
    // second colour is invalid (hsla() needs percentages), so the earlier `transparent` stands.
    [Fact]
    public void Acid3_Escaped_Space_Id_Rule_Hides_Its_Element()
    {
        var (_, _, body) = NewDocument();
        var fail = body.OwnerDocument!.CreateElement("div");
        fail.Id = " ";
        body.AppendChild(fail);

        var engine = EngineWith(
            "#\\  { color: transparent; color: hsla(0, 0, 0, 1); position: fixed; top: 10px; left: 10px; font: 40px Arial, sans-serif; }");
        var style = engine.GetComputedStyle(fail);

        Assert.Equal("fixed", style.GetPropertyValue("position"));
        Assert.Equal("transparent", style.GetPropertyValue("color"));
    }

    // Acid3 writes <input type=HIDDEN>; the user-agent rule input[type="hidden"] must still hide
    // it, since HTML matches `type` values ASCII case-insensitively.
    [Fact]
    public void Hidden_Input_Rule_Matches_Any_Case_Of_The_Type()
    {
        var (_, _, body) = NewDocument();
        var input = body.OwnerDocument!.CreateElement("input");
        input.SetAttribute("type", "hIdDeN");
        body.AppendChild(input);

        var engine = EngineWith("input[type=\"hidden\"] { display: none; } input[name=\"q\" i] { color: red; }");

        Assert.Equal("none", engine.GetComputedStyle(input).GetPropertyValue("display"));
    }

    // `#q\ r` is the id "q r". The rule index used to file it under the type `r`, so a <div> never
    // saw it.
    [Theory]
    [InlineData("#q\\ r", "q r")]
    [InlineData("#\\20 x", " x")]
    [InlineData("#a\\ b", "a b")]
    public void Escaped_Space_Id_Rules_Reach_Their_Element(string selector, string id)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument!.CreateElement("div");
        div.Id = id;
        body.AppendChild(div);

        var engine = EngineWith(selector + " { position: fixed; }");

        Assert.Equal("fixed", engine.GetComputedStyle(div).GetPropertyValue("position"));
    }

    [Theory]
    [InlineData("hsla(0, 0, 0, 1)", "transparent")]
    [InlineData("hsl(0, 0, 0)", "transparent")]
    [InlineData("hsla(0, 0%, 0%, 1)", "hsla(0, 0%, 0%, 1)")]
    [InlineData("rgba(0, 0, 0, 0.5)", "rgba(0, 0, 0, 0.5)")]
    public void An_Invalid_Legacy_Colour_Function_Yields_To_The_Earlier_Colour(string colour, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument!.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith($"div {{ color: transparent; color: {colour}; }}");

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    // A host that knows which elements a change reaches invalidates those alone: the hovered row moves,
    // the two rows and what is in them are resolved again, and every other element keeps its results.
    [Fact]
    public void Invalidating_Some_Elements_Resolves_Those_Alone_Again()
    {
        var (document, _, body) = NewDocument();
        var table = document.CreateElement("table");
        body.AppendChild(table);
        var rows = new List<(DomElement Row, DomElement Cell)>();
        for (var index = 0; index < 3; index++)
        {
            var row = document.CreateElement("tr");
            var cell = document.CreateElement("td");
            row.AppendChild(cell);
            table.AppendChild(row);
            rows.Add((row, cell));
        }

        var state = new MutableUserActionState { Hovered = rows[0].Row };
        var engine = EngineWith("td { color: blue; } tr:hover > td { color: red; }", state);

        Assert.Equal("red", engine.GetComputedStyle(rows[0].Cell).GetPropertyValue("color"));
        var untouched = engine.GetComputedStyle(rows[2].Cell);
        var untouchedCascade = engine.GetCascadedStyle(rows[2].Cell);
        Assert.Equal("blue", untouched.GetPropertyValue("color"));
        Assert.Equal("blue", engine.GetComputedStyle(rows[1].Cell).GetPropertyValue("color"));

        state.Hovered = rows[1].Row;
        engine.InvalidateComputedStyleCaches(new HashSet<DomElement>(ReferenceEqualityComparer.Instance)
        {
            rows[0].Row, rows[0].Cell, rows[1].Row, rows[1].Cell,
        });

        Assert.Equal("blue", engine.GetComputedStyle(rows[0].Cell).GetPropertyValue("color"));
        Assert.Equal("red", engine.GetComputedStyle(rows[1].Cell).GetPropertyValue("color"));
        Assert.Same(untouched, engine.GetComputedStyle(rows[2].Cell));
        Assert.Same(untouchedCascade, engine.GetCascadedStyle(rows[2].Cell));
    }

    [Fact]
    public void Targeted_Invalidation_Clears_Pseudo_And_Print_Variants()
    {
        var (document, _, body) = NewDocument();
        var target = document.CreateElement("div");
        var other = document.CreateElement("div");
        body.AppendChild(target);
        body.AppendChild(other);

        var state = new MutableUserActionState { Hovered = target };
        var engine = EngineWith("""
            div, div::before { color: blue; }
            div:hover, div:hover::before { color: red; }
            @media print {
                div, div::before { color: black; }
                div:hover, div:hover::before { color: green; }
            }
            """, state);

        var otherScreen = engine.GetComputedStyle(other, pseudoElement: "::before");
        AssertColors("red");
        CssComputedStyle otherPrint;
        using (CssPagedMedia.Pin(480, 288))
        {
            otherPrint = engine.GetComputedStyle(other, pseudoElement: "::before");
            AssertColors("green");
        }

        state.Hovered = null;
        engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { target });

        AssertColors("blue");
        Assert.Same(otherScreen, engine.GetComputedStyle(other, pseudoElement: "::before"));
        using (CssPagedMedia.Pin(480, 288))
        {
            AssertColors("black");
            Assert.Same(otherPrint, engine.GetComputedStyle(other, pseudoElement: "::before"));
        }

        void AssertColors(string color)
        {
            Assert.Equal(color, engine.GetComputedStyle(target).GetPropertyValue("color"));
            Assert.Equal(color, engine.GetComputedStyle(target, pseudoElement: "::before").GetPropertyValue("color"));
        }
    }

    [Fact]
    public void Cached_Rollback_Slots_Survive_Later_Cascades()
    {
        var (document, _, body) = NewDocument();
        var first = document.CreateElement("div");
        var second = document.CreateElement("div");
        first.ClassName = "first";
        second.ClassName = "second";
        body.AppendChild(first);
        body.AppendChild(second);
        var engine = EngineWith("""
            @layer base { .first { width: 17px } }
            .first { width: var(--missing, revert-layer) }
            .second { width: 51px }
            """);

        Assert.Equal("var(--missing, revert-layer)", engine.GetCascadedDeclaredValues(first)["width"]);
        Assert.Equal("51px", engine.GetCascadedStyle(second)["width"]);
        Assert.Equal("17px", engine.GetComputedStyle(first).GetPropertyValue("width"));
    }

    // Only a link gets the style of one, in the older spelling as in the standard one. The older was guessed
    // to match, so `:-webkit-any-link { color: green }` coloured every element of the page.
    [Theory]
    [InlineData(":-webkit-any-link", "a")]
    [InlineData(":not(:-webkit-any-link)", "form input label p")]
    [InlineData(":any-link", "a")]
    [InlineData(":not(:any-link)", "form input label p")]
    public void Any_Link_Styles_Only_Links_In_Either_Spelling(string selector, string styled)
    {
        var (document, _, body) = NewDocument();
        foreach (var name in new[] { "form", "input", "label", "p" })
            body.AppendChild(document.CreateElement(name));
        Link(body, "#");

        var engine = EngineWith(selector + " { color: green; }");

        Assert.Equal(styled, string.Join(' ', body.ChildElements
            .Where(element => engine.GetCascadedStyle(element).ContainsKey("color"))
            .Select(element => element.LocalName)));
    }

    // A visited link takes only its colours from its visited style -- in which :visited matches it and
    // :link does not -- each with the alpha of its unvisited colour; everything else, and every query
    // but the renderer's cascade, is as if it were not visited.
    [Fact]
    public void A_Visited_Link_Takes_Only_Colours_From_Its_Visited_Style()
    {
        var (_, _, body) = NewDocument();
        var seen = Link(body, "/seen");
        var fresh = Link(body, "/new");

        var state = new VisitedLinks(seen);
        var engine = EngineWith(
            "a:link { color: red; font-weight: bold; } " +
            "a:visited { color: green; font-size: 40px; background-color: yellow; text-decoration-color: blue; } " +
            "a { background-color: rgba(255, 0, 0, 0.5); }",
            state);

        var visited = engine.GetCascadedStyle(seen);
        Assert.Equal("green", visited["color"]);
        Assert.Equal("700", visited["font-weight"]);
        Assert.False(visited.ContainsKey("font-size"));
        Assert.Equal("rgba(255, 255, 0, 0.502)", visited["background-color"]);
        Assert.Equal("blue", visited["text-decoration-color"]);

        var unvisited = engine.GetCascadedStyle(fresh);
        Assert.Equal("red", unvisited["color"]);
        Assert.Equal("rgba(255, 0, 0, 0.5)", unvisited["background-color"]);

        Assert.Equal("red", engine.GetComputedStyle(seen).GetPropertyValue("color"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(17)]
    public void Renderer_Snapshots_Survive_Reentrant_And_Later_Cascades(int customPropertyCount)
    {
        var (document, _, body) = NewDocument();
        var link = Link(body, "/seen");
        var other = document.CreateElement("div");
        body.AppendChild(other);
        var declarations = string.Concat(Enumerable.Range(0, customPropertyCount).Select(index => $"--token-{index}: 2px;"));
        var state = new VisitedLinks(link);
        var engine = EngineWith(
            $"a {{ color: blue; width: 10px; {declarations} }} " +
            "a:visited { color: green; width: 99px } div { padding-left: 3px }", state);

        IReadOnlyDictionary<string, string>? nested = null;
        state.OnCheck = () =>
        {
            state.OnCheck = null;
            nested = engine.GetCascadedStyle(other);
        };

        var snapshot = engine.GetCascadedStyle(link);
        Assert.Equal("3px", nested!["padding-left"]);
        Assert.Equal("green", snapshot["color"]);
        Assert.Equal("10px", snapshot["WIDTH"]);
        Assert.False(snapshot.ContainsKey("padding-left"));
        Assert.Equal(2 + customPropertyCount, snapshot.Count);

        engine.InvalidateComputedStyleCaches();
        engine.GetCascadedStyle(other);
        Assert.Equal("green", snapshot["color"]);
        Assert.Equal("10px", snapshot["width"]);
        Assert.Equal(2 + customPropertyCount, snapshot.Count);
    }

    // What is inside a visited link is styled with it -- a.visited's descendants match `a:visited span`
    // -- and a colour the visited style leaves undeclared is inherited, not the :link one.
    [Fact]
    public void A_Visited_Links_Descendants_Share_Its_Visited_Style()
    {
        var (document, _, body) = NewDocument();
        var seen = Link(body, "/seen");
        var inside = document.CreateElement("span");
        seen.AppendChild(inside);
        var fresh = Link(body, "/new");
        var freshInside = document.CreateElement("span");
        fresh.AppendChild(freshInside);

        var engine = EngineWith("span { color: red; } a:visited span { color: green; } a:link { color: blue; }", new VisitedLinks(seen));

        Assert.Equal("green", engine.GetCascadedStyle(inside)["color"]);
        Assert.Equal("red", engine.GetCascadedStyle(freshInside)["color"]);
        Assert.False(engine.GetCascadedStyle(seen).ContainsKey("color"));
        Assert.Equal("blue", engine.GetCascadedStyle(fresh)["color"]);
    }

    // A visited background the visited style leaves transparent is the unvisited one, and one it sets
    // over a transparent unvisited background stays transparent.
    [Fact]
    public void A_Visited_Background_Never_Shows_What_The_Unvisited_One_Hides()
    {
        var (_, _, body) = NewDocument();
        var kept = Link(body, "/kept");
        var hidden = Link(body, "/hidden");
        kept.ClassName = "kept";
        hidden.ClassName = "hidden";

        var engine = EngineWith(
            "a.kept:link { background-color: yellow; } a.hidden:visited { background-color: yellow; }",
            new VisitedLinks(kept, hidden));

        Assert.Equal("yellow", engine.GetCascadedStyle(kept)["background-color"]);
        Assert.Equal("rgba(255, 255, 0, 0)", engine.GetCascadedStyle(hidden)["background-color"]);

        // The colour of the text is one that it sets.
        engine = EngineWith(
            ".kept { background-color: white; } a:visited { color: green; background-color: currentcolor; }",
            new VisitedLinks(kept, hidden));

        Assert.Equal("green", engine.GetCascadedStyle(kept)["background-color"]);
        Assert.Equal("rgba(0, 128, 0, 0)", engine.GetCascadedStyle(hidden)["background-color"]);
    }

    // The border of a visited link has the colour that its text is painted in, with the alpha that has, and
    // so has that of what is inside the link. A script gets the one of a link that is not visited.
    [Fact]
    public void A_Visited_Links_Border_Has_The_Colour_Of_Its_Text()
    {
        var (document, _, body) = NewDocument();
        var seen = Link(body, "/seen");
        var inside = document.CreateElement("span");
        seen.AppendChild(inside);
        var fresh = Link(body, "/new");

        var engine = EngineWith(
            "a { color: rgba(0, 0, 255, 0.5); } a:visited { color: green; } a, span { border: 1px solid; }",
            new VisitedLinks(seen));

        Assert.Equal("rgba(0, 128, 0, 0.502)", engine.GetCascadedStyle(seen)["color"]);
        Assert.Equal("rgba(0, 128, 0, 0.502)", engine.GetCascadedStyle(seen)["border-top-color"]);
        Assert.Equal("rgba(0, 128, 0, 0.502)", engine.GetCascadedStyle(inside)["border-top-color"]);
        Assert.Equal("rgba(0, 0, 255, 0.5)", engine.GetCascadedStyle(fresh)["border-top-color"]);
        Assert.Equal("rgba(0, 0, 255, 0.5)", engine.GetComputedStyle(seen).GetPropertyValue("border-top-color"));
    }

    private static DomElement Link(DomElement parent, string href)
    {
        var link = parent.OwnerDocument!.CreateElement("a");
        link.SetAttribute("href", href);
        parent.AppendChild(link);
        return link;
    }

    private sealed class VisitedLinks(params DomElement[] visited) : ICssSelectorStateProvider
    {
        public Action? OnCheck { get; set; }

        public CssElementState GetElementState(DomElement element)
        {
            OnCheck?.Invoke();
            return Array.IndexOf(visited, element) >= 0 ? CssElementState.Visited : CssElementState.None;
        }
    }

    private sealed class MutableUserActionState : ICssSelectorStateProvider
    {
        public DomElement? Hovered { get; set; }

        public DomElement? Focused { get; set; }

        public CssUserActionState GetUserActionState(DomElement element)
        {
            var state = CssUserActionState.None;
            if (ReferenceEquals(element, Hovered))
                state |= CssUserActionState.Hover;
            if (ReferenceEquals(element, Focused))
                state |= CssUserActionState.Focus | CssUserActionState.FocusVisible;
            for (var current = Focused; current is not null; current = current.ParentElement)
            {
                if (ReferenceEquals(current, element))
                    state |= CssUserActionState.FocusWithin;
            }

            return state;
        }
    }

    /// <summary>Counts how often a rule's :hover is tested against one element.</summary>
    private sealed class CountingUserActionState(DomElement counted) : ICssSelectorStateProvider
    {
        public int Questions { get; private set; }

        public CssUserActionState GetUserActionState(DomElement element)
        {
            if (ReferenceEquals(element, counted))
                Questions++;
            return CssUserActionState.None;
        }
    }

    private static CssStyleEngine EngineWith(string css, ICssSelectorStateProvider? state = null)
    {
        var engine = new CssStyleEngine(state);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return engine;
    }

    // Splits a CSS value on commas that sit outside any parenthesised group —
    // used to inspect per-layer background longhands in assertions.
    private static List<string> SplitTopLevelCommas(string value)
    {
        var parts = new List<string>();
        var sb = new System.Text.StringBuilder();
        int depth = 0;
        foreach (char c in value)
        {
            if (c == '(') depth++;
            else if (c == ')' && depth > 0) depth--;

            if (c == ',' && depth == 0)
            {
                parts.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }
        if (sb.Length > 0)
            parts.Add(sb.ToString().Trim());
        return parts;
    }

    private static (DomDocument Document, DomElement Html, DomElement Body) NewDocument()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(html);
        html.AppendChild(body);
        return (document, html, body);
    }

    [Fact]
    public void Cascade_Resolves_By_Specificity_Then_Source_Order()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "x";
        div.ClassName = "c";
        body.AppendChild(div);

        var engine = EngineWith("div { color: red; } .c { color: green; } #x { color: blue; }");

        Assert.Equal("blue", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Cascade_Later_Declaration_Wins_On_Specificity_Tie()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.ClassName = "c";
        body.AppendChild(div);

        var engine = EngineWith(".c { color: red; } .c { color: green; }");

        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Important_Declaration_Beats_Higher_Specificity_Normal()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "x";
        div.ClassName = "c";
        body.AppendChild(div);

        var engine = EngineWith("#x { color: blue; } .c { color: green !important; }");

        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Inline_Style_Beats_Selector_Declarations()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.SetAttribute("style", "color: orange;");
        body.AppendChild(div);

        var engine = EngineWith("div { color: red; }");

        Assert.Equal("orange", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Inherited_Property_Flows_To_Child_Without_Own_Declaration()
    {
        var (_, _, body) = NewDocument();
        var parent = body.OwnerDocument.CreateElement("div");
        parent.ClassName = "p";
        var child = body.OwnerDocument.CreateElement("span");
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith(".p { color: purple; }");

        Assert.Equal("purple", engine.GetComputedStyle(child).GetPropertyValue("color"));
    }

    [Fact]
    public void Non_Inherited_Property_Falls_Back_To_Initial_Value()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("body { display: flex; }");
        var style = engine.GetComputedStyle(div);

        // display is not inherited, so the child keeps its initial value.
        Assert.Equal("inline", style.GetPropertyValue("display"));
        Assert.Equal("rgb(0, 0, 0)", style.GetPropertyValue("color"));
    }

    [Fact]
    public void Shorthand_Margin_Expands_To_Longhands()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { margin: 10px 20px; }");
        var style = engine.GetComputedStyle(div);

        Assert.Equal("10px", style.GetPropertyValue("margin-top"));
        Assert.Equal("20px", style.GetPropertyValue("margin-right"));
        Assert.Equal("10px", style.GetPropertyValue("margin-bottom"));
        Assert.Equal("20px", style.GetPropertyValue("margin-left"));
    }

    [Fact]
    public void Shorthand_Background_Single_Layer_Expands_To_Longhands()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { background: red no-repeat fixed left top / 50px 60px; }");
        var style = engine.GetComputedStyle(div);

        Assert.Equal("red", style.GetPropertyValue("background-color"));
        Assert.Equal("no-repeat", style.GetPropertyValue("background-repeat"));
        Assert.Equal("fixed", style.GetPropertyValue("background-attachment"));
        Assert.Equal("left top", style.GetPropertyValue("background-position"));
        Assert.Equal("50px 60px", style.GetPropertyValue("background-size"));
    }

    [Fact]
    public void Shorthand_Background_Preserves_All_Comma_Separated_Layers()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // Regression: the multi-layer `background` shorthand must keep every
        // layer and emit a clean comma-joined background-image. Dropping layers
        // or leaving a trailing comma corrupts the value the renderer's paint
        // walker splits back into per-layer gradients
        // (background-attachment-margin-root WPT tests).
        var engine = EngineWith(
            "div { background: linear-gradient(rgba(0,255,0,0.5), rgba(0,0,255,0.5)), " +
            "linear-gradient(rgba(0,0,0,1), rgba(0,0,0,1)); }");
        var style = engine.GetComputedStyle(div);
        var image = style.GetPropertyValue("background-image");

        // Both gradient layers survive, split cleanly on the top-level comma.
        var layers = SplitTopLevelCommas(image);
        Assert.Equal(2, layers.Count);
        Assert.All(layers, layer => Assert.StartsWith("linear-gradient(", layer));
        // No phantom "none" layer and no stray trailing comma artifact.
        Assert.DoesNotContain("none", image);
        Assert.False(image.TrimEnd().EndsWith(","));
        Assert.Equal("transparent", style.GetPropertyValue("background-color"));
    }

    [Fact]
    public void Shorthand_Background_Does_Not_Override_Explicit_Attachment_Longhand()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // The `background` shorthand resets attachment to its initial value, but
        // a later `background-attachment` longhand must win (matches the
        // background-attachment-margin-root tests, where the per-layer
        // scroll/fixed split is supplied as a longhand after the shorthand).
        var engine = EngineWith(
            "div { background: linear-gradient(red, blue), linear-gradient(black, black); " +
            "background-attachment: scroll, fixed; }");
        var style = engine.GetComputedStyle(div);

        Assert.Equal("scroll, fixed", style.GetPropertyValue("background-attachment"));
    }

    // A longhand that a CSS-wide keyword resets has its initial value in the computed style. In the others,
    // which have no initial values, it is not there, like one that is not declared. It got the value of the
    // shorthand before it back.
    [Theory]
    [InlineData("outline: 1px solid red", "outline-width")]
    [InlineData("outline: 1px solid red", "outline-style")]
    [InlineData("outline: 1px solid red", "outline-color")]
    [InlineData("background: url(a.png) fixed", "background-attachment")]
    [InlineData("background: red left / cover", "background-size")]
    [InlineData("background: red content-box", "background-origin")]
    [InlineData("background: red content-box", "background-clip")]
    [InlineData("--o: 1px solid red; outline: var(--o)", "outline-width")]
    [InlineData("outline: env(none, 1px solid red)", "outline-style")]
    public void A_Longhand_That_A_Keyword_Resets_Does_Not_Get_The_Shorthands_Value(string shorthand, string longhand)
    {
        foreach (var keyword in new[] { "initial", "UNSET", "revert", "revert-layer", "var(--none, initial)" })
        {
            // That is all the keyword changes.
            var styles = StylesWith(shorthand);
            Assert.All(styles, style => Assert.True(style.Remove(longhand)));
            styles[0][longhand] = CssComputedDefaults.InitialValues[longhand];
            Assert.Equal(styles, StylesWith($"{shorthand}; {longhand}: {keyword}"));
        }

        static Dictionary<string, string>[] StylesWith(string inlineStyle)
        {
            var (_, _, body) = NewDocument();
            var div = body.OwnerDocument.CreateElement("div");
            div.SetAttribute("style", inlineStyle);
            body.AppendChild(div);

            var engine = EngineWith("");
            return
            [
                new(engine.GetComputedStyle(div).Properties),
                new(engine.GetSparseComputedStyle(div)),
                new(engine.GetCascadedStyle(div, includeInlineStyle: true)),
            ];
        }
    }

    // A keyword on a longhand and a shorthand with a var() compete by their weight, like any declarations.
    // The values are Chromium's. An outline-width that is reset is 3px.
    [Theory]
    [InlineData("#t { outline-width: initial; outline: var(--o) }", "outline-width", "1px")]
    [InlineData("#t { font-size: initial; font: var(--f) }", "font-size", "20px")]
    [InlineData("#t { outline: var(--o) } .c { outline-width: unset }", "outline-width", "1px")]
    [InlineData("@layer { #t { outline-width: revert } } .c { outline: var(--o) }", "outline-width", "1px")]
    [InlineData("#t { font: var(--f); font-size: initial }", "font-size", "16px")]
    [InlineData("#t { outline-width: unset } .c { outline: var(--o) }", "outline-width", "3px")]
    [InlineData("@layer { #t { outline: var(--o) } } .c { outline-width: initial }", "outline-width", "3px")]
    [InlineData("#t { outline: var(--o) } .c { outline-width: revert !important }", "outline-width", "3px")]
    // `revert-layer` goes back to the shorthand in the layer below, which may leave the longhand out.
    [InlineData("@layer { #t { outline: var(--o) } } .c { outline: 5px solid; outline-width: revert-layer }", "outline-width", "1px")]
    [InlineData("@layer { #t { outline: var(--s) } } .c { outline: 5px solid; outline-width: revert-layer }", "outline-width", "3px")]
    public void A_Keyword_And_A_Shorthand_With_A_Var_Compete_For_A_Longhand(string css, string property, string expected)
    {
        var (_, _, body) = NewDocument();
        body.SetAttribute("style", "--o: 1px solid red; --s: solid; --f: italic 20px serif");
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        div.ClassName = "c";
        body.AppendChild(div);

        Assert.Equal(expected, EngineWith(css).GetComputedStyle(div).GetPropertyValue(property));
    }

    [Fact]
    public void Custom_Property_Is_Inherited_And_Var_Is_Resolved()
    {
        var (_, html, body) = NewDocument();
        html.SetAttribute("style", "--accent: teal;");
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { color: var(--accent); }");

        Assert.Equal("teal", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Var_Falls_Back_When_Custom_Property_Is_Missing()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { color: var(--missing, crimson); }");

        Assert.Equal("crimson", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    /// <summary>
    /// A parenthesis in a string and an escaped one neither end a <c>var()</c> or an <c>env()</c> nor open
    /// anything in it. <c>var(--none, ")")</c> ended in the string, and its last two characters were left over
    /// in the value. An escaped comma belongs to the name of the property.
    /// </summary>
    [Theory]
    [InlineData("content", "content: var(--none, \")\")", "\")\"")]
    [InlineData("content", "content: \"<\" var(--none, \"a (b\") \">\"", "\"<\" \"a (b\" \">\"")]
    [InlineData("content", "content: var(--none, \"\\\")\") 'c'", "\"\\\")\" 'c'")]
    [InlineData("content", "content: var(--none, var(--none, ')')) \"c\"", "')' \"c\"")]
    [InlineData("content", "--x: \"a\"; content: var(--x, \")\") \"c\"", "\"a\" \"c\"")]
    [InlineData("content", "--x: var(--none, \")\") \"c\"; content: var(--x)", "\")\" \"c\"")]
    [InlineData("content", "content: env(none, \")\") \"c\"", "\")\" \"c\"")]
    [InlineData("font-family", "font-family: var(--none, a\\)b), serif", "a\\)b, serif")]
    [InlineData("font-family", "font: 12px var(--none, \"A (B\"), serif", "\"A (B\", serif")]
    [InlineData("width", "--a\\,b: 7px; width: var(--a\\,b, 3px)", "7px")]
    public void Strings_And_Escapes_Are_No_Syntax_In_A_Substitution(string property, string declarations, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith($"div {{ {declarations}; }}");

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue(property));
        Assert.Equal(expected, engine.GetCascadedStyle(div)[property]);
    }

    [Fact]
    public void Env_Unknown_Name_Falls_Back_To_Provided_Default()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // env(test) is not a UA-defined variable, so the comma-separated fallback
        // is substituted (WPT css-env/fallback-nested-var, with the fallback here
        // a plain value rather than a nested var()).
        var engine = EngineWith("div { color: env(test, crimson); }");

        Assert.Equal("crimson", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Env_Unknown_Name_Resolves_Nested_Var_Fallback()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // The env() fallback may itself contain a var() reference, which must be
        // resolved (WPT css-env/fallback-nested-var).
        var engine = EngineWith(
            "div { --main: rgb(0, 128, 0); color: env(test, var(--main)); }");

        Assert.Equal("rgb(0, 128, 0)", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Env_Unknown_Name_Without_Fallback_Is_Invalid_And_Overrides_Previous()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // An unknown env() with no fallback is invalid at computed-value time. The
        // second declaration still wins the cascade over `green`, so the property
        // resets to its initial value rather than reviving the earlier declaration
        // (WPT css-env/unknown-env-names-override-previous).
        var engine = EngineWith(
            "div { background-color: green; background-color: env(unknown); }");

        var bg = engine.GetComputedStyle(div).GetPropertyValue("background-color");
        Assert.DoesNotContain("green", bg);
        Assert.DoesNotContain("env(", bg);
    }

    [Fact]
    public void Env_Reference_Is_A_Supported_Feature_Query()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // @supports (property: env(name)) is true: env() is valid declaration
        // syntax regardless of whether the name resolves, so the guarded rule
        // applies (WPT css-env/at-supports).
        var engine = EngineWith(
            "@supports (background-color: env(test)) { div { color: rgb(0, 128, 0); } }");

        Assert.Equal("rgb(0, 128, 0)", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Cyclic_Custom_Properties_Resolve_To_Invalid_Without_Exhausting_Memory()
    {
        var (_, html, body) = NewDocument();
        // Branching mutual cycle: --a references --b twice and vice-versa. Without
        // cycle detection each resolution pass doubles the value, blowing up to
        // gigabytes and aborting the process (WPT #1136 shard SIGABRT / OOM).
        html.SetAttribute("style", "--a: var(--b) var(--b); --b: var(--a) var(--a);");
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { color: var(--a, fallback); }");

        // The point of the test is that this returns at all (no OOM / no hang) and
        // never emits a multi-megabyte expansion of the cyclic value.
        var color = engine.GetComputedStyle(div).GetPropertyValue("color");
        Assert.DoesNotContain("var(", color);
        Assert.True(color.Length < 64);
    }

    [Fact]
    public void Acyclic_Exponential_Custom_Property_Chain_Falls_Back_Without_Exhausting_Memory()
    {
        var (_, html, body) = NewDocument();
        // Non-cyclic "billion laughs": each property references the one below it
        // twice, so a naive substitution doubles per level and reaches gigabytes
        // by --prop30 (WPT css-variables/variable-exponential-blowup → SIGABRT).
        // No cycle exists, so cycle detection alone does not help — the length
        // bound must kick in and make the overflowing property guaranteed-invalid.
        var chain = new System.Text.StringBuilder("--prop0: lol;");
        for (var i = 1; i <= 30; i++)
            chain.Append($"--prop{i}: var(--prop{i - 1}) var(--prop{i - 1});");
        html.SetAttribute("style", chain.ToString());
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { background-color: var(--prop30, green); }");

        // The deep property overflows → guaranteed-invalid → the var() uses its
        // fallback. The point is this returns at all (no OOM / no hang).
        var bg = engine.GetComputedStyle(div).GetPropertyValue("background-color");
        Assert.Equal("green", bg);
    }

    [Fact]
    public void Self_Referential_Custom_Property_Does_Not_Recurse_Forever()
    {
        var (_, html, body) = NewDocument();
        html.SetAttribute("style", "--loop: var(--loop);");
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { width: var(--loop, 10px); }");

        // --loop is cyclic → guaranteed-invalid, so the var() falls back to 10px.
        var width = engine.GetComputedStyle(div).GetPropertyValue("width");
        Assert.Equal("10px", width);
    }

    // Each element's styles used to rebuild the custom properties of all its ancestors, twice, so a
    // document's styles cost the sum of its elements' depths: 40% of every pointer move on
    // html5test.com, a page that declares no custom property at all.
    [Theory]
    [InlineData("")]
    [InlineData("html { --accent: teal; } div { color: var(--accent); }")]
    public void Custom_Properties_Are_Resolved_Once_Per_Element(string css)
    {
        var (_, html, body) = NewDocument();
        var elements = new List<DomElement> { html, body };
        var parent = body;
        for (var depth = 0; depth < 40; depth++)
        {
            var div = body.OwnerDocument.CreateElement("div");
            parent.AppendChild(div);
            elements.Add(div);
            parent = div;
        }

        var engine = EngineWith(css);
        foreach (var element in elements)
        {
            engine.GetComputedStyle(element);
            engine.GetCascadedStyle(element);
            engine.GetCascadedStyle(element, includeInlineStyle: true);
        }

        Assert.Equal(elements.Count, engine.CustomPropertyResolutionCount);
        if (css.Length > 0)
            Assert.Equal("teal", engine.GetComputedStyle(parent).GetPropertyValue("color"));
    }

    // An ancestor's custom properties come from its whole cascade, inline style included, read from
    // the engine's inline source. They came from its `style` attribute, which a host's inline source
    // stands in for: HtmlBridge's holds what a script set, which never reaches the attribute.
    [Fact]
    public void An_Ancestors_Inline_Custom_Property_Comes_From_The_Inline_Source()
    {
        var (_, html, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { color: var(--accent, red); }");
        engine.SetInlineStyleSource(element => ReferenceEquals(element, html) ? "--accent: green" : null);

        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
        Assert.Equal("green", engine.GetCascadedStyle(div)["color"]);
    }

    // The renderer's cascade leaves inline style out of the ordinary properties, but an element's own
    // custom properties always included its inline ones -- after which its sheet's were laid over them
    // again, so a sheet's `--accent` beat an inline one.
    [Fact]
    public void An_Inline_Custom_Property_Beats_A_Sheets_In_The_Renderers_Cascade()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.SetAttribute("style", "--accent: green");
        body.AppendChild(div);

        var engine = EngineWith("div { --accent: red; color: var(--accent); }");
        var cascaded = engine.GetCascadedStyle(div);

        Assert.Equal("green", cascaded["--accent"]);
        Assert.Equal("green", cascaded["color"]);
        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    // Every element had a map of its own, its parent's copied and resolved again, though few elements
    // declare a custom property: the variables a page keeps on :root were copied for each element.
    [Fact]
    public void Elements_That_Declare_No_Custom_Property_Share_Their_Parents()
    {
        var (_, _, body) = NewDocument();
        var own = body.OwnerDocument.CreateElement("div");
        own.ClassName = "own";
        var inside = body.OwnerDocument.CreateElement("div");
        var beside = body.OwnerDocument.CreateElement("div");
        body.AppendChild(own);
        own.AppendChild(inside);
        body.AppendChild(beside);

        var engine = EngineWith(
            "html { --a: red; --b: blue; } .own { --a: green; } div { color: var(--a); background-color: var(--b); }");

        foreach (var (element, color) in new[] { (own, "green"), (inside, "green"), (beside, "red") })
        {
            Assert.Equal(color, engine.GetCascadedStyle(element)["color"]);
            Assert.Equal("blue", engine.GetCascadedStyle(element)["background-color"]);
        }

        // The root's, which body and the second div share, and .own's, which the div inside it shares.
        Assert.Equal(2, engine.DistinctCustomPropertyMapCount);
    }

    [Fact]
    public void A_Pseudo_Elements_Own_Custom_Properties_Cover_Its_Elements()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith(
            "div { --a: red; color: var(--a); } " +
            "div::before { --a: green; color: var(--a); } div::after { color: var(--a); }");

        Assert.Equal("green", engine.GetCascadedStyle(div, "::before")["color"]);
        Assert.Equal("green", engine.GetComputedStyle(div, pseudoElement: "::before").GetPropertyValue("--a"));
        Assert.Equal("red", engine.GetCascadedStyle(div, "::after")["color"]);
        Assert.Equal("red", engine.GetCascadedStyle(div)["--a"]);
    }

    // A style's custom properties come from the cascade with inline style, the renderer's other
    // properties from the one without it. For an element without inline style, and for a pseudo-element,
    // the two are one cascade, but the rules were matched for each.
    [Theory]
    [InlineData(null, null, 1)]
    [InlineData("", null, 1)]
    [InlineData("width: 1px", null, 2)]
    [InlineData("width: 1px", "::before", 1)]
    public void Rules_Are_Matched_Once_Where_Inline_Style_Adds_Nothing(string? style, string? pseudoElement, int expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        if (style is not null)
            div.SetAttribute("style", style);
        body.AppendChild(div);

        var state = new CountingUserActionState(div);
        var engine = EngineWith($"div:hover{pseudoElement} {{ color: red; }}", state);
        engine.GetCascadedStyle(div, pseudoElement);
        engine.GetCascadedStyle(div, pseudoElement, includeInlineStyle: true);
        engine.GetComputedStyle(div, pseudoElement: pseudoElement);

        Assert.Equal(expected, state.Questions);
    }

    // A pseudo-element inherits custom properties from its originating element, as it does every other
    // property. They were resolved against that element's parent, so `inherit` on p::before took the
    // div's value. The colors here and below are Chromium's.
    [Theory]
    [InlineData("p::before { color: var(--c); }", "red")]
    [InlineData("p::before { --c: inherit; color: var(--c); }", "red")]
    [InlineData("p::before { --c: unset; color: var(--c); }", "red")]
    [InlineData("p::before { --c: revert; color: var(--c); }", "red")]
    [InlineData("p::before { --c: initial; color: var(--c, lime); }", "lime")]
    [InlineData("p::before { --c: lime; color: var(--c); }", "lime")]
    // Registered as inheriting, which changes nothing but what `initial` is.
    [InlineData("@property --c { syntax: \"*\"; inherits: true; initial-value: green; } p::before { --c: inherit; color: var(--c); }", "red")]
    [InlineData("@property --c { syntax: \"*\"; inherits: true; initial-value: green; } p::before { --c: initial; color: var(--c); }", "green")]
    public void A_Pseudo_Element_Inherits_Custom_Properties_From_Its_Originating_Element(string css, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        div.AppendChild(paragraph);

        var engine = EngineWith("div { --c: blue; } p { --c: red; } " + css);

        Assert.Equal(expected, engine.GetComputedStyle(paragraph, pseudoElement: "::before").GetPropertyValue("color"));
        Assert.Equal(expected, engine.GetCascadedStyle(paragraph, "::before")["color"]);
    }

    // A registered property that does not inherit stops at the originating element, as it does at a
    // parent: the pseudo-element used to start from a copy of that element's whole map, whatever the
    // registrations said. An explicit `inherit` still takes the element's value.
    [Theory]
    [InlineData("initial-value: green;", "p::before { color: var(--n); }", "green")]
    [InlineData("initial-value: green;", "p::before { --n: unset; color: var(--n); }", "green")]
    [InlineData("initial-value: green;", "p::before { --n: inherit; color: var(--n); }", "red")]
    [InlineData("initial-value: green;", "p::before { --n: lime; color: var(--n); }", "lime")]
    [InlineData("", "p::before { color: var(--n, lime); }", "lime")]
    public void A_Property_Registered_Not_To_Inherit_Does_Not_Reach_A_Pseudo_Element(
        string initialValue, string css, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        div.AppendChild(paragraph);

        var engine = EngineWith(
            "@property --n { syntax: \"*\"; inherits: false; " + initialValue + " } div { --n: blue; } p { --n: red; } " + css);

        Assert.Equal(expected, engine.GetComputedStyle(paragraph, pseudoElement: "::before").GetPropertyValue("color"));
        Assert.Equal(expected, engine.GetCascadedStyle(paragraph, "::before")["color"]);
    }

    // The root has no parent element, but its pseudo-elements have the root to inherit from.
    [Fact]
    public void A_Pseudo_Element_Of_The_Root_Inherits_The_Roots_Custom_Properties()
    {
        var (_, html, _) = NewDocument();
        var engine = EngineWith("html { --c: red; } html::before { --c: inherit; color: var(--c); }");

        Assert.Equal("red", engine.GetComputedStyle(html, pseudoElement: "::before").GetPropertyValue("color"));
    }

    [Fact]
    public void Media_Query_Applies_Only_When_Environment_Matches()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { color: red; } @media (min-width: 500px) { div { color: green; } }");

        Assert.Equal("red", engine.GetComputedStyle(div, new CssEnvironment(300, 600)).GetPropertyValue("color"));
        Assert.Equal("green", engine.GetComputedStyle(div, new CssEnvironment(800, 600)).GetPropertyValue("color"));
    }

    [Fact]
    public void Pseudo_Element_Rules_Match_Only_For_That_Pseudo()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div::before { content: \"hi\"; }");

        Assert.Equal("\"hi\"", engine.GetComputedStyle(div, pseudoElement: "::before").GetPropertyValue("content"));
        Assert.NotEqual("\"hi\"", engine.GetComputedStyle(div).GetPropertyValue("content"));
    }

    // A `/*` in a string or in an unquoted url(…) is no comment. It was taken for one: `"/* x */"` came out
    // as `""`, `"a/*b"` as `"a`, and the url without quotes lost its end and the rest of the sheet with it.
    [Theory]
    [InlineData("content", "\"/* x */\"")]
    [InlineData("content", "\"a/*b\"")]
    [InlineData("content", "'a' /* c */ '/*'", "'a'  '/*'")]
    [InlineData("background-image", "url(\"http://x.test/a/*b*/c.png\")")]
    [InlineData("background-image", "url(http://x.test/a/*b.png)")]
    [InlineData("background-image", "url(http://x.test/a/*b.png), /* c */url(c/*d.png)", "url(http://x.test/a/*b.png), url(c/*d.png)")]
    [InlineData("background", "/* c */url(http://x.test/a/*b.png) no-repeat", "url(http://x.test/a/*b.png) no-repeat")]
    public void A_Comment_Mark_In_A_String_Or_A_Url_Is_Part_Of_The_Value(string property, string value, string? expected = null)
    {
        var (_, _, body) = NewDocument();
        var link = body.OwnerDocument.CreateElement("a");
        var paragraph = body.OwnerDocument.CreateElement("p");
        body.AppendChild(link);
        body.AppendChild(paragraph);

        var engine = EngineWith($"a::before {{ {property}: {value}; color: green; }} p {{ color: green; }}");
        var before = engine.GetComputedStyle(link, pseudoElement: "::before");

        Assert.Equal(expected ?? value, before.GetPropertyValue(property));
        Assert.Equal("green", before.GetPropertyValue("color"));
        Assert.Equal("green", engine.GetComputedStyle(paragraph).GetPropertyValue("color"));

        // The same in a style attribute, whose declarations are split another way.
        link.SetAttribute("style", $"{property}: {value}; color: green");
        Assert.Equal(expected ?? value, new CssStyleEngine().GetComputedStyle(link).GetPropertyValue(property));
        Assert.Equal("green", new CssStyleEngine().GetComputedStyle(link).GetPropertyValue("color"));
    }

    // A closer that closes nothing makes its declaration invalid, and no other. It hid the rest of the block.
    [Theory]
    [InlineData("width: 1px)")]
    [InlineData("width: 1px]")]
    [InlineData("width: calc(1px])")]
    [InlineData("width: var(--w))")]
    [InlineData("--w: 1px)")]
    [InlineData("display: block)")]
    [InlineData("background-image: url(/*)*/)")]
    public void A_Declaration_With_A_Stray_Closer_Does_Not_Apply_And_Hides_Nothing(string faulty)
    {
        var (_, _, body) = NewDocument();
        var link = body.OwnerDocument.CreateElement("a");
        var paragraph = body.OwnerDocument.CreateElement("p");
        body.AppendChild(link);
        body.AppendChild(paragraph);
        var property = faulty[..faulty.IndexOf(':')];

        var engine = EngineWith($"a {{ {property}: inherit; {faulty}; color: green }} p {{ color: green }}");
        var expected = EngineWith($"a {{ {property}: inherit }}").GetComputedStyle(link).GetPropertyValue(property);

        Assert.Equal(expected, engine.GetComputedStyle(link).GetPropertyValue(property));
        Assert.Equal("green", engine.GetComputedStyle(link).GetPropertyValue("color"));
        Assert.Equal("green", engine.GetComputedStyle(paragraph).GetPropertyValue("color"));

        // The same in a style attribute, whose declarations are split another way.
        link.SetAttribute("style", $"{property}: inherit; {faulty}; color: green");
        Assert.Equal(expected, new CssStyleEngine().GetComputedStyle(link).GetPropertyValue(property));
        Assert.Equal("green", new CssStyleEngine().GetComputedStyle(link).GetPropertyValue("color"));
    }

    /// <summary>
    /// The lists in front of a block are split at their commas behind a stray closer too, and then it matters what
    /// it invalidates: all of a list of selectors, of names of layers or of container conditions, but only one of
    /// the media queries.
    /// </summary>
    [Theory]
    [InlineData("a) { opacity: 0 }", false)]
    [InlineData("p), a { opacity: 0 }", false)]
    [InlineData("a, p] { opacity: 0 }", false)]
    [InlineData("a:not(p]) { opacity: 0 }", false)]
    [InlineData("} p, a { opacity: 0 }", false)]
    [InlineData("body { p), a { opacity: 0 } }", false)]
    [InlineData("@media print), screen { a { opacity: 0 } }", true)]
    [InlineData("@media screen), print { a { opacity: 0 } }", false)]
    [InlineData("@media not print) { a { opacity: 0 } }", false)]
    [InlineData("@media (min-width: 1px]) { a { opacity: 0 } }", false)]
    [InlineData("@container (width > 1px), (width > 2px) { a { opacity: 0 } }", true)]
    [InlineData("@container (width > 1px]), (width > 2px) { a { opacity: 0 } }", false)]
    [InlineData("@container (width }> 1px), (width > 2px) { a { opacity: 0 } }", false)]
    [InlineData("@container not style(--x: 1]) { a { opacity: 0 } }", false)]
    [InlineData("@supports not (foo: bar)) { a { opacity: 0 } }", false)]
    // Were b declared first, the layer a would come after it and win.
    [InlineData("@layer a), b; @layer a { a { opacity: 0 } } @layer b { a { opacity: 1 } }", false)]
    [InlineData("@layer b, a; @layer a { a { opacity: 0 } } @layer b { a { opacity: 1 } }", true)]
    public void A_Stray_Closer_In_A_Prelude_Applies_Nothing_By_Mistake(string rule, bool applies)
    {
        var (_, _, body) = NewDocument();
        var link = body.OwnerDocument.CreateElement("a");
        body.AppendChild(link);

        var engine = EngineWith($"body {{ container-type: inline-size; width: 500px }} {rule} a {{ color: green }}");
        engine.UpdateEnvironment(new CssEnvironment(800, 600));

        Assert.Equal(applies, engine.GetComputedStyle(link).GetPropertyValue("opacity") == "0");
        Assert.Equal("green", engine.GetComputedStyle(link).GetPropertyValue("color"));
    }

    // What comes after the broken rule or declaration applies, and that itself does not, on any level.
    [Theory]
    [InlineData(".b) { color: blue } .b { color: red; width: 5px }", "red")]
    [InlineData(".b { color: red } .x] { top: 0 } .b { color: lime; width: 5px }", "lime")]
    [InlineData(".b { width: 5px; width: a); color: red } .c { margin: 0 }", "red")]
    public void What_Comes_After_A_Stray_Closer_Applies(string rules, string color)
    {
        var (_, _, body) = NewDocument();
        var paragraph = body.OwnerDocument.CreateElement("p");
        paragraph.ClassName = "b";
        body.AppendChild(paragraph);

        foreach (var around in new[] { "#", "@media screen { # }", "body { # }", "body { @media screen { # } }" })
        {
            var style = EngineWith(around.Replace("#", rules)).GetComputedStyle(paragraph);

            Assert.Equal(color, style.GetPropertyValue("color"));
            Assert.Equal("5px", style.GetPropertyValue("width"));
        }
    }

    [Theory]
    [InlineData("color: green; color: blue) ; width: 5px")]
    // At the end it hides nothing, but the declaration with it counted.
    [InlineData("width: 5px; color: green; color: rgb(0, 0, 255}")]
    [InlineData("color: green; width: var(--w, 5px); --w: calc(9px}")]
    public void A_Stray_Closer_In_A_Style_Attribute_Spoils_Only_Its_Own_Declaration(string declarations)
    {
        var (_, _, body) = NewDocument();
        body.SetAttribute("style", declarations);

        var style = new CssStyleEngine().GetComputedStyle(body);

        Assert.Equal("green", style.GetPropertyValue("color"));
        Assert.Equal("5px", style.GetPropertyValue("width"));
    }

    // Nothing closes the function, so the brace of the rule is in it. That is invalid, and what the declaration was
    // to replace counts: the one before it, or the fallback for a custom property.
    [Theory]
    [InlineData("width: 5px; color: green; color: rgb(0, 0, 255")]
    [InlineData("color: green; width: var(--w, 5px); --w: calc(9px")]
    public void A_Declaration_With_The_Brace_Of_Its_Rule_In_It_Does_Not_Apply(string declarations)
    {
        var (_, _, body) = NewDocument();

        foreach (var css in new[] { $"body {{ {declarations} }}", $"@media screen {{ body {{ {declarations} }} }}" })
        {
            var style = EngineWith(css).GetComputedStyle(body);

            Assert.Equal("green", style.GetPropertyValue("color"));
            Assert.Equal("5px", style.GetPropertyValue("width"));
        }
    }

    // HTML's comment marks are passed over between the rules of a sheet, where old pages have them. Anywhere else
    // they make the rule they are in invalid.
    [Theory]
    [InlineData("<!-- a { opacity: 0 } -->", true)]
    [InlineData("p { opacity: 1 } --> a { opacity: 0 }", true)]
    [InlineData("<!-- @media screen { a { opacity: 0 } } -->", true)]
    [InlineData("@media screen { <!-- a { opacity: 0 } }", false)]
    [InlineData("@media screen { p { opacity: 1 } --> a { opacity: 0 } }", false)]
    [InlineData("body { <!-- a { opacity: 0 } }", false)]
    [InlineData("body <!-- a { opacity: 0 }", false)]
    // No marks
    [InlineData("---> a { opacity: 0 }", false)]
    [InlineData("<!- a { opacity: 0 }", false)]
    [InlineData("\\--> a { opacity: 0 }", false)]
    public void A_Comment_Mark_Of_Html_Is_Skipped_Between_Rules_Only(string css, bool applies)
    {
        var (_, _, body) = NewDocument();
        var link = body.OwnerDocument.CreateElement("a");
        body.AppendChild(link);

        Assert.Equal(applies, EngineWith(css).GetComputedStyle(link).GetPropertyValue("opacity") == "0");
    }

    // A block without a selector is invalid with all that is in it. The rules nested in it were for the whole page.
    [Theory]
    [InlineData("{ a { opacity: 0 } }")]
    [InlineData("{ @media screen { a { opacity: 0 } } }")]
    [InlineData("@media screen { { a { opacity: 0 } } }")]
    [InlineData("p { , { a { opacity: 0 } } }")]
    // Were b declared in there, the layer a would come after it and win.
    [InlineData("{ @layer b; } @layer a { a { opacity: 0 } } @layer b { a { opacity: 1 } }")]
    public void A_Block_Without_A_Selector_Styles_Nothing(string css)
    {
        var (_, _, body) = NewDocument();
        var link = body.OwnerDocument.CreateElement("a");
        body.AppendChild(link);

        var engine = EngineWith(css + " a { color: green }");

        Assert.NotEqual("0", engine.GetComputedStyle(link).GetPropertyValue("opacity"));
        Assert.Equal("green", engine.GetComputedStyle(link).GetPropertyValue("color"));
    }

    // A selector that is missing beside a comma makes the list invalid and the rule with it. The rule was for what
    // the other selectors match. An :is() and a :where() do without it.
    [Theory]
    [InlineData("a, { opacity: 0 }", false)]
    [InlineData(", a { opacity: 0 }", false)]
    [InlineData("a,, p { opacity: 0 }", false)]
    [InlineData("a, /* p */ { opacity: 0 }", false)]
    [InlineData("body, { a { opacity: 0 } }", false)]
    [InlineData("body { a, { opacity: 0 } }", false)]
    [InlineData("@media screen { a, { opacity: 0 } }", false)]
    [InlineData("a:not(p,) { opacity: 0 }", false)]
    [InlineData("a:is(a,) { opacity: 0 }", true)]
    [InlineData("a\\,, a { opacity: 0 }", true)]
    // A no-break space is no white space in CSS, but the name of an element.
    [InlineData("a,\u00a0{ opacity: 0 }", true)]
    public void A_Rule_With_A_Selector_Missing_In_Its_List_Styles_Nothing(string css, bool applies)
    {
        var (_, _, body) = NewDocument();
        var link = body.OwnerDocument.CreateElement("a");
        body.AppendChild(link);

        var engine = EngineWith(css + " a { color: green }");

        Assert.Equal(applies, engine.GetComputedStyle(link).GetPropertyValue("opacity") == "0");
        Assert.Equal("green", engine.GetComputedStyle(link).GetPropertyValue("color"));
    }

    [Theory]
    [InlineData("print), screen", true)]
    [InlineData("print, not screen], screen", true)]
    [InlineData("screen), print", false)]
    [InlineData("(min-width: 1px))", false)]
    [InlineData("not (min-width: 9999px))", false)]
    public void MatchesMediaQuery_A_Stray_Closer_Spoils_Only_Its_Own_Query(string query, bool expected) =>
        Assert.Equal(expected, CssStyleEngine.MatchesMediaQuery(query, new CssEnvironment(800, 600)));

    [Fact]
    public void Relative_Font_Weight_Resolves_Against_Inherited_Weight()
    {
        var (_, _, body) = NewDocument();
        var parent = body.OwnerDocument.CreateElement("div");
        parent.ClassName = "p";
        var child = body.OwnerDocument.CreateElement("span");
        child.ClassName = "c";
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith(".p { font-weight: bold; } .c { font-weight: bolder; }");

        Assert.Equal("700", engine.GetComputedStyle(parent).GetPropertyValue("font-weight"));
        Assert.Equal("900", engine.GetComputedStyle(child).GetPropertyValue("font-weight"));
    }

    /// <summary>
    /// Every boundary of the CSS Fonts 4 §2.2 relative-weight table, for both keywords. Below 100
    /// <c>lighter</c> leaves the weight unchanged, and from 900 up so does <c>bolder</c>.
    /// </summary>
    [Theory]
    [InlineData(50, 400, 50)]
    [InlineData(100, 400, 100)]
    [InlineData(349, 400, 100)]
    [InlineData(350, 700, 100)]
    [InlineData(549, 700, 100)]
    [InlineData(550, 900, 400)]
    [InlineData(749, 900, 400)]
    [InlineData(750, 900, 700)]
    [InlineData(899, 900, 700)]
    [InlineData(900, 900, 700)]
    [InlineData(950, 950, 700)]
    public void Relative_Font_Weight_Follows_The_Css_Fonts_Table(int inherited, int bolder, int lighter)
    {
        var (_, _, body) = NewDocument();
        var parent = body.OwnerDocument.CreateElement("div");
        parent.ClassName = "p";
        var bolderChild = body.OwnerDocument.CreateElement("span");
        bolderChild.ClassName = "b";
        var lighterChild = body.OwnerDocument.CreateElement("span");
        lighterChild.ClassName = "l";
        body.AppendChild(parent);
        parent.AppendChild(bolderChild);
        parent.AppendChild(lighterChild);

        var engine = EngineWith($".p {{ font-weight: {inherited}; }} .b {{ font-weight: bolder; }} .l {{ font-weight: lighter; }}");

        Assert.Equal(inherited.ToString(CultureInfo.InvariantCulture), engine.GetComputedStyle(parent).GetPropertyValue("font-weight"));
        Assert.Equal(bolder.ToString(CultureInfo.InvariantCulture), engine.GetComputedStyle(bolderChild).GetPropertyValue("font-weight"));
        Assert.Equal(lighter.ToString(CultureInfo.InvariantCulture), engine.GetComputedStyle(lighterChild).GetPropertyValue("font-weight"));
    }

    [Theory]
    // The size/line-height slash may carry white space on either or both sides
    // (CSS Fonts `font` shorthand). Every spacing must expand to the same
    // longhands — the family must never be swallowed into font-family.
    [InlineData("50px/1 Ahem")]
    [InlineData("50px / 1 Ahem")]
    [InlineData("50px /1 Ahem")]
    [InlineData("50px/ 1 Ahem")]
    public void Font_Shorthand_Expands_With_Whitespace_Around_LineHeight_Slash(string fontValue)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.ClassName = "t";
        body.AppendChild(div);

        var engine = EngineWith($".t {{ font: {fontValue}; }}");
        var style = engine.GetComputedStyle(div);

        Assert.Equal("50px", style.GetPropertyValue("font-size"));
        Assert.Equal("1", style.GetPropertyValue("line-height"));
        Assert.Equal("Ahem", style.GetPropertyValue("font-family"));
    }

    [Fact]
    public void Font_Shorthand_Without_LineHeight_Keeps_Family()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.ClassName = "t";
        body.AppendChild(div);

        var engine = EngineWith(".t { font: italic bold 20px Ahem; }");
        var style = engine.GetComputedStyle(div);

        Assert.Equal("20px", style.GetPropertyValue("font-size"));
        Assert.Equal("Ahem", style.GetPropertyValue("font-family"));
    }

    [Fact]
    public void Computed_Style_Is_Recomputed_After_Attribute_Mutation()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith(".active { color: green; } div { color: red; }");

        Assert.Equal("red", engine.GetComputedStyle(div).GetPropertyValue("color"));

        div.ClassName = "active";

        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Adding_A_Stylesheet_Invalidates_Cached_Results()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("div { color: red; }"));
        Assert.Equal("red", engine.GetComputedStyle(div).GetPropertyValue("color"));

        engine.AddStyleSheet(new CssParser().ParseStyleSheet("div { color: blue; }"));
        Assert.Equal("blue", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Declared_Cascade_Is_Memoized_But_Invalidated_By_Mutation_And_Stylesheet_Changes()
    {
        // Guards the declared-cascade memo (CollectCascadedDeclarations cache): the
        // hot path behind GetCascadedStyle / anchor positioning must return the same
        // result on repeated queries yet still reflect DOM and stylesheet changes.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith(".active { color: green; } div { color: red; }");

        // First query populates the memo; the immediate repeat must hit it and agree.
        Assert.Equal("red", engine.GetCascadedStyle(div)["color"]);
        Assert.Equal("red", engine.GetCascadedStyle(div)["color"]);

        // An attribute mutation raises document.Mutated -> InvalidateAll -> the memo
        // is dropped, so the higher-specificity rule now wins.
        div.ClassName = "active";
        Assert.Equal("green", engine.GetCascadedStyle(div)["color"]);

        // Registering another sheet must likewise invalidate the memo.
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(".active { color: blue; }"));
        Assert.Equal("blue", engine.GetCascadedStyle(div)["color"]);
    }

    [Fact]
    public void Registered_Custom_Property_Honours_Inherits_False()
    {
        var (_, html, body) = NewDocument();
        html.SetAttribute("style", "--g: 10px;");
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("@property --g { syntax: \"<length>\"; inherits: false; initial-value: 2px; }");
        var style = engine.GetComputedStyle(div);

        // Non-inheriting registered property resets to its registered initial value.
        Assert.Equal("2px", style.GetPropertyValue("--g"));
    }

    // An @property stands for the *. A group that does not apply registers nothing, as in Chromium. One that
    // applies to some elements only does, as a property is registered for all of them.
    [Theory]
    [InlineData("@media print { * }", false)]
    [InlineData("@media screen { * }", true)]
    [InlineData("@supports (nope: 1) { * }", false)]
    [InlineData("@supports (order: 1) { * }", true)]
    [InlineData("@layer a { * }", true)]
    [InlineData("@layer a { @media print { * } }", false)]
    [InlineData("@container (width > 99999px) { * }", true)]
    [InlineData("@scope (.none) { * }", true)]
    public void Custom_Property_Is_Registered_Only_In_A_Group_That_Applies(string css, bool isRegistered)
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(css.Replace("*", "@property --g { syntax: \"<length>\"; inherits: false; initial-value: 2px; }"));

        Assert.Equal(isRegistered ? "2px" : "", engine.GetComputedStyle(body).GetPropertyValue("--g"));
    }

    [Fact]
    public void Registered_Custom_Properties_Follow_The_Viewport_And_The_Style_Sheets()
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(
            "@media (min-width: 1000px) { @property --g { syntax: \"<length>\"; inherits: false; initial-value: 2px; } }");
        string Value() => engine.GetComputedStyle(body).GetPropertyValue("--g");

        engine.UpdateEnvironment(new CssEnvironment(800, 600));
        Assert.Equal("", Value());

        engine.UpdateEnvironment(new CssEnvironment(1200, 600));
        Assert.Equal("2px", Value());

        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "@property --g { syntax: \"<length>\"; inherits: false; initial-value: 3px; }"));
        Assert.Equal("3px", Value());

        engine.ClearStyleSheets();
        Assert.Equal("", Value());
    }

    /// <summary>
    /// The CSS-wide keywords on a custom property, unregistered and registered either way, whose parent
    /// declares <c>--a: 2px</c>. An empty expectation is a property that is not there: an unregistered
    /// one has no initial value.
    /// </summary>
    [Theory]
    [InlineData("", "inherit", "2px")]
    [InlineData("", "initial", "")]
    [InlineData("", "unset", "2px")]
    [InlineData("", "revert", "2px")]
    [InlineData("", "revert-layer", "2px")]
    [InlineData("", "Initial", "")]
    [InlineData("true", "inherit", "2px")]
    [InlineData("true", "initial", "1px")]
    [InlineData("true", "unset", "2px")]
    [InlineData("true", "revert", "2px")]
    [InlineData("false", "inherit", "2px")]
    [InlineData("false", "initial", "1px")]
    [InlineData("false", "unset", "1px")]
    [InlineData("false", "revert", "1px")]
    [InlineData("false", "revert-layer", "1px")]
    public void Css_Wide_Keywords_Apply_To_Custom_Properties(string registeredInherits, string keyword, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var registration = registeredInherits.Length == 0
            ? ""
            : $"@property --a {{ syntax: \"<length>\"; inherits: {registeredInherits}; initial-value: 1px; }}";
        var engine = EngineWith($"{registration} body {{ --a: 2px; }} div {{ --a: {keyword}; }}");

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue("--a"));
    }

    // A registered property that inherits and has no initial value: `initial` leaves it without one, for a
    // child too. It took the parent's value back, which is what `inherit` does. The colors are Chromium's.
    [Theory]
    [InlineData("div { --c: initial; }", "lime")]
    [InlineData("div { --c: initial; } p { --c: inherit; }", "lime")]
    [InlineData("div { --c: initial; } p { --c: blue; }", "blue")]
    [InlineData("div { --c: inherit; }", "red")]
    [InlineData("div { --c: unset; }", "red")]
    public void Initial_Takes_The_Value_Of_A_Registered_Property_Away(string css, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        div.AppendChild(paragraph);

        var engine = EngineWith(
            "@property --c { syntax: \"*\"; inherits: true; } body { --c: red; } p { color: var(--c, lime); } " + css);

        Assert.Equal(expected, engine.GetComputedStyle(paragraph).GetPropertyValue("color"));
        Assert.Equal(expected, engine.GetCascadedStyle(paragraph)["color"]);
        Assert.Equal(expected == "lime" ? "" : expected, engine.GetComputedStyle(paragraph).GetPropertyValue("--c"));
    }

    /// <summary>
    /// The end of a sheet or of a <c>style</c> attribute closes a function that is open there. A custom
    /// property only has the text of one, and where a <c>var()</c> puts that, it takes in what follows: Chromium
    /// computes the same values, and 140px of <c>calc(100px + 20px * 2)</c>.
    /// </summary>
    [Theory]
    [InlineData("div { width: calc(100px + 20px", "", "120px")]
    [InlineData("", "width: calc(100px + 20px", "120px")]
    [InlineData("div { width: var(--none, calc(100px + 20px", "", "120px")]
    [InlineData("div { width: var(--p) } div { --p: calc(100px + 20px", "", "120px")]
    [InlineData("div { width: calc(var(--p) * 2) } div { --p: calc(100px + 20px", "", "140px")]
    [InlineData("div { width: calc(var(--p) * 2) }", "--p: calc(100px + 20px", "140px")]
    [InlineData("div { width: var(--p) } @property --p { syntax: \"*\"; inherits: false; initial-value: calc(100px + 20px", "", "120px")]
    // Not closed in between either, by a fallback or by another custom property.
    [InlineData("div { width: calc(var(--none, var(--p)) * 2) } div { --p: calc(100px + 20px", "", "140px")]
    [InlineData("div { width: calc(var(--q) * 2); --q: var(--p) } div { --p: calc(100px + 20px", "", "140px")]
    // In a shorthand, which is substituted on its own.
    [InlineData("div { margin: 1px calc(var(--p) * 2) } div { --p: calc(100px + 20px", "", "140px", "margin-left")]
    public void A_Function_Open_At_The_End_Is_Closed_There(
        string css, string inlineStyle, string expected, string property = "width")
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.SetAttribute("style", inlineStyle);
        body.AppendChild(div);

        var engine = EngineWith(css);

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue(property));
        Assert.Equal(expected, engine.GetCascadedStyle(div, includeInlineStyle: true)[property]);
    }

    // An empty custom property has a value, and a reference to it is nothing. It was dropped, which left
    // the reference in the value as it was written. Tailwind CSS 3 has 34 of them on every element, and
    // builds its filters, shadows and gradients with them.
    [Theory]
    [InlineData("p { --c: ; margin-left: var(--c) 5px var(--c); }", "")]
    [InlineData("div { --c:; } p { margin-left: var(--c) 5px; }", "")]
    [InlineData("p { margin-left: var(--c) 5px; }", "--c: ;")]
    public void An_Empty_Custom_Property_Substitutes_Nothing(string css, string inlineStyle)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        paragraph.SetAttribute("style", inlineStyle);
        div.AppendChild(paragraph);

        var engine = EngineWith(css);

        Assert.Equal("5px", engine.GetComputedStyle(paragraph).GetPropertyValue("margin-left"));
        Assert.Equal("5px", engine.GetCascadedStyle(paragraph, includeInlineStyle: true)["margin-left"]);
    }

    // A custom property takes the value of the one it refers to. It took the text that one is declared
    // with, so where `--c` was `inherit`, `--d: var(--c)` inherited `--d`. The colors in this test and
    // the next two are Chromium's.
    [Theory]
    [InlineData("div { --c: red; --d: blue; } p { --c: inherit; --d: var(--c); }", "red")]
    [InlineData("div { --c: red; --d: blue; } p { --c: unset; --d: var(--c); }", "red")]
    [InlineData("div { --c: red; --d: blue; } p { --c: revert; --d: var(--c); }", "red")]
    [InlineData("div { --c: red; --d: blue; } p { --c: revert-layer; --d: var(--c); }", "red")]
    [InlineData("div { --c: red; --d: blue; } p { --d: var(--c); --c: INHERIT; }", "red")]
    [InlineData("div { --c: red; --d: blue; } p { --c: initial; --d: var(--c); }", "lime")]
    [InlineData("div { --c: red; --d: blue; } p { --c: initial; --d: var(--c, teal); }", "teal")]
    [InlineData("div { --d: blue; } p { --c: inherit; --d: var(--c); }", "lime")]
    // A keyword may also come out of a fallback.
    [InlineData("div { --c: red; --d: blue; } p { --c: var(--none, inherit); --d: var(--c); }", "red")]
    [InlineData("div { --c: red; --d: blue; } p { --d: var(--c); --c: var(--none, initial); }", "lime")]
    // A registered initial value counts before a fallback does.
    [InlineData("@property --c { syntax: \"*\"; inherits: false; initial-value: teal; } div { --c: red; } p { --d: var(--c, blue); }", "teal")]
    [InlineData("@property --c { syntax: \"*\"; inherits: false; initial-value: teal; } div { --c: red; } p { --c: inherit; --d: var(--c, blue); }", "red")]
    // It is looked at first here, and refers to one that is not substituted yet. Only the end of the sheet
    // closes the second one.
    [InlineData("p { --d: var(--c); --c: var(--e); --e: blue; }", "blue")]
    [InlineData("p { --d: red; --c: var(--e); --e: blue; --d: var(--c", "blue")]
    public void A_Custom_Property_Takes_The_Value_Of_The_One_It_Refers_To(string css, string expected) =>
        AssertColorOfD(css, expected);

    // A property that refers to one without a value has none either. It kept the text of the reference,
    // which a child then resolved with its own properties.
    [Theory]
    [InlineData("div { --d: blue; } p { --d: var(--none); }", "lime")]
    [InlineData("div { --d: blue; } p { --d: env(none); }", "lime")]
    [InlineData("div { --d: var(--c); } p { --c: red; }", "lime")]
    [InlineData("@property --d { syntax: \"*\"; inherits: true; initial-value: teal; } div { --d: var(--none); }", "lime")]
    [InlineData("@property --d { syntax: \"*\"; inherits: true; initial-value: teal; } div { --d: var(--none); } p { --d: inherit; }", "lime")]
    // One registered with a type is `unset` instead.
    [InlineData("@property --d { syntax: \"<color>\"; inherits: true; initial-value: teal; } div { --d: red; } p { --d: var(--none); }", "red")]
    [InlineData("@property --d { syntax: \"<color>\"; inherits: false; initial-value: teal; } div { --d: red; } p { --d: var(--none); }", "teal")]
    public void A_Custom_Property_That_Refers_To_Nothing_Has_No_Value(string css, string expected) =>
        AssertColorOfD(css, expected);

    // Every property in a cycle is invalid, whatever its fallback, and one outside uses its own. A
    // fallback that is not used closes no cycle.
    [Theory]
    [InlineData("p { --d: var(--d, red); }", "lime")]
    [InlineData("p { --d: var(--c, red); --c: var(--d, blue); }", "lime")]
    [InlineData("p { --c: var(--d, blue); --d: var(--c, red); }", "lime")]
    [InlineData("div { --d: red; } p { --d: var(--d); }", "lime")]
    [InlineData("p { --c: var(--c); --d: var(--c, blue); }", "blue")]
    [InlineData("p { --d: var(--c, var(--d)); --c: blue; }", "blue")]
    public void A_Custom_Property_In_A_Cycle_Has_No_Value(string css, string expected) =>
        AssertColorOfD(css, expected);

    // `--a` and `--s` are in a cycle, and `--d` refers to it: `var(--a, blue)`. It is in the cycle too if
    // `--a` refers to it, but a property that is known to be in a cycle uses no more fallbacks. The colors
    // here and in the next test are Chromium's.
    [Theory]
    [InlineData("var(--s, var(--d))", "blue")]
    [InlineData("var(--s) var(--none, var(--d))", "blue")]
    [InlineData("var(--none, var(--s, var(--d)))", "blue")]
    [InlineData("var(--none, var(--s) var(--none, var(--d)))", "blue")]
    [InlineData("env(none, var(--s, var(--d)))", "blue")]
    [InlineData("var(--a) var(--none, var(--d))", "blue")]
    [InlineData("var(--s) env(safe-area-inset-top, var(--d))", "blue")]
    // It is no fallback, or comes first, or is in one that is used already. That of an env() is always used.
    [InlineData("var(--s) var(--d)", "lime")]
    [InlineData("var(--none, var(--d)) var(--s)", "lime")]
    [InlineData("var(--none, var(--s) var(--d))", "lime")]
    [InlineData("var(--s) env(none, var(--d))", "lime")]
    // An invalid value is read to its end too.
    [InlineData("var(--none) var(--none, var(--d)) var(--s)", "lime")]
    public void A_Custom_Property_In_A_Cycle_Uses_No_More_Fallbacks(string a, string expected) =>
        AssertColorOfDInEveryOrder("", expected, $"--a: {a}", "--s: var(--a)", "--d: var(--a, blue)");

    // Whether a property is in a cycle does not depend on which one is looked at first. `--d` took its fallback
    // for one in a cycle if that was done by then, although the cycle went on to `--d`.
    [Theory]
    [InlineData("", "lime", "--e: var(--c) var(--d)", "--c: var(--e)", "--d: var(--c, blue)")]
    [InlineData("", "lime", "--e: var(--c) var(--f)", "--c: var(--e)", "--f: var(--d)", "--d: var(--c, blue)")]
    [InlineData("", "lime", "--c: var(--e) var(--d)", "--e: var(--none, red)", "--d: var(--c, blue)")]
    [InlineData("", "blue", "--e: var(--c) var(--f)", "--c: var(--e)", "--f: red", "--d: var(--c, blue)")]
    // There is none here. `--c` has no value, and what is in the fallback comes first then.
    [InlineData("", "blue", "--d: var(--c, var(--e))", "--c: var(--none)", "--e: var(--f)", "--f: blue")]
    // It is between two cycles, and in none.
    [InlineData("", "blue", "--c: var(--c) var(--d)", "--b: var(--b)", "--d: var(--b, blue)")]
    // One registered with a type is `unset` in a cycle, and has a value for who refers to it.
    [InlineData("@property --c { syntax: \"<color>\"; inherits: false; initial-value: teal; }", "teal",
        "--c: var(--s, var(--d))", "--s: var(--c)", "--d: var(--c, blue)")]
    // The declaration that `--a` goes back to is in the cycle.
    [InlineData("@layer a { p { --a: var(--s) var(--none, var(--d)); } }", "blue",
        "--a: var(--none, revert-layer)", "--s: var(--a)", "--d: var(--a, blue)")]
    public void Custom_Properties_Are_In_A_Cycle_Whichever_Comes_First(string css, string expected, params string[] declarations) =>
        AssertColorOfDInEveryOrder(css, expected, declarations);

    private static void AssertColorOfDInEveryOrder(string css, string expected, params string[] declarations)
    {
        Assert.All(Orders(declarations), order => AssertColorOfD($"{css} p {{ {string.Join("; ", order)}; }}", expected));

        static IEnumerable<string[]> Orders(string[] items) => items.Length < 2
            ? [items]
            : items.SelectMany((item, index) => Orders([.. items[..index], .. items[(index + 1)..]]), (item, rest) => (string[])[item, .. rest]);
    }

    /// <summary>Asserts what <c>p { color: var(--d, lime); }</c> makes of a paragraph in a div.</summary>
    private static void AssertColorOfD(string css, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        div.AppendChild(paragraph);

        var engine = EngineWith("p { color: var(--d, lime); } " + css);

        Assert.Equal(expected, engine.GetComputedStyle(paragraph).GetPropertyValue("color"));
        Assert.Equal(expected, engine.GetCascadedStyle(paragraph)["color"]);
    }

    // The renderer looks further up the tree for a custom property that a style lacks. One without a value
    // is therefore there and empty, which is what getComputedStyle has for it as well.
    [Theory]
    [InlineData("p { --d: initial; }")]
    [InlineData("p { --d: var(--none); }")]
    [InlineData("p { --d: var(--d); }")]
    [InlineData("p { --d: env(none); }")]
    [InlineData("@property --d { syntax: \"*\"; inherits: false; }")]
    public void A_Custom_Property_Without_A_Value_Is_Empty_And_Not_Missing(string css)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        div.AppendChild(paragraph);

        var engine = EngineWith("div { --d: red; } " + css);

        Assert.Equal("", engine.GetCascadedStyle(paragraph)["--d"]);
        Assert.Equal("", engine.GetComputedStyle(paragraph).GetPropertyValue("--d"));
    }

    // An empty custom property is not a missing one: a reference to it takes nothing, and not its fallback.
    // The values are Chromium's.
    [Theory]
    [InlineData("p { --c: ; --d: [var(--c, red)]; }")]
    [InlineData("p { --c: red; --c: ; --d: [var(--c, red)]; }")]
    [InlineData("p { --c: var(--none,); --d: [var(--c, red)]; }")]
    [InlineData("div { --c: ; } p { --d: [var(--c, red)]; }")]
    [InlineData("div { --c: ; } p { --c: inherit; --d: [var(--c, red)]; }")]
    [InlineData("div { --c: ; } p { --c: unset; --d: [var(--c, red)]; }")]
    public void An_Empty_Custom_Property_Is_Not_A_Missing_One(string css)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        div.AppendChild(paragraph);

        Assert.Equal("[]", EngineWith(css).GetComputedStyle(paragraph).GetPropertyValue("--d"));
    }

    // The text of a string is not a reference, and neither is the end of another function's name.
    [Theory]
    [InlineData("\"var(--c)\"")]
    [InlineData("'it\\'s var(--none)'")]
    [InlineData("myvar(--c)")]
    public void What_Only_Looks_Like_A_Reference_Is_Left_Alone(string value)
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith($"body {{ --c: red; --d: {value}; }}");

        Assert.Equal(value, engine.GetComputedStyle(body).GetPropertyValue("--d"));
    }

    // The value of a custom property may hold {} blocks, and a var() in one is substituted too. The parser took
    // such a declaration for a nested rule, which left the property as it was before, or missing, and a reference
    // with its fallback. The values are Chromium's.
    [Theory]
    [InlineData("div { --c: { a: b }; color: red; }", "", "{ a: b }")]
    [InlineData("div { --c: 1px { }; }", "", "1px { }")]
    [InlineData("div { --c:{a:b;c:d} }", "", "{a:b;c:d}")]
    [InlineData("div { --c:hover { color: blue } color: red; margin: 0; }", "", "hover { color: blue } color: red")]
    [InlineData("div { --c: {} }", "", "{}")]
    [InlineData("div { @media all { --c: { a: b } } }", "", "{ a: b }")]
    [InlineData("div { & { --c: red; } --c: { a: b } }", "", "{ a: b }")]
    [InlineData("div { --c: { a: b } !important; --c: red; }", "", "{ a: b }")]
    [InlineData("div { --c: { a: b !important }; --c: red; }", "", "red")]
    [InlineData("div { --c: { a: var(--e) }; --e: 1px; }", "", "{ a: 1px }")]
    [InlineData("div { --c: var(--e); --e: { a: b; }; }", "", "{ a: b; }")]
    [InlineData("div { --c: red; }", "--c: { a: b !important };", "{ a: b !important }")]
    public void A_Custom_Property_May_Hold_Blocks(string css, string inlineStyle, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.SetAttribute("style", inlineStyle);
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        div.AppendChild(paragraph);

        var engine = EngineWith("p { --d: [var(--c, none)]; } " + css);

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue("--c"));
        Assert.Equal($"[{expected}]", engine.GetComputedStyle(paragraph).GetPropertyValue("--d"));
    }

    // What follows a block up to the next `;` is part of the value and declares nothing. What comes after that does.
    [Theory]
    [InlineData("div { --c: { a: b } color: red; }", "green")]
    [InlineData("div { --c:hover { a: b } color: red; color: blue; }", "blue")]
    [InlineData("div { @media all { --c: { a: b } color: red; } }", "green")]
    public void What_Follows_A_Block_In_A_Custom_Property_Is_Its_Value(string css, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        Assert.Equal(expected, EngineWith("body { color: green; } " + css).GetComputedStyle(div).GetPropertyValue("color"));
    }

    /// <summary>
    /// A <c>{}</c> block makes the declaration of any other property invalid, and an earlier one counts. In a
    /// <c>style</c> attribute it won, and the color was <c>red { }</c>. The values are Chromium's.
    /// </summary>
    [Theory]
    [InlineData("color: green; color: red { }", "color", "green")]
    [InlineData("width: 1px; width: { a: b }", "width", "1px")]
    [InlineData("color: green; color: { }", "color", "green")]
    [InlineData("color: green; color: red { } !important", "color", "green")]
    [InlineData("--c: red; color: green; color: var(--c) { }", "color", "green")]
    [InlineData("--c: red; color: green; color: red { a: var(--c) }", "color", "green")]
    [InlineData("margin: 1px; margin: 2px { }", "margin-left", "1px")]
    [InlineData("margin-left: 1px; margin: { 2px }", "margin-left", "1px")]
    [InlineData("transition: { }; transition: color 1s; transition: { all 2s }", "transition", "color 1s")]
    // What comes after it is still read.
    [InlineData("width: 2px { ; }; width: 1px", "width", "1px")]
    [InlineData("color: red { width: 2px; }; width: 1px", "width", "1px")]
    // No blocks
    [InlineData("content: \"a\"; content: \"{}\"", "content", "\"{}\"")]
    [InlineData(@"font-family: a; font-family: b\{\}", "font-family", @"b\{\}")]
    [InlineData("background-image: none; background-image: url(a{b}.png)", "background-image", "url(a{b}.png)")]
    [InlineData("color: red; color: var(--none, green) /* { } */", "color", "green")]
    public void An_Earlier_Declaration_Counts_For_One_With_A_Block(string declarations, string property, string expected) =>
        AssertInAttributeAndSheet(declarations, property, expected);

    /// <summary>
    /// With a <c>var()</c> or an <c>env()</c> in it, a block that is the whole value makes the declaration invalid
    /// only when that is substituted. A property can have a block for its value then as well. In both cases it is
    /// <c>unset</c>, and no earlier declaration comes back. The values are Chromium's.
    /// </summary>
    [Theory]
    [InlineData("color: { a: var(--c) }")]
    [InlineData("--c: red; color: { a: var(--c) }")]
    [InlineData("--c: red; color: {var(--c)}!important")]
    [InlineData("color: { a: env(safe-area-inset-top); b: c }")]
    [InlineData("--c: { a: b }; color: var(--c)")]
    [InlineData("--c: red { }; color: var(--c)")]
    [InlineData("--c: { }; color: red var(--c)")]
    [InlineData("color: var(--none, { a: b })")]
    [InlineData("color: var(--none, red { })")]
    // The text of a var() is nothing to substitute.
    [InlineData("--c: { a: \"var(--d)\" }; color: var(--c)")]
    public void A_Block_Is_No_Value_Once_It_Is_Substituted(string declarations) =>
        AssertInAttributeAndSheet("color: green; " + declarations, "color", "teal");

    [Theory]
    [InlineData("margin: { a: var(--c) }")]
    [InlineData("--c: 2px; margin: { var(--c) }")]
    [InlineData("--c: { 2px }; margin: var(--c)")]
    [InlineData("--c: { 2px }; margin-left: var(--c)")]
    public void Nor_Is_It_For_A_Shorthand_Or_A_Property_That_Does_Not_Inherit(string declarations) =>
        AssertInAttributeAndSheet("margin: 1px; " + declarations, "margin-left", "0px");

    /// <summary>
    /// Asserts what the <paramref name="declarations"/> give a <c>div</c> in a teal body, in its <c>style</c>
    /// attribute and in a style rule.
    /// </summary>
    private static void AssertInAttributeAndSheet(string declarations, string property, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var sheet = EngineWith($"body {{ color: teal; }} div {{ {declarations}; }}");
        Assert.Equal(expected, sheet.GetComputedStyle(div).GetPropertyValue(property));
        Assert.Equal(expected, sheet.GetCascadedStyle(div)[property]);

        div.SetAttribute("style", declarations);
        var attribute = EngineWith("body { color: teal; }");
        Assert.Equal(expected, attribute.GetComputedStyle(div).GetPropertyValue(property));
        Assert.Equal(expected, attribute.GetCascadedStyle(div, includeInlineStyle: true)[property]);
    }

    // In a style rule, a declaration with a block was taken for a nested rule. By itself its selector matches
    // nothing. But any behind a comma did, and so did a :not(&) in the block, which was for the whole page.
    [Theory]
    [InlineData("transition: color 1s, p { opacity: 0 }")]
    [InlineData("font: 12px a, p { opacity: 0 }")]
    [InlineData("color: red { :not(&) { opacity: 0 } }")]
    [InlineData("color: { a: b; p, :not(&) { opacity: 0 } }")]
    [InlineData("@media all { width:1px, p { opacity: 0 } }")]
    public void A_Declaration_With_A_Block_In_A_Style_Rule_Styles_Nothing_Else(string faulty)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);
        var paragraph = body.OwnerDocument.CreateElement("p");
        div.AppendChild(paragraph);

        var engine = EngineWith($"div {{ {faulty} color: green }}");

        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
        Assert.All(new[] { body, div, paragraph }, element =>
            Assert.NotEqual("0", engine.GetComputedStyle(element).GetPropertyValue("opacity")));
    }

    [Theory]
    [InlineData("{ a: b }")]
    [InlineData("a { b } c")]
    public void A_Registered_Property_May_Have_Blocks_In_Its_Initial_Value(string value)
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith(
            $"@property --c {{ syntax: \"*\"; inherits: false; initial-value: {value} }} body {{ --d: [var(--c)]; }}");

        Assert.Equal(value, engine.GetComputedStyle(body).GetPropertyValue("--c"));
        Assert.Equal($"[{value}]", engine.GetComputedStyle(body).GetPropertyValue("--d"));
    }

    // Declared in reverse, a chain needs its last property first, and is too long to follow on the stack.
    // The other one took twice the time for each property more: each of them refers back to the first.
    [Fact]
    public void A_Long_Chain_Of_Custom_Properties_Takes_Neither_The_Stack_Nor_Forever()
    {
        var (_, _, body) = NewDocument();
        var reversed = string.Concat(Enumerable.Range(0, 10_000).Select(index => $"--r{10_000 - index}: var(--r{9_999 - index});"));
        var looped = string.Concat(Enumerable.Range(0, 200).Select(index => $"--l{index}: var(--l{index + 1}, 1px) var(--l0, 1px);"));

        var style = EngineWith(
            $"body {{ {reversed} --r0: 3px; {looped} margin-left: var(--r10000); margin-right: var(--l0, 2px); }}").GetComputedStyle(body);

        Assert.Equal("3px", style.GetPropertyValue("margin-left"));
        Assert.Equal("2px", style.GetPropertyValue("margin-right"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(17)]
    public void Declared_Maps_Preserve_Order_And_Case_Insensitive_Lookup(int count)
    {
        var (_, _, body) = NewDocument();
        var names = Enumerable.Range(0, count).Reverse().Select(index => $"--token-{index}").ToArray();
        var declarations = string.Concat(names.Select(name => $"{name}: 2px;"));
        var engine = EngineWith($"body {{ {declarations} }}");

        var first = engine.GetCascadedDeclaredValues(body);
        Assert.Equal(names, first.Keys);
        foreach (var name in names)
            Assert.Equal("2px", first[name.ToUpperInvariant()]);
        Assert.False(first.ContainsKey("--missing"));

        Assert.IsAssignableFrom<IDictionary<string, string>>(first)["--new"] = "9px";
        Assert.Equal(names, engine.GetCascadedDeclaredValues(body).Keys);
    }

    [Fact]
    public void GetCascadedDeclaredValues_Returns_A_Copy_Of_The_Memo()
    {
        var (_, _, body) = NewDocument();
        var engine = EngineWith("body { color: green; }");

        var owned = Assert.IsAssignableFrom<IDictionary<string, string>>(engine.GetCascadedDeclaredValues(body));
        owned["color"] = "tampered";

        Assert.Equal("green", engine.GetCascadedDeclaredValues(body)["color"]);
        Assert.Equal("green", engine.GetCascadedStyle(body)["color"]);
    }

    // The map a style is computed in grew from empty, one doubling after another, and four steps each
    // listed all its names to look for the few they change: with the page's variables in it, most of
    // what styling an element allocated.
    [Fact]
    public void A_Style_Allocates_Its_Map_Once()
    {
        const int variables = 500;
        var (_, _, body) = NewDocument();
        var first = body.OwnerDocument.CreateElement("div");
        var second = body.OwnerDocument.CreateElement("div");
        body.AppendChild(first);
        body.AppendChild(second);

        var engine = EngineWith(
            $"html {{ {string.Concat(Enumerable.Range(0, variables).Select(index => $"--v{index}: {index}px;"))} }} div {{ color: red; }}");
        var style = engine.GetCascadedStyle(first);
        Assert.Equal(variables + 1, style.Count);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var map = new Dictionary<string, string>(style.Count, StringComparer.OrdinalIgnoreCase);
        var oneMap = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(map);

        before = GC.GetAllocatedBytesForCurrentThread();
        engine.GetCascadedStyle(second);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.InRange(allocated, oneMap, 2 * oneMap);
    }

    [Fact]
    public void Missing_Element_Returns_Empty_Style()
    {
        var engine = EngineWith("div { color: red; }");
        Assert.Same(CssComputedStyle.Empty, engine.GetComputedStyle(null!));
    }

    [Fact]
    public void Invalid_Closed_Keyword_Value_Is_Discarded_Previous_Wins()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        // CSS error recovery: the invalid second declaration is dropped, so the
        // earlier valid value remains the cascade winner.
        var engine = EngineWith("#t { display: inline-block; display: supergrid; }");

        Assert.Equal("inline-block", engine.GetComputedStyle(div).GetPropertyValue("display"));
    }

    [Theory]
    // The layout engine renders inline-table; the renderer cascades through this
    // engine (Phase 5), so dropping it here makes such boxes lose their display
    // and content collapse (WPT MissingContent cluster, issue #1103).
    [InlineData("inline-table")]
    [InlineData("flow")]
    [InlineData("ruby")]
    [InlineData("ruby-text")]
    public void Valid_Display_Keyword_Is_Kept(string display)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        // The second declaration is valid CSS Display 3 and must win over the first.
        var engine = EngineWith($"#t {{ display: inline-block; display: {display}; }}");

        Assert.Equal(display, engine.GetComputedStyle(div).GetPropertyValue("display"));
    }

    [Theory]
    [InlineData("visibility", "visible", "bogus")]
    [InlineData("white-space", "nowrap", "supernowrap")]
    [InlineData("overflow", "hidden", "everywhere")]
    [InlineData("position", "relative", "levitating")]
    public void Invalid_Keyword_Declaration_Is_Ignored(string property, string valid, string invalid)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        var engine = EngineWith($"#t {{ {property}: {valid}; {property}: {invalid}; }}");

        Assert.Equal(valid, engine.GetComputedStyle(div).GetPropertyValue(property));
    }

    /// <summary>
    /// REGRESSION GUARD: an invalid size won over the valid one before it, and layout gave the box no width at all.
    /// With an invalid maximum it did so even if there was no other one, whatever the width of the box was. These
    /// are hacks and mistakes that pages contain.
    /// </summary>
    [Theory]
    [InlineData("bogus")]
    [InlineData("0 px")]
    [InlineData("-5px")]
    [InlineData("100px\\9")]
    [InlineData("expression(document.body.clientWidth / 2)")]
    [InlineData("-moz-available")]
    [InlineData("-moz-calc(100% - 10px)")]
    [InlineData("100% - 10px")]
    [InlineData("calc(100%-10px)")]
    [InlineData("calc(100% - 0)")]
    [InlineData("undefinedpx")]
    public void An_Invalid_Size_Yields_To_The_Earlier_One(string invalid)
    {
        foreach (var (property, initial) in new[]
        {
            ("width", "auto"), ("min-width", "0px"), ("max-width", "none"),
            ("height", "auto"), ("min-height", "0px"), ("max-height", "none"),
        })
        {
            var (_, _, body) = NewDocument();
            var div = body.OwnerDocument.CreateElement("div");
            body.AppendChild(div);

            foreach (var (css, inline) in new[]
            {
                ($"div {{ {property}: 300px; {property}: {invalid}; }}", ""),
                ($"div {{ {property}: 300px; }} div {{ {property}: {invalid} !important; }}", ""),
                ($"div {{ {property}: 300px; }}", $"{property}: {invalid}"),
                ("", $"{property}: 300px; {property}: {invalid}"),
            })
            {
                div.SetAttribute("style", inline);
                var engine = EngineWith(css);
                Assert.Equal("300px", engine.GetComputedStyle(div).GetPropertyValue(property));
                Assert.Equal("300px", engine.GetCascadedStyle(div, includeInlineStyle: true)[property]);
            }

            // Without another one, nothing is declared.
            div.SetAttribute("style", $"{property}: {invalid}");
            var other = EngineWith("");
            Assert.Equal(initial, other.GetComputedStyle(div).GetPropertyValue(property));
            Assert.False(other.GetCascadedStyle(div, includeInlineStyle: true).ContainsKey(property));
        }
    }

    [Theory]
    // CSS Text 4: white-space is a shorthand for white-space-collapse and
    // text-wrap-mode. The modern single keywords and the two-longhand form are
    // valid and must not be dropped as invalid (WPT css-text; issue #1272 lists
    // "white-space: preserve-breaks" and "white-space: break-spaces nowrap" among
    // the most-dropped declarations).
    [InlineData("preserve-breaks")]
    [InlineData("preserve")]
    [InlineData("break-spaces")]
    [InlineData("break-spaces nowrap")]
    [InlineData("preserve-breaks nowrap")]
    [InlineData("collapse wrap")]
    public void Valid_WhiteSpace_Shorthand_Is_Kept(string whiteSpace)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        // The second declaration is a valid CSS Text 4 white-space value and must
        // win over the first rather than being discarded by error recovery.
        var engine = EngineWith($"#t {{ white-space: pre; white-space: {whiteSpace}; }}");

        Assert.Equal(whiteSpace, engine.GetComputedStyle(div).GetPropertyValue("white-space"));
    }

    [Fact]
    public void Invalid_Vendor_Color_Is_Rejected_But_Standard_Prefixes_Pass()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        // -acid3-bogus is an unknown vendor color and must be dropped, leaving red.
        var engine = EngineWith("#t { color: red; color: -acid3-bogus; }");

        Assert.Equal("red", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Invalid_Inline_Declaration_Is_Discarded()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.SetAttribute("style", "display: bogusvalue;");
        body.AppendChild(div);

        // The invalid inline value is dropped; display falls back to the rule value.
        var engine = EngineWith("div { display: flex; }");

        Assert.Equal("flex", engine.GetComputedStyle(div).GetPropertyValue("display"));
    }

    [Fact]
    public void Valid_Custom_Property_With_Closed_Keyword_Name_Is_Not_Validated()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        // Custom properties accept arbitrary values regardless of any longhand name.
        var engine = EngineWith("#t { --display: supergrid; }");

        Assert.Equal("supergrid", engine.GetComputedStyle(div).GetPropertyValue("--display"));
    }

    // ---- GetCascadedStyle (renderer projection view) ----------------------

    [Fact]
    public void GetCascadedStyle_Returns_Cascaded_Value()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        var engine = EngineWith("#t { color: red; }");

        Assert.Equal("red", engine.GetCascadedStyle(div)["color"]);
    }

    [Fact]
    public void GetCascadedStyle_Does_Not_Backfill_Initials()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        var engine = EngineWith("#t { color: red; }");
        var cascaded = engine.GetCascadedStyle(div);

        // Only the declared property is present; undeclared properties are absent rather
        // than backfilled to their initial values (so the renderer keeps its own defaults).
        Assert.True(cascaded.ContainsKey("color"));
        Assert.False(cascaded.ContainsKey("display"));
        Assert.False(cascaded.ContainsKey("margin-top"));
    }

    [Fact]
    public void GetCascadedStyle_Expands_Shorthands()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        var engine = EngineWith("#t { margin: 1px 2px 3px 4px; }");
        var cascaded = engine.GetCascadedStyle(div);

        Assert.Equal("1px", cascaded["margin-top"]);
        Assert.Equal("2px", cascaded["margin-right"]);
        Assert.Equal("3px", cascaded["margin-bottom"]);
        Assert.Equal("4px", cascaded["margin-left"]);
    }

    [Fact]
    public void GetCascadedStyle_Excludes_Inline_Style()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        div.SetAttribute("style", "color: orange;");
        body.AppendChild(div);

        var engine = EngineWith("#t { background-color: blue; }");
        var cascaded = engine.GetCascadedStyle(div);

        // Inline style is applied separately by the renderer to preserve its existing
        // presentational-attribute ordering, so it must not appear here.
        Assert.Equal("blue", cascaded["background-color"]);
        Assert.False(cascaded.ContainsKey("color"));
    }

    [Fact]
    public void GetCascadedStyle_Can_Include_Inline_Style_In_The_Author_Cascade()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        div.SetAttribute("style", "color: orange; margin: 1px 2px;");
        body.AppendChild(div);

        var engine = EngineWith("#t { color: red; } #t { margin: 9px !important; }");
        var cascaded = engine.GetCascadedStyle(div, includeInlineStyle: true);

        Assert.Equal("orange", cascaded["color"]);
        Assert.Equal("9px", cascaded["margin-top"]);
        Assert.Equal("9px", cascaded["margin-right"]);
    }

    [Fact]
    public void GetCascadedStyle_Inline_Important_Beats_Author_Important()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        div.SetAttribute("style", "color: orange !important;");
        body.AppendChild(div);

        var engine = EngineWith("#t { color: red !important; }");

        Assert.Equal("orange", engine.GetCascadedStyle(div, includeInlineStyle: true)["color"]);
    }

    [Theory]
    [InlineData("::selection")]
    [InlineData("::backdrop")]
    [InlineData("::marker")]
    [InlineData("::placeholder")]
    public void GetCascadedStyle_Projects_Generic_Pseudo_Elements(string pseudoElement)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        var engine = EngineWith($"#t {{ color: red; }} #t{pseudoElement} {{ color: blue; }}");
        var cascaded = engine.GetCascadedStyle(div, pseudoElement);

        Assert.Equal("blue", cascaded["color"]);
    }

    [Theory]
    [InlineData("::backdrop")]
    [InlineData("::before")]
    [InlineData("::marker")]
    [InlineData("::placeholder")]
    public void GetCascadedStyle_Matches_Bare_Pseudo_Element_As_Universal(string pseudoElement)
    {
        // A bare pseudo-element selector (e.g. `::backdrop { … }`) is equivalent
        // to `*::backdrop` and must match the pseudo-element of any element. The
        // empty base selector was previously rejected, so author `::backdrop`
        // rules (WPT css-position replaced-object-backdrop) were dropped.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith($"{pseudoElement} {{ color: blue; }}");
        var cascaded = engine.GetCascadedStyle(div, pseudoElement);

        Assert.Equal("blue", cascaded["color"]);
    }

    [Fact]
    public void GetCascadedStyle_Expands_MultiValue_Pseudo_Element_Borders()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.SetAttribute("class", "trick");
        body.AppendChild(div);

        var engine = EngineWith(".trick::before { content: ''; border-style: none solid solid; border-width: 20px; }");
        var cascaded = engine.GetCascadedStyle(div, "::before");

        Assert.Equal("none", cascaded["border-top-style"]);
        Assert.Equal("solid", cascaded["border-right-style"]);
        Assert.Equal("solid", cascaded["border-bottom-style"]);
        Assert.Equal("solid", cascaded["border-left-style"]);
    }

    [Fact]
    public void GetCascadedStyle_Folds_Inherit_To_Parent_Computed()
    {
        var (_, _, body) = NewDocument();
        var parent = body.OwnerDocument.CreateElement("div");
        parent.Id = "p";
        var child = body.OwnerDocument.CreateElement("div");
        child.Id = "c";
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith("#p { color: green; } #c { color: inherit; }");
        var cascaded = engine.GetCascadedStyle(child);

        // `inherit` resolves to the parent's computed value (its used meaning) so the
        // renderer projects a concrete value.
        Assert.Equal("green", cascaded["color"]);
    }

    // The renderer inherits by itself, so its cascade needs the parent's computed style only where a
    // declaration refers to it. It computed the parent's style, and with it every ancestor's, for each
    // element it was asked about.
    [Theory]
    [InlineData("color: red", "color", "red", 0)]
    [InlineData("color: initial", "color", "rgb(0, 0, 0)", 0)]
    [InlineData("color: inherit", "color", "green", 3)]
    [InlineData("color: unset", "color", "green", 3)]
    [InlineData("color: UnSet", "color", "green", 3)]
    [InlineData("color: revert", "color", "green", 3)]
    [InlineData("color: currentcolor", "color", "green", 3)]
    [InlineData("border: 1px solid", "border-top-color", "green", 0)]
    [InlineData("width: unset", "width", "auto", 0)]
    [InlineData("font: inherit", "font-size", "20px", 3)]
    [InlineData("font-weight: bold", "font-weight", "700", 0)]
    [InlineData("font-weight: bolder", "font-weight", "900", 3)]
    [InlineData("font-weight: lighter", "font-weight", "400", 3)]
    [InlineData("line-height: 1.5em", "line-height", "30px", 0)]
    [InlineData("font-size: 2em; line-height: 1.5em", "line-height", "60px", 0)]
    [InlineData("font-size: 2rem; line-height: 1.5em", "line-height", "48px", 1)]
    public void GetCascadedStyle_Computes_Ancestors_Only_Where_A_Declaration_Refers_To_Them(
        string declaration, string property, string expected, int computedStyles)
    {
        var (_, _, body) = NewDocument();
        var parent = body.OwnerDocument.CreateElement("div");
        parent.Id = "p";
        var child = body.OwnerDocument.CreateElement("div");
        child.Id = "c";
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith($"#p {{ color: green; font-weight: 700; font-size: 20px; }} #c {{ {declaration}; }}");

        Assert.Equal(expected, engine.GetCascadedStyle(child)[property]);
        // html, body and the parent, or none of them. A rem is of html alone.
        Assert.Equal(computedStyles, engine.MemoizedComputedStyleCount);
    }

    // ---- `inherit` takes the parent's computed value ------------------------

    // Acid3's score: `* { font: inherit }` and `#result { font-size: 5em }` over a 20px root. The
    // spans are 100px, the paragraph's computed size; folding the paragraph's specified `5em` into
    // them made the renderer resolve it again, against 100px, and draw the score at 500px.
    [Fact]
    public void Font_Inherit_Takes_The_Parents_Computed_Font_Size_Not_Its_Specified_Em()
    {
        var (document, _, body) = NewDocument();
        var result = document.CreateElement("p");
        result.Id = "result";
        var score = document.CreateElement("span");
        var instructions = document.CreateElement("p");
        instructions.Id = "instructions";
        var instructionsSpan = document.CreateElement("span");
        body.AppendChild(result);
        result.AppendChild(score);
        body.AppendChild(instructions);
        instructions.AppendChild(instructionsSpan);

        var engine = EngineWith(
            "* { font: inherit; line-height: 1.2; } html { font: 20px Arial, sans-serif; } " +
            "#result { font-weight: bolder; font-size: 5em; } #instructions { font-size: 0.8em; }");

        Assert.Equal("100px", engine.GetComputedStyle(result).GetPropertyValue("font-size"));
        Assert.Equal("100px", engine.GetComputedStyle(score).GetPropertyValue("font-size"));
        Assert.Equal("100px", engine.GetCascadedStyle(score)["font-size"]);
        Assert.Equal("16px", engine.GetCascadedStyle(instructionsSpan)["font-size"]);

        // The paragraph's own relative size reaches the renderer as written, which resolves it
        // against the body's box -- 20px, the body's `inherit` folded to the root's computed size.
        Assert.Equal("5em", engine.GetCascadedStyle(result)["font-size"]);
        Assert.Equal("20px", engine.GetCascadedStyle(body)["font-size"]);
    }

    [Fact]
    public void Font_Size_Inherit_Does_Not_Compound_Nested_Em_Sizes()
    {
        var (document, html, body) = NewDocument();
        var outer = document.CreateElement("div");
        outer.Id = "outer";
        var inner = document.CreateElement("div");
        inner.Id = "inner";
        var leaf = document.CreateElement("span");
        leaf.Id = "leaf";
        var sized = document.CreateElement("span");
        sized.Id = "sized";
        body.AppendChild(outer);
        outer.AppendChild(inner);
        inner.AppendChild(leaf);
        inner.AppendChild(sized);

        var engine = EngineWith(
            "html { font-size: 10px; } body { font-size: 2em; } #outer { font-size: 1.5em; } " +
            "#inner, #leaf { font-size: inherit; } #sized { font-size: 0.5em; }");

        Assert.Equal("10px", engine.GetComputedStyle(html).GetPropertyValue("font-size"));
        Assert.Equal("20px", engine.GetComputedStyle(body).GetPropertyValue("font-size"));
        Assert.Equal("30px", engine.GetComputedStyle(outer).GetPropertyValue("font-size"));
        Assert.Equal("30px", engine.GetComputedStyle(inner).GetPropertyValue("font-size"));
        Assert.Equal("30px", engine.GetComputedStyle(leaf).GetPropertyValue("font-size"));
        Assert.Equal("15px", engine.GetComputedStyle(sized).GetPropertyValue("font-size"));

        Assert.Equal("30px", engine.GetCascadedStyle(inner)["font-size"]);
        Assert.Equal("30px", engine.GetCascadedStyle(leaf)["font-size"]);
    }

    [Fact]
    public void Font_Size_Inherit_Takes_A_Resolved_Percentage()
    {
        var (document, html, body) = NewDocument();
        var parent = document.CreateElement("div");
        parent.Id = "p";
        var child = document.CreateElement("span");
        child.Id = "c";
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith("html { font-size: 20px; } #p { font-size: 150%; } #c { font: inherit; }");

        Assert.Equal("30px", engine.GetComputedStyle(parent).GetPropertyValue("font-size"));
        Assert.Equal("30px", engine.GetComputedStyle(child).GetPropertyValue("font-size"));
        Assert.Equal("30px", engine.GetCascadedStyle(child)["font-size"]);
    }

    /// <summary>The ways to say that a font size is inherited, over another declaration that says something else.</summary>
    private static readonly string[] InheritedFontSizes =
    [
        "font-size: inherit", "font-size: INHERIT", "font-size: unset", "font-size: revert", "font-size: revert-layer",
        "font: inherit", "font: unset", "all: inherit", "all: unset", "--i: inherit; font-size: var(--i)",
    ];

    /// <summary>
    /// The engine does not compute <c>calc(1em + 4px)</c>, nor <c>2em</c> inside of that, and has them as they are written.
    /// What is written at the parent went to the child, too, and the renderer computed it again there: text with
    /// <c>font: inherit</c> was 4px larger than the text around it, or twice as large. The renderer gets the keyword now,
    /// and takes the size of the parent's box. That of a pseudo-element has this size without a declaration. A script gets
    /// what is written at the parent, as before.
    /// </summary>
    [Theory]
    [InlineData("#p { font-size: calc(1em + 4px) }")]
    [InlineData("#p { font-size: calc(100% + 4px) }")]
    [InlineData("#p { font: max(1.2em, 14px) serif }")]
    [InlineData("html { font-size: clamp(1rem, 0.9rem + 0.5vw, 1.25rem) }")]
    [InlineData("html { font-size: calc(1em + 4px) } #p { font-size: 2em }")]
    [InlineData("html { font-size: calc(1em + 4px) } #p { font-size: 1.5rem }")]
    [InlineData("body { font-size: calc(1em + 4px) } #p { font-size: inherit }")]
    [InlineData("#p { font-size: 3ex }")]
    public void The_Renderer_Inherits_A_Font_Size_That_Only_It_Can_Know(string sheet)
    {
        foreach (var declaration in InheritedFontSizes)
        {
            var (engine, parent, child) = InheritFontSize(sheet, declaration);
            var written = engine.GetComputedStyle(parent).GetPropertyValue("font-size");

            Assert.Equal("inherit", engine.GetCascadedStyle(child).GetValueOrDefault("font-size"));
            Assert.DoesNotContain("font-size", engine.GetCascadedStyle(parent, "::before").Keys);
            Assert.Equal(written, engine.GetComputedStyle(child).GetPropertyValue("font-size"));
            Assert.Equal(written, engine.GetComputedStyle(parent, pseudoElement: "::before").GetPropertyValue("font-size"));
            Assert.False(written is null or "inherit");
        }
    }

    /// <summary>Where the engine knows the size, it is that of the parent, as before.</summary>
    [Theory]
    [InlineData("", "16px")]
    [InlineData("#p { font-size: 20px }", "20px")]
    [InlineData("body { font-size: 10px } #p { font-size: 2em }", "20px")]
    [InlineData("html { font-size: 62.5% } #p { font-size: 1.6rem }", "16px")]
    [InlineData("#p { font-size: large }", "large")]
    [InlineData("#p { font-size: calc(10px * 2) }", "20px")]
    [InlineData("html { font-size: calc(1em + 4px) } #p { font-size: 20px }", "20px")]
    public void The_Renderer_Gets_An_Inherited_Font_Size_That_The_Engine_Knows(string sheet, string expected)
    {
        foreach (var declaration in InheritedFontSizes)
        {
            var (engine, parent, child) = InheritFontSize(sheet, declaration);

            Assert.Equal(expected, engine.GetCascadedStyle(child).GetValueOrDefault("font-size"));
            Assert.Equal(expected, engine.GetCascadedStyle(parent, "::before").GetValueOrDefault("font-size"));
        }
    }

    /// <summary>
    /// A <c>#p</c> with a pseudo-element and a child, <c>#c</c>, that would both have 30px, but inherit the font size by
    /// <paramref name="declaration"/>.
    /// </summary>
    private static (CssStyleEngine Engine, DomElement Parent, DomElement Child) InheritFontSize(string sheet, string declaration)
    {
        var (document, _, body) = NewDocument();
        var parent = document.CreateElement("div");
        parent.Id = "p";
        var child = document.CreateElement("span");
        child.Id = "c";
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith(
            $"span, div::before {{ font-size: 30px }} {sheet} #c, #p::before {{ {declaration} }} #p::before {{ content: 'x' }}");
        return (engine, parent, child);
    }

    [Fact]
    public void Font_Family_Inherits_Through_A_Chain_Of_Font_Inherit()
    {
        var (document, _, body) = NewDocument();
        var paragraph = document.CreateElement("p");
        var span = document.CreateElement("span");
        body.AppendChild(paragraph);
        paragraph.AppendChild(span);

        var engine = EngineWith("* { font: inherit; } html { font: 20px Arial, sans-serif; }");

        // The body's own `font: inherit` folds to the root's family, and what is below it inherits
        // that family rather than the body's literal keyword.
        Assert.Equal("Arial, sans-serif", engine.GetComputedStyle(body).GetPropertyValue("font-family"));
        Assert.Equal("Arial, sans-serif", engine.GetComputedStyle(span).GetPropertyValue("font-family"));
        Assert.Equal("Arial, sans-serif", engine.GetCascadedStyle(body)["font-family"]);
        Assert.Equal("Arial, sans-serif", engine.GetCascadedStyle(paragraph)["font-family"]);
        Assert.Equal("Arial, sans-serif", engine.GetCascadedStyle(span)["font-family"]);
    }

    // A pseudo-element inherits from its originating element, not from that element's parent.
    [Fact]
    public void A_Pseudo_Element_Inherits_From_Its_Originating_Element()
    {
        var (document, _, body) = NewDocument();
        var paragraph = document.CreateElement("p");
        paragraph.Id = "p";
        body.AppendChild(paragraph);

        var engine = EngineWith(
            "body { font-size: 10px; color: red; } #p { font-size: 20px; color: green; } " +
            "#p::before { content: 'x'; font-size: 2em; } #p::after { content: 'y'; font-size: inherit; color: inherit; }");

        var before = engine.GetComputedStyle(paragraph, pseudoElement: "::before");
        Assert.Equal("40px", before.GetPropertyValue("font-size"));
        Assert.Equal("green", before.GetPropertyValue("color"));

        var after = engine.GetCascadedStyle(paragraph, "::after");
        Assert.Equal("20px", after["font-size"]);
        Assert.Equal("green", after["color"]);
    }

    // Acid2's nose: `.nose div :after` gives an after box to each element inside a div inside the
    // nose. The nose's own div is inside the nose but in no div there, so it gets none.
    [Theory]
    [InlineData(".nose div    :after")]
    [InlineData(".nose div ::after")]
    [InlineData(".nose div > :after")]
    public void A_Pseudo_Element_After_A_Combinator_Belongs_To_A_Universal_Compound(string selector)
    {
        var (document, _, body) = NewDocument();
        var nose = document.CreateElement("div");
        nose.ClassName = "nose";
        var outer = document.CreateElement("div");
        var inner = document.CreateElement("div");
        body.AppendChild(nose);
        nose.AppendChild(outer);
        outer.AppendChild(inner);

        var engine = EngineWith(selector + " { content: 'x'; }");

        Assert.False(engine.GetCascadedStyle(outer, "::after").ContainsKey("content"));
        Assert.Equal("'x'", engine.GetCascadedStyle(inner, "::after")["content"]);
    }

    // A pseudo-element is not valid inside :not() or :is(), so these rules reach nothing. Matching them
    // threw, and with them went every ::before query on an element they were tested against.
    [Theory]
    [InlineData("a:not(::after)::before")]
    [InlineData("a:is(::before)::before")]
    [InlineData("html:not(::marker) a::before")]
    public void A_Pseudo_Element_In_An_Argument_Costs_Only_Its_Own_Rule(string selector)
    {
        var (document, _, body) = NewDocument();
        var link = document.CreateElement("a");
        body.AppendChild(link);

        var engine = EngineWith("a::before { color: green; } " + selector + " { color: red; }");

        Assert.Equal("green", engine.GetComputedStyle(link, null, "::before").GetPropertyValue("color"));
    }

    // :is() drops the pseudo-element and answers from the rest of its list. A rule nested in a list is
    // desugared to such an :is(), here `:is(::before, body) a::before`.
    [Theory]
    [InlineData("a:is(::before, a)::before { color: green; }")]
    [InlineData("::before, body { a::before { color: green; } }")]
    public void A_Pseudo_Element_In_A_Forgiving_List_Leaves_The_Rest_Of_It(string css)
    {
        var (document, _, body) = NewDocument();
        var link = document.CreateElement("a");
        body.AppendChild(link);

        Assert.Equal("green", EngineWith(css).GetComputedStyle(link, null, "::before").GetPropertyValue("color"));
    }

    // <a class="btn x" title="::x" part="label">, with the pointer over it
    private static DomElement LinkTitledWithTwoColons()
    {
        var (document, _, body) = NewDocument();
        var link = document.CreateElement("a");
        link.ClassName = "btn x";
        link.SetAttribute("title", "::x");
        link.SetAttribute("part", "label");
        link.SetAttribute(CssUserActionStateMarkup.AttributeName, "hover");
        body.AppendChild(link);
        return link;
    }

    // Two colons in an argument or a value do not make a rule one for a pseudo-element. Taken for that, it
    // was skipped for the element, and so was every rule nested in a list that names a pseudo-element: the
    // first of these is desugared to `:is(.btn, .btn::before).x`.
    [Theory]
    [InlineData(".btn, .btn::before { &.x { color: green; } }")]
    [InlineData("a:is(::before, a) { color: green; }")]
    [InlineData("a[title=\"::x\"] { color: green; }")]
    [InlineData("a:not([title='::y'], :is(::before)) { color: green; }")]
    [InlineData("body:where(::after, body) > a { color: green; }")]
    public void Two_Colons_In_An_Argument_Or_A_Value_Do_Not_Cost_The_Element_Its_Rule(string css) =>
        Assert.Equal("green", EngineWith(css).GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));

    // Nor does the pseudo-element in the argument bring the rule to the element. It is dropped from an :is(),
    // in either spelling, and makes any other pseudo-class invalid, modeled here or not: `:host(::before)`
    // styled every element, and `:after` in a list matched like a pseudo-class that is always true.
    [Theory]
    [InlineData(".btn::before, .btn:after { &.x { color: red; } }")]
    [InlineData("a:is(:before, ::after) { color: red; }")]
    [InlineData("a:is(:before, b) { color: red; }")]
    [InlineData("a:not(:first-line) { color: red; }")]
    [InlineData(":host(::before) { color: red; }")]
    [InlineData("a:-webkit-whatever(::before) { color: red; }")]
    [InlineData("a:nth-of-type(n::before) { color: red; }")]
    public void A_Pseudo_Element_In_An_Argument_Does_Not_Bring_Its_Rule_To_The_Element(string css) =>
        Assert.Equal("green", EngineWith("a { color: green; } " + css).GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));

    // These sheets give Firefox its focus ring back. The matcher guessed that `:-moz-focusring` matches: with
    // Tailwind CSS every element had an outline, with normalize.css every button, and the text of a select
    // was transparent with Bootstrap 4. The last is Bootstrap's color for a placeholder in Internet Explorer,
    // which the text of every field had.
    [Theory]
    [InlineData(":-moz-focusring { outline: auto; }", "outline-style")]
    [InlineData("button:-moz-focusring, [type=\"button\"]:-moz-focusring { outline: 1px dotted ButtonText; }", "outline-style")]
    [InlineData("button:-moz-focusring { color: transparent; }", "color")]
    [InlineData("button:-ms-input-placeholder { color: #6c757d; opacity: 1; }", "color")]
    public void A_Rule_For_Another_Browser_Styles_Nothing(string css, string property)
    {
        var (_, _, body) = NewDocument();
        var button = body.OwnerDocument.CreateElement("button");
        button.SetAttribute("type", "button");
        body.AppendChild(button);

        Assert.DoesNotContain(property, EngineWith(css).GetCascadedStyle(button).Keys);
    }

    // Pico CSS has its variables on `:root, :host` and its base styles on `:where(:root), :where(:host)`, for use
    // in a component as well. In a page the second of each is for nothing. It was guessed to match: every element
    // had the background of the page and the variables of the root, whatever a weaker rule said for it, and a
    // button that is blue in browsers was white.
    [Fact]
    public void A_Rule_For_The_Host_Of_A_Component_Styles_Nothing_In_A_Page()
    {
        var (_, html, body) = NewDocument();
        var button = body.OwnerDocument.CreateElement("button");
        body.AppendChild(button);

        var engine = EngineWith(
            ":root, :host { --background: white; --width: 1px; } " +
            ":where(:root), :where(:host) { background-color: var(--background); outline-width: var(--width); } " +
            "button { --background: blue; --width: 3px; } :where(button) { border-top-width: var(--width); }");

        Assert.Equal("white", engine.GetComputedStyle(html).GetPropertyValue("background-color"));
        Assert.Equal("1px", engine.GetComputedStyle(html).GetPropertyValue("outline-width"));
        Assert.Equal("3px", engine.GetComputedStyle(button).GetPropertyValue("border-top-width"));
        Assert.DoesNotContain("background-color", engine.GetCascadedStyle(button).Keys);
        Assert.DoesNotContain("outline-width", engine.GetCascadedStyle(button).Keys);
    }

    // Nothing fills a form in here, so no field is autofilled, in the older spelling as in the standard one. The
    // older was guessed to match, and Bootstrap has `.form-control:-webkit-autofill ~ label`: the label of every
    // empty floating-label field was drawn small and at the top, as if the field were filled in.
    [Theory]
    [InlineData("input:-webkit-autofill", null)]
    [InlineData("input:-webkit-autofill ~ label", null)]
    [InlineData("input:not(:-webkit-autofill)", "input")]
    [InlineData("input:autofill", null)]
    [InlineData("input:autofill ~ label", null)]
    [InlineData("input:not(:autofill)", "input")]
    public void No_Field_Is_Autofilled_In_Either_Spelling(string selector, string? styled)
    {
        var (document, _, body) = NewDocument();
        var input = document.CreateElement("input");
        var label = document.CreateElement("label");
        body.AppendChild(input);
        body.AppendChild(label);

        var engine = EngineWith(selector + " { color: green; }");

        Assert.Equal(styled == "input", engine.GetCascadedStyle(input).ContainsKey("color"));
        Assert.Equal(styled == "label", engine.GetCascadedStyle(label).ContainsKey("color"));
    }

    // The selector's own pseudo-element does, and its rule still leaves the element alone.
    [Theory]
    [InlineData("a::before")]
    [InlineData("a:before")]
    [InlineData("::selection")]
    [InlineData("a::before:hover")]
    [InlineData("a::before:is(::after, a)")]
    [InlineData("body::before a")]
    [InlineData("a[title=\"::x\"]::before")]
    [InlineData("a[title=\"::x\"]:before")]
    [InlineData("a:is(::before, a)::marker")]
    [InlineData("a:is(::before, a):first-line")]
    public void A_Rule_For_A_Pseudo_Element_Does_Not_Style_The_Element(string selector)
    {
        var engine = EngineWith("a { color: green; } " + selector + " { color: red; }");

        Assert.Equal("green", engine.GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));
    }

    // The one-colon spelling is a pseudo-element wherever it is, not only where the selector ends. With more
    // after it, it was taken for a pseudo-class that matches every element, and each of these styled the link.
    [Theory]
    [InlineData("a:before:hover { color: red; }")]
    [InlineData("a:after:first-child { color: red; }")]
    [InlineData("a:first-letter[title] { color: red; }")]
    [InlineData("a:BEFORE.x { color: red; }")]
    [InlineData("body:before a { color: red; }")]
    [InlineData("body:first-line > a { color: red; }")]
    [InlineData(".btn:before { &.x { color: red; } }")]
    [InlineData(".btn:after { &:hover { color: red; } }")]
    public void A_One_Colon_Pseudo_Element_Is_One_With_Anything_After_It(string css) =>
        Assert.Equal("green", EngineWith("a { color: green; } " + css)
            .GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));

    // Only :before, :after, :first-line and :first-letter have that spelling.
    [Theory]
    [InlineData("a:marker", "::marker")]
    [InlineData("a:selection", "::selection")]
    [InlineData("a:placeholder", "::placeholder")]
    public void Other_Pseudo_Elements_Have_No_One_Colon_Spelling(string selector, string pseudoElement) =>
        Assert.False(EngineWith(selector + " { color: red; }")
            .GetCascadedDeclaredValues(LinkTitledWithTwoColons(), pseudoElement).ContainsKey("color"));

    // These two take only what text has. The values are Chromium's.
    [Theory]
    [InlineData("::first-line", false)]
    [InlineData("::first-letter", false)]
    [InlineData("::before", true)]
    public void The_First_Line_And_The_First_Letter_Have_No_Position(string pseudoElement, bool hasPosition)
    {
        var declared = EngineWith($"a{pseudoElement} {{ color: green; position: absolute; --x: 1; }}")
            .GetCascadedDeclaredValues(LinkTitledWithTwoColons(), pseudoElement);

        Assert.Equal(("green", "1"), (declared["color"], declared["--x"]));
        Assert.Equal(hasPosition, declared.ContainsKey("position"));
    }

    // Of a rule's selectors the most specific one that matches counts, wherever it stands among them.
    [Theory]
    [InlineData("#x, div { color: green } .c { color: red }")]
    [InlineData("div, #x { color: green } .c { color: red }")]
    [InlineData("#x, .c, div { color: green } div.c { color: red }")]
    [InlineData("div, :is(#x, p) { color: green } .c { color: red }")]
    [InlineData("div, #other { color: red } .c { color: green }")]
    public void The_Most_Specific_Selector_That_Matches_Counts(string css)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "x";
        div.SetAttribute("class", "c");
        body.AppendChild(div);

        Assert.Equal("green", EngineWith(css).GetCascadedStyle(div)["color"]);
    }

    // A browser drops the rule of a selector with a pseudo-class it does not know, also where that is inside
    // :not(). The matcher's "no" for it came out of the :not() as a match of every element.
    [Theory]
    [InlineData("a:not(:bogus)", false)]
    [InlineData("a:not(b, b:bogus)", false)]
    [InlineData("a:not(:is(:bogus))", true)]
    [InlineData("a:not(:target-current)", true)]
    public void An_Unknown_Pseudo_Class_Costs_The_Rule_Inside_Not_Too(string selector, bool applies) =>
        Assert.Equal(applies, EngineWith(selector + " { color: red; }")
            .GetCascadedDeclaredValues(LinkTitledWithTwoColons()).ContainsKey("color"));

    // What a ::before query takes: a selector that ends in the first pseudo-element it names. One in an
    // argument or a value does not count. A second one makes the rule one for something else, which is not
    // styled here: `::part(label)::before` is for the ::before of an element in a shadow tree, and gave
    // every element of the page the box. The link's `part` attribute means nothing outside such a tree.
    [Theory]
    [InlineData("a[title=\"::x\"]:before { color: green; }", true)]
    [InlineData("a:is(::before, a):before { color: green; }", true)]
    [InlineData(".btn, .btn::after { &:before { color: green; } }", true)]
    [InlineData("a:is(:after, a):before { color: green; }", true)]
    [InlineData("a[title=\"::x\"]::before { color: green; }", true)]
    [InlineData("::part(label)::before { color: green; }", false)]
    [InlineData("a::part(label)::before { color: green; }", false)]
    [InlineData("::slotted(a)::before { color: green; }", false)]
    [InlineData("a::after::before { color: green; }", false)]
    [InlineData("a:after::before { color: green; }", false)]
    [InlineData("body::before a::before { color: green; }", false)]
    [InlineData("a:is(::before, a) { color: green; }", false)]
    [InlineData("a:not([title=\"::before\"]) { color: green; }", false)]
    [InlineData("a::before:hover { color: green; }", false)]
    [InlineData("a::marker:before { color: green; }", false)]
    [InlineData("a:before:before { color: green; }", false)]
    [InlineData("a:first-line:before { color: green; }", false)]
    [InlineData("a:before:hover { color: green; }", false)]
    [InlineData(".btn, .btn::before { &:after { color: green; } }", false)]
    public void Only_What_A_Selector_Ends_In_Is_Its_Pseudo_Element(string css, bool styled)
    {
        var before = EngineWith("a::before { color: blue; } " + css)
            .GetComputedStyle(LinkTitledWithTwoColons(), null, "::before");

        Assert.Equal(styled ? "green" : "blue", before.GetPropertyValue("color"));
    }

    // The other pseudo-elements are no different: `a::before::marker` is for the marker of the ::before box.
    [Theory]
    [InlineData("a::before::marker", "::marker")]
    [InlineData("a:after::marker", "::marker")]
    [InlineData("a::first-line::first-letter", "::first-letter")]
    public void The_Second_Of_Two_Pseudo_Elements_Is_Not_The_Elements_Own(string selector, string pseudoElement) =>
        Assert.False(EngineWith(selector + " { color: red; }")
            .GetCascadedDeclaredValues(LinkTitledWithTwoColons(), pseudoElement).ContainsKey("color"));

    // The pseudo-element of a list does not weigh on the rules nested in it. It made the first rule of each
    // heavier than the second, which weighs the same and comes later, and so wins in Chromium.
    [Theory]
    [InlineData(".btn, .btn::before { &.x { color: red; } } .btn.x { color: green; }", null)]
    [InlineData(".btn, .btn:before { &.x { color: red; } } .btn.x { color: green; }", null)]
    [InlineData(".btn, .btn::before { &::after { color: red; } } .btn::after { color: green; }", "::after")]
    public void A_Pseudo_Element_In_A_List_Adds_No_Weight_To_A_Nested_Rule(string css, string? pseudoElement) =>
        Assert.Equal("green", EngineWith(css).GetComputedStyle(LinkTitledWithTwoColons(), null, pseudoElement).GetPropertyValue("color"));

    // `&` cannot stand for a pseudo-element, so a rule nested in one for a ::before does not style the box. It
    // did where the nested selector ended in the `&`. A selector that also has a match of its own keeps that.
    [Theory]
    [InlineData("a::before { & { color: red; } }", "::before", false)]
    [InlineData("a::before { body & { color: red; } }", "::before", false)]
    [InlineData("a:before { body & { color: red; } }", "::before", false)]
    [InlineData("a::before { @media all { body & { color: red; } } }", "::before", false)]
    [InlineData("a { &::before { body & { color: red; } } }", "::before", false)]
    [InlineData("a::before { &::before { color: red; } }", "::before", false)]
    [InlineData("a::before { &.x::after { color: red; } }", "::after", false)]
    [InlineData("a::before { a:not(&) { color: red; } }", null, true)]
    [InlineData("a::before { :is(&, .btn)::before { color: red; } }", "::before", true)]
    [InlineData("a { body &::before { color: red; } }", "::before", true)]
    public void The_Nesting_Selector_Cannot_Stand_For_A_Pseudo_Element(string css, string? pseudoElement, bool applies) =>
        Assert.Equal(applies, EngineWith(css)
            .GetCascadedDeclaredValues(LinkTitledWithTwoColons(), pseudoElement).ContainsKey("color"));

    // `&` stands for what the parent matches, not for its text. As text, the `& + &` of a rule for `.nav .item`
    // looked for a .nav beside an .item, the `.x&` of one for li for a class "xli", and `&-primary` found the class
    // that Sass would have made of it. A selector that starts with a combinator lost the `&` that it implies.
    // Inside `:not()` the text is right, and an `:is()` around an invalid parent would match every element there.
    [Theory]
    [InlineData(".nav .item { & + & { color: red; } }", "two three")]
    [InlineData(".nav { .item { & ~ & { color: red; } } }", "two three")]
    [InlineData(".nav .item { @media all { & + & { color: red; } } }", "two three")]
    [InlineData(".nav .item { .dark & { color: red; } }", "one two three")]
    [InlineData(".nav .item { .nav & { color: red; } }", "one two three")]
    [InlineData(".item { body & { body & { color: red; } } }", "one two three")]
    [InlineData(".nav .x { li:not(&) { color: red; } }", "two three")]
    [InlineData(".nav :bogus { li:not(&) { color: red; } }", "")]
    [InlineData(".nav .item { ul:has(> &) { color: red; } }", "list")]
    [InlineData(".nav .item { .x& { color: red; } }", "one")]
    [InlineData("li { .x& { color: red; } }", "one")]
    [InlineData(".item { + & { color: red; } }", "two three")]
    [InlineData(".nav .item { ~ & { color: red; } }", "two three")]
    [InlineData(".item { &-primary { color: red; } }", "")]
    [InlineData(".nav .item { &.x { color: red; } }", "one")]
    [InlineData("li { .dark & { color: red; } }", "one two three")]
    public void The_Nesting_Selector_Stands_For_What_Its_Parent_Matches(string css, string expected)
    {
        // <nav class="nav dark"><ul id="list"><li id="one" class="item x"><li id="two" …><li id="three" …>
        var (document, _, body) = NewDocument();
        var nav = Append(body, "nav", "nav", "nav dark");
        var list = Append(nav, "ul", "list", "");
        Append(list, "li", "one", "item x");
        Append(list, "li", "two", "item");
        Append(list, "li", "three", "item item-primary");

        Assert.Equal(expected, ElementsWithAColor(document, css));
    }

    private static DomElement Append(DomElement parent, string tag, string id, string className)
    {
        var element = parent.OwnerDocument.CreateElement(tag);
        element.Id = id;
        element.ClassName = className;
        parent.AppendChild(element);
        return element;
    }

    // The ids of the elements that the sheet declares a color for
    private static string ElementsWithAColor(DomDocument document, string css)
    {
        var engine = EngineWith(css);
        return string.Join(' ', document.Descendants().OfType<DomElement>()
            .Where(element => engine.GetCascadedDeclaredValues(element).ContainsKey("color"))
            .Select(element => element.Id));
    }

    // <div id="wrap" class="wrap"><p id="y" class="y"><a id="one" class="btn x"><a id="two" class="btn y"></p></div>
    // <a id="three" class="btn">
    private static DomDocument WrappedLinks()
    {
        var (document, _, body) = NewDocument();
        var paragraph = Append(Append(body, "div", "wrap", "wrap"), "p", "y", "y");
        Append(paragraph, "a", "one", "btn x");
        Append(paragraph, "a", "two", "btn y");
        Append(body, "a", "three", "btn");
        return document;
    }

    // A browser drops a rule that is not valid with all that is nested in it. The parser cannot tell, and an `&` that
    // does not start its selector becomes an `:is()`, which drops an invalid parent. So the first two of these were
    // for every link, and the third for every .y.
    [Theory]
    [InlineData(".wrap :bogus { a:not(.y &) { color: red } }")]
    [InlineData(".wrap input:-moz-focusring { a:not(.y &) { color: red } }")]
    [InlineData(".wrap :bogus { :is(.y, &) { color: red } }")]
    [InlineData(":bogus, :nope { a:not(&) { color: red } }")]
    [InlineData(".wrap::before:bogus { a:not(.y &) { color: red } }")]
    [InlineData(".wrap:before:bogus { a:not(.y &) { color: red } }")]
    [InlineData(".btn { &-primary { a:not(.y &) { color: red } } }")]
    // At any depth, and in a group
    [InlineData(".wrap :bogus { b { a:not(.y &) { color: red } } }")]
    [InlineData(".wrap { :bogus & { a:not(.y &) { color: red } } }")]
    [InlineData(".wrap :bogus { @media all { a:not(.y &) { color: red } } }")]
    [InlineData("@media all { .wrap :bogus { a:not(.y &) { color: red } } }")]
    [InlineData(".wrap :bogus { @layer { a:not(.y &) { color: red } } }")]
    [InlineData(".wrap :bogus { @scope (a:not(.y &)) { :scope { color: red } } }")]
    [InlineData(".wrap :bogus { @scope (a:not(.y &)) { color: red } }")]
    [InlineData("@scope (.wrap) { :bogus { a:not(.y &) { color: red } } }")]
    public void What_Is_Nested_In_An_Invalid_Rule_Styles_Nothing(string css) =>
        Assert.Equal("", ElementsWithAColor(WrappedLinks(), css));

    // One valid selector is enough. For a browser the rule is invalid all the same, but the cascade keeps the valid
    // rest of a list. What is nested in the rule stays with it, for the elements that the rest matches.
    [Theory]
    [InlineData(".btn, :bogus { color: red }", "one two three")]
    [InlineData(".btn, :bogus { .wrap & { color: red } }", "one two")]
    [InlineData(":bogus, .x { a:not(&) { color: red } }", "two three")]
    [InlineData(".btn, :bogus { @media all { .wrap & { color: red } } }", "one two")]
    [InlineData(".btn { :bogus &, .wrap & { &.x { color: red } } }", "one")]
    [InlineData(".btn { &-y, &.x { .y & { color: red } } }", "one")]
    public void What_Is_Nested_In_A_List_Applies_For_Its_Valid_Selectors(string css, string expected) =>
        Assert.Equal(expected, ElementsWithAColor(WrappedLinks(), css));

    // A valid rule may match nothing as well, and what is nested in it applies.
    [Theory]
    [InlineData("#nope")]
    [InlineData(":hover")]
    [InlineData(".wrap:target-current")]
    [InlineData(".wrap:is(:bogus)")]
    [InlineData(".wrap:not(:is(:bogus))")]
    [InlineData("[title=':bogus']")]
    [InlineData(@".a\:bogus")]
    [InlineData(@".a\::hover")]
    [InlineData(".wrap::before")]
    [InlineData(".wrap::placeholder")]
    [InlineData(".wrap::-webkit-scrollbar:horizontal")]
    [InlineData("::part(label):hover")]
    public void What_Is_Nested_In_A_Valid_Rule_Applies_Whatever_That_Matches(string parent) =>
        Assert.Equal("one two three", ElementsWithAColor(WrappedLinks(), $"{parent} {{ a:not(.y &) {{ color: red }} }}"));

    // Were b declared in there, the layer a would come after it and win.
    [Theory]
    [InlineData(".wrap :bogus { @layer b { } }")]
    [InlineData(".wrap :bogus { @layer b; }")]
    [InlineData(".wrap :bogus { p { @media all { @layer b { } } } }")]
    public void An_Invalid_Rule_Declares_No_Layer(string css)
    {
        var link = WrappedLinks().Descendants().OfType<DomElement>().First(element => element.Id == "one");
        var engine = EngineWith(css + " @layer a { a { color: red } } @layer b { a { color: green } }");

        Assert.Equal("green", engine.GetComputedStyle(link).GetPropertyValue("color"));
    }

    [Fact]
    public void An_Invalid_Rule_Registers_No_Property()
    {
        const string property = "@property --n { syntax: '*'; inherits: false; initial-value: 5 }";
        var link = WrappedLinks().Descendants().OfType<DomElement>().First(element => element.Id == "one");

        string? OrderWith(string css) =>
            EngineWith(css + " a { order: var(--n, 1) }").GetComputedStyle(link).GetPropertyValue("order");

        Assert.Equal("5", OrderWith(property));
        Assert.Equal("1", OrderWith($".wrap :bogus {{ {property} }}"));

        // In a valid style rule this is the only place for one.
        Assert.Equal("5", OrderWith($".wrap {{ @scope {{ @media all {{ {property} }} }} }}"));
        Assert.Equal("1", OrderWith($".wrap :bogus {{ @scope {{ @media all {{ {property} }} }} }}"));
    }

    // An escaped colon is part of the name it is in and starts no pseudo-element: `.x\:before` is the
    // class "x:before", and `#\:r1\::before` the id ":r1:", as React makes them, and a one-colon :before.
    // The first styled the ::before of every .x, and never the element it names.
    [Theory]
    [InlineData(@".x\:before", "class", "x:before", null, true)]
    [InlineData(@".x\:before", "class", "x", "::before", false)]
    [InlineData(@".x\:before:before", "class", "x:before", "::before", true)]
    [InlineData(@".before\:block::before", "class", "before:block", "::before", true)]
    [InlineData(@".before\:block::before", "class", "before:block", null, false)]
    [InlineData(@"#\:r1\:", "id", ":r1:", null, true)]
    [InlineData(@"#\:r1\::not(.x)", "id", ":r1:", null, true)]
    [InlineData(@"#\:r1\::before", "id", ":r1:", "::before", true)]
    [InlineData(@"#\:r1\::before", "id", ":r1:", null, false)]
    [InlineData(@"#\:r1\:::before", "id", ":r1:", "::before", true)]
    [InlineData(@"#\:r1\:::before", "id", ":r1:", null, false)]
    public void An_Escaped_Colon_Starts_No_Pseudo_Element(string selector, string attribute, string value, string? pseudoElement, bool applies)
    {
        var (document, _, body) = NewDocument();
        var div = document.CreateElement("div");
        div.SetAttribute(attribute, value);
        body.AppendChild(div);

        var engine = EngineWith(selector + " { color: green; }");

        Assert.Equal(applies, engine.GetCascadedDeclaredValues(div, pseudoElement).ContainsKey("color"));
    }

    // An escaped colon was taken for the start of a pseudo-class or a pseudo-element, and an escaped bracket for
    // that of an attribute selector, so that each of these did the opposite: only the last one applied.
    [Theory]
    [InlineData(@".sm\:flex", "sm:flex", null, true)]
    [InlineData(@".top-\[10px\]", "top-[10px]", null, true)]
    [InlineData(@".\[a\:b\]", "[a:b]", null, true)]
    [InlineData(@".a\:before", "a:before", null, true)]
    [InlineData(@":is(.sm\:flex)", "sm:flex", null, true)]
    [InlineData(@".sm\:flex::before", "sm:flex", "::before", true)]
    [InlineData(@":not(.sm\:flex)", "sm:flex", null, false)]
    public void A_Rule_Reads_An_Escaped_Class_Name_Whole(string selector, string className, string? pseudoElement, bool applies)
    {
        var (document, _, body) = NewDocument();
        var link = document.CreateElement("a");
        link.ClassName = className;
        body.AppendChild(link);

        var engine = EngineWith(selector + " { color: red; }");

        Assert.Equal(applies, engine.GetCascadedDeclaredValues(link, pseudoElement).ContainsKey("color"));
    }

    // Declarations directly in a conditional group nested in a style rule style exactly what that rule does,
    // its pseudo-element too, for which `&` cannot stand. The parser dropped them.
    [Theory]
    [InlineData(".btn { @media all { color: green } }", null)]
    [InlineData(".btn { @supports (color: red) { color: green } }", null)]
    [InlineData(".btn { @layer base { color: green } }", null)]
    [InlineData("body { container-type: inline-size; width: 300px } .btn { @container (min-width: 200px) { color: green } }", null)]
    [InlineData(".btn { &.x { @media all { color: green } } }", null)]
    [InlineData(".btn { @media all { @supports (color: red) { color: green } } }", null)]
    [InlineData(".btn::before { @media all { color: green } }", "::before")]
    [InlineData(".btn::before { @media all { color: green; & { color: red } } }", "::before")]
    [InlineData(".btn, .btn::before { @media all { color: green } }", null)]
    [InlineData("a, a::before { color: red } .btn, .btn::before { @media all { color: green } }", "::before")]
    public void Declarations_In_A_Nested_Group_Style_What_The_Parent_Does(string css, string? pseudoElement) =>
        Assert.Equal("green", EngineWith(css).GetComputedStyle(LinkTitledWithTwoColons(), null, pseudoElement).GetPropertyValue("color"));

    // They style nothing where the group does not apply, and nothing else. In an @scope they are for its
    // scoping root, a .x inside the .btn here, and in @starting-style only for where a transition starts.
    [Theory]
    [InlineData(".btn { @media print { color: red } }")]
    [InlineData(".btn { @supports (nonsense: 1) { color: red } }")]
    [InlineData("body { container-type: inline-size; width: 300px } .btn { @container (min-width: 400px) { color: red } }")]
    [InlineData(".btn { &.y { @media all { color: red } } }")]
    [InlineData(".btn::before { @media all { color: red } }")]
    [InlineData(".btn { @scope (.x) { color: red } }")]
    [InlineData(".btn { @starting-style { color: red } }")]
    public void Declarations_In_A_Nested_Group_Style_Nothing_Else(string css) =>
        Assert.Equal("green", EngineWith("a { color: green; } " + css)
            .GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));

    // They keep their place among the rules around them, and what the parent declares after a group comes after it.
    [Theory]
    [InlineData(".btn { @media all { color: red; & { color: green } } }")]
    [InlineData(".btn { @media all { & { color: red } color: green } }")]
    [InlineData(".btn { @media all { color: green; .y { color: red } } }")]
    [InlineData(".btn { @media all { color: red; & { color: red } color: green } }")]
    [InlineData(".btn { color: red; @media all { color: green } }")]
    [InlineData(".btn { @media all { color: red } color: green }")]
    [InlineData(".btn { & { @media all { color: red } } color: green }")]
    [InlineData(".btn { @media all { & { color: red } } color: green }")]
    [InlineData(".btn { @media all { ; & { color: red } } color: green }")]
    [InlineData(".btn { @media all { color: red } color: red; @media all { color: green } }")]
    [InlineData(".btn { @media all { color: red } } .btn { color: green }")]
    public void Declarations_In_A_Nested_Group_Keep_Their_Place(string css) =>
        Assert.Equal("green", EngineWith(css).GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));

    // So do declarations after a nested style rule. They used to be moved in front of it, and lost to it.
    [Theory]
    [InlineData(".btn { & { color: red } color: green }")]
    [InlineData(".btn { color: red; & { color: red } color: green }")]
    [InlineData(".btn { :is(&) { color: red } color: green }")]
    [InlineData(".btn { .y { & { width: 1px } } & { color: red } color: green }")]
    [InlineData("a { &.x { & { color: red } color: green } color: red }")]
    [InlineData(".btn { & { & { color: red } } color: green }")]
    [InlineData(".btn { & { & { color: red } color: red } color: green }")]
    [InlineData(".btn { &.x { color: green } color: red }")]
    public void Declarations_After_A_Nested_Rule_Keep_Their_Place(string css) =>
        Assert.Equal("green", EngineWith(css).GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));

    // They weigh what the parent's selector does, in a list the one that matches. `&` would weigh what #nope does.
    [Theory]
    [InlineData("#nope, .btn { @media all { color: red } } .btn.x { color: green }")]
    [InlineData(".btn.x { @media all { color: green } } .btn { color: red }")]
    public void Declarations_In_A_Nested_Group_Weigh_What_The_Parent_Does(string css) =>
        Assert.Equal("green", EngineWith(css).GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));

    // A rule in such a group, a rule in a group at the top level and a declaration after a nested rule have
    // always applied.
    [Theory]
    [InlineData(".btn { @media all { & { color: green } } }")]
    [InlineData("@media all { .btn { color: green } }")]
    [InlineData(".btn { .y { color: red } color: green }")]
    public void Rules_In_Groups_And_Declarations_After_Rules_Apply(string css) =>
        Assert.Equal("green", EngineWith(css).GetComputedStyle(LinkTitledWithTwoColons()).GetPropertyValue("color"));

    // Acid2's second line of face. `[class=second\ two]` is the value "second two"; the same
    // selector without the backslash is invalid and its rule is dropped.
    [Fact]
    public void An_Attribute_Value_May_Hold_An_Escaped_Space()
    {
        var (document, _, body) = NewDocument();
        var blockquote = document.CreateElement("blockquote");
        blockquote.ClassName = "first one";
        var address = document.CreateElement("address");
        address.ClassName = "second two";
        body.AppendChild(blockquote);
        blockquote.AppendChild(address);

        var engine = EngineWith(
            "[class~=one][class~=first] [class=second\\ two][class=\"second two\"] { float: right; background-color: yellow; } " +
            "[class=second two] { background-color: red; }");

        var style = engine.GetComputedStyle(address);
        Assert.Equal("right", style.GetPropertyValue("float"));
        Assert.Equal("yellow", style.GetPropertyValue("background-color"));
    }

    [Theory]
    [InlineData("[title=a\\ b]", "a b")]
    [InlineData("[title=\"a\\\"b\"]", "a\"b")]
    [InlineData("[title='it\\'s']", "it's")]
    [InlineData("[title=\\31 x]", "1x")]
    public void Attribute_Values_Decode_Their_Escapes(string selector, string title)
    {
        var (document, _, body) = NewDocument();
        var div = document.CreateElement("div");
        div.SetAttribute("title", title);
        body.AppendChild(div);

        var engine = EngineWith(selector + " { color: green; }");

        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Theory]
    [InlineData("12pt", "16px")]
    [InlineData("larger", "24px")]
    [InlineData("2rem", "40px")]
    [InlineData("small", "small")]
    [InlineData("calc(1em + 2px)", "calc(1em + 2px)")]
    public void Font_Size_Computes_To_A_Px_Length_Where_The_Engine_Can_Resolve_It(string specified, string expected)
    {
        var (document, _, body) = NewDocument();
        var div = document.CreateElement("div");
        div.Id = "d";
        body.AppendChild(div);

        var engine = EngineWith($"html {{ font-size: 20px; }} #d {{ font-size: {specified}; }}");

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue("font-size"));
    }

    [Fact]
    public void Em_Under_An_Absolute_Size_Keyword_Resolves_Against_The_Keywords_Size()
    {
        var (document, _, body) = NewDocument();
        var code = document.CreateElement("code");
        code.Id = "code";
        var em = document.CreateElement("span");
        em.Id = "em";
        body.AppendChild(code);
        code.AppendChild(em);

        var big = document.CreateElement("p");
        big.Id = "big";
        body.AppendChild(big);

        var engine = EngineWith(
            "body { font-size: large; } #big { font-size: 2em; } " +
            "#code { font-family: monospace; font-size: medium; } #em { font-size: 2em; }");

        // A keyword stays a keyword, and is 18px (large) as the basis of its children's em.
        Assert.Equal("large", engine.GetComputedStyle(body).GetPropertyValue("font-size"));
        Assert.Equal("36px", engine.GetComputedStyle(big).GetPropertyValue("font-size"));
        // monospace's `medium` is 13px, so 2em under it is 26px.
        Assert.Equal("26px", engine.GetComputedStyle(em).GetPropertyValue("font-size"));
    }

    [Fact]
    public void GetCascadedStyle_Border_Shorthand_Resets_Omitted_Color_To_Initial()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "t";
        body.AppendChild(div);

        // An important `border: 1px solid` must reset border-color even though the
        // shorthand omits it, so it overrides the earlier `border: 2px dotted red`.
        var engine = EngineWith("#t { border: 2px dotted red; } #t { border: 1px solid !important; }");
        var cascaded = engine.GetCascadedStyle(div);

        Assert.Equal("1px", cascaded["border-top-width"]);
        Assert.Equal("solid", cascaded["border-top-style"]);
        // Omitted color is reset to the initial, not left as the prior red.
        Assert.Equal("currentcolor", cascaded["border-top-color"]);
    }

    [Fact]
    public void CssEngineDiagnostics_Reports_Dropped_Declarations_Only()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        // position:wobble is rejected (unknown keyword); color:red is accepted.
        div.SetAttribute("style", "position: wobble; color: red");
        body.AppendChild(div);

        var engine = EngineWith("");
        // There is one handler for the process. Test classes that run meanwhile call it too, and a list can lose
        // one of two items that are added at once.
        var rejected = new System.Collections.Concurrent.ConcurrentQueue<(string Property, string Value)>();
        CssEngineDiagnostics.DeclarationRejected = (p, v) => rejected.Enqueue((p, v));
        try
        {
            engine.GetComputedStyle(div);
        }
        finally
        {
            CssEngineDiagnostics.DeclarationRejected = null;
        }

        Assert.Contains(("position", "wobble"), rejected);
        Assert.DoesNotContain(("color", "red"), rejected);
    }

    // A rule is checked once, and still each element that it is for tells of what it drops: who listens can have
    // come only after the first.
    [Fact]
    public void CssEngineDiagnostics_Reports_A_Rule_Again_For_The_Next_Element()
    {
        var (_, _, body) = NewDocument();
        var first = body.OwnerDocument.CreateElement("div");
        var second = body.OwnerDocument.CreateElement("div");
        body.AppendChild(first);
        body.AppendChild(second);
        var engine = EngineWith("div { position: wobble-once; color: red }");
        engine.GetCascadedStyle(first);

        var rejected = new System.Collections.Concurrent.ConcurrentQueue<(string Property, string Value)>();
        CssEngineDiagnostics.DeclarationRejected = (p, v) => rejected.Enqueue((p, v));
        try
        {
            engine.GetCascadedStyle(second);
        }
        finally
        {
            CssEngineDiagnostics.DeclarationRejected = null;
        }

        Assert.Single(rejected, ("position", "wobble-once"));
    }

    [Fact]
    public void Cached_Inline_Declarations_Still_Report_Rejections()
    {
        var (_, _, body) = NewDocument();
        var first = body.OwnerDocument!.CreateElement("div");
        var second = body.OwnerDocument.CreateElement("div");
        first.SetAttribute("style", "position: wobble-inline-cache; color: red");
        second.SetAttribute("style", "position: wobble-inline-cache; color: red");
        body.AppendChild(first);
        body.AppendChild(second);

        var engine = EngineWith("");
        engine.GetComputedStyle(first);

        var rejected = new System.Collections.Concurrent.ConcurrentQueue<(string Property, string Value)>();
        CssEngineDiagnostics.DeclarationRejected = (p, v) => rejected.Enqueue((p, v));
        try
        {
            Assert.Equal("red", engine.GetComputedStyle(second).GetPropertyValue("color"));
        }
        finally
        {
            CssEngineDiagnostics.DeclarationRejected = null;
        }

        Assert.Single(rejected, ("position", "wobble-inline-cache"));
    }

    [Fact]
    public void Repeated_Provider_Style_Text_Resolves_Per_Element_And_Follows_Updates()
    {
        var (_, _, body) = NewDocument();
        var first = body.OwnerDocument!.CreateElement("div");
        var second = body.OwnerDocument.CreateElement("div");
        first.ClassName = "first";
        second.ClassName = "second";
        body.AppendChild(first);
        body.AppendChild(second);
        var engine = EngineWith(".first { --gap: 1px } .second { --gap: 2px }");
        var inline = "margin: var(--gap)";
        engine.SetInlineStyleSource(element => element == first || element == second ? inline : null);

        Assert.Equal("1px", engine.GetComputedStyle(first).GetPropertyValue("margin-left"));
        Assert.Equal("2px", engine.GetComputedStyle(second).GetPropertyValue("margin-left"));

        inline = "margin: 5px";
        engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { second });
        Assert.Equal("5px", engine.GetComputedStyle(second).GetPropertyValue("margin-left"));
        Assert.Equal("1px", engine.GetComputedStyle(first).GetPropertyValue("margin-left"));
    }

    // ── @supports condition validity ───────────────────────────────────────
    // A malformed <supports-condition> has a false result and its rules must not
    // apply; a well-formed one is evaluated optimistically (assumed supported).

    [Theory]
    // Well-formed feature queries and combinations (valid).
    [InlineData("(color: green)", true)]
    [InlineData("(color: green) and (color: blue)", true)]
    [InlineData("(color: rainbow) or (color: green)", true)]
    [InlineData("not (color: green)", true)]
    [InlineData("not (not (color: green))", true)]
    [InlineData("((margin: 0) and (display: inline-block !important))", true)]
    [InlineData("selector(div, div)", true)]
    [InlineData("not unknown()", true)]
    [InlineData("()", true)]                 // empty general-enclosed: valid but false
    [InlineData("not ()", true)]
    [InlineData("() or (color: green)", true)]
    [InlineData("(--custom: whatever)", true)]
    // An escaped bracket or quote is part of a name.
    [InlineData(@"selector(.a\[)", true)]
    [InlineData(@"selector(.\))", true)]
    [InlineData(@"selector(.a\""b)", true)]
    [InlineData(@"selector(.w-\[10px\])", true)]
    [InlineData(@"(--custom: \})", true)]
    // Malformed conditions (invalid → rules must not apply).
    [InlineData("color: green", false)]      // declaration missing its parentheses
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("(color: green) and (color: green) or (color: green)", false)] // mixed and/or
    [InlineData("(color: green) or (color: green) and (color: green)", false)] // mixed or/and
    [InlineData("not not (color: green)", false)]
    [InlineData("not (color: green) and not (color: green)", false)] // trailing after `not`
    [InlineData("not (color: green) or (color: green)", false)]
    [InlineData("(color: green) or(color: blue)", false)]  // `or(` is a function, not a combinator
    [InlineData("[margin: 0]", false)]                     // brackets are not a supports-in-parens
    [InlineData("(color: green", false)]                   // unclosed group
    [InlineData("(a [b)", false)]                          // unmatched bracket inside general-enclosed
    [InlineData(@"selector(.a\)", false)]                  // the only closing parenthesis is escaped
    [InlineData(@"selector(.a\\[)", false)]                // the backslash is escaped, and not the bracket
    [InlineData("selector(.a\\\n[)", false)]               // nor is it here, after a newline
    [InlineData(@"selector(.a) \", false)]
    public void IsValidSupportsCondition_Matches_Grammar(string condition, bool expected)
    {
        Assert.Equal(expected, CssStyleEngine.IsValidSupportsCondition(condition));
    }

    [Fact]
    public void Supports_Rule_With_Invalid_Condition_Does_Not_Apply()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // "@supports color: green" is invalid (missing parentheses), so the inner
        // rule must be ignored and the base green must win.
        var engine = EngineWith(
            "div { color: green; } @supports color: green { div { color: red; } }");

        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    [Fact]
    public void Supports_Rule_With_Valid_Condition_Applies()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // A well-formed, supported feature query evaluates true, so the inner rule applies.
        var engine = EngineWith(
            "div { color: red; } @supports (color: green) { div { color: green; } }");

        Assert.Equal("green", engine.GetComputedStyle(div).GetPropertyValue("color"));
    }

    // ── @supports condition *evaluation* (truth) ───────────────────────────
    // A valid condition applies its rules only when it evaluates to true. These
    // mirror the WPT css-conditional/css-supports-* family: an unsupported feature
    // query (unknown property, invalid value) and a <general-enclosed> block are
    // false, and boolean combinators (and/or/not) fold those results. `true` means
    // the inner rule must win (condition evaluates true); `false` means it must not.
    [Theory]
    [InlineData("(color: green)", true)]                                   // 001
    [InlineData("((color: green))", true)]                                 // 003 nested condition
    [InlineData("(color: green !important)", true)]                        // 004 !important ignored
    [InlineData("(color: rainbow)", false)]                                // 005 invalid <color>
    [InlineData("(color: Unset)", true)]                                   // a CSS-wide keyword
    [InlineData("(color: rainbow) or (color: green)", true)]               // 006
    [InlineData("(color: green) or (color: rainbow)", true)]               // 007
    [InlineData("(color: green) and (color: blue)", true)]                 // 008
    [InlineData("(color: rainbow) and (color: blue)", false)]             // 009
    [InlineData("(color: blue) and (color: rainbow)", false)]            // 010
    [InlineData("(color: rainbow) or (color: iridescent) or (color: green)", true)] // 011
    [InlineData("(color: red) and (color: green) and (color: blue)", true)]         // 012
    [InlineData("(color: green) and (color: green) or (color: green)", false)] // 013 mixed and/or
    [InlineData("(color: green) or (color: green) and (color: green)", false)] // 014 mixed or/and
    [InlineData("not (color: rainbow)", true)]                             // 016
    [InlineData("not not (color: green)", false)]                          // 017 invalid
    [InlineData("not (not (color: green))", true)]                         // 018
    [InlineData("not (color: rainbow) and not (color: iridescent)", false)] // 019 invalid
    [InlineData("(unknown: green)", false)]                                // 020 unknown property
    [InlineData("(unknown: green) or (color: green)", true)]               // 021
    [InlineData("(unknown:) or (color: green)", true)]                     // 022 empty value
    [InlineData("(unknown) or (color: green)", true)]                      // 023 general-enclosed
    [InlineData("(color:) or (color: green)", true)]                       // 031 empty value
    [InlineData("not (color: rainbow) or (color: green)", false)]          // 029 mixed not/or
    [InlineData("(not (color: rainbow) or (color: green))", false)]        // 030 general-enclosed
    [InlineData("not (@page)", true)]                                      // 032 not(general-enclosed)
    [InlineData("an-extension(of some kind) or (color: green)", true)]     // 036 unknown fn or true
    [InlineData("(color: green) or an-extension(that is [unbalanced)", false)] // 037 unbalanced
    [InlineData("not(unknown: unknown)", false)]                           // 038 not( is a function
    [InlineData("(color: green) or(color: blue)", false)]                  // 039 or( is a function
    [InlineData("not ()", true)]                                           // 040 not(empty)
    [InlineData("(container: main / inline-size)", true)]                  // a shorthand with a grammar
    [InlineData("(container: main / foo)", false)]
    [InlineData("(container-type: size scroll-state)", true)]              // and so has each of its longhands
    [InlineData("(container-type: foo)", false)]
    [InlineData("(container-name: main none)", false)]
    [InlineData(@"selector(.a\[)", true)]                                  // escapes, as Chromium answers
    [InlineData(@"selector(.\))", true)]
    [InlineData(@"selector(.a\""b)", true)]
    [InlineData(@"selector(.a\[) and (color: green)", true)]
    [InlineData(@"not selector(.a\[)", false)]
    [InlineData(@"(selector(.a\[))", true)]
    [InlineData(@"selector(.a\\[)", false)]
    [InlineData(@"selector(.a\)", false)]
    [InlineData("(content: \"/*\")", true)]
    [InlineData("(width: 2px { })", false)]                                // a {} block is only for a custom property
    [InlineData("(width: { a: b })", false)]
    [InlineData("(width: { a: var(--x) })", true)]                         // valid until that is substituted
    [InlineData("(width: 2px { a: var(--x) })", false)]
    [InlineData("(--x: a { b })", true)]
    [InlineData("(content: \"{}\")", true)]
    public void Supports_Rule_Applies_Only_When_Condition_Evaluates_True(string condition, bool shouldApply)
    {
        var (_, html, _) = NewDocument();
        var engine = EngineWith(
            $"html {{ color: green; }} @supports {condition} {{ html {{ color: red; }} }}");

        var expected = shouldApply ? "red" : "green";
        Assert.Equal(expected, engine.GetComputedStyle(html).GetPropertyValue("color"));
    }

    // A color name is supported when the kernel can resolve it: @supports used to answer from
    // name lists of its own, which held 132 names the kernel did not know.
    [Theory]
    [InlineData("tomato", true)]
    [InlineData("RebeccaPurple", true)]
    [InlineData("lightslategrey", true)]
    [InlineData("transparent", true)]
    [InlineData("ButtonText", true)]
    [InlineData("ThreeDLightShadow", true)]
    [InlineData("tomatoes", false)]
    [InlineData("rainbow", false)]
    public void Supports_Knows_The_Color_Names_The_Kernel_Knows(string name, bool known)
    {
        Assert.Equal(known, CssValueParser.TryParseColor(name, out _));
        Assert.Equal(known, CssStyleEngine.EvaluatesSupportsCondition($"(color: {name})"));
    }

    // CSS Text 4 §text-align / §text-align-last (issue #1276): the value validator
    // must accept 'justify-all' for text-align and the text-align-last keywords, so
    // the declaration survives the cascade and reaches the renderer instead of being
    // dropped as invalid.
    [Theory]
    [InlineData("justify-all")]
    [InlineData("justify")]
    [InlineData("start")]
    [InlineData("end")]
    [InlineData("match-parent")]
    public void TextAlign_Accepts_JustifyAll_And_Standard_Values(string value)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith($"div {{ text-align: {value}; }}");
        Assert.Equal(value, engine.GetCascadedStyle(div)["text-align"]);
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("start")]
    [InlineData("end")]
    [InlineData("left")]
    [InlineData("right")]
    [InlineData("center")]
    [InlineData("justify")]
    public void TextAlignLast_Accepts_Standard_Values(string value)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith($"div {{ text-align-last: {value}; }}");
        Assert.Equal(value, engine.GetCascadedStyle(div)["text-align-last"]);
    }

    [Fact]
    public void TextAlignLast_Drops_Invalid_Value()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { text-align-last: bogus; }");
        Assert.False(engine.GetCascadedStyle(div).ContainsKey("text-align-last"));
    }

    [Fact]
    public void TextAlignLast_Is_Inherited()
    {
        var (_, _, body) = NewDocument();
        var parent = body.OwnerDocument.CreateElement("div");
        var child = body.OwnerDocument.CreateElement("span");
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith("div { text-align-last: justify; }");
        Assert.Equal("justify", engine.GetComputedStyle(child).GetPropertyValue("text-align-last"));
    }

    // A style inherits from that of the parent, which inherits from that of its own, up to the root. If the innermost
    // element is asked for first, every level takes some of the stack, and an overflow would end the process.
    [Fact]
    public void A_Deeply_Nested_Element_Is_Styled_On_A_Small_Stack()
    {
        const int Depth = 1_500;
        var (_, _, body) = NewDocument();
        var innermost = body;
        for (var level = 0; level < Depth; level++)
        {
            var child = body.OwnerDocument.CreateElement("div");
            innermost.AppendChild(child);
            innermost = child;
        }

        var engine = EngineWith("body { color: red; }");
        string[] colors = [];
        var thread = new Thread(
            () => colors =
            [
                engine.GetComputedStyle(innermost).GetPropertyValue("color"),
                engine.GetSparseComputedStyle(innermost, sparseInheritance: true)["color"],
            ],
            maxStackSize: 1024 * 1024);
        thread.Start();
        thread.Join();

        Assert.Equal(["red", "red"], colors);
    }

    // How much of the stack a call takes is up to the JIT, which inlines more into a method that is called often. So
    // the test above can pass alone and overflow after many others. Without a call for every level there is nothing
    // that could add up, and that does not depend on what has run before.
    [Theory]
    [InlineData("computed")]
    [InlineData("sparse")]
    [InlineData("pseudo-element")]
    public void The_Ancestors_Of_An_Element_Are_Styled_Without_A_Call_For_Every_Level(string style)
    {
        const int Levels = 400;
        var few = MostFrames(depth: 10);
        var many = MostFrames(depth: 10 + Levels);

        // What is inlined can change in between, which makes a difference of some frames.
        Assert.InRange(many - few, -Levels / 4, Levels / 4);

        // The most calls that were open at once when the engine asked for an inline style.
        int MostFrames(int depth)
        {
            var (_, _, body) = NewDocument();
            var innermost = body;
            for (var level = 0; level < depth; level++)
            {
                var child = body.OwnerDocument.CreateElement("div");
                innermost.AppendChild(child);
                innermost = child;
            }

            var engine = EngineWith("body { color: red; }");
            var frames = 0;
            engine.SetInlineStyleSource(_ =>
            {
                frames = Math.Max(frames, new System.Diagnostics.StackTrace().FrameCount);
                return null;
            });

            Assert.Equal("red", style switch
            {
                "computed" => engine.GetComputedStyle(innermost).GetPropertyValue("color"),
                "sparse" => engine.GetSparseComputedStyle(innermost, sparseInheritance: true)["color"],
                _ => engine.GetComputedStyle(innermost, pseudoElement: "::before").GetPropertyValue("color"),
            });
            return frames;
        }
    }

    // ---- GetSparseComputedStyle: computed pipeline without initial-value backfill ----

    [Fact]
    public void GetSparseComputedStyle_Omits_Undeclared_NonInherited_Property()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        // No UA sheet is loaded by EngineWith, so `display` has no author or UA rule.
        var engine = EngineWith("div { color: red; }");
        var sparse = engine.GetSparseComputedStyle(div);

        // The declared property is present; the undeclared, non-inherited ones stay
        // ABSENT (read back as null) rather than resolving to their initial value —
        // the null-for-undeclared contract the anchor/layout consumers depend on.
        Assert.Equal("red", sparse["color"]);
        Assert.False(sparse.ContainsKey("display"));
        Assert.False(sparse.ContainsKey("position"));

        // The one documented exception: ApplyLogicalSizeAliases always materialises the
        // physical/logical size pair (to "auto" when undeclared), exactly as the bridge's
        // GetComputedProps does — so the sparse contract deliberately carries width/height
        // even when undeclared. Parity with the bridge, not a leak of the initial backfill.
        Assert.Equal("auto", sparse["width"]);

        // GetComputedStyle (full initials) would instead report the initial values,
        // which is exactly why those consumers cannot use it directly.
        var full = engine.GetComputedStyle(div);
        Assert.Equal("inline", full.GetPropertyValue("display"));
    }

    [Fact]
    public void GetSparseComputedStyle_Backfills_Inherited_Property_From_Parent()
    {
        var (_, _, body) = NewDocument();
        var parent = body.OwnerDocument.CreateElement("div");
        parent.ClassName = "p";
        var child = body.OwnerDocument.CreateElement("span");
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith(".p { color: purple; }");

        // `color` is inherited: the sparse projection backfills it onto the child even
        // though the child declares nothing. This is the difference from
        // GetCascadedStyle, which is stylesheet-declared-only (no inheritance backfill).
        Assert.Equal("purple", engine.GetSparseComputedStyle(child)["color"]);
        Assert.False(engine.GetCascadedStyle(child).ContainsKey("color"));

        // Still no initial backfill: an undeclared non-inherited property is absent.
        Assert.False(engine.GetSparseComputedStyle(child).ContainsKey("display"));
    }

    [Fact]
    public void GetSparseComputedStyle_Expands_Shorthands_Without_Initial_Longhands()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { margin: 10px 20px; }");
        var sparse = engine.GetSparseComputedStyle(div);

        // The declared shorthand expands to longhands...
        Assert.Equal("10px", sparse["margin-top"]);
        Assert.Equal("20px", sparse["margin-right"]);
        Assert.Equal("10px", sparse["margin-bottom"]);
        Assert.Equal("20px", sparse["margin-left"]);

        // ...but an unrelated, undeclared longhand is NOT backfilled to its initial.
        Assert.False(sparse.ContainsKey("padding-top"));
        Assert.Equal("0px", engine.GetComputedStyle(div).GetPropertyValue("padding-top"));
    }

    [Fact]
    public void GetSparseComputedStyle_Is_A_Subset_Of_GetComputedStyle_Agreeing_On_Shared_Keys()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("div { color: red; margin: 5px; }");
        var sparse = engine.GetSparseComputedStyle(div);
        var full = engine.GetComputedStyle(div);

        // For a plain (non-form-control, no-logical-property) element the sparse map is
        // exactly the full computed map minus the initial-value backfill: every sparse
        // key is present in full with an equal value, and full carries strictly more
        // keys (the undeclared-initials the sparse view deliberately omits).
        foreach (var kv in sparse)
            Assert.Equal(kv.Value, full.GetPropertyValue(kv.Key));

        Assert.False(sparse.ContainsKey("display"));
        Assert.Equal("inline", full.GetPropertyValue("display"));
    }

    [Fact]
    public void GetSparseComputedStyle_Returns_Empty_For_Null_Element()
    {
        var engine = EngineWith("div { color: red; }");
        Assert.Empty(engine.GetSparseComputedStyle(null!));
    }

    [Fact]
    public void GetSparseComputedStyle_SparseInheritance_Omits_Nowhere_Declared_Inherited_Property()
    {
        var (_, _, body) = NewDocument();
        var parent = body.OwnerDocument.CreateElement("div");
        var child = body.OwnerDocument.CreateElement("span");
        body.AppendChild(parent);
        parent.AppendChild(child);

        // Only `color` is declared (on the parent); `visibility` is inherited but declared
        // nowhere on the ancestor chain.
        var engine = EngineWith("div { color: purple; }");

        var full = engine.GetSparseComputedStyle(child);                          // default: full inheritance
        var sparse = engine.GetSparseComputedStyle(child, sparseInheritance: true);

        // An inherited property DECLARED on an ancestor propagates in both modes.
        Assert.Equal("purple", full["color"]);
        Assert.Equal("purple", sparse["color"]);

        // A nowhere-declared inherited property materialises under FULL inheritance (from the
        // parent's full computed style, which carries root initials) but stays ABSENT under
        // SPARSE inheritance — the class-2 distinction the bridge's GetComputedProps relies on.
        Assert.True(full.ContainsKey("visibility"));
        Assert.False(sparse.ContainsKey("visibility"));

        // Sparse inheritance still omits the initial backfill for non-inherited props.
        Assert.False(sparse.ContainsKey("display"));
    }

    [Fact]
    public void GetSparseComputedStyle_SparseInheritance_Propagates_Declared_Value_Down_Ancestor_Chain()
    {
        var (_, _, body) = NewDocument();
        var grandparent = body.OwnerDocument.CreateElement("div");
        grandparent.ClassName = "gp";
        var parent = body.OwnerDocument.CreateElement("div");
        var child = body.OwnerDocument.CreateElement("span");
        body.AppendChild(grandparent);
        grandparent.AppendChild(parent);
        parent.AppendChild(child);

        var engine = EngineWith(".gp { color: teal; }");

        // `color` declared on the grandparent propagates two levels down under sparse
        // inheritance (exercising the cached sparse recursion up the ancestor chain),
        // while a nowhere-declared inherited property stays absent.
        var sparse = engine.GetSparseComputedStyle(child, sparseInheritance: true);
        Assert.Equal("teal", sparse["color"]);
        Assert.False(sparse.ContainsKey("visibility"));
    }
}
