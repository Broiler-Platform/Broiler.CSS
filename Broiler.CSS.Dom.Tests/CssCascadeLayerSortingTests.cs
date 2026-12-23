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

    /// <summary>Asserts that a link is green, through the rule index and through the linear scan.</summary>
    private static void AssertLinkIsGreen(string css)
    {
        var (_, _, body) = NewDocument();
        var link = body.OwnerDocument.CreateElement("a");
        body.AppendChild(link);

        foreach (var useRuleIndex in new[] { true, false })
        {
            var engine = EngineWith(css);
            engine.UseRuleIndex = useRuleIndex;

            var color = engine.GetCascadedStyle(link).GetValueOrDefault("color");
            Assert.True(color == "green", $"With UseRuleIndex = {useRuleIndex} it is {color ?? "unset"}: {css}");
        }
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

    // Checked against Chromium 159, like the blocks with an invalid name below.
    [Theory]
    [InlineData("@layer { a { color: green } @layer l { a { color: red } } }")]
    [InlineData("@layer { @layer l { a { color: red } } a { color: green } }")]
    [InlineData("@layer { a { color: green } @layer { a { color: red } } }")]
    [InlineData("@layer m { @layer { a { color: green } @layer l { a { color: red } } } }")]
    [InlineData("@layer m { a { color: green } @layer l { a { color: red } } }")]
    // !important turns the order around.
    [InlineData("@layer { a { color: red !important } @layer l { a { color: green !important } } }")]
    // The l in an unnamed layer is neither the one in the next unnamed layer nor the one at the top level.
    [InlineData("@layer { @layer l { body a { color: red } } } @layer { @layer l { a { color: green } } }")]
    [InlineData("@layer { @layer l { } } @layer x { a { color: red } } @layer l { a { color: green } }")]
    [InlineData("@layer { @layer l; } @layer x { a { color: red } } @layer l { a { color: green } }")]
    public void Layers_Inside_An_Anonymous_Layer_Are_Its_Sublayers(string css) => AssertLinkIsGreen(css);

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
    //
    // An important revert-layer takes back the normal declarations of its layer as well, and everything
    // between the two, so it goes on where a normal one does: below the layer. The outcomes in this section
    // are Chromium's.

    [Fact]
    public void Important_Revert_Layer_Skips_Later_Important_Layer()
    {
        // In !important, layer 'a' has higher priority than layer 'b'. But 'b' is the higher layer, and
        // nothing is below 'a', so color is inherited.
        var (_, _, body) = NewDocument();
        body.SetAttribute("style", "color: rgb(10, 20, 30);");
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
        Assert.Equal("rgb(10, 20, 30)", cascaded["color"]);
    }

    [Fact]
    public void Important_Revert_Layer_Skips_Unlayered_Important()
    {
        // Layered !important beats unlayered !important, but what is unlayered is above every layer.
        var (_, _, body) = NewDocument();
        body.SetAttribute("style", "color: rgb(10, 20, 30);");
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
        Assert.Equal("rgb(10, 20, 30)", cascaded["color"]);
    }

    [Fact]
    public void Important_Revert_Layer_Skips_Unlayered_Normal()
    {
        var (_, _, body) = NewDocument();
        body.SetAttribute("style", "color: rgb(10, 20, 30);");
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
        Assert.Equal("rgb(10, 20, 30)", cascaded["color"]);
    }

    /// <summary>
    /// The computed <c>order</c> of an element with the id "i" and this style attribute, which has to be the
    /// same with the rule index and without. The engine has no initial value for it: 0 is one that is not set.
    /// </summary>
    private static string OrderOf(string author, string inline = "", string user = "", string userAgent = "")
    {
        var (_, _, body) = NewDocument();
        var element = body.OwnerDocument.CreateElement("div");
        element.Id = "i";
        element.SetAttribute("style", inline);
        body.AppendChild(element);

        string With(bool useRuleIndex)
        {
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(userAgent), CssOrigin.UserAgent);
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(user), CssOrigin.User);
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(author), CssOrigin.Author);
            return engine.GetComputedStyle(element).GetPropertyValue("order") is { Length: > 0 } order ? order : "0";
        }

        var indexed = With(useRuleIndex: true);
        Assert.Equal(With(useRuleIndex: false), indexed);
        return indexed;
    }

    [Theory]
    [InlineData("@layer z { #i { order: 1 } } @layer a { #i { order: revert-layer !important } } #i { order: 2 }", "1")]
    [InlineData("#i { order: 1 } #i { order: revert-layer !important }", "0")]
    [InlineData("@layer a, b; @layer a { #i { order: revert-layer !important } } @layer b { #i { order: 2 !important } }", "0")]
    [InlineData("@layer a { #i { order: revert-layer !important } } #i { order: 2 !important }", "0")]
    [InlineData("@layer z { #i { order: 1 } } @layer a { #i { order: 3 } #i { order: revert-layer !important } } @layer b { #i { order: 4 } #i { order: 5 !important } }", "1")]
    // What a layer below declares may be the keyword again.
    [InlineData("@layer y { #i { order: 1 } } @layer z { #i { order: revert-layer } } #i { order: 2 } #i { order: revert-layer !important }", "1")]
    // The layers in a layer are below its own rules.
    [InlineData("@layer a { @layer x { #i { order: 1 } } #i { order: 3 } #i { order: revert-layer !important } } #i { order: 2 }", "1")]
    [InlineData("@layer a { @layer x { #i { order: revert-layer !important } } #i { order: 3 } }", "0")]
    // It is no different for a custom property.
    [InlineData("@layer z { #i { --c: 1 } } #i { --c: 2; order: var(--c) } #i { --c: revert-layer !important }", "1")]
    public void Important_Revert_Layer_Goes_On_Below_The_Normal_Declarations_Of_Its_Layer(string css, string expected) =>
        Assert.Equal(expected, OrderOf(css));

    // The style attribute is above the sheets for important declarations as well. What they declare important
    // is between the two levels of the attribute, but it is in a lower layer, and so not skipped.
    [Theory]
    [InlineData("#i { order: 1 } #i { order: 2 !important }", "2")]
    [InlineData("@layer a { #i { order: 3 !important } } #i { order: 2 !important }", "3")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: 1 }", "1")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: 1 } #i { order: revert-layer !important }", "3")]
    [InlineData("", "0")]
    public void Important_Revert_Layer_In_The_Style_Attribute_Rolls_Back_To_The_Sheets(string css, string expected)
    {
        Assert.Equal(expected, OrderOf(css, "order: revert-layer !important"));
        Assert.Equal(expected, OrderOf(css, "order: 5; order: revert-layer !important"));
    }

    // A normal declaration in the style attribute is one of those that a sheet's keyword skips.
    [Theory]
    [InlineData("#i { order: 1 } #i { order: revert-layer !important }", "0")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: 1 } #i { order: revert-layer !important }", "3")]
    [InlineData("@layer z { #i { order: 3 } } @layer a { #i { order: revert-layer !important } } #i { order: 1 }", "3")]
    public void Important_Revert_Layer_In_A_Sheet_Skips_The_Style_Attribute(string css, string expected) =>
        Assert.Equal(expected, OrderOf(css, "order: 5"));

    // Important declarations of the user, and of the user agent, beat the author's. Their keyword skips all
    // that the author declares, important or not, and in the style attribute too.
    [Theory]
    [InlineData("#i { order: 1 }", "#i { order: 2 } #i { order: revert-layer !important }", "1")]
    [InlineData("#i { order: 1 }", "@layer a { #i { order: 3 } } #i { order: 2 } #i { order: revert-layer !important }", "3")]
    [InlineData("#i { order: 1 }", "@layer a { #i { order: revert-layer !important } } #i { order: 2 !important }", "1")]
    [InlineData("", "#i { order: 2 } #i { order: revert-layer !important }", "0")]
    [InlineData("#i { order: 1 } #i { order: revert-layer !important }", "#i { order: 2 } #i { order: 3 !important }", "0")]
    public void Important_Revert_Layer_Of_The_User_Or_The_User_Agent_Skips_The_Author(string userAgent, string user, string expected) =>
        Assert.Equal(expected, OrderOf("#i { order: 6 } #i { order: 7 !important }", "order: 8 !important", user, userAgent));

    // The author's goes on with the normal declarations of the user, and then the user agent's.
    [Theory]
    [InlineData("#i { order: 1 }", "#i { order: 2 }", "2")]
    [InlineData("#i { order: 1 }", "@layer a { #i { order: 2 } }", "2")]
    [InlineData("#i { order: 1 }", "#i { order: revert-layer }", "1")]
    [InlineData("#i { order: 1 }", "", "1")]
    public void Important_Revert_Layer_Of_The_Author_Rolls_Back_To_The_Origins_Below(string userAgent, string user, string expected)
    {
        Assert.Equal(expected, OrderOf("#i { order: 6 } #i { order: revert-layer !important }", "order: 8", user, userAgent));
        Assert.Equal(expected, OrderOf("", "order: revert-layer !important", user, userAgent));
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

    [Fact]
    public void Important_Shorthand_Revert_Layer_Skips_Longhands_Of_Its_Layer_And_Above()
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var engine = EngineWith("""
            @layer base {
                div { margin: 10px 20px; }
            }
            @layer overrides {
                div { margin-top: 1px; margin: revert-layer !important; }
            }
            div {
                margin-left: 2px;
                margin-bottom: 3px !important;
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

    // ---- 10. Layer Names ---------------------------------------------------

    /// <summary>
    /// CSS compares the names of layers without their escapes and with case. The expected values are those of
    /// Chromium 159.
    /// </summary>
    [Theory]
    // `\62 ase` is `base`, wherever it is written.
    [InlineData(@"@layer base, z; @layer z { #i { order: 2 } } @layer \62 ase { #i { order: 1 } }", "2")]
    [InlineData(@"@layer \62 ase, z; @layer z { #i { order: 2 } } @layer base { @layer x { #i { order: 1 } } }", "2")]
    [InlineData(@"@layer p.base, z; @layer z { #i { order: 2 } } @layer p { @layer \62 ase { #i { order: 1 } } }", "2")]
    [InlineData(@"@import url(""data:text/css,"") layer(\62 ase); @layer z { #i { order: 2 } } @layer base { #i { order: 1 } }", "2")]
    // `A` is not `a`, not as an escape either.
    [InlineData("@layer a { #i { order: 1 } } @layer z { #i { order: 2 } } @layer A { #i { order: 3 } }", "3")]
    [InlineData("@layer a, z, A; @layer a { #i { order: 1 } } @layer z { #i { order: 2 } }", "2")]
    [InlineData("@layer P.a, z, p.a; @layer z { #i { order: 2 } } @layer p.a { #i { order: 1 } }", "1")]
    [InlineData(@"@layer a, z; @layer z { #i { order: 2 } } @layer \41  { #i { order: 1 } }", "1")]
    // `a\.b` is not the `b` in `a`, and what is in it is not in that.
    [InlineData(@"@layer a\.b { #i { order: 1 } } @layer z { #i { order: 2 } } @layer a { @layer b { #i { order: 3 } } }", "3")]
    [InlineData(@"@layer a.b, z, a\.b; @layer z { #i { order: 2 } } @layer a\.b { #i { order: 1 } }", "1")]
    [InlineData(@"@layer a\.b, z, a.b; @layer z { #i { order: 2 } } @layer a\2e b { #i { order: 1 } }", "2")]
    [InlineData(@"@layer a\.b, z, a.b; @layer z { #i { order: 2 } } @layer a\.b { @layer c { #i { order: 1 } } }", "2")]
    [InlineData(@"@layer a.b, z, a\.b; @layer z { #i { order: 2 } } @layer a\.b { @layer c { #i { order: 1 } } }", "1")]
    // An identifier may need its escape, and a backslash in it is not one more escape.
    [InlineData(@"@layer \31 st, z; @layer z { #i { order: 2 } } @layer \31 st { @layer x { #i { order: 1 } } }", "2")]
    [InlineData(@"@layer a\\62, z, ab; @layer z { #i { order: 2 } } @layer a\\62  { @layer x { #i { order: 1 } } }", "2")]
    // An escaped space at the end belongs to the name: `a\ ` is `a\20 `, and not `a`.
    [InlineData(@"@layer a\ { } #i { order: 1 }", "1")]
    [InlineData(@"@layer a\ { #i { order: 1 } }", "1")]
    [InlineData(@"@layer a\20 , z; @layer z { #i { order: 2 } } @layer a\ { #i { order: 1 } }", "2")]
    [InlineData(@"@layer a, z; @layer z { #i { order: 2 } } @layer a\ { #i { order: 1 } }", "1")]
    // `default` is a name like any other, unlike for a container.
    [InlineData("@layer default { #i { order: 1 } }", "1")]
    [InlineData("@layer z, default; @layer default { #i { order: 1 } } @layer z { #i { order: 2 } }", "1")]
    [InlineData(@"@layer z, d\65 fault.x; @layer default { @layer x { #i { order: 1 } } } @layer z { #i { order: 2 } }", "1")]
    [InlineData("@layer default, z, DEFAULT; @layer z { #i { order: 2 } } @layer DEFAULT { #i { order: 1 } }", "1")]
    [InlineData(@"@import url(""data:text/css,"") layer(default); @layer z { #i { order: 2 } } @layer default { #i { order: 1 } }", "2")]
    // And so is a CSS-wide keyword.
    [InlineData(@"@layer z, \69nitial.x; @layer initial { @layer x { #i { order: 1 } } } @layer z { #i { order: 2 } }", "1")]
    [InlineData("@layer initial, z, INITIAL; @layer z { #i { order: 2 } } @layer INITIAL { #i { order: 1 } }", "1")]
    // `\$anon_1` is a name, and not the anonymous layer that the registry calls `$anon_1`.
    [InlineData(@"@layer { #i { order: 1 } } @layer z { #i { order: 2 } } @layer \$anon_1 { #i { order: 3 } }", "3")]
    [InlineData(@"@layer \$anon_1, z; @layer z { #i { order: 2 } } @layer { #i { order: 3 } } @layer \$anon_1 { #i { order: 1 } }", "3")]
    [InlineData(@"@layer { #i { order: 1 } } @layer z { #i { order: 2 } } @layer \$anon_1 { @layer x { #i { order: 3 } } }", "3")]
    // What is in an anonymous layer stays in it.
    [InlineData("@layer x, z; @layer { @layer x { #i { order: 3 } } } @layer z { #i { order: 2 } }", "3")]
    [InlineData("@layer { @layer x { #i { order: 1 } } #i { order: 2 } }", "2")]
    public void Layer_Names_Are_Compared_Without_Escapes_And_With_Case(string css, string expected)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "i";
        body.AppendChild(div);

        string OrderOf(bool useRuleIndex)
        {
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(css), CssOrigin.Author);
            return engine.GetCascadedStyle(div)["order"];
        }

        Assert.Equal(expected, OrderOf(useRuleIndex: true));
        Assert.Equal(expected, OrderOf(useRuleIndex: false));
    }

    /// <summary>
    /// <c>default</c> and the CSS-wide keywords are names of layers like any other, as in Chromium 159. CSS
    /// Cascade 5 reserves the CSS-wide keywords, and says that a rule with one for a name is invalid.
    /// </summary>
    [Theory]
    [InlineData("default")]
    [InlineData("initial")]
    [InlineData("inherit")]
    [InlineData("unset")]
    [InlineData("revert")]
    [InlineData("revert-layer")]
    [InlineData("a.initial")]
    [InlineData("REVERT.a")]
    [InlineData(@"\69nitial")]
    public void Keyword_Is_The_Name_Of_A_Layer_Like_Any_Other(string name)
    {
        const string Rule = "#i { order: 1 }";
        const string Z = "@layer z { #i { order: 2 } }";

        // A block applies, and a statement gives the layer its place before z or after it.
        AssertOrder("1", $$"""@layer {{name}} { {{Rule}} }""");
        AssertOrder("2", $$"""@layer {{name}}, z; {{Z}} @layer {{name}} { {{Rule}} }""");
        AssertOrder("1", $$"""@layer z, {{name}}; @layer {{name}} { {{Rule}} } {{Z}}""");

        // The sheet of an import applies, and is in the layer.
        var loader = new SingleSheetLoader(Rule);
        AssertOrder("1", $"@import url(x.css) layer({name});", loader);
        AssertOrder("2", $"@import url(x.css) layer({name}); {Z}", loader);
        AssertOrder("1", $"@layer z, {name}; @import url(x.css) layer({name}); {Z}", loader);
    }

    // ---- 11. Blocks With An Invalid Name -----------------------------------

    [Theory]
    [InlineData("1x")]
    [InlineData("a, b")]
    [InlineData("\"x\"")]
    [InlineData("a..b")]
    [InlineData(",")]
    // A backslash in front of a line break is no escape.
    [InlineData("a\\\n")]
    public void Block_With_An_Invalid_Name_Does_Not_Apply(string name)
    {
        const string Red = "a { color: red !important }";

        AssertLinkIsGreen($$"""a { color: green } @layer {{name}} { {{Red}} }""");
        AssertLinkIsGreen($$"""@layer {{name}} { {{Red}} } a { color: green }""");

        // Nor do the groups and the layers in it.
        AssertLinkIsGreen($$"""a { color: green } @layer {{name}} { @media all { {{Red}} } }""");
        AssertLinkIsGreen($$"""a { color: green } @layer {{name}} { @layer l { {{Red}} } @layer { {{Red}} } }""");

        // It is no part of the group or the layer that it stands in.
        AssertLinkIsGreen($$"""a { color: green } @media all { @layer {{name}} { {{Red}} } }""");
        AssertLinkIsGreen($$"""@layer m { a { color: green } @layer {{name}} { {{Red}} } }""");
        AssertLinkIsGreen($$"""@layer { a { color: green } @layer {{name}} { {{Red}} } }""");
    }

    [Theory]
    [InlineData("@layer 1x { a { color: red } } @layer l { a { color: green } }")]
    // The layers in the block are not declared: b would come before c.
    [InlineData("@layer 1x { @layer b, c; } @layer c { a { color: red } } @layer b { a { color: green } }")]
    // A statement has no block to drop.
    [InlineData("@layer 1x; a { color: green }")]
    public void Invalid_Name_Leaves_The_Rest_Of_The_Sheet_Alone(string css) => AssertLinkIsGreen(css);

    // ---- 12. Conditional Groups and Imports, as in Chromium 159 ------------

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

    // ---- 13. Malformed Blocks ----------------------------------------------

    /// <summary>
    /// A block takes the name of one layer or none. With anything else it is dropped as a whole, as in
    /// Chromium 159: its rules do not apply, not even in the layer around it, and no layer is declared by it
    /// or in it. One such block made every style query throw, for every element.
    /// </summary>
    [Theory]
    [InlineData("@layer a, b { #i { order: 1 } }", null)]
    [InlineData("@layer 1bad { #i { order: 1 } }", null)]
    [InlineData("@layer b, a { #i { order: 1 } } @layer a { #i { order: 2 } } @layer b { #i { order: 3 } }", "3")]
    [InlineData("@layer a, b { @layer z, y; } @layer y { #i { order: 1 } } @layer z { #i { order: 2 } }", "2")]
    [InlineData("@layer p { #i { order: 1 } @layer a, b { #i { order: 2 } } }", "1")]
    [InlineData("@media all { #i { order: 1 } @layer a, b { #i { order: 2 } } }", "1")]
    [InlineData("#i { order: 1; @layer a, b { order: 2 } }", "1")]
    public void Malformed_Block_Is_Dropped_As_A_Whole(string css, string? order)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        div.Id = "i";
        body.AppendChild(div);

        Assert.Equal(order, Order(useRuleIndex: true));
        Assert.Equal(order, Order(useRuleIndex: false));

        string? Order(bool useRuleIndex)
        {
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(css), CssOrigin.Author);
            return engine.GetCascadedStyle(div).GetValueOrDefault("order");
        }
    }

    /// <summary>The parser drops such a block. The cascade skips one in a rule that was not parsed.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Malformed_Block_That_Was_Not_Parsed_Is_Skipped(bool useRuleIndex)
    {
        var (_, _, body) = NewDocument();
        var div = body.OwnerDocument.CreateElement("div");
        body.AppendChild(div);

        var rules = new CssParser().ParseStyleSheet("""
            div { order: 1 }
            @layer c { div { order: 2 } }
            @property --x { syntax: "*"; inherits: false; initial-value: 3 }
            """).Rules;
        var block = new CssAtRule("layer", "a, b", blockText: string.Empty, declarations: null, rules, default);
        var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
        engine.AddStyleSheet(new CssStyleSheet([block], []), CssOrigin.Author);

        Assert.Empty(engine.GetCascadedStyle(div));
        Assert.Equal(0, engine.GetLayerOrder().LayerCount);
        Assert.Equal("", engine.GetComputedStyle(div).GetPropertyValue("--x"));
    }

    // ---- 14. Statements, and the Order as in Chromium 159 ------------------

    [Theory]
    // A layer in an anonymous one is not at the top level.
    [InlineData("@layer { @layer x { #i { order: 1 } } #i { order: 2 } }", "2")]
    [InlineData("@layer { @layer x { #i { order: 1 } } } @layer y { #i { order: 2 } } @layer x { #i { order: 3 } }", "3")]
    // A name is the same with an escape and without, and another one in another case.
    [InlineData(@"@layer \61 { @layer x { #i { order: 1 } } #i { order: 2 } }", "2")]
    [InlineData(@"@layer \61 { #i { order: 1 } } @layer b { #i { order: 2 } } @layer a { #i { order: 3 } }", "2")]
    [InlineData("@layer a { #i { order: 1 } } @layer A { #i { order: 2 } } @layer a { #i { order: 3 } }", "2")]
    // A statement declares nothing in a group that does not apply, or with a malformed name in it.
    [InlineData("@media print { @layer b, a; } @layer a { #i { order: 1 } } @layer b { #i { order: 2 } }", "2")]
    [InlineData("@supports (nope: 1) { @layer b, a; } @layer a { #i { order: 1 } } @layer b { #i { order: 2 } }", "2")]
    [InlineData("@layer b, 1bad, a; @layer a { #i { order: 1 } } @layer b { #i { order: 2 } }", "2")]
    public void Layers_Have_The_Order_They_Have_In_Chromium(string css, string expected) =>
        AssertOrder(expected, css);

    /// <summary>
    /// A statement holds no rules, and so it is not valid in a style rule. It put b before a from there, and 1 won.
    /// In an <c>@scope</c> it is valid, wherever that is, and so is a block in a style rule.
    /// </summary>
    [Theory]
    [InlineData("a { @layer b, a; }", "2")]
    [InlineData("a { color: red; @layer b; @layer a }", "2")]
    [InlineData("a { & b { @layer b, a; } }", "2")]
    [InlineData("a { @media all { @layer b, a; } }", "2")]
    [InlineData("a { @container (width > 0px) { @supports (order: 1) { @layer b, a; } } }", "2")]
    [InlineData("a { @layer { @layer b, a; } }", "2")]
    [InlineData("@scope (.x) { a { @layer b, a; } }", "2")]
    [InlineData("a { @scope (.x) { a { @layer b, a; } } }", "2")]
    [InlineData("@scope (.x) { @layer b, a; }", "1")]
    [InlineData("a { @scope (.x) { @layer b, a; } }", "1")]
    [InlineData("a { @scope (.x) { @media all { @layer b, a; } } }", "1")]
    // But not if the style rule around the @scope is invalid.
    [InlineData("a:nope { @scope (.x) { @layer b, a; } }", "2")]
    [InlineData("a { @layer b { } }", "1")]
    [InlineData("a { @layer c, a; @layer b { color: red } }", "1")]
    public void Statement_In_A_Style_Rule_Does_Not_Count_Outside_Of_A_Scope(string css, string expected) =>
        AssertOrder(expected, css + " @layer a { #i { order: 1 } } @layer b { #i { order: 2 } }");

    [Fact]
    public void Statement_In_A_Layer_Block_In_A_Style_Rule_Does_Not_Order_The_Layers_In_That() =>
        AssertOrder("2", "a { @layer x { @layer b, a; } } @layer x.a { #i { order: 1 } } @layer x.b { #i { order: 2 } }");

    // 1 wins if the statement puts b before a, and 2 if it is dropped.
    [Theory]
    [InlineData("b, a", "1")]
    [InlineData("b, default, a", "1")]
    [InlineData("b, initial, a", "1")]
    [InlineData("b, x.revert-layer, a", "1")]
    [InlineData("b, , a", "2")]
    [InlineData("b, a,", "2")]
    [InlineData("b a", "2")]
    [InlineData("b, a .x", "2")]
    // The space is part of this name.
    [InlineData(@"b, x\ , a", "1")]
    public void Statement_With_A_Malformed_Name_Is_Dropped_As_A_Whole(string names, string expected) =>
        AssertOrder(expected, $$"""
            @layer {{names}};
            @layer a { #i { order: 1 } }
            @layer b { #i { order: 2 } }
            """);
}
