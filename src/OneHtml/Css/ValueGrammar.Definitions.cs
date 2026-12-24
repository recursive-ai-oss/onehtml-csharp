using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

// Value definitions written out from the current specifications for the properties whose table entry names a type the matcher
// does not define (or defines too loosely). See docs/cssom-support.md section 3.
internal static partial class ValueGrammar
{
    private const string LpNn = "<length-percentage [0,\u221E]>";

    // Types defined in terms of the grammar itself and expanded in place, so one of them may span several component values.
    private static readonly Dictionary<string, string> Extra = new(StringComparer.Ordinal)
    {
        // CSS Compositing 1 section 3 and 4.
        ["blend-mode"] = "normal | multiply | screen | overlay | darken | lighten | color-dodge | color-burn | hard-light | soft-light | difference | exclusion | hue | saturation | color | luminosity",
        // CSS Values 4 section 9.4.
        ["position"] = "[ [ left | center | right ] || [ top | center | bottom ] | [ left | center | right | <length-percentage> ] [ top | center | bottom | <length-percentage> ]? | [ [ left | right ] <length-percentage> ] && [ [ top | bottom ] <length-percentage> ] ]",
        // CSS Backgrounds 3 and CSS Masking 1.
        ["visual-box"] = "content-box | padding-box | border-box",
        ["coord-box"] = "content-box | padding-box | border-box | fill-box | stroke-box | view-box",
        ["shape-box"] = "content-box | padding-box | border-box | margin-box",
        ["geometry-box"] = "<shape-box> | fill-box | stroke-box | view-box",
        ["repeat-style"] = "repeat-x | repeat-y | [ repeat | space | round | no-repeat ]{1,2}",
        ["bg-size"] = "[ " + LpNn + " | auto ]{1,2} | cover | contain",
        ["bg-clip-value"] = "<visual-box> | [ border-area || text ]",
        ["compositing-operator"] = "add | subtract | intersect | exclude",
        ["masking-mode"] = "alpha | luminance | match-source",
        ["mask-layer"] = "[ none | <image> ] || <position> [ / <bg-size> ]? || <repeat-style> || <coord-box> || [ <coord-box> | no-clip ] || <compositing-operator> || <masking-mode>",
        // CSS Images 4 sections 2 and 3: <image> and the functions it lists. A prefixed legacy function takes any arguments.
        ["image"] = "<url> | <image-function>",
        ["image-function"] = "<gradient> | image(<color>) | <image-set-fn> | cross-fade(<cf-image>#) | light-dark(<image> , <image>) | -webkit-cross-fade() | element() | -moz-element() | paint() | src()",
        ["image-set-fn"] = "image-set(<image-set-option>#) | -webkit-image-set(<image-set-option>#)",
        ["image-set-option"] = "[ <image> | <string> ] [ <resolution> || type(<string>) ]?",
        ["cursor-image"] = "<url> | <image-set-fn> | light-dark(<cursor-leaf> , <cursor-leaf>)",
        ["cursor-leaf"] = "<url> | <image-set-fn>",
        ["cf-image"] = "[ <image> | <color> ] && <percentage [0,100]>?",
        ["gradient"] = "linear-gradient(<linear-gradient-args>) | repeating-linear-gradient(<linear-gradient-args>) | radial-gradient(<radial-gradient-args>) | repeating-radial-gradient(<radial-gradient-args>) | conic-gradient(<conic-gradient-args>) | repeating-conic-gradient(<conic-gradient-args>) | -webkit-linear-gradient() | -webkit-repeating-linear-gradient() | -webkit-radial-gradient() | -webkit-repeating-radial-gradient() | -webkit-gradient()",
        // The optional first argument is followed by a comma, and is never empty.
        ["linear-gradient-args"] = "[ [ [ <angle> | <zero> | to <side-or-corner> ] || <color-interpolation-method> ] , ]? <color-stop-list>",
        ["side-or-corner"] = "[ left | right ] || [ top | bottom ]",
        ["radial-gradient-args"] = "[ [ <radial-geometry> || <color-interpolation-method> ] , ]? <color-stop-list>",
        // Images 3 section 3.2: a circle takes one length, an ellipse two length-percentages; with no shape the count decides. Images 4 adds one or two extent keywords.
        ["radial-geometry"] = "[ circle || [ <length [0,\u221E]> | <radial-extent> ] | ellipse || [ <radial-extent>{1,2} | <length-percentage [0,\u221E]>{2} ] | <radial-extent>{1,2} | <length [0,\u221E]> | <length-percentage [0,\u221E]>{2} ] [ at <position> ]? | at <position>",
        ["radial-extent"] = "closest-side | closest-corner | farthest-side | farthest-corner",
        ["conic-gradient-args"] = "[ [ <conic-geometry> || <color-interpolation-method> ] , ]? <angular-color-stop-list>",
        ["conic-geometry"] = "from [ <angle> | <zero> ] [ at <position> ]? | at <position>",
        ["color-stop-list"] = "<linear-color-stop> [ , [ <length-percentage> , ]? <linear-color-stop> ]*",
        ["linear-color-stop"] = "<color> <length-percentage>{1,2}?",
        ["angular-color-stop-list"] = "<angular-color-stop> [ , [ [ <angle-percentage> | <zero> ] , ]? <angular-color-stop> ]*",
        ["angular-color-stop"] = "<color> [ <angle-percentage> | <zero> ]{1,2}?",
        // Scroll-driven Animations 1.
        ["timeline-range-name"] = "cover | contain | entry | exit | entry-crossing | exit-crossing",
        ["anim-range-edge"] = "normal | <length-percentage> | <timeline-range-name> <length-percentage>?",
        // CSS Grid 2 sections 7.2 and 7.3.
        ["track-breadth"] = LpNn + " | <flex [0,\u221E]> | min-content | max-content | auto",
        ["inflexible-breadth"] = LpNn + " | min-content | max-content | auto",
        ["fixed-breadth"] = LpNn,
        ["track-size"] = "<track-breadth> | minmax(<inflexible-breadth> , <track-breadth>) | fit-content(" + LpNn + ")",
        ["fixed-size"] = "<fixed-breadth> | minmax(<fixed-breadth> , <track-breadth>) | minmax(<inflexible-breadth> , <fixed-breadth>)",
        ["line-names"] = "'[' <ident-not:span,auto>* ']'",
        ["track-repeat"] = "repeat(<integer [1,\u221E]> , [ <line-names>? <track-size> ]+ <line-names>?)",
        ["fixed-repeat"] = "repeat(<integer [1,\u221E]> , [ <line-names>? <fixed-size> ]+ <line-names>?)",
        ["auto-repeat"] = "repeat([ auto-fill | auto-fit ] , [ <line-names>? <fixed-size> ]+ <line-names>?)",
        ["track-list"] = "[ <line-names>? [ <track-size> | <track-repeat> ] ]+ <line-names>?",
        ["auto-track-list"] = "[ <line-names>? [ <fixed-size> | <fixed-repeat> ] ]* <line-names>? <auto-repeat> [ <line-names>? [ <fixed-size> | <fixed-repeat> ] ]* <line-names>?",
        ["explicit-track-list"] = "[ <line-names>? <track-size> ]+ <line-names>?",
        ["line-name-list"] = "[ <line-names> | repeat([ <integer [1,\u221E]> | auto-fill ] , <line-names>+) ]+",
        ["grid-tracks"] = "none | <track-list> | <auto-track-list> | subgrid <line-name-list>?",
        ["grid-line"] = "auto | <ident-not:span,auto> | [ <nonzero-integer> && <ident-not:span,auto>? ] | [ span && [ <integer [1,\u221E]> || <ident-not:span,auto> ] ]",
        ["grid-template-value"] = "none | <grid-tracks> / <grid-tracks> | [ <line-names>? <area-string> <track-size>? <line-names>? ]+ [ / <explicit-track-list> ]?",
        ["grid-value"] = "<grid-template-value> | <grid-tracks> / [ auto-flow && dense? ] <track-size>* | [ auto-flow && dense? ] <track-size>* / <grid-tracks>",
        // CSS Filter Effects 1 section 5.
        ["filter-fn"] = "blur([ <length [0,\u221E]> ]?) | brightness(<amount>?) | contrast(<amount>?) | grayscale(<amount>?) | invert(<amount>?) | opacity(<amount>?) | saturate(<amount>?) | sepia(<amount>?) | hue-rotate([ <angle-strict> | <zero> ]?) | drop-shadow(<color>? && [ <length>{2} <length [0,\u221E]>? ]) | <url>",
        ["amount"] = "<number [0,\u221E]> | <percentage [0,\u221E]>",
        // CSS Shapes 1 section 3, CSS Masking 1 section 5.1, CSS Shapes 2 for shape().
        ["border-radius-value"] = LpNn + "{1,4} [ / " + LpNn + "{1,4} ]?",
        ["shape-radius"] = LpNn + " | closest-side | farthest-side",
        ["fill-rule"] = "nonzero | evenodd",
        ["basic-shape-base"] = "inset(<length-percentage>{1,4} [ round <border-radius-value> ]?) | circle([ <shape-radius>? [ at <position> ]? ]?) | ellipse([ [ <shape-radius>{2} ]? [ at <position> ]? ]?) | polygon([ [ <fill-rule> [ round <length [0,∞]> ]? | round <length [0,∞]> ] , ]? [ <length-percentage> <length-percentage> ]#) | rect([ <length-percentage> | auto ]{4} [ round <border-radius-value> ]?) | xywh(<length-percentage>{2} " + LpNn + "{2} [ round <border-radius-value> ]?) | shape([ <fill-rule> ]? from <coordinate-pair> , <shape-command>#)",
        ["basic-shape"] = "<basic-shape-base> | path([ <fill-rule> , ]? <svg-path>)",
        // CSS Motion Path 1 section 2.1: path() inside offset-path has no fill rule.
        ["offset-shape"] = "<basic-shape-base> | path(<svg-path>)",
        ["coordinate-pair"] = "[ left | center | right | x-start | x-end | <length-percentage> ] [ top | center | bottom | y-start | y-end | <length-percentage> ]",
        ["shape-command"] = "move <by-to> <coordinate-pair> | line <by-to> <coordinate-pair> | hline <by-to> [ <length-percentage> | left | center | right | x-start | x-end ] | vline <by-to> [ <length-percentage> | top | center | bottom | y-start | y-end ] | curve <by-to> <coordinate-pair> with <coordinate-pair> [ / <coordinate-pair> ]? | smooth <by-to> <coordinate-pair> [ with <coordinate-pair> ]? | arc <by-to> <coordinate-pair> of <length-percentage>{1,2} [ [ cw | ccw ] || [ small | large ] || [ rotate <angle-strict> ] ]? | close",
        ["by-to"] = "by | to",
        // CSS Motion Path 1.
        ["ray-fn"] = "ray([ <angle-strict> && [ closest-side | closest-corner | farthest-side | farthest-corner | sides ]? && contain? && [ at <position> ]? ])",
        ["offset-path-value"] = "none | [ <ray-fn> | <url> | <offset-shape> ] || <coord-box>",
        ["offset-rotate-value"] = "[ reverse | auto ] || <angle-strict>",
        ["offset-value"] = "[ normal | auto | <position> ]? [ <offset-path-value> [ <length-percentage> || <offset-rotate-value> ]? ]? [ / [ auto | <position> ] ]?",
        // CSS Fonts 4.
        ["color-interpolation-method"] = "in [ srgb | srgb-linear | display-p3 | display-p3-linear | a98-rgb | prophoto-rgb | rec2020 | lab | oklab | xyz | xyz-d50 | xyz-d65 | [ hsl | hwb | lch | oklch ] [ [ shorter | longer | increasing | decreasing ] hue ]? ]",
        ["palette-mix-value"] = "palette-mix([ <color-interpolation-method> , ]? [ [ normal | light | dark | <dashed-ident> | <palette-mix-value> ] && <percentage [0,100]>? ]#)",
        // CSS Text 4 and CSS Text Decoration.
        ["text-edge"] = "[ text | cap | ex | ideographic | ideographic-ink ] [ text | alphabetic | ideographic | ideographic-ink ]? | alphabetic",
        ["text-spacing-trim-value"] = "normal | space-all | space-first | trim-start | trim-both | trim-all | auto",
        ["text-autospace-value"] = "normal | auto | no-autospace | [ ideograph-alpha || ideograph-numeric || punctuation ] || [ insert | replace ]",
        // CSS Inline 3.
        ["alignment-baseline-value"] = "baseline | alphabetic | ideographic | middle | central | mathematical | text-bottom | text-top | hanging",
        ["baseline-shift-value"] = LpNn.Replace(" [0,\u221E]", string.Empty, StringComparison.Ordinal) + " | sub | super | top | center | bottom",
        // CSS Lists 3 and CSS Counter Styles 3.
        ["symbols-fn"] = "symbols([ [ cyclic | symbolic | fixed ]? <string>+ | [ numeric | alphabetic ] <string>{2,} ])",
        ["list-style-type-value"] = "<ident-not:none> | <symbols-fn> | <string> | none",
        ["counter-fn"] = "counter(<ident-not:none> [ , [ <ident-not:none> | <symbols-fn> ] ]?) | counters(<ident-not:none> , <string> [ , [ <ident-not:none> | <symbols-fn> ] ]?)",
        ["content-item"] = "<string> | <image> | contents | open-quote | close-quote | no-open-quote | no-close-quote | <counter-fn> | <leader()> | <target-counter()> | <target-counters()> | <target-text()> | <string()> | <content()> | <element()>",
        ["content-value"] = "normal | none | <content-item>+ [ / [ <string> | <counter-fn> ]+ ]?",
        // CSS UI 4.
        ["cursor-keyword"] = "auto | default | none | context-menu | help | pointer | progress | wait | cell | crosshair | text | vertical-text | alias | copy | move | no-drop | not-allowed | grab | grabbing | e-resize | n-resize | ne-resize | nw-resize | s-resize | se-resize | sw-resize | w-resize | ew-resize | ns-resize | nesw-resize | nwse-resize | col-resize | row-resize | all-scroll | zoom-in | zoom-out",
        // CSS Display 3 section 2.
        ["display-outside"] = "block | inline | run-in",
        ["display-inside"] = "flow | flow-root | table | flex | grid | ruby",
        ["display-listitem"] = "<display-outside>? && [ flow | flow-root ]? && list-item",
        ["display-internal"] = "table-row-group | table-header-group | table-footer-group | table-row | table-cell | table-column-group | table-column | table-caption | ruby-base | ruby-text | ruby-base-container | ruby-text-container",
        ["display-box"] = "contents | none",
        // The legacy two-keyword forms of CSS Display 3 section 2.7, and the prefixed box types browsers still accept.
        ["display-legacy"] = "inline-block | inline-table | inline-flex | inline-grid | -webkit-box | -webkit-inline-box",
        // CSS Box Alignment 3 section 4.
        ["self-position"] = "center | start | end | self-start | self-end | flex-start | flex-end",
        ["content-distribution"] = "space-between | space-around | space-evenly | stretch",
        ["content-position"] = "center | start | end | flex-start | flex-end",
        ["overflow-position"] = "unsafe | safe",
        ["baseline-position"] = "[ first | last ]? && baseline",
        // CSS Easing 2 section 2 and CSS Transitions 2 and CSS Animations 2.
        ["easing-function"] = "linear | ease | ease-in | ease-out | ease-in-out | step-start | step-end | <linear()> | cubic-bezier(<number>#{4}) | steps(<integer> [ , [ jump-start | jump-end | jump-none | jump-both | start | end ] ]?)",
        ["single-animation-direction"] = "normal | reverse | alternate | alternate-reverse",
        ["single-animation-fill-mode"] = "none | forwards | backwards | both",
        ["single-animation-iteration-count"] = "infinite | <number [0,\u221E]>",
        ["single-animation-play-state"] = "running | paused",
        ["single-animation-composition"] = "replace | add | accumulate",
        ["single-animation-timeline"] = "auto | none | <dashed-ident> | <scroll()> | <view()>",
        ["keyframes-name"] = "<custom-ident> | <string>",
        ["single-animation"] = "<time> || <easing-function> || <time> || <single-animation-iteration-count> || <single-animation-direction> || <single-animation-fill-mode> || <single-animation-play-state> || [ none | <keyframes-name> ] || <single-animation-timeline>",
        ["single-transition-property"] = "all | <custom-ident>",
        ["transition-behavior-value"] = "normal | allow-discrete",
        ["single-transition"] = "[ none | <single-transition-property> ] || <time> || <easing-function> || <time> || <transition-behavior-value>",
        // CSS Backgrounds 3 section 3 and CSS Images 4.
        ["bg-image"] = "none | <image>",
        ["bg-position"] = "<position>",
        ["bg-layer"] = "<bg-image> || <position> [ / <bg-size> ]? || <repeat-style> || [ scroll | fixed | local ] || <visual-box> || <visual-box>",
        ["final-bg-layer"] = "<color> || <bg-image> || <position> [ / <bg-size> ]? || <repeat-style> || [ scroll | fixed | local ] || <visual-box> || <visual-box>",
        ["repetition"] = "repeat | space | round | no-repeat",
        ["image-1D"] = "<image>",
        ["mask-reference"] = "none | <image> | <url>",
        ["opacity-value"] = "<number> | <percentage>",
        // CSS Fonts 4.
        ["absolute-size"] = "xx-small | x-small | small | medium | large | x-large | xx-large | xxx-large",
        ["relative-size"] = "larger | smaller",
        ["font-weight-absolute"] = "normal | bold | <number [1,1000]>",
        ["font-family-name"] = "<string> | <custom-ident>+",
        ["generic-font-family"] = "serif | sans-serif | cursive | fantasy | monospace | system-ui | ui-serif | ui-sans-serif | ui-monospace | ui-rounded | emoji | math | fangsong",
        ["system-font-family-name"] = "caption | icon | menu | message-box | small-caption | status-bar",
        ["font-variant-css2"] = "normal | small-caps",
        ["font-width-css3"] = "normal | ultra-condensed | extra-condensed | condensed | semi-condensed | semi-expanded | expanded | extra-expanded | ultra-expanded",
        ["common-lig-values"] = "common-ligatures | no-common-ligatures",
        ["discretionary-lig-values"] = "discretionary-ligatures | no-discretionary-ligatures",
        ["historical-lig-values"] = "historical-ligatures | no-historical-ligatures",
        ["contextual-alt-values"] = "contextual | no-contextual",
        ["numeric-figure-values"] = "lining-nums | oldstyle-nums",
        ["numeric-spacing-values"] = "proportional-nums | tabular-nums",
        ["numeric-fraction-values"] = "diagonal-fractions | stacked-fractions",
        ["east-asian-variant-values"] = "jis78 | jis83 | jis90 | jis04 | simplified | traditional",
        ["east-asian-width-values"] = "full-width | proportional-width",
        ["font-feature-value-name"] = "<custom-ident>",
        // CSS Basic UI 4 section 4.
        ["outline-line-style"] = "none | dotted | dashed | solid | double | groove | ridge | inset | outset",
        // SVG 2 section 13.
        ["paint"] = "none | <color> | <url> [ none | <color> ]? | context-fill | context-stroke",
        ["marker-ref"] = "none | <url>",
        // CSS Anchor Positioning 1.
        ["anchor-name"] = "<dashed-ident>",
        // CSS Backgrounds 3 and CSS Images 4, as the property table writes them.
        ["border-radius"] = "<length-percentage [0,\u221E]>{1,2}",
        // CSS Gap Decorations 1: the lists of widths, styles and colours of the gap rules, and their insets.
        ["inset-value"] = "<length-percentage> | overlap-join",
        ["filter-value-list"] = "<filter-fn>+",
        ["transform-list"] = "<transform-function>+",
        // CSS Anchor Positioning 1 sections 3, 4 and 5.
        ["position-area"] = "none | [ [ left | center | right | span-left | span-right | x-start | x-end | span-x-start | span-x-end | x-self-start | x-self-end | span-x-self-start | span-x-self-end | span-all ] || [ top | center | bottom | span-top | span-bottom | y-start | y-end | span-y-start | span-y-end | y-self-start | y-self-end | span-y-self-start | span-y-self-end | span-all ] | [ block-start | center | block-end | span-block-start | span-block-end | span-all ] || [ inline-start | center | inline-end | span-inline-start | span-inline-end | span-all ] | [ self-block-start | center | self-block-end | span-self-block-start | span-self-block-end | span-all ] || [ self-inline-start | center | self-inline-end | span-self-inline-start | span-self-inline-end | span-all ] | [ start | center | end | span-start | span-end | span-all ]{1,2} | [ self-start | center | self-end | span-self-start | span-self-end | span-all ]{1,2} ]",
        // CSS Gap Decorations 1 section 3: comma-separated lists of values, with repeat() for runs of them.
        ["line-width-list"] = "[ <line-width> | repeat(<integer [1,\u221E]> , [ <line-width> ]#) ]#",
        ["auto-line-width-list"] = "[ [ <line-width> | repeat(<integer [1,\u221E]> , [ <line-width> ]#) ]# , ]? repeat(auto , [ <line-width> ]#) [ , [ <line-width> | repeat(<integer [1,\u221E]> , [ <line-width> ]#) ]# ]?",
        ["line-style-list"] = "[ <line-style> | repeat(<integer [1,\u221E]> , [ <line-style> ]#) ]#",
        ["auto-line-style-list"] = "[ [ <line-style> | repeat(<integer [1,\u221E]> , [ <line-style> ]#) ]# , ]? repeat(auto , [ <line-style> ]#) [ , [ <line-style> | repeat(<integer [1,\u221E]> , [ <line-style> ]#) ]# ]?",
        ["line-color-list"] = "[ <color> | repeat(<integer [1,\u221E]> , [ <color> ]#) ]#",
        ["auto-line-color-list"] = "[ [ <color> | repeat(<integer [1,\u221E]> , [ <color> ]#) ]# , ]? repeat(auto , [ <color> ]#) [ , [ <color> | repeat(<integer [1,\u221E]> , [ <color> ]#) ]# ]?",
        ["gap-rule"] = "<line-width> || <line-style> || <color>",
        ["gap-rule-or-repeat"] = "<gap-rule> | repeat(<integer [1,\u221E]> , <gap-rule>#)",
        ["gap-rule-list"] = "<gap-rule-or-repeat>#",
        ["gap-auto-rule-list"] = "[ <gap-rule-or-repeat># , ]? repeat(auto , <gap-rule>#) [ , <gap-rule-or-repeat># ]?",
        // CSS Containment 3 section 3.1: the names `none`, `and`, `not` and `or` are not container names.
        ["container-name-list"] = "none | <ident-not:none,and,not,or>+",
        // CSS Basic UI 4 section 4.2 and Chrome's legacy keyword set for the property.
        ["compat-auto"] = "searchfield | textarea | checkbox | radio | menulist | listbox | meter | progress-bar | button",
        ["compat-special"] = "textfield | menulist-button",
        ["try-size"] = "most-width | most-height | most-block-size | most-inline-size",
        ["try-tactic"] = "flip-block || flip-inline || flip-start",
        // CSS Shapes 1 section 3.1 (the shapes the rectangle forms of basic-shape name).
        ["basic-shape-rect"] = "inset(<length-percentage>{1,4} [ round <'border-radius'> ]?) | rect([ <length-percentage> | auto ]{4} [ round <'border-radius'> ]?) | xywh(<length-percentage>{2} <length-percentage [0,\u221E]>{2} [ round <'border-radius'> ]?)",
    };

    // A property's whole value definition where the property table's entry cannot be matched as it stands. The check is conjunctive: a
    // declaration the older checks accept must also match this definition (or be undecidable) to be supported.
    private static readonly Dictionary<string, string> Properties = new(StringComparer.Ordinal)
    {
        ["isolation"] = "auto | isolate",
        ["mix-blend-mode"] = "<blend-mode> | plus-darker | plus-lighter",
        ["background-blend-mode"] = "<blend-mode>#",
        ["background-attachment"] = "[ scroll | fixed | local ]#",
        ["background-clip"] = "<bg-clip-value>#",
        ["background-origin"] = "<visual-box>#",
        ["background-repeat"] = "<repeat-style>#",
        ["background-size"] = "<bg-size>#",
        ["border-top-left-radius"] = LpNn + "{1,2}",
        ["border-top-right-radius"] = LpNn + "{1,2}",
        ["border-bottom-left-radius"] = LpNn + "{1,2}",
        ["border-bottom-right-radius"] = LpNn + "{1,2}",
        ["box-shadow"] = "none | [ <color>? && [ <length>{2} [ <length [0,\u221E]> <length>? ]? ] && inset? ]#",
        ["text-shadow"] = "none | [ <color>? && <length>{2} <length [0,\u221E]>? ]#",
        ["orphans"] = "<integer [1,\u221E]>",
        ["widows"] = "<integer [1,\u221E]>",
        ["color-scheme"] = "normal | [ light | dark | <ident-not:normal,only> ]+ && only?",
        ["content"] = "<content-value>",
        ["font-feature-settings"] = "normal | [ <opentype-tag> [ <integer [0,\u221E]> | on | off ]? ]#",
        ["font-variation-settings"] = "normal | [ <opentype-tag> <number> ]#",
        ["font-language-override"] = "normal | <lang-tag>",
        ["font-palette"] = "normal | light | dark | <dashed-ident> | <palette-mix-value>",
        ["grid-auto-columns"] = "<track-size>+",
        ["grid-auto-rows"] = "<track-size>+",
        ["grid-template-columns"] = "<grid-tracks>",
        ["grid-template-rows"] = "<grid-tracks>",
        ["grid-template-areas"] = "none | <area-string>+",
        ["grid-column"] = "<grid-line> [ / <grid-line> ]?",
        ["grid-row"] = "<grid-line> [ / <grid-line> ]?",
        ["grid-template"] = "<grid-template-value>",
        ["grid"] = "<grid-value>",
        ["animation-range-start"] = "[ <anim-range-edge> ]#",
        ["animation-range-end"] = "[ <anim-range-edge> ]#",
        ["animation-range"] = "[ <anim-range-edge> <anim-range-edge>? ]#",
        ["object-position"] = "<position>",
        ["perspective-origin"] = "<position>",
        ["mask-position"] = "<position>#",
        ["mask-repeat"] = "<repeat-style>#",
        ["mask-size"] = "<bg-size>#",
        ["mask-composite"] = "<compositing-operator>#",
        ["mask-mode"] = "<masking-mode>#",
        ["mask-origin"] = "<coord-box>#",
        ["mask-clip"] = "[ <coord-box> | no-clip ]#",
        ["mask"] = "<mask-layer>#",
        ["offset-position"] = "normal | auto | <position>",
        ["offset-anchor"] = "auto | <position>",
        ["offset-path"] = "<offset-path-value>",
        ["offset-rotate"] = "<offset-rotate-value>",
        ["offset"] = "<offset-value>",
        ["ruby-overhang"] = "auto | none | spaces",
        ["line-clamp"] = "none | [ <integer [1,∞]> || [ no-ellipsis | ellipsis | auto | <string> ] || [ auto | discard ] ] -webkit-legacy?",
        ["text-emphasis-position"] = "auto | [ over | under ] && [ right | left ]?",
        ["outline-color"] = "auto | <color>",
        ["outline-offset"] = "<length> | inset",
        ["clip-path"] = "none | <url> | [ <basic-shape> || <geometry-box> ]",
        ["shape-outside"] = "none | [ <basic-shape> || <shape-box> ] | <image>",
        ["shape-image-threshold"] = "<number> | <percentage>",
        // CSS Containment 3 section 3.1: the names `none`, `and`, `not` and `or` are not container names (they are reserved for @container conditions).
        ["container-name"] = "none | <ident-not:none,and,not,or>+",
        ["filter"] = "none | [ <filter-fn> ]+",
        ["backdrop-filter"] = "none | [ <filter-fn> ]+",
        ["transform"] = "none | <transform-function>+",
        ["aspect-ratio"] = "auto || [ <number [0,\u221E]> [ / <number [0,\u221E]> ]? ]",
        ["contain-intrinsic-size"] = "[ auto? [ none | <length [0,\u221E]> ] ]{1,2}",
        ["contain-intrinsic-width"] = "auto? [ none | <length [0,\u221E]> ]",
        ["contain-intrinsic-height"] = "auto? [ none | <length [0,\u221E]> ]",
        ["contain-intrinsic-inline-size"] = "auto? [ none | <length [0,\u221E]> ]",
        ["contain-intrinsic-block-size"] = "auto? [ none | <length [0,\u221E]> ]",
        ["column-count"] = "auto | <integer [1,\u221E]>",
        ["column-width"] = "auto | <length [0,\u221E]>",
        ["border-block-start-color"] = "<color>",
        ["border-block-end-color"] = "<color>",
        ["border-inline-start-color"] = "<color>",
        ["border-inline-end-color"] = "<color>",
        ["scroll-padding"] = "[ auto | " + LpNn + " ]{1,4}",
        ["scroll-padding-block"] = "[ auto | " + LpNn + " ]{1,2}",
        ["scroll-padding-inline"] = "[ auto | " + LpNn + " ]{1,2}",
        ["-webkit-line-clamp"] = "none | <integer [1,\u221E]>",
        ["page"] = "auto | <custom-ident>",
        ["list-style-type"] = "<list-style-type-value>",
        ["list-style"] = "[ inside | outside ] || [ <image> | none ] || <list-style-type-value>",
        ["image-orientation"] = "from-image | none",
        ["vertical-align"] = "[ first | last ] || <alignment-baseline-value> || <baseline-shift-value>",
        ["alignment-baseline"] = "<alignment-baseline-value>",
        ["dominant-baseline"] = "auto | text-bottom | alphabetic | ideographic | middle | central | mathematical | hanging | text-top",
        ["text-box-edge"] = "auto | <text-edge>",
        ["text-box-trim"] = "none | trim-start | trim-end | trim-both",
        ["text-box"] = "normal | [ none | trim-start | trim-end | trim-both ] || [ auto | <text-edge> ]",
        ["text-autospace"] = "<text-autospace-value>",
        ["text-spacing-trim"] = "<text-spacing-trim-value>",
        ["text-spacing"] = "none | auto | <text-spacing-trim-value> || <text-autospace-value>",
        ["counter-increment"] = "[ <ident-not:none> <integer>? ]+ | none",
        ["counter-set"] = "[ <ident-not:none> <integer>? ]+ | none",
        ["counter-reset"] = "[ <ident-not:none> <integer>? | reversed(<ident-not:none>) <integer>? ]+ | none",
        ["cursor"] = "[ [ <cursor-image> [ <number> <number> ]? ] , ]* <cursor-keyword>",
        // SVG 2 geometry properties also take a bare number, as browsers read them.
        ["x"] = "<length-percentage> | <number>",
        ["y"] = "<length-percentage> | <number>",
        ["cx"] = "<length-percentage> | <number>",
        ["cy"] = "<length-percentage> | <number>",
        ["r"] = "<length-percentage [0,\u221E]> | <number [0,\u221E]>",
        ["rx"] = "auto | <length-percentage [0,\u221E]> | <number [0,\u221E]>",
        ["ry"] = "auto | <length-percentage [0,\u221E]> | <number [0,\u221E]>",
        ["will-change"] = "auto | [ scroll-position | contents | <ident-not:will-change,none,all,auto,scroll-position,contents> ]#",
    };

    // Definitions of properties that browsers check when the declaration is parsed, so a value outside them drops the declaration in the
    // cascade as well as failing CSS.supports. Each is the property's grammar from its specification, as Chrome accepts it.
    private const string SizeValue = "<box-size> | -webkit-fit-content | -webkit-min-content | -webkit-max-content";
    private const string MarginValue = "<length-percentage> | auto";

    private static readonly Dictionary<string, string> ParseTime = new(StringComparer.Ordinal)
    {
        // The properties with a unitless length quirk (CSS Values 4 appendix C): a number without a unit that the quirk has not
        // rewritten is invalid, so these are judged in full. The legacy sizing keywords are those Chrome 156 takes.
        ["width"] = "auto | " + SizeValue,
        ["height"] = "auto | " + SizeValue,
        ["min-width"] = "auto | " + SizeValue,
        ["min-height"] = "auto | " + SizeValue,
        ["max-width"] = "none | " + SizeValue,
        ["max-height"] = "none | " + SizeValue,
        ["margin-top"] = MarginValue,
        ["margin-right"] = MarginValue,
        ["margin-bottom"] = MarginValue,
        ["margin-left"] = MarginValue,
        ["border-top-width"] = "<line-width>",
        ["border-right-width"] = "<line-width>",
        ["border-bottom-width"] = "<line-width>",
        ["border-left-width"] = "<line-width>",
        ["text-indent"] = "<length-percentage> && hanging? && each-line?",
        ["vertical-align"] = "[ first | last ] || <alignment-baseline-value> || <baseline-shift-value> | -webkit-baseline-middle",
        ["mask-position"] = "<position>#",
        // CSS Anchor Positioning 1.
        ["anchor-name"] = "none | <dashed-ident>#",
        ["anchor-scope"] = "none | all | <dashed-ident>#",
        ["position-anchor"] = "auto | <dashed-ident> | none | match-parent",
        ["position-area"] = "<position-area>",
        ["position-try"] = "<'position-try-order'>? <'position-try-fallbacks'>",
        ["position-try-fallbacks"] = "none | [ [ <dashed-ident> || <try-tactic> ] | <position-area> ]#",
        ["position-try-order"] = "normal | <try-size>",
        ["position-visibility"] = "always | [ [ anchor-valid | anchors-valid ] || [ anchor-visible | anchors-visible ] || no-overflow ]",
        // CSS Shapes 1 and CSS Images 4.
        ["object-view-box"] = "none | <basic-shape-rect>",
        // CSS Overscroll Behavior 1 section 2: the shorthand takes one or two keywords.
        ["overscroll-behavior"] = "[ contain | none | auto ]{1,2}",
        ["overscroll-behavior-x"] = "contain | none | auto",
        ["overscroll-behavior-y"] = "contain | none | auto",
        // `base` is CSS Forms 1's opt-in to the base appearance; the engine lays form controls out for it.
        ["appearance"] = "none | auto | base | base-select | <compat-auto> | <compat-special>",
        // CSS Multi-column 2 section 5.1: the integer form spans that many columns and `auto` is the current draft's. A zero or negative integer is invalid.
        ["column-span"] = "none | <integer [1,\u221E]> | all | auto",
        // CSS Containment 3 section 3.3: the name list is that of container-name, so `none` is a name only on its own.
        ["container"] = "<container-name-list> [ / <'container-type'> ]?",
        // CSS Borders 4 section 4: border colours are colours.
        ["border-top-color"] = "<color>",
        ["border-right-color"] = "<color>",
        ["border-bottom-color"] = "<color>",
        ["border-left-color"] = "<color>",
        ["border-start-start-radius"] = LpNn + "{1,2}",
        ["border-start-end-radius"] = LpNn + "{1,2}",
        ["border-end-start-radius"] = LpNn + "{1,2}",
        ["border-end-end-radius"] = LpNn + "{1,2}",
        // SVG 2 and CSS Masking 1.
        ["fill"] = "<paint>",
        ["stroke"] = "<paint>",
        ["fill-opacity"] = "<number> | <percentage>",
        ["stroke-opacity"] = "<number> | <percentage>",
        ["flood-opacity"] = "<number> | <percentage>",
        ["stop-opacity"] = "<number> | <percentage>",
        ["stroke-width"] = "<length-percentage [0,\u221E]> | <number [0,\u221E]>",
        ["stroke-miterlimit"] = "<number [0,\u221E]>",
        ["stroke-dasharray"] = "none | [ <length-percentage [0,\u221E]> | <number [0,\u221E]> ]+#",
        ["marker"] = "none | <url>",
        ["marker-start"] = "none | <url>",
        ["marker-mid"] = "none | <url>",
        ["marker-end"] = "none | <url>",
        ["mask-image"] = "<mask-reference>#",
        // CSS Transforms 2 section 5: a zero angle is written with its unit.
        ["rotate"] = "none | <angle-strict> | [ x | y | z | <number>{3} ] && <angle-strict>",
        ["hyphenate-limit-chars"] = "[ auto | <integer [1,\u221E]> ]{1,3}",
        ["view-transition-class"] = "none | <ident-not:none>+",
        // CSS Gap Decorations 1: the longhands take lists, the insets lengths.
        ["column-rule-inset-cap-start"] = "<inset-value>",
        ["column-rule-inset-cap-end"] = "<inset-value>",
        ["column-rule-inset-junction-start"] = "<inset-value>",
        ["column-rule-inset-junction-end"] = "<inset-value>",
        ["row-rule-inset-cap-start"] = "<inset-value>",
        ["row-rule-inset-cap-end"] = "<inset-value>",
        ["row-rule-inset-junction-start"] = "<inset-value>",
        ["row-rule-inset-junction-end"] = "<inset-value>",
        ["column-rule-inset-cap"] = "<inset-value>{1,2}",
        ["row-rule-inset-cap"] = "<inset-value>{1,2}",
        ["column-rule-inset-junction"] = "<inset-value>{1,2}",
        ["row-rule-inset-junction"] = "<inset-value>{1,2}",
        ["rule-inset-cap"] = "<inset-value>{1,2}",
        ["rule-inset-junction"] = "<inset-value>{1,2}",
        ["column-rule-inset-start"] = "<inset-value>",
        ["column-rule-inset-end"] = "<inset-value>",
        ["row-rule-inset-start"] = "<inset-value>",
        ["row-rule-inset-end"] = "<inset-value>",
        ["rule-inset-start"] = "<inset-value>",
        ["rule-inset-end"] = "<inset-value>",
        ["column-rule-inset"] = "<inset-value>{1,2} [ / <inset-value>{1,2} ]?",
        ["row-rule-inset"] = "<inset-value>{1,2} [ / <inset-value>{1,2} ]?",
        ["rule-inset"] = "<inset-value>{1,2} [ / <inset-value>{1,2} ]?",
        ["column-rule-color"] = "<line-color-list> | <auto-line-color-list>",
        ["column-rule-style"] = "<line-style-list> | <auto-line-style-list>",
        ["column-rule-width"] = "<line-width-list> | <auto-line-width-list>",
        ["column-rule"] = "<gap-rule-list> | <gap-auto-rule-list>",
        ["row-rule"] = "<gap-rule-list> | <gap-auto-rule-list>",
        ["rule"] = "<gap-rule-list> | <gap-auto-rule-list>",
        ["row-rule-color"] = "<line-color-list> | <auto-line-color-list>",
        ["row-rule-style"] = "<line-style-list> | <auto-line-style-list>",
        ["row-rule-width"] = "<line-width-list> | <auto-line-width-list>",
        ["rule-color"] = "<line-color-list> | <auto-line-color-list>",
        ["rule-style"] = "<line-style-list> | <auto-line-style-list>",
        ["rule-width"] = "<line-width-list> | <auto-line-width-list>",
        ["interest-delay"] = "[ normal | <time [0s,\u221E]> ]{1,2}",
        // CSS Masking 1 section 6.6: `text` and the old box names are taken under -webkit-mask-clip only.
        ["mask-clip"] = "[ <coord-box> | no-clip ]#",
        // CSS Text 3 section 6.1, with the -webkit- keywords browsers take.
        ["text-align"] = "start | end | left | right | center | <string> | justify | match-parent | justify-all | -webkit-center | -webkit-left | -webkit-right | -webkit-auto | -webkit-match-parent",
    };

    /// <summary>The hand-written value definition for <paramref name="property"/>, or null when the property table's own entry is used.</summary>
    internal static string? PropertyDefinition(string property) =>
        ParseTime.TryGetValue(property, out string? p) ? p : Properties.TryGetValue(property, out string? d) ? d : null;

    /// <summary>Whether the property is one judged in full only so that a number without its unit is invalid where no quirk applies.</summary>
    internal static bool IsJudgedForQuirks(string property) => property is "width" or "height" or "min-width" or "min-height" or "max-width"
        or "max-height" or "margin-top" or "margin-right" or "margin-bottom" or "margin-left" or "border-top-width" or "border-right-width"
        or "border-bottom-width" or "border-left-width" or "text-indent" or "vertical-align" or "mask-position";

    /// <summary>The definition of a property that is checked when its declaration is parsed (see <see cref="ParseTime"/>), or null.</summary>
    internal static string? ParseTimeDefinition(string property) => ParseTime.TryGetValue(property, out string? d) ? d : null;

    /// <summary>Whether <paramref name="name"/> is a value type the matcher defines or decides itself, so a grammar naming it is checked in full.</summary>
    internal static bool IsDefined(string name) =>
        name is "custom-ident" or "dashed-ident" or "ident" or "image" or "angle-strict" or "nonzero-integer" or "opentype-tag" or "lang-tag" or "area-string" or "svg-path"
        || name.StartsWith("ident-not:", StringComparison.Ordinal)
        || Named.ContainsKey(name) || Extra.ContainsKey(name) || SimpleSyntax.Supported(name);

    private static GNode? NamedGrammar(string name)
    {
        string? def;
        if (!Named.TryGetValue(name, out def) && !Extra.TryGetValue(name, out def))
        {
            return null;
        }

        return Cache.GetOrAdd(def, static s => Parse(s));
    }

    // Types that are predicates on one component value rather than grammars.
    private static bool SpecialType(string name, TokenRange r, int i, out bool handled)
    {
        handled = true;
        if (name.StartsWith("ident-not:", StringComparison.Ordinal))
        {
            // <custom-ident> without the listed words (CSS Values 4 section 4.2: also without the CSS-wide keywords and "default").
            if (r.Kind(i) != CssTokenKind.Ident)
            {
                return false;
            }

            ReadOnlySpan<char> word = r.Name(i, out _);
            if (CssWideKeywords.FromName(word) != CssWideKeyword.None || word.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            foreach (string excluded in name["ident-not:".Length..].Split(','))
            {
                if (word.Equals(excluded, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        switch (name)
        {
            case "angle-strict":
                // An angle with a unit, or a math function; the unitless zero is a different type (<zero>) where a property allows it.
                return r.Kind(i) != CssTokenKind.Number && SimpleSyntax.Matches("angle", false, r, i);
            case "nonzero-integer":
                return r.Kind(i) == CssTokenKind.Number && SimpleSyntax.Matches("integer", false, r, i) && r.Number(i) != 0;
            case "opentype-tag":
                // CSS Fonts 4 sections 6.12 and 7: a string of exactly four printable ASCII characters (U+0020 to U+007E).
                return r.Kind(i) == CssTokenKind.QuotedString && StringBody(r, i, out ReadOnlySpan<char> tag) && tag.Length == 4 && IsPrintableAscii(tag);
            case "lang-tag":
                // CSS Fonts 4 section 6.10 (font-language-override): one to four printable ASCII characters.
                return r.Kind(i) == CssTokenKind.QuotedString && StringBody(r, i, out ReadOnlySpan<char> lang) && lang.Length is >= 1 and <= 4 && IsPrintableAscii(lang);
            case "area-string":
                // CSS Grid 2 section 7.3: a string that holds at least one cell name or null cell token.
                return r.Kind(i) == CssTokenKind.QuotedString && StringBody(r, i, out ReadOnlySpan<char> area) && !area.Trim().IsEmpty;
            case "svg-path":
                return r.Kind(i) == CssTokenKind.QuotedString && StringBody(r, i, out ReadOnlySpan<char> path) && SvgPathIsValid(path);
            default:
                handled = false;
                return false;
        }
    }

    private static bool StringBody(TokenRange r, int i, out ReadOnlySpan<char> body)
    {
        ReadOnlySpan<char> raw = r.Text(i);
        if (raw.Length < 2)
        {
            body = default;
            return false;
        }

        if (raw.Contains('\\'))
        {
            // Escapes stand for one character each once decoded (CSS Syntax 3 section 4.3.7).
            body = CssChars.Decode(raw[1..^1], inString: true);
            return true;
        }

        body = raw[1..^1];
        return true;
    }

    private static bool IsPrintableAscii(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
        {
            if (c is < ' ' or > '~')
            {
                return false;
            }
        }

        return true;
    }

    // SVG 2 path data grammar: a moveto first, then commands with the right number of numbers; an empty path is invalid for path().
    private static bool SvgPathIsValid(ReadOnlySpan<char> s)
    {
        int p = 0;
        bool any = false;
        while (true)
        {
            SkipSep(s, ref p, commas: false);
            if (p >= s.Length)
            {
                return any;
            }

            char c = s[p++];
            int args = char.ToLowerInvariant(c) switch
            {
                'm' or 'l' or 't' => 2,
                'h' or 'v' => 1,
                'c' => 6,
                's' or 'q' => 4,
                'a' => 7,
                'z' => 0,
                _ => -1,
            };
            if (args < 0 || (!any && c is not ('M' or 'm')))
            {
                return false;
            }

            any = true;
            if (args == 0)
            {
                continue;
            }

            int groups = 0;
            while (true)
            {
                int save = p;
                SkipSep(s, ref p, commas: groups > 0);
                bool ok = true;
                for (int k = 0; k < args && ok; k++)
                {
                    if (k > 0)
                    {
                        SkipSep(s, ref p, commas: true);
                    }

                    ok = char.ToLowerInvariant(c) == 'a' && k is 3 or 4 ? Flag(s, ref p) : Number(s, ref p);
                }

                if (!ok)
                {
                    if (groups == 0)
                    {
                        return false;
                    }

                    p = save;
                    break;
                }

                groups++;
            }
        }
    }

    private static void SkipSep(ReadOnlySpan<char> s, ref int p, bool commas)
    {
        bool comma = false;
        while (p < s.Length && (s[p] is ' ' or '\t' or '\n' or '\r' or '\f' || (commas && !comma && s[p] == ',')))
        {
            comma |= s[p] == ',';
            p++;
        }
    }

    private static bool Flag(ReadOnlySpan<char> s, ref int p)
    {
        if (p < s.Length && s[p] is '0' or '1')
        {
            p++;
            return true;
        }

        return false;
    }

    private static bool Number(ReadOnlySpan<char> s, ref int p)
    {
        int q = p;
        if (q < s.Length && s[q] is '+' or '-')
        {
            q++;
        }

        int digits = 0;
        while (q < s.Length && char.IsAsciiDigit(s[q]))
        {
            q++;
            digits++;
        }

        if (q < s.Length && s[q] == '.')
        {
            q++;
            while (q < s.Length && char.IsAsciiDigit(s[q]))
            {
                q++;
                digits++;
            }
        }

        if (digits == 0)
        {
            return false;
        }

        if (q < s.Length && s[q] is 'e' or 'E')
        {
            int e = q + 1;
            if (e < s.Length && s[e] is '+' or '-')
            {
                e++;
            }

            int ed = 0;
            while (e < s.Length && char.IsAsciiDigit(s[e]))
            {
                e++;
                ed++;
            }

            if (ed > 0)
            {
                q = e;
            }
        }

        p = q;
        return true;
    }
}
