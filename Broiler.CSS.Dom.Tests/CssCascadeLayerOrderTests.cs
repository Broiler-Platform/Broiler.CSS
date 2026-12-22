using System;
using System.Linq;
using Broiler.Dom;
using Xunit;

namespace Broiler.CSS.Dom.Tests;

public sealed class CssCascadeLayerOrderTests
{
    private static CssStyleSheet Parse(string css) =>
        new CssParser().ParseStyleSheet(css);

    [Fact]
    public void Statement_Rule_Establishes_Layer_Precedence()
    {
        var sheet = Parse("@layer base, reset, components;");
        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(3, order.LayerCount);
        Assert.Equal(["base", "reset", "components"], order.OrderedLayerNames);
        Assert.Equal(0, order.GetLayerIndex("base"));
        Assert.Equal(1, order.GetLayerIndex("reset"));
        Assert.Equal(2, order.GetLayerIndex("components"));
        Assert.Equal(CssCascadeLayerOrder.UnlayeredIndex, order.GetLayerIndex((string?)null));
        Assert.Equal(CssCascadeLayerOrder.UnlayeredIndex, order.GetLayerIndex(""));
    }

    [Fact]
    public void First_Declaration_Wins_Precedence()
    {
        // "base" appears first, then "reset". Later mentions do not alter order.
        var sheet = Parse("""
            @layer base;
            @layer reset;
            @layer base;
            @layer components, reset;
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(3, order.LayerCount);
        Assert.Equal(["base", "reset", "components"], order.OrderedLayerNames);
        Assert.True(order.GetLayerIndex("base") < order.GetLayerIndex("reset"));
        Assert.True(order.GetLayerIndex("reset") < order.GetLayerIndex("components"));
    }

    [Fact]
    public void Pre_Declaration_Overrides_Block_Source_Order()
    {
        // Statement declares reset < base. Blocks appear in reverse (base then reset).
        // Statement order must win.
        var sheet = Parse("""
            @layer reset, base;
            @layer base { p { color: red; } }
            @layer reset { p { color: green; } }
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(["reset", "base"], order.OrderedLayerNames);
        Assert.Equal(0, order.GetLayerIndex("reset"));
        Assert.Equal(1, order.GetLayerIndex("base"));
    }

    [Fact]
    public void Nested_Dotted_Layers_Sort_Hierarchically()
    {
        // Per CSS Cascade 5 §6.4.3:
        // Top-level layers: framework < custom.
        // Inside framework: grid < buttons < direct rules in framework.
        var sheet = Parse("""
            @layer framework.grid, framework.buttons;
            @layer custom;
            @layer framework { div { margin: 0; } }
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        // Child sublayers sort first, then direct styles in the parent layer, then sibling top-level layers.
        Assert.Equal(["framework.grid", "framework.buttons", "framework", "custom"], order.OrderedLayerNames);
        Assert.True(order.GetLayerIndex("framework.grid") < order.GetLayerIndex("framework.buttons"));
        Assert.True(order.GetLayerIndex("framework.buttons") < order.GetLayerIndex("framework"));
        Assert.True(order.GetLayerIndex("framework") < order.GetLayerIndex("custom"));
    }

    [Fact]
    public void Sublayers_Across_Different_Parents_Respect_Parent_Order()
    {
        // A is declared before B. All sublayers of A must sort before all sublayers of B.
        var sheet = Parse("""
            @layer A, B;
            @layer B.sub2, B.sub1;
            @layer A.sub2, A.sub1;
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(["A.sub2", "A.sub1", "A", "B.sub2", "B.sub1", "B"], order.OrderedLayerNames);
        Assert.True(order.GetLayerIndex("A.sub1") < order.GetLayerIndex("B.sub2"));
    }

    [Fact]
    public void Block_Nesting_Resolves_To_Canonical_Sublayer_Names()
    {
        var sheet = Parse("""
            @layer parent {
                @layer child1, child2;
                @layer child2 { p { color: blue; } }
                @layer child1 { p { color: green; } }
            }
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(["parent.child1", "parent.child2", "parent"], order.OrderedLayerNames);
        Assert.Equal(0, order.GetLayerIndex("parent.child1"));
        Assert.Equal(1, order.GetLayerIndex("parent.child2"));
        Assert.Equal(2, order.GetLayerIndex("parent"));
    }

    [Fact]
    public void Anonymous_Layers_Are_Unique_And_Maintain_Source_Precedence()
    {
        var sheet = Parse("""
            @layer base;
            @layer { p { color: yellow; } }
            @layer reset;
            @layer { p { color: purple; } }
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(4, order.LayerCount);
        Assert.Equal("base", order.OrderedLayerNames[0]);
        Assert.StartsWith("$anon_", order.OrderedLayerNames[1], StringComparison.Ordinal);
        Assert.Equal("reset", order.OrderedLayerNames[2]);
        Assert.StartsWith("$anon_", order.OrderedLayerNames[3], StringComparison.Ordinal);

        Assert.Equal(0, order.GetLayerIndex("base"));
        Assert.Equal(2, order.GetLayerIndex("reset"));
    }

    [Fact]
    public void Anonymous_Layer_Inside_Named_Layer_Sorts_As_Sublayer()
    {
        var sheet = Parse("""
            @layer base {
                @layer sub;
                @layer { p { color: pink; } }
            }
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(3, order.LayerCount);
        Assert.Equal("base.sub", order.OrderedLayerNames[0]);
        Assert.StartsWith("base.$anon_", order.OrderedLayerNames[1], StringComparison.Ordinal);
        Assert.Equal("base", order.OrderedLayerNames[2]);
    }

    // Whether a block or a statement declares it, and in whichever group.
    [Theory]
    [InlineData("@layer { @layer l { } }", "$anon_1.l", "$anon_1")]
    [InlineData("@layer { @layer { } }", "$anon_1.$anon_2", "$anon_1")]
    [InlineData("@layer { @layer b, a; @layer a.c; }", "$anon_1.b", "$anon_1.a.c", "$anon_1.a", "$anon_1")]
    [InlineData("@layer { @media all { @layer l { } } }", "$anon_1.l", "$anon_1")]
    [InlineData("@layer { @layer { @layer l { } } }", "$anon_1.$anon_2.l", "$anon_1.$anon_2", "$anon_1")]
    [InlineData("@layer m { @layer { @layer l { } } }", "m.$anon_1.l", "m.$anon_1", "m")]
    [InlineData("@layer m { @layer l { } }", "m.l", "m")]
    [InlineData("@layer { @layer l { } } @layer l { }", "$anon_1.l", "$anon_1", "l")]
    [InlineData("@layer { @layer l { } } @layer { @layer l { } }", "$anon_1.l", "$anon_1", "$anon_2.l", "$anon_2")]
    public void Layer_Inside_An_Anonymous_Layer_Sorts_As_Its_Sublayer(string css, params string[] expected)
    {
        var order = CssCascadeLayerOrder.Build(Parse(css).Rules);

        Assert.Equal(expected, order.OrderedLayerNames);
    }

    [Fact]
    public void Identifier_Of_An_Anonymous_Layer_Names_It_As_A_Parent()
    {
        var order = new CssCascadeLayerOrder();
        var outer = order.DeclareAnonymousLayer();

        var named = order.DeclareLayer("l", outer);
        var inner = order.DeclareAnonymousLayer(outer);
        order.DeclareStatement("s", outer);
        order.Scan(Parse("@import url(a.css) layer(i); @import url(b.css) layer; @layer b { }").Rules, outer);

        Assert.Equal($"{outer}.l", named);
        Assert.Equal(
            [named, inner, $"{outer}.s", $"{outer}.i", $"{outer}.$anon_3", $"{outer}.b", outer],
            order.OrderedLayerNames);
    }

    // Nor do the statement and the block in it, which would put b before a.
    [Theory]
    [InlineData("1x")]
    [InlineData("a, b")]
    [InlineData("\"x\"")]
    [InlineData("a..b")]
    [InlineData(",")]
    public void Block_With_An_Invalid_Name_Declares_No_Layer(string name)
    {
        var sheet = Parse($$"""
            @layer {{name}} {
                @layer b;
                @media all { @layer a { p { color: red; } } }
            }
            @layer a, b;
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(["a", "b"], order.OrderedLayerNames);
        Assert.Equal(-1, order.GetLayerIndex(Assert.IsType<CssAtRule>(sheet.Rules[0])));
    }

    // The layer(...) is then no layer, but a media query that nothing matches.
    [Theory]
    [InlineData("1x")]
    [InlineData("a, b")]
    [InlineData("\"x\"")]
    [InlineData("a..b")]
    [InlineData(",")]
    [InlineData("")]
    public void Import_With_An_Invalid_Layer_Name_Declares_No_Layer(string name)
    {
        var sheet = Parse($"@import url(a.css) layer({name}); @layer b;");

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(["b"], order.OrderedLayerNames);
        Assert.Equal(-1, order.GetLayerIndex(Assert.IsType<CssAtRule>(sheet.Rules[0])));
    }

    [Fact]
    public void Every_Spelling_Of_A_Name_Finds_The_Layer_By_Its_Canonical_Name()
    {
        var order = CssCascadeLayerOrder.Build(Parse(@"@layer \62 ase, a\2e b, a.b, A, \31 st; @layer base;").Rules);

        Assert.Equal(["base", @"a\.b", "a.b", "a", "A", @"\31 st"], order.OrderedLayerNames);
        Assert.Equal(6, order.LayerCount);

        Assert.Equal(0, order.GetLayerIndex("base"));
        Assert.Equal(0, order.GetLayerIndex(@"b\61 se"));
        Assert.Equal(1, order.GetLayerIndex(@"a\.b"));
        Assert.Equal(2, order.GetLayerIndex("a.b"));
        Assert.Equal(3, order.GetLayerIndex("a"));
        Assert.Equal(4, order.GetLayerIndex("A"));
        Assert.Equal(5, order.GetLayerIndex(@"\000031st"));
        Assert.Equal(-1, order.GetLayerIndex("Base"));

        Assert.Equal("base.x", order.DeclareLayer(@"\78", parentLayer: @"b\61 se"));
    }

    [Fact]
    public void A_Name_Does_Not_Find_An_Anonymous_Layer()
    {
        var order = new CssCascadeLayerOrder();
        var anonymous = order.DeclareAnonymousLayer();
        Assert.Equal("$anon_1", anonymous);
        Assert.Equal(-1, order.GetLayerIndex(@"\$anon_1"));

        var named = order.DeclareLayer(@"\$anon_1");
        Assert.Equal([anonymous, named], order.OrderedLayerNames);
        Assert.Equal(1, order.GetLayerIndex(@"\$anon_1"));
    }

    [Fact]
    public void A_Sublayer_Is_In_The_Layer_Around_It_Whatever_That_Is_Called()
    {
        var order = CssCascadeLayerOrder.Build(Parse("""
            @layer { @layer x; @layer { } }
            @layer \$anon_1 { @layer x; }
            @layer a.b;
            @layer a\.b { @layer x; }
            @layer a\20 { @layer x; }
            """).Rules);

        Assert.Equal(
            [
                "$anon_1.x", "$anon_1.$anon_2", "$anon_1",
                @"\$anon_1.x", @"\$anon_1",
                "a.b", "a",
                @"a\.b.x", @"a\.b",
                @"a\ .x", @"a\ ",
            ],
            order.OrderedLayerNames);
    }

    [Fact]
    public void Import_Layers_Are_Recognized_During_Scan()
    {
        var sheet = Parse("""
            @import url(reset.css) layer(reset);
            @import url(anon.css) layer;
            @import url(base.css) layer(base);
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(3, order.LayerCount);
        Assert.Equal("reset", order.OrderedLayerNames[0]);
        Assert.StartsWith("$anon_", order.OrderedLayerNames[1], StringComparison.Ordinal);
        Assert.Equal("base", order.OrderedLayerNames[2]);
    }

    [Fact]
    public void Layers_Inside_Conditional_Groups_Participate_In_Global_Order()
    {
        var sheet = Parse("""
            @media (min-width: 1000px) {
                @layer wide;
            }
            @supports (display: grid) {
                @layer grid;
            }
            """);

        var order = CssCascadeLayerOrder.Build(sheet.Rules);

        Assert.Equal(["wide", "grid"], order.OrderedLayerNames);
    }

    // Whether a prelude is valid does not depend on an environment. `@scope (> .c)` is valid only in another @scope.
    [Theory]
    [InlineData("@container none (width > 0px) { @layer b; } @layer a, b;", "a", "b")]
    [InlineData("@scope (> .c) { @layer b; } @layer a, b;", "a", "b")]
    [InlineData("@scope (.c) { @layer a { @scope (> .c) { @layer b; } } }", "a.b", "a")]
    public void Layers_In_A_Group_With_An_Invalid_Prelude_Are_Not_Declared(string css, params string[] expected) =>
        Assert.Equal(expected, CssCascadeLayerOrder.Build(Parse(css).Rules).OrderedLayerNames);

    // Without an environment, every @media and @supports group counts. The engine has one.
    [Theory]
    [InlineData("@media not all { @layer b; }")]
    [InlineData("@media not all { @layer b { p { color: red; } } }")]
    [InlineData("@supports (unknown: 1) { @layer b; }")]
    [InlineData("@media all { @supports (unknown: 1) { @layer b; } }")]
    [InlineData("@supports (color: red) { @media not all { @layer b; } }")]
    [InlineData("@import url(x.css) layer(b) not all;")]
    [InlineData("@import url(x.css) layer(b) supports(unknown: 1);")]
    public void Layers_Are_Not_Declared_By_What_Does_Not_Apply(string css) =>
        Assert.Equal(["a", "b"], OrderInEngine(css + " @layer a, b;"));

    [Fact]
    public void Sublayers_Are_Not_Declared_By_What_Does_Not_Apply() =>
        Assert.Equal(["z.a", "z.b", "z"], OrderInEngine("@layer z { @media not all { @layer b; } @layer a, b; }"));

    [Theory]
    [InlineData("@media all { @layer b; }")]
    [InlineData("@supports (color: red) { @layer b; }")]
    [InlineData("@import url(x.css) layer(b) all;")]
    [InlineData("@import url(x.css) layer(b) supports(color: red);")]
    [InlineData("@import url(x.css) layer(b) supports(not (unknown: 1)) all;")]
    // Whether these apply depends on the element, and there is one order for all elements.
    [InlineData("@container (min-width: 99999px) { @layer b; }")]
    [InlineData("@scope (.none) { @layer b; }")]
    [InlineData("@starting-style { @layer b; }")]
    public void Layers_Are_Declared_By_What_Applies_Or_May(string css) =>
        Assert.Equal(["b", "a"], OrderInEngine(css + " @layer a, b;"));

    private static IReadOnlyList<string> OrderInEngine(string css)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(css));
        return engine.GetLayerOrder().OrderedLayerNames;
    }

    [Fact]
    public void Rule_Index_Includes_Rules_Inside_Layer_Blocks_With_Correct_Layer_Index()
    {
        var sheet = Parse("""
            @layer reset, base;
            p { color: black; }
            @layer base {
                p.base-item { color: blue; }
            }
            @layer reset {
                p.reset-item { color: green; }
            }
            """);

        var index = CssCascadeRuleIndex.Build(
            [new(sheet, CssOrigin.Author)],
            _ => true,
            _ => true);

        // Previously, rules inside @layer were discarded and RuleCount was only 1 (the unlayered 'p').
        // Now, all 3 style rules must be indexed.
        Assert.Equal(3, index.RuleCount);

        var layerOrder = index.GetLayerOrder(CssOrigin.Author);
        Assert.Equal(["reset", "base"], layerOrder.OrderedLayerNames);

        var resetIndex = layerOrder.GetLayerIndex("reset");
        var baseIndex = layerOrder.GetLayerIndex("base");

        Assert.Equal(0, resetIndex);
        Assert.Equal(1, baseIndex);

        // Find candidate rules for <p class="base-item reset-item">
        var doc = new DomDocument();
        var p = doc.CreateElement("p");
        p.SetAttribute("class", "base-item reset-item");

        var candidates = new System.Collections.Generic.List<int>();
        index.CollectCandidates(p, candidates);

        Assert.Equal(3, candidates.Count);

        // Verify that each candidate entry carries its proper LayerIndex:
        // Entry 0: p { color: black } => UnlayeredIndex
        // Entry 1: p.base-item => baseIndex (1)
        // Entry 2: p.reset-item => resetIndex (0)
        var entries = candidates.Select(c => index[c]).ToList();

        var unlayeredEntry = entries.Single(e => e.Rule.Selectors.Selectors[0].Text == "p");
        Assert.Equal(CssCascadeLayerOrder.UnlayeredIndex, unlayeredEntry.LayerIndex);

        var baseEntry = entries.Single(e => e.Rule.Selectors.Selectors[0].Text == "p.base-item");
        Assert.Equal(baseIndex, baseEntry.LayerIndex);

        var resetEntry = entries.Single(e => e.Rule.Selectors.Selectors[0].Text == "p.reset-item");
        Assert.Equal(resetIndex, resetEntry.LayerIndex);
    }

    [Fact]
    public void Rule_Index_Propagates_Layer_Index_Through_Nested_Conditional_Groups()
    {
        var sheet = Parse("""
            @layer base {
                @media screen {
                    @supports (display: flex) {
                        span { display: flex; }
                    }
                }
            }
            """);

        var index = CssCascadeRuleIndex.Build(
            [new(sheet, CssOrigin.Author)],
            _ => true,
            _ => true);

        Assert.Equal(1, index.RuleCount);

        var doc = new DomDocument();
        var span = doc.CreateElement("span");
        var candidates = new System.Collections.Generic.List<int>();
        index.CollectCandidates(span, candidates);

        var entry = index[Assert.Single(candidates)];
        Assert.Equal("span", entry.Rule.Selectors.Selectors[0].Text);
        Assert.Equal(0, entry.LayerIndex); // base layer index is 0
    }
}
