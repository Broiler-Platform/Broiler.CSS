using Broiler.CSS.Cssom;

namespace Broiler.CSS.Tests.Cssom;

public sealed class CssomRuleMetadataTests
{
    private static CssRule ParseSingleRule(string css) =>
        new CssParser().ParseStyleSheet(css).Rules[0];

    [Theory]
    [InlineData(".a { color: red }", CssomRuleType.Style)]
    [InlineData("@charset \"utf-8\";", CssomRuleType.Charset)]
    [InlineData("@import url(a.css);", CssomRuleType.Import)]
    [InlineData("@media screen { .a { color: red } }", CssomRuleType.Media)]
    [InlineData("@font-face { font-family: A }", CssomRuleType.FontFace)]
    [InlineData("@page :first { margin: 0 }", CssomRuleType.Page)]
    [InlineData("@keyframes spin { from { top: 0 } }", CssomRuleType.Keyframes)]
    [InlineData("@namespace svg url(http://www.w3.org/2000/svg);", CssomRuleType.Namespace)]
    [InlineData("@counter-style c { system: cyclic }", CssomRuleType.CounterStyle)]
    [InlineData("@supports (display:grid) { .a { color: red } }", CssomRuleType.Supports)]
    [InlineData("@layer base { .a { color: red } }", CssomRuleType.Layer)]
    [InlineData("@property --x { syntax: \"*\"; inherits: false }", CssomRuleType.Property)]
    [InlineData("@container (min-width: 0) { .a { color: red } }", CssomRuleType.Unknown)]
    public void GetRuleType_Maps_The_Model_Kind(string css, CssomRuleType expected)
    {
        Assert.Equal(expected, CssomRuleMetadata.GetRuleType(ParseSingleRule(css)));
        Assert.Equal((int)expected, CssomRuleMetadata.GetCssomTypeNumber(ParseSingleRule(css)));
    }

    [Fact]
    public void GetSelectorText_Joins_Selectors_Like_The_Serializer()
    {
        var rule = Assert.IsType<CssStyleRule>(ParseSingleRule(".card, #hero:hover { color: red }"));
        Assert.Equal(".card, #hero:hover", CssomRuleMetadata.GetSelectorText(rule));
    }

    [Theory]
    [InlineData("(.a)", ".a", null)]
    [InlineData("(.a:hover, #b, div)", ".a:hover, #b, div", null)]
    [InlineData("(.a) to (.b)", ".a", ".b")]
    [InlineData("(.a)to (.b)", ".a", ".b")]
    [InlineData("( .a ) TO\n( > .b, & .c )", ".a", "> .b, & .c")]
    [InlineData("to (.a)", null, ".a")]
    [InlineData("", null, null)]
    [InlineData(" ", null, null)]
    [InlineData("(:is(.a, .b) [title=\") to (\"])", ":is(.a, .b) [title=\") to (\"]", null)]
    [InlineData("/* x */ (/* . */.a) /* ) */ to/**/(.b)", ".a", ".b")]
    [InlineData(@"(.a\))", @".a\)", null)]
    [InlineData(@"(.a\ )", @".a\ ", null)]
    // That its selectors are not valid, or not in this place, is not for the grammar to say.
    [InlineData("(.a::before) to (:bogus)", ".a::before", ":bogus")]
    public void The_Prelude_Of_A_Scope_Has_Two_Parts(string prelude, string? start, string? end)
    {
        Assert.True(CssomRuleMetadata.TryParseScopePrelude(prelude, out var scope));
        Assert.Equal(new CssScopeMetadata(start, end), scope);
    }

    [Theory]
    [InlineData("()")]
    [InlineData("( )")]
    [InlineData("to ()")]
    [InlineData("(.a) to ()")]
    [InlineData("(.a, )")]
    [InlineData("(.a,, .b)")]
    [InlineData(".a")]
    [InlineData("(.a) .b")]
    [InlineData("(.a) (.b)")]
    [InlineData("(.a) to")]
    [InlineData("(.a) to .b")]
    [InlineData("(.a) to(.b)")]
    [InlineData("(.a) to (.b) (.c)")]
    [InlineData("(.a) from (.b)")]
    [InlineData("to-x (.a)")]
    [InlineData("(.a")]
    public void Anything_Else_Is_No_Prelude_Of_A_Scope(string prelude)
    {
        Assert.False(CssomRuleMetadata.TryParseScopePrelude(prelude, out var scope));
        Assert.Equal(default, scope);
    }

    [Theory]
    [InlineData("@keyframes spin { from { top: 0 } }", "spin")]
    [InlineData("@keyframes \"quoted\" { from { top: 0 } }", "quoted")]
    public void GetKeyframesName_Unquotes(string css, string expected)
    {
        Assert.Equal(expected, CssomRuleMetadata.GetKeyframesName((CssAtRule)ParseSingleRule(css)));
    }

    [Fact]
    public void GetCharsetEncoding_Unquotes()
    {
        Assert.Equal("utf-8", CssomRuleMetadata.GetCharsetEncoding((CssAtRule)ParseSingleRule("@charset \"utf-8\";")));
    }

    [Theory]
    [InlineData("@import url(\"a.css\") screen;", "a.css", CssImportLayer.None, null, null, "screen")]
    [InlineData("@import 'b.css';", "b.css", CssImportLayer.None, null, null, "")]
    [InlineData("@import url(c.css) print, tv;", "c.css", CssImportLayer.None, null, null, "print, tv")]
    [InlineData("@import url(\"a.css\") layer;", "a.css", CssImportLayer.Anonymous, null, null, "")]
    [InlineData("@import url(\"a.css\") layer(base);", "a.css", CssImportLayer.Named, "base", null, "")]
    [InlineData("@import url('a.css') layer(base.reset);", "a.css", CssImportLayer.Named, "base.reset", null, "")]
    [InlineData("@import url(a.css) layer(default) screen;", "a.css", CssImportLayer.Named, "default", null, "screen")]
    [InlineData("@import url(a.css) layer(base.initial) screen;", "a.css", CssImportLayer.Named, "base.initial", null, "screen")]
    [InlineData("@import url(a.css) supports(display: grid);", "a.css", CssImportLayer.None, null, "display: grid", "")]
    [InlineData("@import url(\"a.css\") layer(framework.grid) supports(display: grid) screen and (min-width: 600px);", "a.css", CssImportLayer.Named, "framework.grid", "display: grid", "screen and (min-width: 600px)")]
    [InlineData("@import \"a.css\" layer supports((display: flex) and (display: grid));", "a.css", CssImportLayer.Anonymous, null, "(display: flex) and (display: grid)", "")]
    [InlineData("@import url(\"nested(1).css\");", "nested(1).css", CssImportLayer.None, null, null, "")]
    [InlineData("@import url(\"a\\\"b.css\");", "a\"b.css", CssImportLayer.None, null, null, "")]
    [InlineData("@import url(\\31 .css);", "1.css", CssImportLayer.None, null, null, "")]
    [InlineData("@import url(http://x.test/a/*b.css) screen;", "http://x.test/a/*b.css", CssImportLayer.None, null, null, "screen")]
    [InlineData("@import \"a/*b*/c.css\"/* c */ layer(/* c */base) screen;", "a/*b*/c.css", CssImportLayer.Named, "base", null, "screen")]
    [InlineData("@import url(a.css) supports(cursor: url(a/*b), auto) screen;", "a.css", CssImportLayer.None, null, "cursor: url(a/*b), auto", "screen")]
    [InlineData("@import url(a.css) screen/**/and/**/(min-width: 600px);", "a.css", CssImportLayer.None, null, null, "screen and (min-width: 600px)")]
    [InlineData("@import url(a.css) layer(a/**/.b) supports(margin: 1px/**/2px);", "a.css", CssImportLayer.Named, "a.b", "margin: 1px 2px", "")]
    // The end of the sheet closes what is open. A `;` before it is in the parentheses, and in no layer name.
    [InlineData("@import url(a.css", "a.css", CssImportLayer.None, null, null, "")]
    [InlineData("@import 'a.css", "a.css", CssImportLayer.None, null, null, "")]
    [InlineData("@import url(a.css) layer(base", "a.css", CssImportLayer.Named, "base", null, "")]
    [InlineData("@import url(a.css) layer(base;", "a.css", CssImportLayer.None, null, null, "layer(base;)")]
    [InlineData("@import url(a.css) supports(display: grid", "a.css", CssImportLayer.None, null, "display: grid", "")]
    [InlineData("@import url(a.css) screen and (min-width: 600px", "a.css", CssImportLayer.None, null, null, "screen and (min-width: 600px)")]
    public void GetImport_Decomposes_Cascade5_Prelude(
        string css,
        string href,
        CssImportLayer layer,
        string? layerName,
        string? supports,
        string media)
    {
        var import = CssomRuleMetadata.GetImport((CssAtRule)ParseSingleRule(css));
        Assert.Equal(href, import.Href);
        Assert.Equal(layer, import.Layer);
        Assert.Equal(layerName, import.LayerName);
        Assert.Equal(supports, import.Supports);
        Assert.Equal(media, import.Media);

        // Verify two-tuple deconstruction compatibility
        var (h, m) = import;
        Assert.Equal(href, h);
        Assert.Equal(media, m);
    }

    [Theory]
    [InlineData("@import url(a.css) layer(1bad) screen;", "a.css", CssImportLayer.None, null, null, "layer(1bad) screen")]
    [InlineData("@import url(a.css) supports(display: grid) layer(base);", "a.css", CssImportLayer.None, null, "display: grid", "layer(base)")]
    public void GetImport_Leaves_Malformed_Or_OutOfOrder_Parts_In_Media(
        string css,
        string href,
        CssImportLayer layer,
        string? layerName,
        string? supports,
        string media)
    {
        var import = CssomRuleMetadata.GetImport((CssAtRule)ParseSingleRule(css));
        Assert.Equal(href, import.Href);
        Assert.Equal(layer, import.Layer);
        Assert.Equal(layerName, import.LayerName);
        Assert.Equal(supports, import.Supports);
        Assert.Equal(media, import.Media);
    }

    /// <summary>
    /// The prelude's parenthesis scan is <see cref="CssSyntax.FindMatching"/> now that the two
    /// agree on <c>-1</c> for no match. A <c>layer(</c> or <c>supports(</c> that never closes is
    /// still not a layer or a feature query, and what follows stays in the media list. The parser
    /// closes them where the sheet ends, so only a prelude from elsewhere can have one.
    /// </summary>
    [Theory]
    [InlineData("url(a.css) layer(base", CssImportLayer.None, null, null, "layer(base")]
    [InlineData("url(a.css) layer(base.reset screen", CssImportLayer.None, null, null, "layer(base.reset screen")]
    [InlineData("url(a.css) supports(display: grid", CssImportLayer.None, null, null, "supports(display: grid")]
    public void ParseImportPrelude_Ignores_An_Unterminated_Layer_Or_Supports(
        string prelude,
        CssImportLayer layer,
        string? layerName,
        string? supports,
        string media)
    {
        var import = CssomRuleMetadata.ParseImportPrelude(prelude + ";");
        Assert.Equal("a.css", import.Href);
        Assert.Equal(layer, import.Layer);
        Assert.Equal(layerName, import.LayerName);
        Assert.Equal(supports, import.Supports);
        Assert.Equal(media, import.Media);
    }

    [Theory]
    [InlineData("base", true)]
    [InlineData("reset", true)]
    [InlineData("base.reset", true)]
    [InlineData("a.b.c", true)]
    [InlineData("-custom", true)]
    [InlineData("--theme", true)]
    [InlineData("_private", true)]
    [InlineData("\\31 st", true)]
    // The name of a layer is made of <ident>s. Only a <custom-ident> excludes `default`.
    [InlineData("default", true)]
    [InlineData("default.reset", true)]
    // CSS Cascade 5 reserves the CSS-wide keywords, but Chromium 159 takes them for names.
    [InlineData("initial", true)]
    [InlineData("inherit", true)]
    [InlineData("unset", true)]
    [InlineData("revert", true)]
    [InlineData("revert-layer", true)]
    [InlineData("base.initial", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    [InlineData(".base", false)]
    [InlineData("base.", false)]
    [InlineData("base..reset", false)]
    [InlineData("base . reset", false)]
    [InlineData("base reset", false)]
    [InlineData("1bad", false)]
    [InlineData("-1bad", false)]
    public void CssLayerNameMetadata_Validates_Layer_Names(string? name, bool expectedValid)
    {
        Assert.Equal(expectedValid, CssLayerNameMetadata.IsValidLayerName(name));
    }

    [Theory]
    [InlineData("base", true)]
    [InlineData("-custom", true)]
    [InlineData("--theme", true)]
    [InlineData("_foo", true)]
    [InlineData("\\31 st", true)]
    [InlineData("default", true)]
    [InlineData("initial", true)]
    [InlineData("base.reset", false)]
    [InlineData("1bad", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void CssLayerNameMetadata_Validates_Segments(string? segment, bool expectedValid)
    {
        Assert.Equal(expectedValid, CssLayerNameMetadata.IsValidSegment(segment));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("base", false)]
    public void CssLayerNameMetadata_Identifies_Anonymous_Layers(string? name, bool expectedAnonymous)
    {
        Assert.Equal(expectedAnonymous, CssLayerNameMetadata.IsAnonymous(name));
    }

    [Fact]
    public void CssLayerNameMetadata_Splits_And_Normalizes_Segments()
    {
        Assert.Equal(["base", "reset"], CssLayerNameMetadata.GetSegments("base.reset"));
        Assert.Equal(["a", "b", "c"], CssLayerNameMetadata.GetSegments("a.b.c"));
        Assert.Empty(CssLayerNameMetadata.GetSegments("invalid..name"));
        Assert.Empty(CssLayerNameMetadata.GetSegments(null));

        Assert.Equal("base.reset", CssLayerNameMetadata.NormalizeLayerName("base.reset"));
        Assert.Equal("base.reset", CssLayerNameMetadata.NormalizeLayerName("\\62 ase.\\72 eset"));
        Assert.Equal(string.Empty, CssLayerNameMetadata.NormalizeLayerName(""));
    }

    /// <summary>
    /// A normalized name has the escapes that CSSOM's "serialize an identifier" gives it, so that it can be
    /// read again and two names have the same text only if they are the same. Chromium 159 writes
    /// <c>CSSLayerBlockRule.name</c> like this.
    /// </summary>
    [Theory]
    [InlineData(@"\62 ase", "base")]
    [InlineData(@"\000062ase.\72 eset", "base.reset")]
    [InlineData("Base", "Base")]
    [InlineData(@"\e9 t\E9", "été")]
    [InlineData(@"a\.b", @"a\.b")]
    [InlineData(@"a\2e b.c", @"a\.b.c")]
    [InlineData(@"\$anon_1", @"\$anon_1")]
    [InlineData(@"a\\62", @"a\\62")]
    [InlineData(@"\000031st", @"\31 st")]
    [InlineData(@"\31", @"\31 ")]
    [InlineData(@"-\31.a1", @"-\31 .a1")]
    [InlineData(@"\2d", @"\-")]
    [InlineData(@"\2d\2d", "--")]
    [InlineData(@"a\20", @"a\ ")]
    [InlineData(@"a\A b\7f", @"a\a b\7f ")]
    [InlineData(@"a\0", "a\uFFFD")]
    [InlineData("a\\\0", "a\uFFFD")]
    public void CssLayerNameMetadata_Writes_A_Name_One_Way(string name, string expected)
    {
        Assert.Equal(expected, CssLayerNameMetadata.NormalizeLayerName(name));
        Assert.Equal(expected, CssLayerNameMetadata.NormalizeLayerName(expected));
    }

    [Fact]
    public void CssLayerNameMetadata_Parses_Statement_Layer_Names()
    {
        var names = CssLayerNameMetadata.ParseStatementLayerNames("reset, base, framework.grid;");
        Assert.Equal(["reset", "base", "framework.grid"], names);

        var withComment = CssLayerNameMetadata.ParseStatementLayerNames("reset, /* comment */ base, theme;");
        Assert.Equal(["reset", "base", "theme"], withComment);

        Assert.Equal(["reset", "default", "theme"], CssLayerNameMetadata.ParseStatementLayerNames("reset, default, theme;"));

        // A comment is no white space, which a name must not have beside its dot.
        Assert.Equal(["reset", "a.b"], CssLayerNameMetadata.ParseStatementLayerNames("reset, a/**/./**/b"));
        Assert.Null(CssomRuleMetadata.ParseImportPrelude("\"a.css\" layer(a/**/b)").LayerName);

        // An escaped quote is part of a name and does not keep the comment after it.
        Assert.Equal(["a\\\"", "b"], CssLayerNameMetadata.ParseStatementLayerNames("a\\\"/* c */, b"));

        // An escaped space at the end of a name is part of it.
        Assert.Equal([@"a\ ", "b"], CssLayerNameMetadata.ParseStatementLayerNames(@"a\ , b"));

        Assert.Empty(CssLayerNameMetadata.ParseStatementLayerNames(null));
        Assert.Empty(CssLayerNameMetadata.ParseStatementLayerNames("  ; "));
    }

    // One malformed name makes the whole statement invalid, as in Chromium 159.
    [Theory]
    [InlineData("reset, base, 1bad, theme;")]
    [InlineData("reset, , theme;")]
    [InlineData("reset, theme,;")]
    [InlineData(", reset")]
    [InlineData("reset theme")]
    [InlineData("reset/**/theme")]
    [InlineData("reset, framework.")]
    [InlineData("reset, framework. grid")]
    [InlineData("reset, \"theme\"")]
    [InlineData("reset), theme")]
    [InlineData("reset, base], theme;")]
    [InlineData("reset}, theme")]
    public void CssLayerNameMetadata_Finds_No_Names_In_A_Malformed_Statement(string prelude)
    {
        Assert.Empty(CssLayerNameMetadata.ParseStatementLayerNames(prelude));
    }

    // A CSS-wide keyword is a name like any other here too, as in Chromium 159.
    [Theory]
    [InlineData("reset, initial, theme;", "reset", "initial", "theme")]
    [InlineData("reset, base.REVERT-LAYER, theme;", "reset", "base.REVERT-LAYER", "theme")]
    [InlineData(@"\69nitial, theme;", @"\69nitial", "theme")]
    [InlineData("unset;", "unset")]
    public void CssLayerNameMetadata_Takes_A_Css_Wide_Keyword_For_A_Name_In_A_Statement(string prelude, params string[] expected)
    {
        Assert.Equal(expected, CssLayerNameMetadata.ParseStatementLayerNames(prelude));
    }

    [Theory]
    [InlineData("@namespace svg url(http://www.w3.org/2000/svg);", "svg", "http://www.w3.org/2000/svg")]
    [InlineData("@namespace svg/**/url(http://www.w3.org/2000/svg);", "svg", "http://www.w3.org/2000/svg")]
    [InlineData("@namespace \"http://example.test/ns\";", null, "http://example.test/ns")]
    public void GetNamespace_Decomposes_Prefix_And_Uri(string css, string? prefix, string uri)
    {
        var ns = CssomRuleMetadata.GetNamespace((CssAtRule)ParseSingleRule(css));
        Assert.Equal(prefix, ns.Prefix);
        Assert.Equal(uri, ns.Uri);
    }

    [Fact]
    public void At_Rule_Prelude_And_Declarations_Are_Model_Metadata()
    {
        // media/supports/layer/page/property/counter-style names are the trimmed
        // prelude directly; declaration-bodied at-rules expose their descriptors
        // via the declaration block — no serialization round-trip needed.
        var media = (CssAtRule)ParseSingleRule("@media screen and (min-width: 600px) { .a { color: red } }");
        Assert.Equal("screen and (min-width: 600px)", media.Prelude);

        var property = (CssAtRule)ParseSingleRule("@property --x { syntax: \"<color>\"; inherits: false; initial-value: red }");
        Assert.Equal("--x", property.Prelude);
        Assert.Equal("\"<color>\"", property.Declarations!.GetPropertyValue("syntax"));
        Assert.Equal("false", property.Declarations!.GetPropertyValue("inherits"));
    }
}
