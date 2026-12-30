namespace Broiler.CSS;

public static partial class CssPropertyGrammar
{
    // A line has the names of the properties that take the same, a colon, and what they take, in the notation of
    // CssValueGrammar. Types have their names in angle brackets, and `<'top'>` is what the property `top` takes. A line that
    // starts with white space continues the one before it.
    //
    // These are the definitions of the specifications, and where Chromium 159 has others, those. All is in lower case, as a
    // value is when it is checked. Where a page can have a name of its own, those that CSS has itself are there, too. They are
    // keywords, which can be written in any letter case.
    internal const string Definitions = """
        // Short names: lp is a length or a percentage, np a number or a percentage, and a0 an angle or a 0. With a + it is not
        // below 0, and with a q it can do without its unit in quirks mode.
        <lp>: <length-percentage>
        <lp+>: <length-percentage [0,∞]>
        <lpq>: <length-percentage> | <unitless>
        <lpq+>: <length-percentage [0,∞]> | <unitless [0,∞]>
        <np>: <number> | <percentage>
        <np+>: <number [0,∞]> | <percentage [0,∞]>
        <a0>: <angle> | <zero>

        // Colors
        <color>: <named-color> | currentcolor | -webkit-link | -webkit-activelink | <hex-color>
            | rgb( <rgb> ) | rgba( <rgb> ) | hsl( <hsl> ) | hsla( <hsl> ) | hwb( <hue> <channel>{2} <opacity>? | <relative> )
            | lab( <lab> ) | oklab( <lab> ) | lch( <lch> ) | oklch( <lch> )
            | color( <color-space> <channel>{3} <opacity>? | from <color> <color-space> <any>{3} [ / <any> ]? )
            | color-mix( [ in <interpolation> , ]? [ <color> && <percentage [0,100]>? ]#{2} )
            | light-dark( <color>#{2} ) | contrast-color( <color> ) | alpha( from <color> / <any> )
        <colorq>: <color> | <hashless-color>
        <relative>: from <color> <any>{3} [ / <any> ]?
        <rgb>: <channel>{3} <opacity>? | [ <number>#{3} | <percentage>#{3} ] [ , <np> ]? | <relative>
        <hsl>: <hue> <channel>{2} <opacity>? | [ <number> | <angle> ] , <percentage>#{2} [ , <np> ]? | <relative>
        <lab>: <channel>{3} <opacity>? | <relative>
        <lch>: <channel>{2} <hue> <opacity>? | <relative>
        <channel>: <np> | none
        <hue>: <number> | <angle> | none
        <opacity>: / <channel>
        <color-space>: srgb | srgb-linear | display-p3 | display-p3-linear | a98-rgb | prophoto-rgb | rec2020
            | xyz | xyz-d50 | xyz-d65
        <interpolation>: <color-space> | lab | oklab
            | [ hsl | hwb | lch | oklch ] [ [ shorter | longer | increasing | decreasing ] hue ]?

        // Images
        <image>: <url> | <gradient> | <image-set> | image( <color> ) | light-dark( [ <image> | none ]#{2} )
            | -webkit-cross-fade( [ <image> | none ]#{2} , <np> )
        <image-set>: image-set( <image-option># ) | -webkit-image-set( <image-option># )
        <image-option>: [ <image> | <string> ] [ <resolution [0,∞]> || type( <string> ) ]?
        <gradient>: linear-gradient( <linear> ) | repeating-linear-gradient( <linear> )
            | radial-gradient( <radial> ) | repeating-radial-gradient( <radial> )
            | conic-gradient( <conic> ) | repeating-conic-gradient( <conic> )
            | -webkit-linear-gradient( <old-linear> ) | -webkit-repeating-linear-gradient( <old-linear> )
            | -webkit-radial-gradient( <old-radial> ) | -webkit-repeating-radial-gradient( <old-radial> )
            | -webkit-gradient( <any>+ )
        <linear>: [ [ [ <a0> | to [ [ left | right ] || [ top | bottom ] ] ] || in <interpolation> ] , ]? <stops>
        <radial>: [ [ [ <ending> | at <position> | <ending> at <position> ] || in <interpolation> ] , ]? <stops>
        <ending>: [ circle | ellipse ] || <extent> | circle || <length [0,∞]> | ellipse || <lp+>{2}
        <extent>: closest-side | closest-corner | farthest-side | farthest-corner
        <conic>: [ [ [ from <a0> | at <position> | from <a0> at <position> ] || in <interpolation> ] , ]? <angular-stops>
        <old-linear>: [ [ <a0> | [ left | right ] || [ top | bottom ] ] , ]? <stop>#
        <old-radial>: [ <position> , ]? [ [ [ circle | ellipse ] || [ <extent> | contain | cover ] | <lp+>{2} ] , ]? <stop>#
        <stops>: <stop> [ , [ <lp> , ]? <stop> ]*
        <stop>: <color> <lp>{0,2}
        <angular-stops>: <angular-stop> [ , [ <turn> , ]? <angular-stop> ]*
        <angular-stop>: <color> <turn>{0,2}
        <turn>: <a0> | <percentage>

        // Boxes
        <line-width>: thin | medium | thick | <length [0,∞]>
        <line-widthq>: <line-width> | <unitless [0,∞]>
        <line-style>: none | hidden | dotted | dashed | solid | double | groove | ridge | inset | outset
        <line>: <line-width> || <line-style> || <color>
        <size>: <lp+> | min-content | max-content | fit-content | stretch | calc-size( <any>+ )
            | -webkit-min-content | -webkit-max-content | -webkit-fit-content | -webkit-fill-available
        <inset>: auto | <lp> | <anchor> | <anchor-size>
        <margin>: auto | <lp> | <anchor-size>
        <anchor>: anchor( [ <dashed-ident>? && <anchor-side> ] [ , [ <lp> | <anchor> | <anchor-size> ] ]? )
        <anchor-side>: inside | outside | top | right | bottom | left | start | end | self-start | self-end | center
            | <percentage>
        <anchor-size>: anchor-size( ) | anchor-size( [ <anchor-measure> , ]? [ <lp> | <anchor> | <anchor-size> ] )
            | anchor-size( <anchor-measure> )
        <anchor-measure>: <dashed-ident> || [ width | height | block | inline | self-block | self-inline ]
        <area>: [ left | center | right | span-left | span-right | x-start | x-end | span-x-start | span-x-end
            | self-x-start | self-x-end | span-self-x-start | span-self-x-end | span-all ]
            || [ top | center | bottom | span-top | span-bottom | y-start | y-end | span-y-start | span-y-end | self-y-start
            | self-y-end | span-self-y-start | span-self-y-end | span-all ]
            | [ block-start | center | block-end | span-block-start | span-block-end | span-all ]
            || [ inline-start | center | inline-end | span-inline-start | span-inline-end | span-all ]
            | [ self-block-start | center | self-block-end | span-self-block-start | span-self-block-end | span-all ]
            || [ self-inline-start | center | self-inline-end | span-self-inline-start | span-self-inline-end | span-all ]
            | [ start | center | end | span-start | span-end | span-all ]{1,2}
            | [ self-start | center | self-end | span-self-start | span-self-end | span-all ]{1,2}
        <box>: border-box | padding-box | content-box
        <clip-box>: <box> | border-area || text
        <coord-box>: <box> | fill-box | stroke-box | view-box
        <old-box>: <box> | border | padding | content
        <repeats>: auto | <integer [1,∞]>

        // Backgrounds and masks
        <position>: left | center | right | top | bottom | <lp>
            | [ left | center | right | <lp> ] [ top | center | bottom | <lp> ]
            | [ left | center | right ] && [ top | center | bottom ]
            | [ [ left | right ] <lp> ] && [ [ top | bottom ] <lp> ]
        <layer-position>: <position> | [ center | [ left | right ] <lp>? ] && [ center | [ top | bottom ] <lp>? ]
        <layer-positionq>: <layer-position> | [ left | center | right | <lpq> ] [ top | center | bottom | <lpq> ]?
            | [ center | [ left | right ] <lpq>? ] && [ center | [ top | bottom ] <lpq>? ]
        <layer-size>: [ auto | <lp+> ]{1,2} | cover | contain
        <repeat>: repeat-x | repeat-y | [ repeat | space | round | no-repeat ]{1,2}
        <attachment>: scroll | fixed | local
        <layer>: [ none | <image> ] || <layer-position> [ / <layer-size> ]? || <repeat> || <attachment> || <box> || <clip-box>
        <last-layer>: <color> || [ none | <image> ] || <layer-position> [ / <layer-size> ]? || <repeat> || <attachment>
            || <box> || <clip-box>
        <mask-operator>: add | subtract | intersect | exclude
        <mask-mode>: match-source | alpha | luminance
        <blend-mode>: normal | multiply | screen | overlay | darken | lighten | color-dodge | color-burn | hard-light
            | soft-light | difference | exclusion | hue | saturation | color | luminosity

        // Shapes, transforms, filters and time
        <shape>: circle( <radius>? [ at <position> ]? ) | ellipse( [ <radius>{2} ]? [ at <position> ]? )
            | inset( <lp>{1,4} [ round <'border-radius'> ]? ) | xywh( <lp>{2} <lp+>{2} [ round <'border-radius'> ]? )
            | rect( [ auto | <lp> ]{4} [ round <'border-radius'> ]? )
            | polygon( [ [ <fill-rule> | <fill-rule>? round <length [0,∞]> ] , ]? [ <lp>{2} ]# )
            | path( [ <fill-rule> , ]? <string> ) | shape( <any>+ )
        <radius>: <lp+> | closest-side | farthest-side
        <fill-rule>: nonzero | evenodd
        <transform>: matrix( <number>#{6} ) | matrix3d( <number>#{16} ) | perspective( none | <length [0,∞]> )
            | translate( <lp>#{1,2} ) | translatex( <lp> ) | translatey( <lp> ) | translatez( <length> )
            | translate3d( <lp> , <lp> , <length> ) | scale( <np>#{1,2} ) | scalex( <np> ) | scaley( <np> ) | scalez( <np> )
            | scale3d( <np>#{3} ) | rotate( <a0> ) | rotatex( <a0> ) | rotatey( <a0> ) | rotatez( <a0> )
            | rotate3d( <number>#{3} , <a0> ) | skew( <a0>#{1,2} ) | skewx( <a0> ) | skewy( <a0> )
        <filter>: <url> | blur( <length [0,∞]>? ) | brightness( <np+>? ) | contrast( <np+>? ) | grayscale( <np+>? )
            | invert( <np+>? ) | opacity( <np+>? ) | saturate( <np+>? ) | sepia( <np+>? ) | hue-rotate( <a0>? )
            | drop-shadow( <color>? && [ <length>{2} <length [0,∞]>? ] )
        <easing>: linear | ease | ease-in | ease-out | ease-in-out | step-start | step-end
            | cubic-bezier( <number [0,1]> , <number> , <number [0,1]> , <number> )
            | steps( <integer [1,∞]> [ , [ jump-start | jump-end | jump-both | start | end ] ]?
            | <integer [2,∞]> , jump-none ) | linear( [ <number> && <percentage>{0,2} ]#{2,} )
        <direction>: normal | reverse | alternate | alternate-reverse
        <fill-mode>: none | forwards | backwards | both
        <play-state>: running | paused
        <iterations>: infinite | <number [0,∞]>
        <keyframes>: none | <custom-ident> | <string>
        <timeline>: none | auto | <dashed-ident> | scroll( ) | scroll( [ nearest | root | self ] || <axis> )
            | view( ) | view( <axis> || [ auto | <lp> ]{1,2} )
        <axis>: block | inline | x | y
        <range>: normal | <lp> | [ cover | contain | entry | exit | entry-crossing | exit-crossing | scroll ] <lp>?

        // Alignment
        <baseline>: [ first | last ]? baseline
        <distribution>: space-between | space-around | space-evenly | stretch
        <overflow-position>: safe | unsafe
        <content-position>: center | start | end | flex-start | flex-end | flow-start | flow-end
        <self-position>: <content-position> | self-start | self-end

        // Grids. One repeat() can be automatic, and all other tracks have a fixed size then.
        <track>: <track-breadth> | <flex [0,∞]> | minmax( <track-breadth> , [ <track-breadth> | <flex [0,∞]> ] )
            | fit-content( <lp+> )
        <track-breadth>: <lp+> | min-content | max-content | auto
        <tracks>: [ <lines>? [ <track> | repeat( <integer [1,∞]> , [ <lines>? <track> ]+ <lines>? ) ] ]+ <lines>?
            | <fixed-tracks>? <lines>? repeat( [ auto-fill | auto-fit ] , [ <lines>? <fixed-track> ]+ <lines>? )
            <fixed-tracks>? <lines>?
        <fixed-tracks>: [ <lines>? [ <fixed-track> | repeat( <integer [1,∞]> , [ <lines>? <fixed-track> ]+ <lines>? ) ] ]+
        <fixed-track>: <lp+> | minmax( <lp+> , [ <track-breadth> | <flex [0,∞]> ] ) | minmax( <track-breadth> , <lp+> )
        <subgrid>: subgrid <subgrid-lines>* [ repeat( auto-fill , <lines>+ ) <subgrid-lines>* ]?
        <subgrid-lines>: <lines> | repeat( <integer [1,∞]> , <lines>+ )
        <lines>: '[' <line-name>* ']'
        <line-name>: <custom-ident except span auto>
        <grid-line>: auto | [ <integer [-∞,-1]> | <integer [1,∞]> ] || <line-name>
            | span && [ <integer [1,∞]> || <line-name> ]

        // Text
        <font-size>: xx-small | x-small | small | medium | large | x-large | xx-large | xxx-large | -webkit-xxx-large
            | smaller | larger | math | <lp+>
        <font-width>: normal | ultra-condensed | extra-condensed | condensed | semi-condensed | semi-expanded | expanded
            | extra-expanded | ultra-expanded
        <font-caps>: small-caps | all-small-caps | petite-caps | all-petite-caps | unicase | titling-caps
        <counter>: counter( <custom-ident> [ , <counter-style> ]? ) | counters( <custom-ident> , <string> [ , <counter-style> ]? )
        <generic-family>: serif | sans-serif | cursive | fantasy | monospace | system-ui | math | -webkit-body
        <counter-style>: <own-counter-style> | <custom-ident>
            | symbols( [ cyclic | symbolic | fixed ]? <string>+ | [ numeric | alphabetic ] <string>{2,} )
        <own-counter-style>: disc | circle | square | disclosure-open | disclosure-closed | decimal | decimal-leading-zero
            | lower-roman | upper-roman | lower-greek | lower-alpha | lower-latin | upper-alpha | upper-latin
            | armenian | lower-armenian | upper-armenian | georgian | hebrew | arabic-indic | persian | bengali | cambodian
            | devanagari | gujarati | gurmukhi | kannada | khmer | lao | malayalam | mongolian | myanmar | oriya | tamil
            | telugu | thai | tibetan | ethiopic-numeric | ethiopic-halehame | hiragana | hiragana-iroha | katakana
            | katakana-iroha | cjk-decimal | cjk-ideographic | cjk-earthly-branch | cjk-heavenly-stem | japanese-informal
            | japanese-formal | korean-hangul-formal | korean-hanja-informal | korean-hanja-formal | simp-chinese-informal
            | simp-chinese-formal | trad-chinese-informal | trad-chinese-formal

        // The properties
        accent-color, caret-color: auto | <color>
        align-content: normal | first? baseline | <distribution> | <overflow-position>? <content-position>
        align-items: normal | stretch | <baseline> | <overflow-position>? <self-position>
        align-self: auto | normal | stretch | <baseline> | <overflow-position>? [ <self-position> | anchor-center ]
        alignment-baseline: auto | baseline | before-edge | text-before-edge | middle | central | after-edge | text-after-edge
            | ideographic | alphabetic | hanging | mathematical
        anchor-name: none | <dashed-ident>#
        anchor-scope: none | all | <dashed-ident>#
        animation: [ [ auto | <time [0,∞]> ] || <easing> || <time> || <iterations> || <direction> || <fill-mode> || <play-state>
            || <keyframes> ]#
        animation-composition: [ replace | add | accumulate ]#
        animation-delay, transition-delay: <time>#
        animation-direction: <direction>#
        animation-duration: [ auto | <time [0,∞]> ]#
        animation-fill-mode: <fill-mode>#
        animation-iteration-count: <iterations>#
        animation-name: <keyframes>#
        animation-play-state: <play-state>#
        animation-range: [ <range>{1,2} ]#
        animation-range-end, animation-range-start: <range>#
        animation-timeline: <timeline>#
        animation-timing-function, transition-timing-function: <easing>#
        appearance: none | auto | base-select | button | checkbox | listbox | menulist | menulist-button | meter | progress-bar
            | radio | searchfield | slider-vertical | textarea | textfield
        aspect-ratio: auto || <number [0,∞]> [ / <number [0,∞]> ]?
        backdrop-filter, filter: none | <filter>+
        backface-visibility: visible | hidden
        background: [ <layer> , ]* <last-layer>
        background-attachment: <attachment>#
        background-blend-mode: <blend-mode>#
        background-clip: <clip-box>#
        background-color, border-bottom-color, border-left-color, border-right-color, border-top-color, color: <colorq>
        background-image, mask-image: [ none | <image> ]#
        background-origin: <box>#
        background-position, -webkit-mask-position: <layer-positionq>#
        background-position-x, -webkit-mask-position-x: [ center | left | right | [ left | right ]? <lp> ]#
        background-position-y, -webkit-mask-position-y: [ center | top | bottom | [ top | bottom ]? <lp> ]#
        background-repeat, mask-repeat: <repeat>#
        background-size, mask-size: <layer-size>#
        baseline-shift: baseline | sub | super | <lp> | <number>
        block-size, inline-size, min-block-size, min-inline-size: auto | <size> | <anchor-size>
        border, border-block, border-block-end, border-block-start, border-bottom, border-inline, border-inline-end,
            border-inline-start, border-left, border-right, border-top: <line>
        border-block-color, border-inline-color: <color>{1,2}
        border-block-end-color, border-block-start-color, border-inline-end-color, border-inline-start-color: <color>
        border-block-end-style, border-block-start-style, border-bottom-style, border-inline-end-style,
            border-inline-start-style, border-left-style, border-right-style, border-top-style: <line-style>
        border-block-end-width, border-block-start-width, border-inline-end-width, border-inline-start-width: <line-width>
        border-block-style, border-inline-style: <line-style>{1,2}
        border-block-width, border-inline-width: <line-width>{1,2}
        border-bottom-left-radius, border-bottom-right-radius, border-end-end-radius, border-end-start-radius,
            border-start-end-radius, border-start-start-radius, border-top-left-radius, border-top-right-radius: <lp+>{1,2}
        border-bottom-width, border-left-width, border-right-width, border-top-width: <line-widthq>
        border-collapse: collapse | separate
        border-color: <colorq>{1,4}
        border-image, -webkit-mask-box-image: <'border-image-source'> || <'border-image-slice'> [ / <'border-image-width'>
            | / <'border-image-width'>? / <'border-image-outset'> ]? || <'border-image-repeat'>
        border-image-outset, -webkit-mask-box-image-outset: [ <number [0,∞]> | <length [0,∞]> ]{1,4}
        border-image-repeat, -webkit-mask-box-image-repeat: [ stretch | repeat | round | space ]{1,2}
        border-image-slice, -webkit-mask-box-image-slice: <np+>{1,4} && fill?
        border-image-source, list-style-image, -webkit-mask-box-image-source: none | <image>
        border-image-width, -webkit-mask-box-image-width: [ auto | <number [0,∞]> | <lp+> ]{1,4}
        border-radius: <lp+>{1,4} [ / <lp+>{1,4} ]?
        border-spacing: [ <length [0,∞]> | <unitless [0,∞]> ]{1,2}
        border-style: <line-style>{1,4}
        border-width: <line-widthq>{1,4}
        bottom, left, right, top: <inset> | <unitless>
        box-decoration-break: slice | clone
        box-shadow: none | [ inset? && [ <length>{2} [ <length [0,∞]> <length>? ]? ] && <color>? ]#
        box-sizing: content-box | border-box
        break-after, break-before: auto | avoid | avoid-column | avoid-page | column | page | left | right | recto | verso
        break-inside: auto | avoid | avoid-column | avoid-page
        caption-side: top | bottom
        clear: none | left | right | both | inline-start | inline-end
        clip: auto | rect( [ auto | <length> | <unitless> ]{4} ) | rect( [ auto | <length> | <unitless> ]#{4} )
        clip-path: none | <url> | <shape> || [ <coord-box> | margin-box ]
        clip-rule, fill-rule: <fill-rule>
        color-interpolation, color-interpolation-filters: auto | srgb | linearrgb
        color-scheme: normal | [ light | dark | <custom-ident except normal only> ]+ && only?
        column-count: auto | <integer [1,∞]>
        column-fill: auto | balance
        column-gap, grid-column-gap, grid-row-gap, row-gap: normal | <lp+>
        column-rule: [ <line> | repeat( <repeats> , <line># ) ]#
        column-rule-color: [ <color> | repeat( <repeats> , <color># ) ]#
        column-rule-style: [ <line-style> | repeat( <repeats> , <line-style># ) ]#
        column-rule-width: [ <line-width> | repeat( <repeats> , <line-width># ) ]#
        column-span: none | all
        column-width: auto | <length [0,∞]>
        columns: [ <'column-count'> || <'column-width'> ] [ / <'column-width'> ]?
        contain: none | strict | content | [ size | inline-size ] || layout || style || paint
        contain-intrinsic-block-size, contain-intrinsic-height, contain-intrinsic-inline-size, contain-intrinsic-width:
            auto? [ none | <length [0,∞]> ]
        contain-intrinsic-size: <'contain-intrinsic-width'>{1,2}
        container: <'container-name'> [ / <'container-type'> ]?
        container-name: none | <custom-ident except none and or not>+
        container-type: normal | [ size | inline-size ] || scroll-state || anchored
        content: normal | none | [ <image> | <counter> | <string> | open-quote | close-quote | no-open-quote | no-close-quote ]+
            [ / [ <string> | <counter> ]+ ]?
        content-visibility: visible | auto | hidden
        counter-increment, counter-reset, counter-set: none | [ <custom-ident except none> <integer>? ]+
        cursor: [ [ <url> | <image-set> ] [ <number>{2} ]? , ]* [ auto | default | none | context-menu | help | pointer
            | progress | wait | cell | crosshair | text | vertical-text | alias | copy | move | no-drop | not-allowed | grab
            | grabbing | e-resize | n-resize | ne-resize | nw-resize | s-resize | se-resize | sw-resize | w-resize | ew-resize
            | ns-resize | nesw-resize | nwse-resize | col-resize | row-resize | all-scroll | zoom-in | zoom-out
            | -webkit-grab | -webkit-grabbing | -webkit-zoom-in | -webkit-zoom-out ]
        cx, cy, stroke-dashoffset, x, y: <lp> | <number>
        d: none | path( <string> )
        direction: ltr | rtl
        dominant-baseline: auto | alphabetic | central | hanging | ideographic | mathematical | middle | no-change | reset-size
            | text-after-edge | text-before-edge | use-script
        empty-cells: show | hide
        field-sizing: fixed | content
        fill, stroke: none | context-fill | context-stroke | <color> | <url> [ none | <color> ]?
        fill-opacity, flood-opacity, opacity, shape-image-threshold, stop-opacity, stroke-opacity: <np>
        flex: none | <number [0,∞]>{1,2} || [ auto | content | min-content | max-content | fit-content | stretch | <lp+> ]
        flex-basis: auto | content | min-content | max-content | fit-content | stretch | <lp+> | calc-size( <any>+ )
        flex-direction: row | row-reverse | column | column-reverse
        flex-flow: <'flex-direction'> || <'flex-wrap'>
        flex-grow, flex-shrink, stroke-miterlimit: <number [0,∞]>
        flex-wrap: nowrap | [ wrap | wrap-reverse ] || balance
        float, css-float: none | left | right | inline-start | inline-end
        flood-color, lighting-color, stop-color, text-decoration-color, text-emphasis-color: <color>
        font: caption | icon | menu | message-box | small-caption | status-bar | -webkit-control | -webkit-mini-control
            | -webkit-small-control | [ [ normal | italic | oblique <angle [-90,90]>? ] || [ normal | small-caps ]
            || [ normal | bold | bolder | lighter | <number [1,1000]> ] || <font-width> ]?
            <font-size> [ / <'line-height'> ]? <'font-family'>
        font-family: [ <string> | <generic-family> | <custom-ident> | <ident>{2,} ]#
        font-feature-settings: normal | [ <opentype-tag> [ on | off | <integer> ]? ]#
        font-kerning: auto | normal | none
        font-language-override: normal | <string>
        font-optical-sizing: auto | none
        font-size: <font-size> | <unitless [0,∞]>
        font-size-adjust: none | [ ex-height | cap-height | ch-width | ic-width | ic-height ]? [ from-font | <number [0,∞]> ]
        font-stretch: <font-width> | <percentage [0,∞]>
        font-synthesis: none | weight || style || small-caps
        font-variant: normal | none | [ common-ligatures | no-common-ligatures ]
            || [ discretionary-ligatures | no-discretionary-ligatures ] || [ historical-ligatures | no-historical-ligatures ]
            || [ contextual | no-contextual ] || <font-caps> || historical-forms || stylistic( <custom-ident> )
            || styleset( <custom-ident># ) || character-variant( <custom-ident># ) || swash( <custom-ident> )
            || ornaments( <custom-ident> ) || annotation( <custom-ident> ) || [ lining-nums | oldstyle-nums ]
            || [ proportional-nums | tabular-nums ] || [ diagonal-fractions | stacked-fractions ] || ordinal || slashed-zero
            || [ jis78 | jis83 | jis90 | jis04 | simplified | traditional ] || [ full-width | proportional-width ] || ruby
            || [ sub | super ] || [ text | emoji | unicode ]
        font-variant-alternates: normal | historical-forms || stylistic( <custom-ident> ) || styleset( <custom-ident># )
            || character-variant( <custom-ident># ) || swash( <custom-ident> ) || ornaments( <custom-ident> )
            || annotation( <custom-ident> )
        font-variant-caps: normal | <font-caps>
        font-variant-east-asian: normal | [ jis78 | jis83 | jis90 | jis04 | simplified | traditional ]
            || [ full-width | proportional-width ] || ruby
        font-variant-emoji: normal | text | emoji | unicode
        font-variant-ligatures: normal | none | [ common-ligatures | no-common-ligatures ]
            || [ discretionary-ligatures | no-discretionary-ligatures ] || [ historical-ligatures | no-historical-ligatures ]
            || [ contextual | no-contextual ]
        font-variant-numeric: normal | [ lining-nums | oldstyle-nums ] || [ proportional-nums | tabular-nums ]
            || [ diagonal-fractions | stacked-fractions ] || ordinal || slashed-zero
        font-variant-position: normal | sub | super
        font-variation-settings: normal | [ <opentype-tag> <number> ]#
        forced-color-adjust: auto | none | preserve-parent-color
        gap, grid-gap: <'column-gap'>{1,2}
        grid: <'grid-template'> | <'grid-template-rows'> / [ auto-flow && dense? ] <track>*
            | [ auto-flow && dense? ] <track>* / <'grid-template-columns'>
        grid-area: <grid-line> [ / <grid-line> ]{0,3}
        grid-auto-columns, grid-auto-rows: <track>+
        grid-auto-flow: [ row | column ] || dense
        grid-column, grid-row: <grid-line> [ / <grid-line> ]?
        grid-column-end, grid-column-start, grid-row-end, grid-row-start: <grid-line>
        grid-template: none | <'grid-template-rows'> / <'grid-template-columns'>
            | [ <lines>? <string> <track>? <lines>? ]+ [ / [ <lines>? <track> ]+ <lines>? ]?
        grid-template-areas: none | <string>+
        grid-template-columns, grid-template-rows: none | <tracks> | <subgrid>
        height, min-height, min-width, width: auto | <size> | <unitless [0,∞]> | <anchor-size>
        hyphenate-character: auto | <string>
        hyphenate-limit-chars: [ auto | <integer [1,∞]> ]{1,3}
        hyphens: none | manual | auto
        image-rendering: auto | pixelated | crisp-edges | -webkit-optimize-contrast
        initial-letter: normal | <number [1,∞]> <integer [1,∞]> | <number [1,∞]> && [ drop | raise ]?
        inset: <inset>{1,4}
        inset-block, inset-inline: <inset>{1,2}
        inset-block-end, inset-block-start, inset-inline-end, inset-inline-start: <inset>
        isolation: auto | isolate
        justify-content: normal | <distribution> | <overflow-position>? [ <content-position> | left | right ]
        justify-items: normal | stretch | <baseline> | <overflow-position>? [ <self-position> | left | right ]
            | legacy | legacy && [ left | right | center ]
        justify-self: auto | normal | stretch | <baseline>
            | <overflow-position>? [ <self-position> | left | right | anchor-center ]
        letter-spacing, word-spacing: normal | <lpq>
        line-break: auto | loose | normal | strict | anywhere
        line-height: normal | <number [0,∞]> | <lp+>
        list-style: [ inside | outside ] || [ none | <image> ] || [ none | <string> | <counter-style> ]
        list-style-position: inside | outside
        list-style-type: none | <string> | <counter-style>
        margin: [ <margin> | <unitless> ]{1,4}
        margin-block, margin-inline: <margin>{1,2}
        margin-block-end, margin-block-start, margin-inline-end, margin-inline-start: <margin>
        margin-bottom, margin-left, margin-right, margin-top: <margin> | <unitless>
        margin-trim: none | block | block-start || block-end
        marker, marker-end, marker-mid, marker-start: none | <url>
        mask: [ [ none | <image> ] || <layer-position> [ / <layer-size> ]? || <repeat> || <coord-box> || [ <coord-box> | no-clip ]
            || <mask-operator> || <mask-mode> ]#
        mask-clip: [ <coord-box> | no-clip ]#
        mask-composite: <mask-operator>#
        mask-mode: <mask-mode>#
        mask-origin: <coord-box>#
        mask-position: [ <position> | [ left | center | right | <lpq> ] [ top | center | bottom | <lpq> ]? ]#
        mask-type: luminance | alpha
        max-block-size, max-inline-size: none | <size> | <anchor-size>
        max-height, max-width: none | <size> | <unitless [0,∞]> | <anchor-size>
        mix-blend-mode: <blend-mode> | plus-lighter
        object-fit: fill | contain | cover | none | scale-down
        object-position, perspective-origin: <position>
        offset: [ <'offset-position'> | <'offset-position'>? <'offset-path'> [ <'offset-distance'> || <'offset-rotate'> ]? ]
            [ / <'offset-anchor'> ]?
        offset-anchor: auto | <position>
        offset-distance: <lp>
        offset-path: none | [ <url> | <shape> | ray( <angle> && [ <extent> | sides ]? && contain? && [ at <position> ]? ) ]
            || <coord-box>
        offset-position: auto | normal | <position>
        offset-rotate: [ auto | reverse ] || <angle>
        order: <integer>
        orphans, widows: <integer [1,∞]>
        outline: <'outline-width'> || <'outline-style'> || <'outline-color'>
        outline-color: <color> | -webkit-focus-ring-color
        outline-offset: <length>
        outline-style: auto | none | dotted | dashed | solid | double | groove | ridge | inset | outset
        outline-width: <line-width>
        overflow: <'overflow-x'>{1,2}
        overflow-anchor: auto | none | visible
        overflow-block, overflow-inline, overflow-x, overflow-y: visible | hidden | clip | scroll | auto | overlay
        overflow-clip-margin: <box> || <length>
        overflow-wrap, word-wrap: normal | break-word | anywhere
        overscroll-behavior: <'overscroll-behavior-x'>{1,2}
        overscroll-behavior-block, overscroll-behavior-inline, overscroll-behavior-x, overscroll-behavior-y:
            auto | contain | none | chain
        padding: <lpq+>{1,4}
        padding-block, padding-inline: <lp+>{1,2}
        padding-block-end, padding-block-start, padding-inline-end, padding-inline-start, shape-margin: <lp+>
        padding-bottom, padding-left, padding-right, padding-top: <lpq+>
        page: auto | <custom-ident>
        page-break-after, page-break-before: auto | always | avoid | left | right
        page-break-inside: auto | avoid
        paint-order: normal | fill || stroke || markers
        perspective: none | <length [0,∞]>
        place-content: <'align-content'> <'justify-content'>?
        place-items: <'align-items'> <'justify-items'>?
        place-self: <'align-self'> <'justify-self'>?
        pointer-events: auto | none | visiblepainted | visiblefill | visiblestroke | visible | painted | fill | stroke | all
            | bounding-box
        position: static | relative | absolute | fixed | sticky
        position-anchor: auto | normal | none | <dashed-ident>
        position-area: none | <area>
        position-try: <'position-try-order'>? <'position-try-fallbacks'>
        position-try-fallbacks: none | [ <dashed-ident> || [ flip-block || flip-inline || flip-start || flip-x || flip-y ]
            | <area> ]#
        position-try-order: normal | most-width | most-height | most-block-size | most-inline-size
        position-visibility: always | [ anchor-valid | anchors-valid ] || [ anchor-visible | anchors-visible ] || no-overflow
        print-color-adjust: economy | exact
        quotes: auto | none | [ <string> <string> ]+
        r, stroke-width: <lp+> | <number [0,∞]>
        resize: none | both | horizontal | vertical | block | inline | auto
        rotate: none | <angle> | [ x | y | z | <number>{3} ] && <angle>
        ruby-align: start | center | space-between | space-around
        ruby-position: over | under
        rx, ry: auto | <lp+> | <number [0,∞]>
        scale: none | <np>{1,3}
        scroll-behavior: auto | smooth
        scroll-margin: <length>{1,4}
        scroll-margin-block, scroll-margin-inline: <length>{1,2}
        scroll-margin-block-end, scroll-margin-block-start, scroll-margin-bottom, scroll-margin-inline-end,
            scroll-margin-inline-start, scroll-margin-left, scroll-margin-right, scroll-margin-top: <length>
        scroll-padding: [ auto | <lp+> ]{1,4}
        scroll-padding-block, scroll-padding-inline: [ auto | <lp+> ]{1,2}
        scroll-padding-block-end, scroll-padding-block-start, scroll-padding-bottom, scroll-padding-inline-end,
            scroll-padding-inline-start, scroll-padding-left, scroll-padding-right, scroll-padding-top: auto | <lp+>
        scroll-snap-align: [ none | start | end | center ]{1,2}
        scroll-snap-stop: normal | always
        scroll-snap-type: none | [ x | y | block | inline | both | pair ] [ mandatory | proximity ]?
        scroll-timeline: [ [ none | <dashed-ident> ] <axis>? ]#
        scroll-timeline-axis, view-timeline-axis: <axis>#
        scroll-timeline-name, view-timeline-name: [ none | <dashed-ident> ]#
        shape-outside: none | <image> | <shape> || [ <box> | margin-box ]
        shape-rendering: auto | optimizespeed | crispedges | geometricprecision
        stroke-dasharray: none | [ [ <lp+> | <number [0,∞]> ]+ ]#
        stroke-linecap: butt | round | square
        stroke-linejoin: miter | bevel | round
        tab-size: <number [0,∞]> | <length [0,∞]>
        table-layout: auto | fixed
        text-anchor: start | middle | end
        text-autospace: normal | no-autospace
        text-combine-upright: none | all
        text-decoration: <'text-decoration-line'> || <'text-decoration-thickness'> || <'text-decoration-style'> || <color>
        text-decoration-line: none | spelling-error | grammar-error | underline || overline || line-through || blink
        text-decoration-skip-ink: auto | none | all
        text-decoration-style: solid | double | dotted | dashed | wavy
        text-decoration-thickness: auto | from-font | <lp>
        text-emphasis: <'text-emphasis-style'> || <color>
        text-emphasis-position: [ over | under ] && [ left | right ]?
        text-emphasis-style: none | <string> | [ filled | open ] || [ dot | circle | double-circle | triangle | sesame ]
        text-indent: <lpq> && hanging? && each-line?
        text-justify: auto | none | inter-word | inter-character | distribute
        text-orientation: mixed | upright | sideways | sideways-right
        text-overflow: clip | ellipsis | <string>
        text-rendering: auto | optimizespeed | optimizelegibility | geometricprecision
        text-shadow: none | [ <color>? && [ <length>{2} <length [0,∞]>? ] ]#
        text-size-adjust: auto | none | <percentage [0,∞]>
        text-spacing-trim: normal | space-all | space-first | trim-start
        text-underline-offset: auto | <lp>
        text-underline-position: auto | [ from-font | under ] || [ left | right ]
        text-wrap: <'text-wrap-mode'> || <'text-wrap-style'>
        text-wrap-mode: wrap | nowrap
        text-wrap-style: auto | balance | pretty | stable
        touch-action: auto | none | manipulation
            | [ pan-x | pan-left | pan-right ] || [ pan-y | pan-up | pan-down ] || pinch-zoom
        transform: none | <transform>+
        transform-box: content-box | border-box | fill-box | stroke-box | view-box
        transform-origin: left | center | right | top | bottom | <lp>
            | [ left | center | right | <lp> ] [ top | center | bottom | <lp> ] <length>?
            | [ [ left | center | right ] && [ top | center | bottom ] ] <length>?
        transform-style: flat | preserve-3d
        transition: none || <time [0,∞]> || <easing> || <time> || [ normal | allow-discrete ]
            | [ [ all | <property> | <custom-ident except none> ] || <time [0,∞]> || <easing> || <time>
            || [ normal | allow-discrete ] ]#
        transition-behavior: [ normal | allow-discrete ]#
        transition-duration: <time [0,∞]>#
        transition-property: none | [ all | <property> | <custom-ident except none> ]#
        translate: none | <lp> [ <lp> <length>? ]?
        unicode-bidi: normal | embed | isolate | bidi-override | isolate-override | plaintext
            | -webkit-isolate | -webkit-isolate-override | -webkit-plaintext
        user-select: auto | text | none | all
        vector-effect: none | non-scaling-stroke
        view-timeline: [ [ none | <dashed-ident> ] [ <axis> || [ auto | <lp> ]{1,2} ]? ]#
        view-timeline-inset: [ [ auto | <lp> ]{1,2} ]#
        visibility: visible | hidden | collapse
        white-space-collapse: collapse | preserve | preserve-breaks | break-spaces
        will-change: auto | [ contents | scroll-position | <custom-ident except auto none all will-change> ]#
        word-break: normal | break-all | keep-all | auto-phrase | break-word
        writing-mode: horizontal-tb | vertical-rl | vertical-lr | sideways-rl | sideways-lr | lr | lr-tb | rl | rl-tb | tb | tb-rl
        z-index: auto | <integer>
        zoom: normal | <np+>

        // Names that begin with -webkit- and take something else than the plain one, or have none
        -webkit-background-clip: [ <box> | text ]#
        -webkit-background-origin, -webkit-mask-origin: <old-box>#
        -webkit-box-align: stretch | start | end | center | baseline
        -webkit-box-direction: normal | reverse
        -webkit-box-flex: <number>
        -webkit-box-ordinal-group: <integer [1,∞]>
        -webkit-box-orient: horizontal | vertical | inline-axis | block-axis
        -webkit-box-pack: start | end | center | justify
        -webkit-font-smoothing: auto | none | antialiased | subpixel-antialiased
        -webkit-line-break: auto | loose | normal | strict | after-white-space
        -webkit-line-clamp: none | <integer [1,∞]>
        -webkit-mask: [ [ none | <image> ] || <layer-position> [ / <layer-size> ]? || <repeat> || <old-box>
            || [ <old-box> | text ] || <mask-operator> || <mask-mode> ]#
        -webkit-mask-clip: [ <old-box> | text ]#
        -webkit-mask-composite: [ clear | copy | source-over | source-in | source-out | source-atop | destination-over
            | destination-in | destination-out | destination-atop | xor | plus-lighter ]#
        -webkit-perspective: none | <length [0,∞]> | <number [0,∞]>
        -webkit-ruby-position: before | after
        -webkit-tap-highlight-color, -webkit-text-fill-color, -webkit-text-stroke-color: <color>
        -webkit-text-orientation: upright | sideways | sideways-right | vertical-right
        -webkit-text-security: none | circle | disc | square
        -webkit-text-stroke: <line-width> || <color>
        -webkit-text-stroke-width: <line-width>
        -webkit-user-drag: auto | none | element
        -webkit-user-modify: read-only | read-write | read-write-plaintext-only
        -webkit-writing-mode: horizontal-tb | vertical-rl | vertical-lr

        // What this engine takes in another way than Chromium, on purpose. Of `display` it has the ruby boxes of the
        // specification, and neither `list-item` with another word nor -webkit-flex.
        display: block | inline | inline-block | none | flex | inline-flex | grid | inline-grid | table | inline-table
            | table-row | table-cell | table-column | table-row-group | table-header-group | table-footer-group
            | table-column-group | table-caption | list-item | contents | run-in | flow | flow-root | math
            | ruby | ruby-base | ruby-text | ruby-base-container | ruby-text-container | -webkit-box | -webkit-inline-box
            | [ block | inline | run-in ] && [ flow | flow-root | table | flex | grid | ruby ]
        font-style: normal | italic | oblique
        font-weight: normal | bold | bolder | lighter | <integer [1,1000]>
        text-align: start | end | left | right | center | justify | match-parent | justify-all
            | -webkit-left | -webkit-right | -webkit-center
        text-align-last: auto | start | end | left | right | center | justify | match-parent
        text-transform: none | math-auto | [ capitalize | uppercase | lowercase ] || full-width || full-size-kana
        vertical-align: baseline | sub | super | text-top | text-bottom | middle | top | bottom | <lpq>
        white-space: normal | nowrap | pre | pre-wrap | pre-line
            | [ <'white-space-collapse'> | preserve-spaces ] || <'text-wrap-mode'>
        """;
}
