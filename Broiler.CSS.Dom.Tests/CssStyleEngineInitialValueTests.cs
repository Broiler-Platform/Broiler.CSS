using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A property that nobody declares has its initial value in a computed style (CSS Cascade 5 §7.1).
/// <para>
/// REGRESSION GUARD: the engine knew that of 216 of the 480 properties that Chromium lists for an element. For the others,
/// such as <c>order</c>, <c>flex-grow</c> and <c>transition-duration</c>, a script got nothing.
/// </para>
/// </summary>
/// <remarks>
/// Every expectation is Chromium 159's, but for three: an <c>inherit</c> does nothing there for <c>content</c>, nor does
/// <c>all: inherit</c> for <c>animation-trigger</c> and <c>baseline-source</c>. The inherited properties are in
/// <see cref="CssStyleEngineInheritanceTests"/>.
/// </remarks>
public sealed class CssStyleEngineInitialValueTests
{
    // The other properties that Chromium lists, each with a value and with the initial one. Not here are the four sizes and
    // display. An overlay cannot be declared.
    private const string Table = """
        align-content | center | normal
        align-items | center | normal
        align-self | center | auto
        alignment-baseline | baseline | auto
        anchor-name | --a | none
        anchor-scope | --a | none
        animation-composition | add | replace
        animation-delay | 3s | 0s
        animation-direction | reverse | normal
        animation-duration | 3s | 0s
        animation-fill-mode | forwards | none
        animation-iteration-count | 3 | 1
        animation-name | a | none
        animation-play-state | paused | running
        animation-range-end | 7px | normal
        animation-range-start | 7px | normal
        animation-timeline | --a | auto
        animation-timing-function | linear | ease
        animation-trigger | --t play | none
        appearance | auto | none
        aspect-ratio | 1 / 3 | auto
        backdrop-filter | url("#a") | none
        backface-visibility | hidden | visible
        background-attachment | fixed | scroll
        background-blend-mode | overlay | normal
        background-clip | padding-box | border-box
        background-color | rgb(1, 2, 3) | rgba(0, 0, 0, 0)
        background-image | url("#a") | none
        background-origin | border-box | padding-box
        background-position | 7px 9px | 0% 0%
        background-repeat | round | repeat
        background-size | 7px 9px | auto
        baseline-shift | 7px | 0px
        baseline-source | first | auto
        border-block-end-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        border-block-end-style | hidden | none
        border-block-end-width | 7px | 0px
        border-block-start-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        border-block-start-style | hidden | none
        border-block-start-width | 7px | 0px
        border-bottom-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        border-bottom-left-radius | 7px | 0px
        border-bottom-right-radius | 7px | 0px
        border-bottom-style | hidden | none
        border-bottom-width | 7px | 0px
        border-end-end-radius | 7px | 0px
        border-end-start-radius | 7px | 0px
        border-image-outset | 3 | 0
        border-image-repeat | round | stretch
        border-image-slice | 3 | 100%
        border-image-source | url("#a") | none
        border-image-width | 3 | 1
        border-inline-end-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        border-inline-end-style | hidden | none
        border-inline-end-width | 7px | 0px
        border-inline-start-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        border-inline-start-style | hidden | none
        border-inline-start-width | 7px | 0px
        border-left-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        border-left-style | hidden | none
        border-left-width | 7px | 0px
        border-right-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        border-right-style | hidden | none
        border-right-width | 7px | 0px
        border-shape | path("M 0 0 L 9 9") | none
        border-start-end-radius | 7px | 0px
        border-start-start-radius | 7px | 0px
        border-top-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        border-top-left-radius | 7px | 0px
        border-top-right-radius | 7px | 0px
        border-top-style | hidden | none
        border-top-width | 7px | 0px
        bottom | 7px | auto
        box-decoration-break | clone | slice
        box-shadow | rgb(1, 2, 3) 3px 3px 0px 0px | none
        box-sizing | border-box | content-box
        break-after | left | auto
        break-before | left | auto
        break-inside | avoid | auto
        buffered-rendering | static | auto
        clear | left | none
        clip | rect(1px, 2px, 3px, 4px) | auto
        clip-path | url("#a") | none
        column-count | 3 | auto
        column-fill | auto | balance
        column-gap | 7px | normal
        column-height | 7px | auto
        column-rule-break | none | normal
        column-rule-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        column-rule-inset-cap-end | 7px | 0px
        column-rule-inset-cap-start | 7px | 0px
        column-rule-inset-junction-end | 7px | 0px
        column-rule-inset-junction-start | 7px | 0px
        column-rule-style | hidden | none
        column-rule-visibility-items | all | normal
        column-rule-width | 7px | 3px
        column-span | all | none
        column-width | 7px | auto
        column-wrap | nowrap | auto
        contain | strict | none
        contain-intrinsic-block-size | 7px | none
        contain-intrinsic-height | 7px | none
        contain-intrinsic-inline-size | 7px | none
        contain-intrinsic-size | 7px | none
        contain-intrinsic-width | 7px | none
        container-name | a | none
        container-type | size | normal
        content | "a" | normal
        content-visibility | hidden | visible
        corner-bottom-left-shape | superellipse(3) | superellipse(1)
        corner-bottom-right-shape | superellipse(3) | superellipse(1)
        corner-end-end-shape | superellipse(3) | superellipse(1)
        corner-end-start-shape | superellipse(3) | superellipse(1)
        corner-start-end-shape | superellipse(3) | superellipse(1)
        corner-start-start-shape | superellipse(3) | superellipse(1)
        corner-top-left-shape | superellipse(3) | superellipse(1)
        corner-top-right-shape | superellipse(3) | superellipse(1)
        counter-increment | a 3 | none
        counter-reset | a 3 | none
        counter-set | a 3 | none
        cx | 7px | 0px
        cy | 7px | 0px
        d | path("M 0 0 L 9 9") | none
        field-sizing | content | fixed
        filter | url("#a") | none
        flex-basis | 7px | auto
        flex-direction | column | row
        flex-grow | 3 | 0
        flex-line-count | 3 | 1
        flex-shrink | 3 | 1
        flex-wrap | wrap | nowrap
        float | left | none
        flood-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        flood-opacity | 0.5 | 1
        frame-sizing | content-width | auto
        grid-auto-columns | 7px | auto
        grid-auto-flow | dense | row
        grid-auto-rows | 7px | auto
        grid-column-end | 3 | auto
        grid-column-start | 3 | auto
        grid-row-end | 3 | auto
        grid-row-start | 3 | auto
        grid-template-areas | "a" | none
        grid-template-columns | 7px | none
        grid-template-rows | 7px | none
        initial-letter | 3 | normal
        inset-block-end | 7px | auto
        inset-block-start | 7px | auto
        inset-inline-end | 7px | auto
        inset-inline-start | 7px | auto
        interest-delay-end | 3s | normal
        interest-delay-start | 3s | normal
        isolation | isolate | auto
        justify-content | center | normal
        justify-items | center | normal
        justify-self | center | auto
        left | 7px | auto
        lighting-color | rgb(1, 2, 3) | rgb(255, 255, 255)
        margin-block-end | 7px | 0px
        margin-block-start | 7px | 0px
        margin-bottom | 7px | 0px
        margin-inline-end | 7px | 0px
        margin-inline-start | 7px | 0px
        margin-left | 7px | 0px
        margin-right | 7px | 0px
        margin-top | 7px | 0px
        margin-trim | block | none
        mask-clip | padding-box | border-box
        mask-composite | subtract | add
        mask-image | url("#a") | none
        mask-mode | alpha | match-source
        mask-origin | padding-box | border-box
        mask-position | 7px 9px | 0% 0%
        mask-repeat | round | repeat
        mask-size | 7px 9px | auto
        mask-type | alpha | luminance
        max-block-size | 7px | none
        max-height | 7px | none
        max-inline-size | 7px | none
        max-width | 7px | none
        min-block-size | 7px | 0px
        min-height | 7px | 0px
        min-inline-size | 7px | 0px
        min-width | 7px | 0px
        mix-blend-mode | overlay | normal
        object-fit | cover | fill
        object-position | 7px 9px | 50% 50%
        object-view-box | inset(3px) | none
        offset-anchor | 7px 9px | auto
        offset-distance | 7px | 0px
        offset-path | url("#a") | none
        offset-position | 7px 9px | normal
        offset-rotate | 7deg | auto 0deg
        opacity | 0.5 | 1
        order | 3 | 0
        outline-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        outline-offset | 7px | 0px
        outline-style | solid | none
        outline-width | 7px | 3px
        overflow-anchor | none | auto
        overflow-block | auto | visible
        overflow-clip-margin | 7px | 0px
        overflow-inline | auto | visible
        overflow-x | auto | visible
        overflow-y | auto | visible
        overlay | - | none
        overscroll-behavior-block | none | auto
        overscroll-behavior-inline | none | auto
        overscroll-behavior-x | none | auto
        overscroll-behavior-y | none | auto
        padding-block-end | 7px | 0px
        padding-block-start | 7px | 0px
        padding-bottom | 7px | 0px
        padding-inline-end | 7px | 0px
        padding-inline-start | 7px | 0px
        padding-left | 7px | 0px
        padding-right | 7px | 0px
        padding-top | 7px | 0px
        perspective | 7px | none
        position | absolute | static
        position-anchor | --a | normal
        position-area | left bottom | none
        position-try-fallbacks | --a | none
        position-try-order | most-width | normal
        position-visibility | always | anchor-visible
        r | 7px | 0px
        reading-flow | grid-rows | normal
        reading-order | 3 | 0
        resize | both | none
        right | 7px | auto
        rotate | 7deg | none
        row-gap | 7px | normal
        row-rule-break | none | normal
        row-rule-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        row-rule-inset-cap-end | 7px | 0px
        row-rule-inset-cap-start | 7px | 0px
        row-rule-inset-junction-end | 7px | 0px
        row-rule-inset-junction-start | 7px | 0px
        row-rule-style | hidden | none
        row-rule-visibility-items | all | normal
        row-rule-width | 7px | 3px
        rule-overlap | column-over-row | row-over-column
        rx | 7px | auto
        ry | 7px | auto
        scale | 3 | none
        scroll-axis-lock | none | auto
        scroll-behavior | smooth | auto
        scroll-initial-target | nearest | none
        scroll-margin-block-end | 7px | 0px
        scroll-margin-block-start | 7px | 0px
        scroll-margin-bottom | 7px | 0px
        scroll-margin-inline-end | 7px | 0px
        scroll-margin-inline-start | 7px | 0px
        scroll-margin-left | 7px | 0px
        scroll-margin-right | 7px | 0px
        scroll-margin-top | 7px | 0px
        scroll-marker-group | before links | none
        scroll-padding-block-end | 7px | auto
        scroll-padding-block-start | 7px | auto
        scroll-padding-bottom | 7px | auto
        scroll-padding-inline-end | 7px | auto
        scroll-padding-inline-start | 7px | auto
        scroll-padding-left | 7px | auto
        scroll-padding-right | 7px | auto
        scroll-padding-top | 7px | auto
        scroll-snap-align | start end | none
        scroll-snap-stop | always | normal
        scroll-snap-type | x mandatory | none
        scroll-target-group | auto | none
        scroll-timeline-axis | inline | block
        scroll-timeline-name | --a | none
        scrollbar-gutter | stable | auto
        scrollbar-width | none | auto
        shape-image-threshold | 0.5 | 0
        shape-margin | 7px | 0px
        shape-outside | url("#a") | none
        stop-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        stop-opacity | 0.5 | 1
        table-layout | fixed | auto
        text-box-trim | trim-start | none
        text-decoration | underline | none
        text-decoration-color | rgb(1, 2, 3) | rgb(0, 0, 0)
        text-decoration-inset | 7px | 0px
        text-decoration-line | underline | none
        text-decoration-style | dotted | solid
        text-decoration-thickness | 7px | auto
        text-overflow | ellipsis | clip
        timeline-scope | --a | none
        timeline-trigger-activation-range-end | 7px | normal
        timeline-trigger-activation-range-start | 7px | normal
        timeline-trigger-active-range-end | 7px | auto
        timeline-trigger-active-range-start | 7px | auto
        timeline-trigger-name | --a | none
        timeline-trigger-source | --a | auto
        top | 7px | auto
        touch-action | none | auto
        transform | matrix(1, 0, 0, 1, 3, 0) | none
        transform-box | border-box | view-box
        transform-style | preserve-3d | flat
        transition-behavior | allow-discrete | normal
        transition-delay | 3s | 0s
        transition-duration | 3s | 0s
        transition-property | opacity | all
        transition-timing-function | linear | ease
        translate | 7px | none
        trigger-scope | --a | none
        unicode-bidi | embed | normal
        vector-effect | non-scaling-stroke | none
        vertical-align | 7px | baseline
        view-timeline-axis | inline | block
        view-timeline-inset | 7px | auto
        view-timeline-name | --a | none
        view-transition-class | a | none
        view-transition-group | a | normal
        view-transition-name | a | none
        view-transition-scope | all | none
        will-change | opacity | auto
        x | 7px | 0px
        y | 7px | 0px
        z-index | 3 | auto
        zoom | 3 | 1
        -webkit-border-image | url("http://x.test/a") 3 fill / 4px / 5px round | none
        -webkit-box-align | center | stretch
        -webkit-box-decoration-break | clone | slice
        -webkit-box-direction | reverse | normal
        -webkit-box-flex | 3 | 0
        -webkit-box-ordinal-group | 3 | 1
        -webkit-box-orient | vertical | horizontal
        -webkit-box-pack | center | start
        -webkit-box-reflect | below 3px none | none
        -webkit-line-clamp | 3 | none
        -webkit-mask-box-image | url("http://x.test/a") 3 fill / 4px / 5px round | none
        -webkit-mask-box-image-outset | 3 | 0
        -webkit-mask-box-image-repeat | round | stretch
        -webkit-mask-box-image-slice | 3 | 0 fill
        -webkit-mask-box-image-source | url("#a") | none
        -webkit-mask-box-image-width | 3 | auto
        -webkit-mask-position-x | 7px | 0%
        -webkit-mask-position-y | 7px | 0%
        -webkit-user-drag | none | auto
        """;

    public static TheoryData<string, string, string> Properties
    {
        get
        {
            var rows = new TheoryData<string, string, string>();
            foreach (var row in Table.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var cells = row.Split(" | ");
                rows.Add(cells[0], cells[1], cells[2]);
            }

            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void A_Property_Has_Its_Initial_Value(string property, string value, string initial)
    {
        Check(initial, "");

        // The style sheet of a browser says this about a block.
        Assert.Equal(property == "unicode-bidi" ? "isolate" : initial, Compute(property, "", "div"));
        if (property == "overlay")
            return;

        // No child has it from its parent, but for one that asks for it.
        Check(initial, $"#p {{ {property}: {value} }}");
        Check(value, $"#p {{ {property}: {value} }} #i {{ {property}: inherit }}");
        Check(value, $"#i {{ {property}: {value} }}");
        foreach (var keyword in new[] { "initial", "unset", "revert", "revert-layer", "var(--none)" })
            Check(initial, $"#p {{ {property}: {value} }} #i {{ {property}: {value}; {property}: {keyword} }}");

        // This is not one of the properties that `all` sets.
        var isSetByAll = property != "unicode-bidi";
        Check(initial, $"#p {{ {property}: {value} }} #i {{ all: initial }}");
        Check(isSetByAll ? value : initial, $"#p {{ {property}: {value} }} #i {{ all: inherit }}");
        Check(isSetByAll ? initial : value, $"#i {{ {property}: {value}; all: unset }}");

        void Check(string expected, string author) => Assert.Equal((author, expected), (author, Compute(property, author)));
    }

    /// <summary>
    /// The table and that of the inherited properties have all that the engine knows, but for the shorthands, which Chromium
    /// does not list, and those that are named above.
    /// </summary>
    [Fact]
    public void The_Table_Is_That_Of_The_Engine()
    {
        string[] others =
        [
            "display", "width", "height", "inline-size", "block-size", "margin", "padding", "border-width", "border-style",
            "border-color", "border-radius", "overflow", "overscroll-behavior",
        ];
        var known = StyleOf("").Properties.Select(static entry => entry.Key);

        Assert.Equal(Properties.Select(static row => row.Data.Item1).Concat(others).Order(),
            known.Except(CssComputedDefaults.InheritedProperties).Order());
    }

    /// <summary>
    /// HtmlBridge and the renderer take a property that is there for one that somebody declares. HtmlBridge looks at
    /// <c>flex-flow</c> only if there is no <c>flex-direction</c>. That goes for one that a keyword resets, too.
    /// </summary>
    [Fact]
    public void The_Other_Styles_Do_Not_Have_It()
    {
        var names = CssComputedDefaults.OnDemand.Keys.ToArray();
        foreach (var value in new[] { null, "initial", "unset", "revert", "revert-layer", "inherit", "var(--none)" })
        {
            var (element, engine) = Build(value is null ? "" : $"#i {{ {string.Concat(names.Select(name => $"{name}: {value};"))} }}");
            Assert.DoesNotContain(engine.GetSparseComputedStyle(element).Keys, names.Contains);
            Assert.DoesNotContain(engine.GetCascadedStyle(element).Keys, names.Contains);

            // It leaves an `inherit` to HtmlBridge.
            var sparse = engine.GetSparseComputedStyle(element, sparseInheritance: true);
            Assert.DoesNotContain(sparse, entry => names.Contains(entry.Key) && entry.Value != "inherit");
        }
    }

    /// <summary>These are hundreds, and every element of a page has a style. So that has none of them, but finds them.</summary>
    [Fact]
    public void No_Style_Has_A_Copy()
    {
        var map = StyleOf("").AsMap();

        Assert.True(map.Count < 80, $"{map.Count}");
        Assert.DoesNotContain(map.Keys, CssComputedDefaults.OnDemand.ContainsKey);
    }

    /// <summary>
    /// The engine does not take these declarations apart. So it does not know what they make of the
    /// <paramref name="longhands"/>, and says nothing. The initial value would be wrong.
    /// </summary>
    [Theory]
    [InlineData("animation: a 2s", "animation-delay animation-direction animation-duration animation-fill-mode animation-iteration-count animation-name animation-play-state animation-timing-function")]
    [InlineData("-webkit-animation: a 2s", "animation-duration animation-name")]
    [InlineData("animation-range: entry 10% exit 20%", "animation-range-end animation-range-start")]
    [InlineData("animation-timeline: scroll()", "animation-duration")]
    [InlineData("app-region: drag", "window-drag")]
    [InlineData("window-drag: move", "app-region")]
    [InlineData("border-image: url(a) 3 / 4px / 5px round", "border-image-outset border-image-repeat border-image-slice border-image-source border-image-width -webkit-border-image")]
    [InlineData("border-image-source: url(a)", "-webkit-border-image")]
    [InlineData("box-decoration-break: clone", "-webkit-box-decoration-break")]
    [InlineData("column-rule: 7px solid red", "column-rule-color column-rule-style column-rule-width")]
    [InlineData("column-rule-inset: 7px", "column-rule-inset-cap-end column-rule-inset-cap-start column-rule-inset-junction-end column-rule-inset-junction-start")]
    [InlineData("column-rule-inset-cap: 7px", "column-rule-inset-cap-end column-rule-inset-cap-start")]
    [InlineData("columns: 2 7px", "column-count column-height column-width")]
    [InlineData("contain-intrinsic-size: 7px", "contain-intrinsic-block-size contain-intrinsic-height contain-intrinsic-inline-size contain-intrinsic-width")]
    [InlineData("contain-intrinsic-width: 7px", "contain-intrinsic-size")]
    [InlineData("contain-intrinsic-block-size: 7px", "contain-intrinsic-size")]
    [InlineData("content-visibility: auto", "contain-intrinsic-block-size contain-intrinsic-height contain-intrinsic-inline-size contain-intrinsic-size contain-intrinsic-width")]
    [InlineData("corner-shape: bevel", "corner-bottom-left-shape corner-bottom-right-shape corner-end-end-shape corner-end-start-shape corner-start-end-shape corner-start-start-shape corner-top-left-shape corner-top-right-shape")]
    [InlineData("corner-top-shape: bevel", "corner-start-start-shape corner-start-end-shape corner-top-left-shape corner-top-right-shape")]
    [InlineData("corner-block-end-shape: bevel", "corner-bottom-left-shape corner-bottom-right-shape corner-end-end-shape corner-end-start-shape")]
    [InlineData("corner-top-left-shape: bevel", "corner-start-start-shape")]
    [InlineData("corner-start-start-shape: bevel", "corner-top-left-shape")]
    [InlineData("flex: 1", "flex-basis flex-grow flex-shrink")]
    [InlineData("--f: 1; flex: var(--f)", "flex-basis flex-grow flex-shrink")]
    [InlineData("flex-flow: column wrap", "flex-direction flex-wrap")]
    [InlineData("gap: 7px", "column-gap row-gap")]
    [InlineData("grid-gap: 7px", "column-gap row-gap")]
    [InlineData("grid-column-gap: 7px", "column-gap")]
    [InlineData("grid-row-gap: 7px", "row-gap")]
    [InlineData("grid: auto-flow dense 3px / 9px", "grid-auto-columns grid-auto-flow grid-auto-rows grid-template-areas grid-template-columns grid-template-rows")]
    [InlineData("grid-area: 1 / 2 / 3 / 4", "grid-column-end grid-column-start grid-row-end grid-row-start")]
    [InlineData("grid-column: 1 / 3", "grid-column-end grid-column-start")]
    [InlineData("grid-row: 1 / 3", "grid-row-end grid-row-start")]
    [InlineData("grid-template: 3px / 4px", "grid-template-areas grid-template-columns grid-template-rows")]
    [InlineData("interest-delay: 1s 2s", "interest-delay-end interest-delay-start")]
    [InlineData("mask: url(a) 3px 4px / 5px 6px no-repeat content-box padding-box subtract alpha", "mask-clip mask-composite mask-image mask-mode mask-origin mask-position mask-repeat mask-size -webkit-mask-position-x -webkit-mask-position-y")]
    [InlineData("mask-position: 3px 4px", "-webkit-mask-position-x -webkit-mask-position-y")]
    [InlineData("-webkit-mask-position-x: 3px", "mask-position")]
    [InlineData("-webkit-mask-position-y: 3px", "mask-position")]
    [InlineData("offset: 3px 4px ray(45deg)", "offset-anchor offset-distance offset-path offset-position offset-rotate")]
    [InlineData("page-break-after: always", "break-after")]
    [InlineData("page-break-before: always", "break-before")]
    [InlineData("page-break-inside: avoid", "break-inside")]
    [InlineData("-webkit-column-break-after: always", "break-after")]
    [InlineData("-webkit-column-break-before: always", "break-before")]
    [InlineData("-webkit-column-break-inside: avoid", "break-inside")]
    [InlineData("place-content: center", "align-content justify-content")]
    [InlineData("place-items: center", "align-items justify-items")]
    [InlineData("place-self: center", "align-self justify-self")]
    [InlineData("position-try: most-width flip-block", "position-try-fallbacks position-try-order")]
    [InlineData("row-rule: 7px solid red", "row-rule-color row-rule-style row-rule-width")]
    [InlineData("row-rule-inset-end: 7px", "row-rule-inset-cap-end row-rule-inset-junction-end")]
    [InlineData("rule: 7px solid red", "column-rule-color column-rule-style column-rule-width row-rule-color row-rule-style row-rule-width")]
    [InlineData("rule-break: none", "column-rule-break row-rule-break")]
    [InlineData("rule-color: red", "column-rule-color row-rule-color")]
    [InlineData("rule-inset: 7px", "column-rule-inset-cap-end column-rule-inset-cap-start column-rule-inset-junction-end column-rule-inset-junction-start row-rule-inset-cap-end row-rule-inset-cap-start row-rule-inset-junction-end row-rule-inset-junction-start")]
    [InlineData("rule-inset-junction: 7px", "column-rule-inset-junction-end column-rule-inset-junction-start row-rule-inset-junction-end row-rule-inset-junction-start")]
    [InlineData("rule-inset-start: 7px", "column-rule-inset-cap-start column-rule-inset-junction-start row-rule-inset-cap-start row-rule-inset-junction-start")]
    [InlineData("rule-style: solid", "column-rule-style row-rule-style")]
    [InlineData("rule-visibility-items: all", "column-rule-visibility-items row-rule-visibility-items")]
    [InlineData("rule-width: 7px", "column-rule-width row-rule-width")]
    [InlineData("scroll-margin: 7px", "scroll-margin-block-end scroll-margin-block-start scroll-margin-bottom scroll-margin-inline-end scroll-margin-inline-start scroll-margin-left scroll-margin-right scroll-margin-top")]
    [InlineData("scroll-padding: 7px", "scroll-padding-block-end scroll-padding-block-start scroll-padding-bottom scroll-padding-inline-end scroll-padding-inline-start scroll-padding-left scroll-padding-right scroll-padding-top")]
    [InlineData("scroll-timeline: --a x", "scroll-timeline-axis scroll-timeline-name")]
    [InlineData("text-box: trim-both cap alphabetic", "text-box-trim")]
    [InlineData("text-decoration: underline 3px red wavy", "text-decoration-color text-decoration-line text-decoration-style text-decoration-thickness")]
    [InlineData("timeline-trigger: --a view() contain / entry 3px exit 4px", "timeline-trigger-activation-range-end timeline-trigger-activation-range-start timeline-trigger-active-range-end timeline-trigger-active-range-start timeline-trigger-name timeline-trigger-source")]
    [InlineData("timeline-trigger-activation-range: contain", "timeline-trigger-activation-range-end timeline-trigger-activation-range-start")]
    [InlineData("timeline-trigger-active-range: contain", "timeline-trigger-active-range-end timeline-trigger-active-range-start")]
    [InlineData("transition: opacity 2s", "transition-behavior transition-delay transition-duration transition-property transition-timing-function")]
    [InlineData("view-timeline: --a x 3px", "view-timeline-axis view-timeline-inset view-timeline-name")]
    [InlineData("-webkit-mask-box-image: url(a) 3", "-webkit-mask-box-image-outset -webkit-mask-box-image-repeat -webkit-mask-box-image-slice -webkit-mask-box-image-source -webkit-mask-box-image-width")]
    [InlineData("-webkit-mask-box-image-source: url(a)", "-webkit-mask-box-image")]
    // The old name takes some values that the other one does not.
    [InlineData("-webkit-background-origin: content", "background-origin")]
    [InlineData("-webkit-mask-clip: content", "mask-clip")]
    [InlineData("-webkit-mask-origin: content", "mask-origin")]
    [InlineData("-webkit-perspective: 800", "perspective")]
    public void What_Another_Declaration_May_Have_Set_Is_Left_Out(string declaration, string longhands)
    {
        var names = longhands.Split(' ');
        Assert.All(names, name => Assert.Equal("", Compute(name, $"#i {{ {declaration} }}")));

        // Nothing is uncertain if the declaration is reset, or if it is that of the parent.
        var (property, plain) = (declaration[..declaration.LastIndexOf(':')], StyleOf(""));
        var shorthand = property[(property.LastIndexOf(' ') + 1)..];
        Assert.All(names, name => Assert.Equal(plain.GetPropertyValue(name), Compute(name, $"#i {{ {declaration}; {shorthand}: initial }}")));
        if (!CssComputedDefaults.InheritedProperties.Contains(names[0]))
            Assert.All(names, name => Assert.Equal(plain.GetPropertyValue(name), Compute(name, $"#p {{ {declaration} }}")));
    }

    /// <summary>
    /// A keyword inherits what the parent has, which can be a value that no declaration says. If that is not known, the one of
    /// the element is not known either. A shorthand inherits for its longhands.
    /// </summary>
    [Theory]
    [InlineData("flex: 1", "flex-grow: inherit", "flex-grow", "")]
    [InlineData("flex: 1", "flex-grow: inherit", "flex-shrink", "1")]
    [InlineData("flex: 1", "flex: inherit", "flex-grow", "")]
    [InlineData("flex-grow: 3", "flex: inherit", "flex-grow", "3")]
    [InlineData("flex-grow: 3", "flex: inherit", "flex-shrink", "1")]
    [InlineData("flex-grow: 3", "flex: initial", "flex-grow", "0")]
    [InlineData("row-gap: 7px", "gap: inherit", "row-gap", "7px")]
    [InlineData("row-gap: 7px", "gap: inherit", "column-gap", "normal")]
    [InlineData("row-gap: 7px", "GAP: INHERIT", "row-gap", "7px")]
    [InlineData("row-gap: 7px", "gap: inherit; row-gap: 3px", "row-gap", "3px")]
    [InlineData("gap: 7px", "gap: inherit", "gap", "7px")]
    [InlineData("transition: all 2s", "transition-duration: inherit", "transition-duration", "")]
    [InlineData("animation-duration: 3s", "animation-timeline: inherit", "animation-duration", "0s")]
    [InlineData("rule-inset-start: 7px", "rule-inset: inherit", "row-rule-inset-cap-start", "")]
    [InlineData("scroll-margin-inline-start: 7px", "scroll-margin: inherit", "scroll-margin-left", "7px")]
    [InlineData("scroll-margin-inline-start: 7px", "scroll-margin: inherit", "scroll-margin-inline-start", "7px")]
    [InlineData("break-before: right", "page-break-before: inherit", "break-before", "right")]
    [InlineData("break-before: right", "page-break-before: left; -webkit-column-break-before: inherit", "break-before", "")]
    [InlineData("corner-top-left-shape: bevel", "corner-shape: inherit", "corner-top-left-shape", "")]
    [InlineData("outline-color: rgb(9, 9, 9)", "outline-color: inherit", "outline-color", "rgb(9, 9, 9)")]
    [InlineData("view-transition-name: a", "view-transition-name: inherit", "view-transition-name", "a")]
    public void A_Keyword_Inherits_What_The_Parent_Has(string parents, string own, string property, string expected) =>
        Assert.Equal(expected, Compute(property, $"#p {{ {parents} }} #i {{ {own} }}"));

    /// <summary>These are certain, although a declaration that is not taken apart has a name like theirs.</summary>
    [Theory]
    [InlineData("flex: 1", "flex-direction", "row")]
    [InlineData("flex: 1; flex-grow: 3", "flex-grow", "3")]
    [InlineData("animation: a 2s", "animation-timeline", "auto")]
    [InlineData("animation: a 2s", "animation-range-start", "normal")]
    [InlineData("animation-timeline: auto", "animation-duration", "0s")]
    [InlineData("border: 3px solid", "border-image-source", "none")]
    [InlineData("border-image-slice: 3", "-webkit-border-image", "none")]
    [InlineData("mask: url(a)", "mask-type", "luminance")]
    [InlineData("content-visibility: visible", "contain-intrinsic-size", "none")]
    [InlineData("text-decoration: none", "text-decoration-line", "none")]
    [InlineData("text-decoration: none", "text-decoration-thickness", "auto")]
    [InlineData("outline: solid", "outline-width", "3px")]
    [InlineData("outline: 5px solid", "outline-offset", "0px")]
    [InlineData("scroll-margin-inline: 7px", "scroll-margin-left", "7px")]
    [InlineData("scroll-margin-inline: 7px", "scroll-margin-top", "0px")]
    public void What_It_Cannot_Set_Is_There(string declarations, string property, string expected) =>
        Assert.Equal(expected, Compute(property, $"#i {{ {declarations} }}"));

    /// <summary>
    /// A color that is that of the text is so from the start, and the keyword is what an element inherits, like the color of
    /// a border. Those of a gradient and of a filter are black whatever the text has.
    /// </summary>
    [Theory]
    [InlineData("outline-color", true)]
    [InlineData("column-rule-color", true)]
    [InlineData("row-rule-color", true)]
    [InlineData("text-decoration-color", true)]
    [InlineData("stop-color", false)]
    [InlineData("flood-color", false)]
    public void A_Color_Can_Be_That_Of_The_Text(string property, bool isOfTheText)
    {
        const string Colors = "#p { color: rgb(9, 9, 9) } #i { color: rgb(3, 3, 3) } ";
        var expected = isOfTheText ? "rgb(3, 3, 3)" : "rgb(0, 0, 0)";

        Assert.Equal(expected, Compute(property, Colors));
        Assert.Equal(expected, Compute(property, $"{Colors} #i {{ {property}: initial }}"));
        Assert.Equal(expected, Compute(property, $"{Colors} #p {{ {property}: initial }} #i {{ {property}: inherit }}"));
        Assert.Equal("rgb(3, 3, 3)", Compute(property, $"{Colors} #p {{ {property}: currentcolor }} #i {{ {property}: inherit }}"));
    }

    /// <summary>
    /// The style sheet of a browser keeps the text of a block apart from that around it, and that of an element with a
    /// direction of its own. A host need not have that style sheet.
    /// </summary>
    [Theory]
    [InlineData("div", null, "", "isolate")]
    [InlineData("SECTION", null, "", "isolate")]
    [InlineData("td", null, "", "isolate")]
    [InlineData("bdi", null, "", "isolate")]
    [InlineData("output", null, "", "isolate")]
    [InlineData("span", null, "", "normal")]
    [InlineData("body", null, "", "normal")]
    [InlineData("fieldset", null, "", "normal")]
    [InlineData("x-foo", null, "", "normal")]
    [InlineData("span", "rtl", "", "isolate")]
    [InlineData("span", "AUTO", "", "isolate")]
    [InlineData("span", "right", "", "normal")]
    [InlineData("bdo", null, "", "isolate-override")]
    [InlineData("bdo", "rtl", "", "isolate-override")]
    [InlineData("pre", "auto", "", "plaintext")]
    [InlineData("pre", "ltr", "", "isolate")]
    [InlineData("textarea", "auto", "", "plaintext")]
    [InlineData("textarea", null, "", "normal")]
    [InlineData("input", "auto", "", "isolate")]
    [InlineData("div", null, "unicode-bidi: initial", "normal")]
    [InlineData("div", null, "unicode-bidi: unset", "normal")]
    [InlineData("div", null, "unicode-bidi: var(--none)", "normal")]
    [InlineData("div", null, "unicode-bidi: revert", "isolate")]
    [InlineData("div", null, "unicode-bidi: revert-layer", "isolate")]
    [InlineData("div", null, "unicode-bidi: embed", "embed")]
    [InlineData("span", null, "unicode-bidi: inherit", "isolate")]
    [InlineData("div", null, "all: initial", "isolate")]
    [InlineData("div", null, "display: inline", "isolate")]
    [InlineData("div", null, "order: inherit", "isolate")]
    public void A_Block_Is_Isolated(string tag, string? direction, string declarations, string expected)
    {
        var (element, engine) = Build($"#i {{ {declarations} }}", tag);
        if (direction is not null)
            element.SetAttribute("dir", direction);

        Assert.Equal(expected, Read(engine.GetComputedStyle(element), "unicode-bidi"));
        Assert.Equal(declarations.Contains("embed"), engine.GetSparseComputedStyle(element).ContainsKey("unicode-bidi"));

        // Its pseudo-elements are not.
        Assert.Equal("normal", Read(engine.GetComputedStyle(element, pseudoElement: "::before"), "unicode-bidi"));
    }

    [Theory]
    [InlineData("search", "plaintext")]
    [InlineData("TEL", "plaintext")]
    [InlineData("url", "plaintext")]
    [InlineData("email", "plaintext")]
    [InlineData("text", "isolate")]
    [InlineData("password", "isolate")]
    public void A_Field_Can_Find_Its_Direction(string type, string expected)
    {
        var (element, engine) = Build("", "input");
        element.SetAttribute("dir", "auto");
        element.SetAttribute("type", type);

        Assert.Equal(expected, Read(engine.GetComputedStyle(element), "unicode-bidi"));
    }

    /// <summary>
    /// The style sheet of a browser names the root for a view transition. HtmlBridge has none, and goes by this value: it
    /// takes <c>none</c> for a page that leaves its root out, which would be every page.
    /// </summary>
    [Theory]
    [InlineData("", "root")]
    [InlineData("view-transition-name: page", "page")]
    [InlineData("view-transition-name: none", "none")]
    [InlineData("view-transition-name: initial", "none")]
    [InlineData("view-transition-name: unset", "none")]
    [InlineData("view-transition-name: inherit", "none")]
    [InlineData("view-transition-name: revert", "root")]
    [InlineData("view-transition-name: revert-layer", "root")]
    [InlineData("all: initial", "none")]
    [InlineData("all: unset", "none")]
    [InlineData("all: revert", "root")]
    [InlineData("all: initial; view-transition-name: revert", "root")]
    public void The_Root_Has_A_Name_In_A_View_Transition(string declarations, string expected)
    {
        var (element, engine) = Build($"html {{ {declarations} }}");
        var root = element.OwnerDocument!.DocumentElement!;

        Assert.Equal(expected, Read(engine.GetComputedStyle(root), "view-transition-name"));
        Assert.Equal("none", Read(engine.GetComputedStyle(root, pseudoElement: "::before"), "view-transition-name"));
        Assert.Equal("none", Read(engine.GetComputedStyle(element), "view-transition-name"));

        // No other element has it, unless it asks for it.
        var parent = element.ParentElement!;
        Assert.Equal("none", Read(engine.GetComputedStyle(parent), "view-transition-name"));
        parent.SetAttribute("style", "view-transition-name: inherit");
        Assert.Equal(expected, Read(engine.GetComputedStyle(parent), "view-transition-name"));

        // With a direction of its own it is isolated as well.
        root.SetAttribute("dir", "rtl");
        Assert.Equal(expected, Read(engine.GetComputedStyle(root), "view-transition-name"));
        Assert.Equal("isolate", Read(engine.GetComputedStyle(root), "unicode-bidi"));
    }

    /// <summary>
    /// An attribute can set these on an SVG element, as in <c>&lt;circle r="5"&gt;</c>. The engine does not read it, and says
    /// nothing. Chromium has the value of the attribute, or the initial one.
    /// </summary>
    [Fact]
    public void An_Svg_Element_Can_Have_It_From_An_Attribute()
    {
        var (element, engine) = Build(".a { cx: 7px }");
        var circle = element.OwnerDocument!.CreateElementNS(DomNamespaces.Svg, "circle");
        element.AppendChild(circle);

        var style = engine.GetComputedStyle(circle);
        foreach (var property in new[]
        {
            "alignment-baseline", "baseline-shift", "buffered-rendering", "clip", "clip-path", "cx", "cy", "d", "flood-color",
            "flood-opacity", "lighting-color", "mask-type", "r", "rx", "ry", "stop-color", "stop-opacity", "text-overflow",
            "unicode-bidi", "vector-effect", "x", "y",
        })
        {
            Assert.Equal((property, ""), (property, Read(style, property)));
        }

        Assert.Equal("0", Read(style, "order"));
        Assert.Equal("0s", Read(style, "transition-duration"));
        circle.SetAttribute("class", "a");
        Assert.Equal("7px", Read(engine.GetComputedStyle(circle), "cx"));

        // The root of an SVG document has no name.
        var document = new DomDocument();
        var svg = document.CreateElementNS(DomNamespaces.Svg, "svg");
        document.AppendChild(svg);
        Assert.Equal("none", Read(engine.GetComputedStyle(svg), "view-transition-name"));
    }

    /// <summary>The name of a property is not case-sensitive.</summary>
    [Fact]
    public void It_Is_Found_By_Any_Spelling_Of_The_Name()
    {
        var style = StyleOf("", "div");

        Assert.Equal("0", style.GetPropertyValue("ORDER"));
        Assert.Equal("isolate", style.GetPropertyValue("Unicode-Bidi"));
        Assert.Equal("0px", style.GetPropertyValue("Scroll-Margin-Inline-Start"));
    }

    private static string Compute(string property, string author, string tag = "span") => Read(StyleOf(author, tag), property);

    /// <summary>The value of <paramref name="property"/> in <paramref name="style"/>, whose list has to have the same.</summary>
    private static string Read(CssComputedStyle style, string property)
    {
        var value = style.GetPropertyValue(property);
        Assert.Equal(value.Length > 0 ? [value] : [], style.Properties.Where(entry => entry.Key == property).Select(static entry => entry.Value));
        return value;
    }

    private static CssComputedStyle StyleOf(string author, string tag = "span")
    {
        var (element, engine) = Build(author, tag);
        return engine.GetComputedStyle(element);
    }

    /// <summary>The element <c>#i</c> in a <c>&lt;div id=p&gt;</c>, and an engine with this sheet of the page.</summary>
    private static (DomElement Element, CssStyleEngine Engine) Build(string author, string tag = "span")
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var parent = document.CreateElement("div");
        parent.Id = "p";
        html.AppendChild(parent);
        var element = document.CreateElement(tag);
        element.Id = "i";
        parent.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(author));
        return (element, engine);
    }
}
