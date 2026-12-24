using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// What a group such as <c>@media</c> holds for all elements at once: the places of the cascade layers that it is
/// the first to name, and the properties that an <c>@property</c> in it registers. Every case is asked by the
/// rule index and by the linear scan. The colors are Chromium 159's.
/// </summary>
public sealed class CssStyleEngineGroupTests
{
    // Red once this is registered.
    private const string Property = "@property --x { syntax: \"<color>\"; inherits: false; initial-value: red }";
    private const string UseOfProperty = " a { color: var(--x, green) }";

    // Red if something in front of it has named b, which is then the lower of the two layers.
    private const string Layers = " @layer a { a { color: red } } @layer b { a { color: green } }";

    // What is in the group stands for the *.
    [Theory]
    // Its condition is false.
    [InlineData("@media (width < 1px) { * }")]
    [InlineData("@supports (nope: 1) { * }")]
    [InlineData("@container (width > 0px) { @media (width < 1px) { * } }")]
    // Its prelude is not valid, and browsers drop the rule.
    [InlineData("@layer 1x { * }")]
    [InlineData("@container { * }")]
    [InlineData("@container none (width > 0px) { * }")]
    [InlineData("@container (width > 0px) x { * }")]
    [InlineData("@container c, none { * }")]
    [InlineData("@scope () { * }")]
    [InlineData("@scope (.c) to { * }")]
    [InlineData("@scope (:nope) { * }")]
    [InlineData("@scope (> .c) { * }")]
    [InlineData("@starting-style x { * }")]
    [InlineData("@media all { @container none (width > 0px) { @supports (order: 1) { * } } }")]
    // It is no group, and holds keyframes.
    [InlineData("@keyframes k { * }")]
    [InlineData("@-webkit-keyframes k { @media all { * } }")]
    public void Nothing_Counts_In_A_Group_That_Applies_To_No_Element(string group)
    {
        AssertLink("green", group.Replace("*", Property) + UseOfProperty);
        AssertLink("green", group.Replace("*", "@layer b;") + Layers);
        AssertLink("green", group.Replace("*", "@layer b { a { color: blue } }") + Layers);
    }

    [Theory]
    [InlineData("@media all { * }")]
    [InlineData("@supports (order: 1) { * }")]
    // Whether these apply is up to the element, while there is one order and one registration for all of them.
    [InlineData("@container (width > 99999px) { * }")]
    [InlineData("@container (foo), c (width > 99999px) { * }")]
    [InlineData("@container c { * }")]
    [InlineData("@scope { * }")]
    [InlineData("@scope (.c) to (> .d) { * }")]
    [InlineData("@scope (.c) { @scope (> .d) { * } }")]
    [InlineData("@scope (.c) { @media all { @scope (> .d) { * } } }")]
    [InlineData("@starting-style { * }")]
    public void Everything_Counts_In_A_Group_That_May_Apply(string group)
    {
        AssertLink("red", group.Replace("*", Property) + UseOfProperty);
        AssertLink("red", group.Replace("*", "@layer b;") + Layers);
        AssertLink("red", group.Replace("*", "@layer b { a { color: blue } }") + Layers);
    }

    [Theory]
    [InlineData("@layer l { * }")]
    [InlineData("@layer { * }")]
    [InlineData("@scope (.c) { @layer l { @scope (> .d) { * } } }")]
    public void A_Property_Is_Registered_In_A_Layer(string layer) =>
        AssertLink("red", layer.Replace("*", Property) + UseOfProperty);

    // An @property is not valid in a style rule, nor in a group or directly in an @scope there. In a group in that
    // @scope it is again.
    [Theory]
    [InlineData("a { * }", "green")]
    [InlineData("a { @media all { * } }", "green")]
    [InlineData("a { @layer l { * } }", "green")]
    [InlineData("a { @scope (.c) { * } }", "green")]
    [InlineData("@scope (.c) { a { * } }", "green")]
    [InlineData("a { @scope (.c) { @media all { * } } }", "red")]
    public void A_Property_Is_Not_Registered_In_A_Style_Rule(string css, string expected) =>
        AssertLink(expected, css.Replace("*", Property) + UseOfProperty);

    // Without a sheet, the import does not load.
    [Theory]
    [InlineData("@media (width < 500px) { " + Property + " }" + UseOfProperty)]
    [InlineData("@import url(x.css) (width < 500px);" + UseOfProperty, Property)]
    [InlineData("@media (width < 500px) { @layer b; }" + Layers)]
    [InlineData("@import url(x.css) (width < 500px);" + Layers, "@layer b;")]
    [InlineData("@import url(x.css) layer(b) (width < 500px);" + Layers, "a { color: blue }")]
    [InlineData("@import url(x.css) layer(b) (width < 500px);" + Layers)]
    public void What_Counts_Follows_The_Viewport(string css, string? imported = null)
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            var (engine, link) = Style(css, useRuleIndex, new SingleSheetLoader(imported));
            foreach (var (width, expected) in new[] { (800, "green"), (400, "red"), (800, "green") })
            {
                engine.UpdateEnvironment(new CssEnvironment(width, 600));
                Assert.Equal((useRuleIndex, width, expected), (useRuleIndex, width, ColorOf(engine, link)));
            }
        }
    }

    private static void AssertLink(string expected, string css)
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            var (engine, link) = Style(css, useRuleIndex);
            Assert.Equal((css, useRuleIndex, expected), (css, useRuleIndex, ColorOf(engine, link)));
        }
    }

    private static string ColorOf(CssStyleEngine engine, DomElement link) =>
        engine.GetComputedStyle(link).GetPropertyValue("color");

    private static (CssStyleEngine Engine, DomElement Link) Style(
        string css, bool useRuleIndex, ICssStyleSheetLoader? loader = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var link = document.CreateElement("a");
        html.AppendChild(link);

        var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css), loader ?? new SingleSheetLoader(null));
        engine.UpdateEnvironment(new CssEnvironment(800, 600));
        return (engine, link);
    }

    private sealed class SingleSheetLoader(string? css) : ICssStyleSheetLoader
    {
        public string? LoadStyleSheet(string href, string? referrerUrl = null) => css;
    }
}
