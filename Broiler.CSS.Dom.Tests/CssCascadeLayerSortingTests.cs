using System;
using System.Collections.Generic;
using Broiler.Dom;
using Xunit;

namespace Broiler.CSS.Dom.Tests;

public sealed class CssCascadeLayerSortingTests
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

    private static CssStyleEngine EngineWith(string css)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css), CssOrigin.Author);
        return engine;
    }

    // ---- 1. Normal Author Cascade ------------------------------------------

    [Fact]
    public void Normal_Author_Unlayered_Beats_Layered_Regardless_Of_Specificity()
    {
        // CSS Cascade 5 §4.1: Normal unlayered declarations override declarations in layers.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "target";
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                #target { color: red; }
            }
            div {
                color: green;
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Normal_Author_Later_Layer_Beats_Earlier_Layer_Regardless_Of_Specificity()
    {
        // Later layer beats earlier layer, overriding selector specificity.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "target";
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer a, b;
            @layer a {
                #target { color: red; }
            }
            @layer b {
                div { color: green; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Pre_Declaration_Establishes_Layer_Order_For_Normal_Cascade()
    {
        // Even if block for 'b' appears before 'a', statement @layer b, a makes 'a' win.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "target";
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer b, a;
            @layer a {
                div { color: green; }
            }
            @layer b {
                #target { color: red; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    // ---- 2. Important Author Cascade ---------------------------------------

    [Fact]
    public void Important_Author_Layered_Beats_Unlayered()
    {
        // CSS Cascade 5 §4.1: For !important declarations, layered rules override unlayered rules.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "target";
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { color: green !important; }
            }
            #target {
                color: red !important;
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Important_Author_Earlier_Layer_Beats_Later_Layer()
    {
        // CSS Cascade 5 §4.1: For !important declarations, earlier layers override later layers.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "target";
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer a, b;
            @layer a {
                div { color: green !important; }
            }
            @layer b {
                #target { color: red !important; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    // ---- 3. Intra-Layer Specificity & Order --------------------------------

    [Fact]
    public void Within_Same_Layer_Higher_Specificity_Wins()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "target";
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { color: red; }
                #target { color: green; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Within_Same_Layer_Source_Order_Breaks_Tie()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.ClassName = "c1 c2";
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                .c1 { color: red; }
                .c2 { color: green; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    // ---- 4. Nested & Anonymous Layers --------------------------------------

    [Fact]
    public void Nested_Layers_Follow_Hierarchical_Order()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer framework {
                @layer base { div { color: red; } }
                @layer theme { div { color: green; } }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Anonymous_Layers_Participate_In_Declaration_Order()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer {
                div { color: red; }
            }
            @layer {
                div { color: green; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    // ---- 5. revert-layer Rollback -------------------------------------------

    [Fact]
    public void Revert_Layer_In_Later_Layer_Rolls_Back_To_Earlier_Layer()
    {
        // CSS Cascade 5 §4.3: revert-layer rolls back to previous cascade layer.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { color: red; }
            }
            @layer theme {
                div { color: green; }
            }
            @layer overrides {
                div { color: revert-layer; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Revert_Layer_Chained_Rolls_Back_Multiple_Layers()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { color: red; }
            }
            @layer theme {
                div { color: revert-layer; }
            }
            @layer overrides {
                div { color: revert-layer; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("red", cascaded["color"]);
    }

    [Fact]
    public void Revert_Layer_In_Unlayered_Rolls_Back_To_Highest_Layer()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { color: red; }
            }
            @layer theme {
                div { color: green; }
            }
            div {
                color: revert-layer;
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Revert_Layer_Does_Not_Roll_Back_Within_Same_Layer()
    {
        // revert-layer rolls back to the PREVIOUS cascade layer, not to another
        // declaration in the same layer.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "special";
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { color: green; }
            }
            @layer theme {
                div { color: red; }
                #special { color: revert-layer; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Revert_Layer_In_First_Layer_Rolls_Back_To_UserAgent_Origin()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = new CssStyleEngine();
        // UA sheet specifies display: block
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("div { display: block; }"), CssOrigin.UserAgent);
        // Author sheet in layer rolls back display
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("""
            @layer base {
                div { display: revert-layer; }
            }
            """), CssOrigin.Author);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("block", cascaded["display"]);
    }

    [Fact]
    public void Revert_Layer_Resolves_As_Unset_When_No_Prior_Declaration_Exists()
    {
        var (_, _, body) = NewDocument();
        body.SetAttribute("style", "color: rgb(10, 20, 30);");
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { color: revert-layer; }
            }
            """);

        // Inherited property 'color' with no prior declaration behaves as unset -> inherits from parent.
        var computed = engine.GetComputedStyle(div);
        Assert.Equal("rgb(10, 20, 30)", computed.GetPropertyValue("color"));
    }

    // ---- 6. Inline Style Interactions --------------------------------------

    [Fact]
    public void Inline_Style_Beats_All_Author_Layers()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "target";
        div.SetAttribute("style", "color: purple;");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer theme {
                #target { color: green; }
            }
            #target {
                color: red;
            }
            """);

        var cascaded = engine.GetCascadedStyle(div, includeInlineStyle: true);
        Assert.Equal("purple", cascaded["color"]);
    }

    [Fact]
    public void Inline_Important_Beats_Layered_Important()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "target";
        div.SetAttribute("style", "color: purple !important;");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer theme {
                #target { color: green !important; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div, includeInlineStyle: true);
        Assert.Equal("purple", cascaded["color"]);
    }

    [Fact]
    public void Inline_Revert_Layer_Rolls_Back_To_Author_Stylesheet()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.SetAttribute("style", "color: revert-layer;");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { color: red; }
            }
            @layer theme {
                div { color: green; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div, includeInlineStyle: true);
        Assert.Equal("green", cascaded["color"]);
    }

    // ---- 7. Important revert-layer Rollback ---------------------------------

    [Fact]
    public void Important_Revert_Layer_Rolls_Back_To_Later_Important_Layer()
    {
        // In !important, layer 'a' has higher priority than layer 'b'.
        // If 'a' declares revert-layer !important, it rolls back to 'b'.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer a, b;
            @layer a {
                div { color: revert-layer !important; }
            }
            @layer b {
                div { color: green !important; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("green", cascaded["color"]);
    }

    [Fact]
    public void Important_Revert_Layer_Rolls_Back_To_Unlayered_Important()
    {
        // Layered !important beats unlayered !important.
        // Rolling back from layered !important reaches unlayered !important.
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer a {
                div { color: revert-layer !important; }
            }
            div {
                color: blue !important;
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("blue", cascaded["color"]);
    }

    [Fact]
    public void Important_Revert_Layer_Rolls_Back_To_Normal_Author_When_No_Other_Important()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer a {
                div { color: revert-layer !important; }
            }
            div {
                color: blue;
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("blue", cascaded["color"]);
    }

    // ---- 8. Shorthand revert-layer -----------------------------------------

    [Fact]
    public void Shorthand_Revert_Layer_Rolls_Back_All_Longhands()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { margin: 10px 20px; }
            }
            @layer overrides {
                div { margin: revert-layer; }
            }
            """);

        var cascaded = engine.GetCascadedStyle(div);
        Assert.Equal("10px", cascaded["margin-top"]);
        Assert.Equal("20px", cascaded["margin-right"]);
        Assert.Equal("10px", cascaded["margin-bottom"]);
        Assert.Equal("20px", cascaded["margin-left"]);
    }

    // ---- 9. Parity: RuleIndex vs LinearScan --------------------------------

    [Fact]
    public void Parity_RuleIndex_Vs_LinearScan_Produces_Identical_Cascaded_Styles()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "main";
        div.ClassName = "card featured";
        div.SetAttribute("style", "padding: 5px;");
        body.AppendChild(div);

        var css = """
            @layer reset, base, components, overrides;

            @layer reset {
                * { margin: 0; padding: 0; box-sizing: border-box; }
            }

            @layer base {
                div { color: black; background-color: white; font-size: 14px; }
                #main { color: navy; }
            }

            @layer components {
                .card { padding: 16px; border: 1px solid gray; }
                .featured { border-color: gold; }
            }

            @layer overrides {
                .featured { color: revert-layer; }
                #main { background-color: lightyellow; }
            }

            /* Unlayered normal author styles */
            div.card { font-weight: bold; }
            """;

        var indexedEngine = new CssStyleEngine { UseRuleIndex = true };
        indexedEngine.AddStyleSheet(new CssParser().ParseStyleSheet(css), CssOrigin.Author);

        var linearEngine = new CssStyleEngine { UseRuleIndex = false };
        linearEngine.AddStyleSheet(new CssParser().ParseStyleSheet(css), CssOrigin.Author);

        var indexedStyle = indexedEngine.GetCascadedStyle(div, includeInlineStyle: true);
        var linearStyle = linearEngine.GetCascadedStyle(div, includeInlineStyle: true);

        Assert.Equal(linearStyle.Count, indexedStyle.Count);
        foreach (var (prop, val) in linearStyle)
        {
            Assert.True(indexedStyle.TryGetValue(prop, out var indexedVal), $"Property '{prop}' missing in indexed cascade");
            Assert.Equal(val, indexedVal);
        }
    }

    // ---- 10. Answers of Chromium 159 ---------------------------------------

    // A layer's own rules sort after those of its sublayers, also when it has no name.
    [Theory]
    [InlineData("@layer { @layer b { #i { order: 4 } } #i { order: 5 } }", "5")]
    [InlineData("@layer { @layer { #i { order: 4 } } #i { order: 5 } }", "5")]
    [InlineData("@layer z { @layer b { #i { order: 4 } } #i { order: 5 } }", "5")]
    [InlineData("@layer z { @layer { @layer b { #i { order: 3 } } #i { order: 4 } } #i { order: 5 } }", "5")]
    [InlineData("@layer { @layer b { #i { order: 4 !important } } #i { order: 5 !important } }", "4")]
    // The names in it are its own.
    [InlineData("@layer { @layer x, y; } @layer y { #i { order: 1 } } @layer x { #i { order: 2 } }", "2")]
    // A name with an escape is one that has to be found, too.
    [InlineData(@"@layer \62 ase { @layer b { #i { order: 4 } } #i { order: 5 } }", "5")]
    public void Rules_Of_A_Layer_Beat_Those_Of_Its_Sublayers(string css, string expected) =>
        AssertOrder(expected, css);

    [Fact]
    public void Rules_Of_A_Sheet_Imported_Into_An_Anonymous_Layer_Beat_Those_Of_Its_Layers() =>
        AssertOrder("5", "@import url(x.css) layer;",
            new SingleSheetLoader("@layer b { #i { order: 4 } } #i { order: 5 }"));

    // A layer has its place from the first rule that names it, of those that apply.
    [Theory]
    [InlineData("@media not all { @layer b { #i { order: 1 } } }", "3")]
    [InlineData("@media all { @layer b { #i { order: 1 } } }", "2")]
    [InlineData("@media not all { @layer b; }", "3")]
    [InlineData("@media all { @media not all { @layer b; } }", "3")]
    [InlineData("@supports (unknown: 1) { @layer b { #i { order: 1 } } }", "3")]
    [InlineData("@supports (color: red) { @layer b { #i { order: 1 } } }", "2")]
    [InlineData("#i { @media not all { @layer b { order: 1 } } }", "3")]
    [InlineData("#i { @media all { @layer b { order: 1 } } }", "2")]
    [InlineData("@container (min-width: 99999px) { @layer b { #i { order: 1 } } }", "2")]
    [InlineData("@import url(x.css) layer(b) not all;", "3")]
    [InlineData("@import url(x.css) layer(b) all;", "2")]
    [InlineData("@import url(x.css) layer(b) supports(unknown: 1);", "3")]
    [InlineData("@import url(x.css) layer(b) supports(color: red);", "2")]
    [InlineData("@import url(x.css) layer(b) supports(color: red) not all;", "3")]
    public void Layers_Have_Their_Place_From_What_Applies(string first, string expected)
    {
        var css = first + " @layer a { #i { order: 2 } } @layer b { #i { order: 3 } }";

        // An import with its sheet, with one that cannot be had, and as the engine finds it without a loader.
        AssertOrder(expected, css, new SingleSheetLoader("#i { order: 1 }"));
        AssertOrder(expected, css, new SingleSheetLoader(null));
        AssertOrder(expected, css);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Layer_Order_Follows_The_Viewport(bool useRuleIndex)
    {
        var (engine, element) = Style("""
            @media (min-width: 1000px) { @layer b; }
            @layer a { #i { order: 2 } }
            @layer b { #i { order: 3 } }
            """, useRuleIndex);

        engine.UpdateEnvironment(new CssEnvironment(800, 600));
        Assert.Equal("3", engine.GetCascadedStyle(element)["order"]);

        engine.UpdateEnvironment(new CssEnvironment(1200, 600));
        Assert.Equal("2", engine.GetCascadedStyle(element)["order"]);
    }

    /// <summary>Asserts the <c>order</c> of <c>#i</c>, by the rule index and by the linear scan.</summary>
    private static void AssertOrder(string expected, string css, ICssStyleSheetLoader? loader = null)
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            var (engine, element) = Style(css, useRuleIndex, loader);
            Assert.Equal(expected, engine.GetCascadedStyle(element)["order"]);
        }
    }

    private static (CssStyleEngine Engine, DomElement Element) Style(
        string css, bool useRuleIndex, ICssStyleSheetLoader? loader = null)
    {
        var (document, _, body) = NewDocument();
        var element = document.CreateElement("div");
        element.Id = "i";
        body.AppendChild(element);

        var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
        var sheet = new CssParser().ParseStyleSheet(css);
        if (loader is null)
            engine.AddStyleSheet(sheet);
        else
            engine.AddStyleSheet(sheet, loader);
        return (engine, element);
    }

    private sealed class SingleSheetLoader(string? css) : ICssStyleSheetLoader
    {
        public string? LoadStyleSheet(string href, string? referrerUrl = null) => css;
    }
}
