using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// An element has the value of its parent for an inherited property that it does not declare, and the initial value if
/// no ancestor declares it either (CSS Cascade 5 §7.2).
/// <para>
/// REGRESSION GUARD: the engine knew 18 inherited properties. Chromium has over a hundred. The items of a list with
/// <c>list-style-type: square</c> were <c>disc</c> for a script, and the children of an element with
/// <c>pointer-events: none</c> had no value at all.
/// </para>
/// </summary>
/// <remarks>
/// Every expectation is Chromium 159's, but for the spelling of four initial values. It has <c>"Times New Roman"</c> for
/// the family of the font, <c>0px</c> for <c>word-spacing</c>, and a color behind the <c>none</c> of <c>text-emphasis</c>
/// and the <c>0px</c> of <c>-webkit-text-stroke</c>.
/// </remarks>
public sealed class CssStyleEngineInheritanceTests
{
    // The inherited properties, each with a value and with the initial one.
    private const string Table = """
        accent-color | rgb(1, 2, 3) | auto
        border-collapse | collapse | separate
        border-spacing | 3px 5px | 0px
        caption-side | bottom | top
        caret-animation | manual | auto
        caret-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        caret-shape | block | auto
        clip-rule | evenodd | nonzero
        color | rgb(1, 2, 3) | rgb(0, 0, 0)
        color-interpolation | linearrgb | srgb
        color-interpolation-filters | srgb | linearrgb
        color-rendering | optimizespeed | auto
        color-scheme | light | normal
        cursor | pointer | auto
        direction | rtl | ltr
        dominant-baseline | middle | auto
        dynamic-range-limit | standard | no-limit
        empty-cells | hide | show
        fill | rgb(1, 2, 3) | rgb(0, 0, 0)
        fill-opacity | 0.5 | 1
        fill-rule | evenodd | nonzero
        font-family | monospace | serif
        font-feature-settings | "liga" 0 | normal
        font-kerning | none | auto
        font-language-override | "DEU" | normal
        font-optical-sizing | none | auto
        font-palette | dark | normal
        font-size | 20px | 16px
        font-size-adjust | 0.5 | none
        font-stretch | 50% | 100%
        font-style | italic | normal
        font-synthesis | none | weight style small-caps
        font-synthesis-small-caps | none | auto
        font-synthesis-style | none | auto
        font-synthesis-weight | none | auto
        font-variant | small-caps | normal
        font-variant-alternates | historical-forms | normal
        font-variant-caps | small-caps | normal
        font-variant-east-asian | jis78 | normal
        font-variant-emoji | text | normal
        font-variant-ligatures | none | normal
        font-variant-numeric | tabular-nums | normal
        font-variant-position | sub | normal
        font-variation-settings | "wght" 300 | normal
        font-weight | 700 | 400
        forced-color-adjust | none | auto
        hyphenate-character | "-" | auto
        hyphenate-limit-chars | 5 2 2 | auto
        hyphens | none | manual
        image-orientation | none | from-image
        image-rendering | pixelated | auto
        interactivity | inert | auto
        interpolate-size | allow-keywords | numeric-only
        letter-spacing | 7px | normal
        line-break | strict | auto
        line-height | 20px | normal
        list-style-image | url("http://x.test/a") | none
        list-style-position | inside | outside
        list-style-type | square | disc
        marker | url("#a") | none
        marker-end | url("#a") | none
        marker-mid | url("#a") | none
        marker-start | url("#a") | none
        math-depth | 3 | 0
        math-shift | compact | normal
        math-style | compact | normal
        orphans | 3 | 2
        overflow-wrap | anywhere | normal
        paint-order | stroke | normal
        pointer-events | none | auto
        print-color-adjust | exact | economy
        quotes | "a" "b" | auto
        ruby-align | center | space-around
        ruby-overhang | spaces | auto
        ruby-position | under | over
        scrollbar-color | rgb(1, 2, 3) rgb(4, 5, 6) | auto
        shape-rendering | optimizespeed | auto
        speak | spell-out | normal
        stroke | rgb(1, 2, 3) | none
        stroke-dasharray | 5px, 5px | none
        stroke-dashoffset | 7px | 0px
        stroke-linecap | round | butt
        stroke-linejoin | round | miter
        stroke-miterlimit | 3 | 4
        stroke-opacity | 0.5 | 1
        stroke-width | 7px | 1px
        tab-size | 3 | 8
        text-align | center | start
        text-align-last | center | auto
        text-anchor | end | start
        text-autospace | normal | no-autospace
        text-box-edge | cap alphabetic | auto
        text-combine-upright | all | none
        text-decoration-skip-ink | none | auto
        text-emphasis | dot rgb(1, 2, 3) | none
        text-emphasis-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        text-emphasis-position | under | over
        text-emphasis-style | dot | none
        text-fit | grow | none
        text-indent | 7px | 0px
        text-justify | inter-word | auto
        text-orientation | upright | mixed
        text-rendering | optimizelegibility | auto
        text-shadow | rgb(1, 2, 3) 1px 1px 0px | none
        text-size-adjust | 50% | auto
        text-spacing-trim | space-all | normal
        text-transform | uppercase | none
        text-underline-offset | 7px | auto
        text-underline-position | under | auto
        text-wrap | balance | wrap
        text-wrap-mode | nowrap | wrap
        text-wrap-style | stable | auto
        user-select | none | auto
        visibility | hidden | visible
        white-space | pre | normal
        white-space-collapse | preserve | collapse
        widows | 3 | 2
        word-break | break-all | normal
        word-spacing | 7px | normal
        word-wrap | anywhere | normal
        writing-mode | vertical-rl | horizontal-tb
        -webkit-font-smoothing | antialiased | auto
        -webkit-tap-highlight-color | rgb(1, 2, 3) | rgba(0, 0, 0, 0.18)
        -webkit-text-fill-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        -webkit-text-security | disc | none
        -webkit-text-stroke | 2px rgb(1, 2, 3) | 0px
        -webkit-text-stroke-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        -webkit-text-stroke-width | 7px | 0px
        """;

    public static TheoryData<string, string, string> Properties
    {
        get
        {
            var rows = new TheoryData<string, string, string>();
            foreach (var row in Table.Split('\n', StringSplitOptions.TrimEntries))
            {
                var cells = row.Split(" | ");
                rows.Add(cells[0], cells[1], cells[2]);
            }

            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void A_Property_Is_Inherited(string property, string value, string initial)
    {
        Check(initial, "");
        Check(value, $"#p {{ {property}: {value} }}");
        foreach (var keyword in new[] { "inherit", "unset", "revert", "revert-layer", "var(--none)", "var(--none, inherit)" })
            Check(value, $"#p {{ {property}: {value} }} #i {{ {property}: {keyword} }}");
        foreach (var own in new[] { initial, "initial", "var(--none, initial)" })
            Check(initial, $"#p {{ {property}: {value} }} #i {{ {property}: {own} }}");

        // The direction is not one of the properties that `all` sets.
        Check(property == "direction" ? value : initial, $"#p {{ {property}: {value} }} #i {{ all: initial }}");
        Check(value, $"#p {{ {property}: {value} }} #i {{ all: unset }}");
        Check(value, $"#p {{ {property}: {value} }} #i {{ all: inherit }}");
        Check(value, $"#p {{ {property}: {initial} }} #i {{ all: initial; {property}: {value} }}");

        void Check(string expected, string author)
        {
            Assert.Equal(expected, Compute(property, author));
            Assert.Equal(expected, Render(property, author));
        }
    }

    [Fact]
    public void The_Table_Is_That_Of_The_Engine()
    {
        var rows = Table.Split('\n', StringSplitOptions.TrimEntries).Select(static row => row.Split(" | ")).ToArray();

        Assert.Equal(rows.Select(static row => row[0]).Order(), CssComputedDefaults.InheritedProperties.Order());
        Assert.All(rows, static row => Assert.Equal(row[2], Read(row[0], static _ => null)));
    }

    [Theory]
    [InlineData("opacity", "0.5", "1")]
    [InlineData("overflow-x", "hidden", "visible")]
    [InlineData("vertical-align", "top", "baseline")]
    [InlineData("float", "left", "none")]
    public void Another_Property_Is_Not(string property, string value, string initial) =>
        Assert.Equal(initial, Compute(property, $"#p {{ {property}: {value} }}"));

    /// <summary>
    /// The shorthand sets all three, and pages mostly write a list style with it. A <c>none</c> can be for the image or
    /// for the type.
    /// </summary>
    [Theory]
    [InlineData("list-style: none", "outside none none")]
    [InlineData("list-style: square", "outside none square")]
    [InlineData("list-style: inside", "inside none disc")]
    [InlineData("list-style: INSIDE Square", "inside none square")]
    [InlineData("list-style: none inside", "inside none none")]
    [InlineData("list-style: url(\"http://x.test/a\")", "outside url(\"http://x.test/a\") disc")]
    [InlineData("list-style: none url(\"http://x.test/a\")", "outside url(\"http://x.test/a\") none")]
    [InlineData("list-style: square none", "outside none square")]
    [InlineData("list-style: none none", "outside none none")]
    [InlineData("list-style: \"-  \\\" \" inside", "inside none \"-  \\\" \"")]
    [InlineData("list-style: \"(x)\" inside", "inside none \"(x)\"")]
    [InlineData("list-style: x\\\" inside", "inside none x\\\"")]
    [InlineData("list-style: outside symbols(\"*\" \"+\")", "outside none symbols(\"*\" \"+\")")]
    [InlineData("list-style: decimal url(\"http://x.test/a\")inside", "inside url(\"http://x.test/a\") decimal")]
    [InlineData("list-style: inside inside", "inside none inside")]
    [InlineData("list-style: My-Style", "outside none My-Style")]
    [InlineData("list-style: inherit", "inside url(\"http://x.test/p\") lower-roman")]
    [InlineData("list-style: initial", "outside none disc")]
    [InlineData("list-style: var(--none)", "inside url(\"http://x.test/p\") lower-roman")]
    [InlineData("--l: none inside; list-style: var(--l)", "inside none none")]
    [InlineData("--l: square; list-style: var(--l) outside", "outside none square")]
    [InlineData("--l: 3px; list-style: var(--l)", "inside url(\"http://x.test/p\") lower-roman")]
    // An invalid one is dropped.
    [InlineData("list-style: circle; list-style: disc square", "outside none circle")]
    [InlineData("list-style: circle; list-style: none none none", "outside none circle")]
    [InlineData("list-style: circle; list-style: none url(a) disc", "outside none circle")]
    [InlineData("list-style: circle; list-style: url(a) url(b)", "outside none circle")]
    [InlineData("list-style: circle; list-style: 3px", "outside none circle")]
    [InlineData("list-style: circle; list-style: #fff", "outside none circle")]
    [InlineData("list-style: circle; list-style: default", "outside none circle")]
    [InlineData("list-style: circle; list-style: inherit inside", "outside none circle")]
    // It competes with the longhands.
    [InlineData("list-style-type: circle; list-style: inside", "inside none disc")]
    [InlineData("list-style: inside; list-style-type: circle", "inside none circle")]
    [InlineData("list-style-type: circle !important; list-style: inside square", "inside none circle")]
    [InlineData("list-style: circle; list-style: revert-layer", "inside url(\"http://x.test/p\") lower-roman")]
    [InlineData("list-style: circle; all: unset", "inside url(\"http://x.test/p\") lower-roman")]
    public void A_List_Style_Is_Taken_Apart(string declarations, string expected)
    {
        var author = $"#p {{ list-style: lower-roman url(\"http://x.test/p\") inside }} #i {{ {declarations} }}";

        Assert.Equal(expected, $"{Compute("list-style-position", author)} {Compute("list-style-image", author)} {Compute("list-style-type", author)}");
        Assert.Equal(expected, $"{Render("list-style-position", author)} {Render("list-style-image", author)} {Render("list-style-type", author)}");
    }

    /// <summary>These are two names for one property.</summary>
    [Theory]
    [InlineData("word-wrap: break-word", "break-word")]
    [InlineData("overflow-wrap: break-word", "break-word")]
    [InlineData("word-wrap: break-word; overflow-wrap: normal", "normal")]
    [InlineData("overflow-wrap: normal; word-wrap: break-word", "break-word")]
    [InlineData("word-wrap: initial", "normal")]
    [InlineData("word-wrap: unset", "anywhere")]
    [InlineData("--w: break-word; word-wrap: var(--w)", "break-word")]
    [InlineData("word-wrap: normal; all: unset", "anywhere")]
    public void Word_Wrap_Is_Overflow_Wrap(string declarations, string expected)
    {
        foreach (var parents in new[] { "overflow-wrap", "word-wrap" })
        {
            var author = $"#p {{ {parents}: anywhere }} #i {{ {declarations} }}";
            foreach (var name in new[] { "overflow-wrap", "word-wrap" })
            {
                Assert.Equal(expected, Compute(name, author));
                Assert.Equal(expected, Render(name, author));
            }
        }
    }

    /// <summary>
    /// A name with a vendor prefix counts for these properties only if Chromium knows it. Otherwise one that it ignores
    /// would count for everything in the element.
    /// </summary>
    [Theory]
    [InlineData("-webkit-user-select: none", "user-select", "none")]
    [InlineData("-webkit-user-select: none; user-select: text", "user-select", "text")]
    [InlineData("user-select: text; -webkit-user-select: none", "user-select", "none")]
    [InlineData("-moz-user-select: none", "user-select", "auto")]
    [InlineData("user-select: text; -ms-user-select: none", "user-select", "text")]
    [InlineData("-webkit-line-break: strict", "line-break", "strict")]
    [InlineData("-webkit-hyphens: none", "hyphens", "manual")]
    [InlineData("-moz-tab-size: 3", "tab-size", "8")]
    [InlineData("-webkit-writing-mode: vertical-rl", "writing-mode", "vertical-rl")]
    [InlineData("-webkit-list-style: square", "list-style-type", "disc")]
    public void A_Name_With_A_Prefix_Counts_If_It_Is_Known(string parents, string property, string expected)
    {
        Assert.Equal(expected, Compute(property, $"#p {{ {parents} }}"));
        Assert.Equal(expected, Render(property, $"#p {{ {parents} }}"));
    }

    /// <summary>What <c>font</c> resets is not inherited, although it cannot say anything else about it.</summary>
    [Theory]
    [InlineData("font: 12px cursive", "auto 100% normal")]
    [InlineData("font: initial", "auto 100% normal")]
    [InlineData("font: inherit", "none 75% tabular-nums")]
    [InlineData("font: unset", "none 75% tabular-nums")]
    [InlineData("font: 12px cursive; all: unset", "none 75% tabular-nums")]
    [InlineData("font: 12px cursive; all: var(--none, unset)", "none 75% tabular-nums")]
    [InlineData("all: unset; font: 12px cursive", "auto 100% normal")]
    [InlineData("all: initial; font: inherit", "none 75% tabular-nums")]
    [InlineData("font: var(--none)", "none 75% tabular-nums")]
    [InlineData("font: var(--none, 12px cursive)", "auto 100% normal")]
    [InlineData("font: 12px cursive; font-kerning: inherit", "none 100% normal")]
    [InlineData("font-variant: small-caps", "none 75% normal")]
    public void A_Font_Is_More_Than_Its_Name(string declarations, string expected)
    {
        var author = $"#p {{ font-kerning: none; font-stretch: 75%; font-variant-numeric: tabular-nums }} #i {{ {declarations} }}";

        Assert.Equal(expected, $"{Compute("font-kerning", author)} {Compute("font-stretch", author)} {Compute("font-variant-numeric", author)}");
    }

    /// <summary>So it is with the other shorthands that the engine keeps as they are written.</summary>
    [Theory]
    [InlineData("text-wrap-style: balance", "text-wrap: nowrap", "text-wrap-style", "auto")]
    [InlineData("text-wrap-style: balance", "white-space: pre", "text-wrap-style", "balance")]
    [InlineData("text-wrap-style: balance", "all: initial; text-wrap: inherit", "text-wrap-style", "balance")]
    [InlineData("text-wrap-mode: nowrap", "text-wrap: wrap", "text-wrap-mode", "wrap")]
    [InlineData("text-wrap-mode: nowrap", "white-space: normal", "text-wrap-mode", "wrap")]
    [InlineData("white-space-collapse: preserve", "white-space: normal", "white-space-collapse", "collapse")]
    [InlineData("white-space-collapse: preserve", "text-wrap: wrap", "white-space-collapse", "preserve")]
    [InlineData("text-emphasis-color: red", "text-emphasis: dot", "text-emphasis-color", "rgb(0, 0, 0)")]
    [InlineData("-webkit-text-stroke-width: 7px", "-webkit-text-stroke: red", "-webkit-text-stroke-width", "0px")]
    [InlineData("font-synthesis-weight: none", "font-synthesis: weight", "font-synthesis-weight", "auto")]
    [InlineData("marker-end: url(\"#a\")", "marker: none", "marker-end", "none")]
    public void A_Longhand_Is_Not_Inherited_Past_Its_Shorthand(string parents, string own, string property, string expected) =>
        Assert.Equal(expected, Compute(property, $"#p {{ {parents} }} #i {{ {own} }}"));

    /// <summary>A color that is that of the text is inherited as the keyword, and is that of the element's own text then.</summary>
    [Theory]
    [InlineData("caret-color")]
    [InlineData("text-emphasis-color")]
    [InlineData("-webkit-text-fill-color")]
    [InlineData("-webkit-text-stroke-color")]
    [InlineData("fill")]
    [InlineData("stroke")]
    public void A_Color_Of_The_Text_Is_That_Of_The_Elements_Own(string property)
    {
        const string colors = "#p { color: rgb(9, 9, 9) } #i { color: rgb(3, 3, 3) } ";
        Check("rgb(3, 3, 3)", $"#p {{ {property}: currentcolor }}");
        Check("rgb(3, 3, 3)", $"#p {{ {property}: rgb(9, 9, 9) }} #i {{ {property}: currentcolor }}");
        Check("rgb(9, 9, 9)", $"#p {{ {property}: rgb(9, 9, 9) }}");
        if (property is "fill" or "stroke")
            return;

        // The others are so from the start.
        Check("rgb(3, 3, 3)", "");
        Check("rgb(3, 3, 3)", $"#p {{ {property}: rgb(9, 9, 9) }} #i {{ {property}: initial }}");

        void Check(string expected, string author)
        {
            Assert.Equal(expected, Compute(property, colors + author));
            Assert.Equal(expected, Render(property, colors + author));
        }
    }

    /// <summary>A length in em is inherited as what it comes to, and a percentage as it is.</summary>
    [Theory]
    [InlineData("tab-size", "2em", "40px")]
    [InlineData("border-spacing", "1em 2em", "20px 40px")]
    [InlineData("text-underline-offset", "0.5em", "10px")]
    [InlineData("text-underline-offset", "50%", "50%")]
    [InlineData("stroke-width", "0.5em", "10px")]
    [InlineData("stroke-dashoffset", "1em", "20px")]
    [InlineData("stroke-dasharray", "1em, 2em", "20px, 40px")]
    [InlineData("-webkit-text-stroke-width", "0.1em", "2px")]
    [InlineData("-webkit-text-stroke", "0.1em rgb(1, 2, 3)", "2px rgb(1, 2, 3)")]
    [InlineData("hyphenate-character", "\"1em\"", "\"1em\"")]
    public void A_Length_Is_Of_The_Font_That_Declares_It(string property, string value, string expected)
    {
        var (element, engines) = Build($"#p {{ font-size: 20px; {property}: {value} }} #i {{ font-size: 10px }}");

        Assert.All(engines, engine =>
        {
            Assert.Equal(expected, engine.GetComputedStyle(element).GetPropertyValue(property));
            Assert.Equal(expected, engine.GetSparseComputedStyle(element)[property]);
            Assert.Equal(expected, engine.GetCascadedStyle((DomElement)element.ParentNode!)[property]);
        });
    }

    /// <summary>
    /// The <c>dir</c> attribute says what the direction is where nothing is declared. The engine that answers scripts has
    /// no style sheet of a browser that would do it.
    /// </summary>
    [Theory]
    [InlineData("rtl", null, "", "rtl")]
    [InlineData("rtl", "ltr", "", "ltr")]
    [InlineData(null, "RTL", "", "rtl")]
    [InlineData("rtl", "", "", "rtl")]
    [InlineData("rtl", "right", "", "rtl")]
    [InlineData(null, " rtl", "", "ltr")]
    [InlineData("rtl", null, "#p { direction: ltr }", "ltr")]
    [InlineData(null, "rtl", "#i { direction: initial }", "ltr")]
    [InlineData(null, "rtl", "#i { direction: unset }", "ltr")]
    [InlineData(null, "rtl", "#i { direction: revert-layer }", "rtl")]
    [InlineData(null, "ltr", "#p { direction: rtl } #i { direction: inherit }", "rtl")]
    [InlineData(null, "rtl", "#i { all: initial }", "rtl")]
    [InlineData("rtl", null, "#i { all: initial }", "rtl")]
    public void The_Direction_Can_Come_From_An_Attribute(string? parents, string? own, string author, string expected)
    {
        var (element, engines) = Build(author + " #i { margin-inline-start: 3px }");
        if (parents is not null)
            ((DomElement)element.ParentNode!).SetAttribute("dir", parents);
        if (own is not null)
            element.SetAttribute("dir", own);

        Assert.All(engines, engine =>
        {
            // A pseudo-element has no attributes, and what it inherits can be another direction.
            var style = engine.GetComputedStyle(element);
            Assert.Equal(expected, style.GetPropertyValue("direction"));
            Assert.Equal(expected, engine.GetComputedStyle(element, pseudoElement: "::before").GetPropertyValue("direction"));
            Assert.Equal(expected, engine.GetSparseComputedStyle(element).GetValueOrDefault("direction", "ltr"));
            Assert.Equal(expected == "rtl" ? "0px 3px" : "3px 0px",
                $"{style.GetPropertyValue("margin-left")} {style.GetPropertyValue("margin-right")}");
        });
    }

    [Fact]
    public void It_Comes_From_Any_Ancestor_And_Reaches_A_Pseudo_Element()
    {
        var (element, engines) = Build(
            "html { pointer-events: none; list-style: square inside } #p { list-style-type: circle } #i::before { content: ''; tab-size: 3 }");

        Assert.All(engines, engine =>
        {
            foreach (var style in new[] { engine.GetComputedStyle(element), engine.GetComputedStyle(element, pseudoElement: "::before") })
            {
                Assert.Equal("none", style.GetPropertyValue("pointer-events"));
                Assert.Equal("inside", style.GetPropertyValue("list-style-position"));
                Assert.Equal("circle", style.GetPropertyValue("list-style-type"));
            }

            Assert.Equal("3", engine.GetComputedStyle(element, pseudoElement: "::before").GetPropertyValue("tab-size"));
            Assert.Equal("8", engine.GetComputedStyle(element).GetPropertyValue("tab-size"));
        });
    }

    /// <summary>
    /// HtmlBridge takes a property that is not there for one that nobody declares, or looks further up by itself. The
    /// renderer inherits by itself, also what the parent has from an attribute, as the type of a list. That is not known
    /// here.
    /// </summary>
    [Theory]
    [InlineData("inherit")]
    [InlineData("unset")]
    [InlineData("revert")]
    [InlineData("revert-layer")]
    [InlineData("var(--none)")]
    public void The_Other_Styles_Have_Only_What_Is_Declared(string keyword)
    {
        var (element, engines) = Build(
            "#p { user-select: none; list-style-type: disc } " +
            $"#i {{ tab-size: {keyword}; list-style-type: {keyword}; user-select: {keyword} }}");

        Assert.All(engines, engine =>
        {
            foreach (var style in new[] { engine.GetSparseComputedStyle(element), engine.GetSparseComputedStyle(element, sparseInheritance: true) })
            {
                Assert.Equal("none", style["user-select"]);
                Assert.Equal("disc", style["list-style-type"]);
                Assert.False(style.ContainsKey("tab-size"));
                Assert.False(style.ContainsKey("word-break"));
                Assert.False(style.ContainsKey("direction"));
            }

            Assert.False(engine.GetCascadedStyle(element).ContainsKey("tab-size"));
            Assert.False(engine.GetCascadedStyle(element).ContainsKey("list-style-type"));
        });
    }

    /// <summary>
    /// An attribute can set the property on an SVG element, which the engine does not read. HtmlBridge can where the
    /// property is absent.
    /// </summary>
    [Fact]
    public void An_Svg_Element_Has_Only_Its_Own_For_HtmlBridge()
    {
        var (element, engines) = Build("#p { text-anchor: middle; stroke-width: 3px } text { stroke-width: 9px; paint-order: revert-layer }");
        var text = element.OwnerDocument!.CreateElementNS(DomNamespaces.Svg, "text");
        element.AppendChild(text);

        Assert.All(engines, engine =>
        {
            Assert.Equal("middle", engine.GetComputedStyle(text).GetPropertyValue("text-anchor"));
            Assert.Equal("middle", engine.GetSparseComputedStyle(text)["text-anchor"]);

            var style = engine.GetSparseComputedStyle(text, sparseInheritance: true);
            Assert.False(style.ContainsKey("text-anchor"));
            Assert.False(style.ContainsKey("paint-order"));
            Assert.Equal("9px", style["stroke-width"]);
        });
    }

    /// <summary>
    /// The renderer takes a <c>currentcolor</c> that it does not know for black. So it does not get it where the color is
    /// that of the text anyway, as in a component that starts with <c>all: initial</c>.
    /// </summary>
    [Theory]
    [InlineData("", "all: initial", false)]
    [InlineData("", "-webkit-text-fill-color: initial", false)]
    [InlineData("-webkit-text-fill-color: red", "all: initial", true)]
    [InlineData("-webkit-text-fill-color: red", "-webkit-text-fill-color: initial", true)]
    public void The_Renderer_Gets_The_Color_Of_The_Text_Only_In_Place_Of_Another(string parents, string own, bool expected)
    {
        var (element, engines) = Build($"#p {{ {parents} }} #i {{ {own} }}");

        Assert.All(engines, engine => Assert.Equal(expected ? "currentcolor" : null,
            engine.GetCascadedStyle(element).GetValueOrDefault("-webkit-text-fill-color")));
    }

    /// <summary>
    /// A font size in a function of several units is worked out by the renderer, and so is one that is relative to it. What
    /// inherits it inherits what it comes to. It got the size as the parent has it in its style, and the renderer took that
    /// for a declaration of its own: with <c>calc(1em + 4px)</c> in 16px text, <c>inherit</c> was 24px and not 20px.
    /// </summary>
    [Theory]
    [InlineData("#p { font-size: calc(1em + 4px) }")]
    [InlineData("#p { font-size: max(1rem, 2vw) }")]
    [InlineData("#p { font: calc(1rem + 1vw)/2 serif }")]
    [InlineData("html { font-size: calc(1rem + 1vw) }")]
    [InlineData("html { font-size: calc(1rem + 1vw) } #p { font-size: 2em }")]
    [InlineData("html { font-size: calc(1rem + 1vw) } #p { font-size: 150% }")]
    [InlineData("html { font-size: calc(1rem + 1vw) } #p { font-size: 2rem }")]
    [InlineData("html { font-size: calc(1rem + 1vw) } #p { font-size: larger }")]
    [InlineData("html { font-size: calc(1rem + 1vw) } #p { font-size: inherit }")]
    [InlineData("#p { font-size: 3ex }")] // It takes the font to know it.
    public void The_Renderer_Inherits_A_Font_Size_That_Is_Not_Known_In_Px(string parents)
    {
        foreach (var own in new[]
        {
            "font-size: inherit", "font-size: INHERIT", "font-size: unset", "font-size: revert", "font-size: revert-layer",
            "font-size: var(--none)", "font: inherit", "font: unset", "font-size: 9px; all: unset", "font-size: 9px; all: inherit",
        })
        {
            var (element, engines) = Build($"{parents} #i, #i::before {{ content: ''; {own} }}");

            Assert.All(engines, engine =>
            {
                Assert.Equal("inherit", engine.GetCascadedStyle(element)["font-size"]);

                // The renderer puts the text of the parent in the place of the keyword for these, which have inherited by then.
                Assert.False(engine.GetCascadedStyle(element, "::before").ContainsKey("font-size"));

                // Scripts read what the parent has in its style, and so does HtmlBridge, which resolves `inherit` itself.
                var parent = (DomElement)element.ParentNode!;
                Assert.Equal(engine.GetComputedStyle(parent).GetPropertyValue("font-size"),
                    engine.GetComputedStyle(element).GetPropertyValue("font-size"));
                Assert.Equal(own.Contains("inherit", StringComparison.OrdinalIgnoreCase)
                        ? "inherit"
                        : engine.GetSparseComputedStyle(parent, sparseInheritance: true)["font-size"],
                    engine.GetSparseComputedStyle(element, sparseInheritance: true)["font-size"], ignoreCase: true);
            });
        }
    }

    /// <summary>A size that is known is given in its place, and one that is declared as it is written.</summary>
    [Theory]
    [InlineData("#p { font-size: 20px }", "font-size: inherit", "20px")]
    [InlineData("#p { font-size: 2em }", "font-size: unset", "32px")]
    [InlineData("#p { font-size: calc(10px * 2) }", "font: inherit", "20px")]
    [InlineData("html { font-size: calc(1rem + 1vw) } #p { font-size: 15pt }", "font-size: revert", "20px")]
    [InlineData("html { font-size: calc(1rem + 1vw) } #p { font-size: large }", "font-size: inherit", "large")]
    [InlineData("", "font-size: inherit", "16px")]
    [InlineData("#p { font-size: calc(1em + 4px) }", "font-size: initial", "16px")]
    [InlineData("#p { font-size: calc(1em + 4px) }", "font-size: calc(1em + 4px)", "calc(1em + 4px)")]
    [InlineData("#p { font-size: calc(1em + 4px) }", "font-size: 2em", "2em")]
    [InlineData("#p { font-size: calc(1em + 4px) }", "color: red", null)]
    [InlineData("#p { font-size: calc(1em + 4px) }", "all: unset", null)]
    public void The_Renderer_Gets_Any_Other_Font_Size_As_It_Is(string parents, string own, string? expected)
    {
        var (element, engines) = Build($"{parents} #i, #i::before {{ content: ''; {own} }}");

        Assert.All(engines, engine =>
        {
            Assert.Equal(expected, engine.GetCascadedStyle(element).GetValueOrDefault("font-size"));
            Assert.Equal(expected, engine.GetCascadedStyle(element, "::before").GetValueOrDefault("font-size"));
        });
    }

    /// <summary>The root has nothing to inherit, and the size that a function has there is its own.</summary>
    [Fact]
    public void The_Font_Size_Of_The_Root()
    {
        foreach (var (own, expected) in new[] { ("inherit", null), ("unset", "16px"), ("calc(1rem + 1vw)", "calc(1rem + 1vw)") })
        {
            var (element, engines) = Build($"html {{ font-size: {own} }}");
            Assert.All(engines, engine =>
                Assert.Equal(expected, engine.GetCascadedStyle(element.OwnerDocument!.DocumentElement!).GetValueOrDefault("font-size")));
        }
    }

    [Fact]
    public void All_Of_A_Style_Has_The_Initial_Values_Too()
    {
        var (element, engines) = Build("#p { pointer-events: none } #i { color: rgb(3, 3, 3); quotes: none }");

        Assert.All(engines, engine =>
        {
            var style = engine.GetComputedStyle(element);
            var all = style.Properties.ToDictionary(StringComparer.OrdinalIgnoreCase);
            Assert.All(all, property => Assert.Equal(style.GetPropertyValue(property.Key), property.Value));
            Assert.All(CssComputedDefaults.InitialValues.Keys, name => Assert.True(all.ContainsKey(name), name));
            Assert.Equal(["none", "none", "normal", "rgb(3, 3, 3)"],
                new[] { "pointer-events", "quotes", "word-break", "caret-color" }.Select(name => all[name]));
        });
    }

    /// <summary>The style of the parent is computed for its child first, and kept.</summary>
    [Fact]
    public void A_Parent_Has_The_Initial_Values_Too()
    {
        var (element, engines) = Build("#i { word-break: break-all }");

        Assert.All(engines, engine =>
        {
            Assert.Equal("break-all", engine.GetComputedStyle(element).GetPropertyValue("word-break"));
            Assert.Equal("normal", engine.GetComputedStyle((DomElement)element.ParentNode!).GetPropertyValue("word-break"));
        });
    }

    /// <summary>A style that is not the engine's has what it is made of, and nothing else.</summary>
    [Fact]
    public void A_Style_Of_Others_Has_No_Initial_Values()
    {
        var style = new CssComputedStyle(new Dictionary<string, string> { ["quotes"] = "none" });

        Assert.Equal("quotes", Assert.Single(style.Properties).Key);
        Assert.Equal("", style.GetPropertyValue("pointer-events"));
        Assert.Equal("", CssComputedStyle.Empty.GetPropertyValue("pointer-events"));
    }

    [Theory]
    [InlineData("class", "on", "pointer-events", "none")]
    [InlineData("style", "list-style: none", "list-style-type", "none")]
    [InlineData("dir", "rtl", "direction", "rtl")]
    public void A_Change_Of_The_Parent_Is_Seen(string attribute, string value, string property, string expected)
    {
        var (element, engines) = Build(".on { pointer-events: none }");

        Assert.All(engines, engine =>
        {
            var parent = (DomElement)element.ParentNode!;
            var initial = CssComputedDefaults.InitialValues[property];
            Assert.Equal(initial, engine.GetComputedStyle(element).GetPropertyValue(property));
            parent.SetAttribute(attribute, value);
            Assert.Equal(expected, engine.GetComputedStyle(element).GetPropertyValue(property));
            parent.RemoveAttribute(attribute);
            Assert.Equal(initial, engine.GetComputedStyle(element).GetPropertyValue(property));
        });
    }

    /// <summary>
    /// The host is asked for the state of an element while the style of that is computed. It can change the style sheets
    /// then, and so can another thread.
    /// </summary>
    [Fact]
    public void The_Style_Sheets_Can_Change_In_Between()
    {
        var (element, _) = Build("");
        var host = new ChangingHost();
        var engine = new CssStyleEngine(host);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("#i:hover { order: 3 }"));
        host.Change = () => engine.AddStyleSheet(new CssParser().ParseStyleSheet("#i { tab-size: 3 }"));

        engine.GetComputedStyle(element);
        Assert.Null(host.Change);
        Assert.Equal("3", engine.GetComputedStyle(element).GetPropertyValue("tab-size"));
    }

    [Fact]
    public void Shorthands_Of_Others_Are_Taken_Apart_Alike()
    {
        var declarations = new Dictionary<string, string> { ["list-style"] = "none inside", ["list-style-type"] = "circle" };
        CssStyleEngine.ExpandShorthands(declarations);

        Assert.Equal("inside", declarations["list-style-position"]);
        Assert.Equal("none", declarations["list-style-image"]);
        Assert.Equal("circle", declarations["list-style-type"]);
        Assert.Equal("none inside", declarations["list-style"]);
    }

    /// <summary>
    /// The value of <paramref name="property"/> on <c>#i</c>, a child of <c>#p</c>, for a script and for the layout code of
    /// HtmlBridge. That has the two sparse styles. In one it finds an <c>inherit</c> as it is, and looks further up.
    /// </summary>
    private static string Compute(string property, string author)
    {
        var (element, engines) = Build(author);
        return Assert.Single(engines.SelectMany(engine => new[]
        {
            Read(property, engine.GetComputedStyle(element).GetPropertyValue),
            Read(property, engine.GetSparseComputedStyle(element).GetValueOrDefault),
            Read(property, name => Ancestry(element)
                .Select(ancestor => engine.GetSparseComputedStyle(ancestor, sparseInheritance: true).GetValueOrDefault(name))
                .FirstOrDefault(static value => value != "inherit")),
        }).Distinct());
    }

    /// <summary>
    /// The value of <paramref name="property"/> that the renderer has for <c>#i</c>. It inherits what is not there, and takes
    /// a <c>list-style</c> apart by itself.
    /// </summary>
    private static string Render(string property, string author)
    {
        var (element, engines) = Build(author);
        return Assert.Single(engines.Select(engine => Read(property, name => Ancestry(element)
            .Select(ancestor =>
            {
                var style = new Dictionary<string, string>(engine.GetCascadedStyle(ancestor));
                CssStyleEngine.ExpandShorthands(style);
                return style.GetValueOrDefault(name);
            })
            .FirstOrDefault(static value => value is not null))).Distinct());
    }

    /// <summary>
    /// What a style has for a property, or its initial value. If that is the color of the text, it is that. The engine
    /// writes the initial weight of a font as <c>normal</c> only if nobody declares one.
    /// </summary>
    private static string Read(string property, Func<string, string?> style)
    {
        var initial = CssComputedDefaults.InitialValues[property];
        var value = style(property) ?? (property.EndsWith("-color") && initial == "rgb(0, 0, 0)" ? "currentcolor" : initial);
        return value == "currentcolor" ? style("color") ?? "rgb(0, 0, 0)"
            : value == "normal" && property == "font-weight" ? "400"
            : value;
    }

    private static IEnumerable<DomElement> Ancestry(DomElement? element)
    {
        for (; element is not null; element = element.ParentNode as DomElement)
            yield return element;
    }

    /// <summary>The element, and an engine that uses the rule index and one that does not.</summary>
    private static (DomElement Element, CssStyleEngine[] Engines) Build(string author)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var parent = document.CreateElement("div");
        parent.Id = "p";
        html.AppendChild(parent);
        var element = document.CreateElement("div");
        element.Id = "i";
        parent.AppendChild(element);

        return (element, [Engine(useRuleIndex: true), Engine(useRuleIndex: false)]);

        CssStyleEngine Engine(bool useRuleIndex)
        {
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(author));
            return engine;
        }
    }

    private sealed class ChangingHost : ICssSelectorStateProvider
    {
        public Action? Change { get; set; }

        public CssUserActionState GetUserActionState(DomElement element)
        {
            var change = Change;
            Change = null;
            change?.Invoke();
            return CssUserActionState.None;
        }
    }
}
