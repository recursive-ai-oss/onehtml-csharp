# CSS values, the property table, media queries and `@supports`

Normative behaviour of the value layer of `RecursiveAI.OneHtml.Css`, written so another language can reproduce it. It
sits on the tokens and component values of `css-syntax.md`. The algorithms are those of CSS Values and Units 4,
CSS Color 4 (with the Color 5 relative-color and `color-mix()` parts), CSS Variables 1, Media Queries 5 and CSS
Conditional 3 as of 20 October 2026; this file records what those texts leave open and what is not implemented.

## Property table

- **Source.** `ed/css.json` of the `@webref/css@latest` branch of <https://github.com/w3c/webref>, commit
  `bb927df3d6cc86f1c0beca204844a170a0843a18` (committed 2026-10-22), SHA-256
  `30cb8daa786d6c27a1f74c5d413311c785ee0eec1dd34c65e8a4e6681c86baca`. This is webref's merged extract of every CSS
  specification's property definitions, not the per-spec curated files.
- **Generator.** `tools/generate-css-properties.py <css.json>` writes `src/OneHtml/Css/Generated/PropertyTableData.g.cs`.
  It checks the input against the pinned SHA-256, is deterministic, and records commit and date in the generated file.
  The fetch commands are in the script's header. `tools/generate-css-colors.py` does the same for the named-color
  table of CSS Color 4 (`Generated/NamedColors.g.cs`).
- **Content.** 890 properties, of which 180 are shorthands, 64 are logical-property members (20 logical groups), and 127
  are legacy aliases. Each entry has its name, inheritance (yes, no, "see longhands", unspecified), initial value as
  text, applies-to, percentages, computed-value text, value syntax, alias target, longhands, reset-only longhands
  and logical group. The initial value is parsed to component values on first use.
- **Prose values.** An initial value is "text" only when the source gives a value that is CSS. Otherwise the entry says
  which kind of prose it is and the initial value is not guessed:
  - *see longhands* (98): `all`, `animation`, `background`, `border` and its sides, `color-adjust`, `columns`,
    `container`, `font`, `gap`, `list-style`, `margin-block`, `margin-inline`, `mask`, `offset`, `outline`,
    `padding-block`, `padding-inline`, `text-decoration`, `transition`, the `rule*` and `column-rule*` families, the
    `corner-*-shape` family, the `timeline-trigger*` and `*-timeline` shorthands, `place-items`, `cue`, `pause`, `rest`,
    and the others the generator reports with `PropertyInitialKind.SeeLonghands`;
  - *depends on the user agent* (1): `font-family`;
  - *not defined for shorthand properties* (1): `marker`;
  - *missing in the source* (127): the `-webkit-` aliases (flexbox, animation, transition, transform, mask, box and
    appearance properties, the logical and column names), and `flow-tolerance`, `font-stretch`, `grid-column-gap`, `grid-gap`, `grid-row-gap`,
    `word-wrap`.
  `PropertyTable.All.Where(p => p.InitialKind != PropertyInitialKind.Value)` lists them.
- **Rows the extract lacks.** `tools/generate-css-properties.py` adds four rows (`OVERRIDES`): `flow-tolerance` (an alias of `fit-tolerance`),
  `grid-lanes-direction`, `grid-lanes-pack` and the `grid-lanes` shorthand. It also adds the non-standard rows browsers have: `-webkit-box-direction`,
  `app-region` and its alias, the `-webkit-` aliases Chrome takes (`LEGACY_ALIASES`, below), and the halves of `border-spacing`, `-webkit-border-horizontal-spacing` and `-webkit-border-vertical-spacing`, which
  `border-spacing` is made the shorthand of (`LONGHAND_PATCHES`). The sources of the four grid rows are CSS Grid Layout 3 and the tentative
  web-platform-tests parsing files; the generated table's header says so. Rows whose extract entry lacks an initial value or an inheritance
  (`stop-color`, `stop-opacity`, `column-width`) get it from the defining specification (`PROPERTY_PATCHES`), and the draft's
  `background-tbd` placeholder is left out.
- **Typed properties.** 37 properties have a typed parser (`TypedProperties.IsTyped`): the accessibility set
  (`display`, `visibility`, `content`, `color` and the other color properties, `background-image`, `opacity`, `font-size`,
  `font-weight`, `font-style`, `font-family`, `outline-*`, `clip`, `clip-path`, `position` (the five keywords and `running(<custom-ident>)`, see `cascade.md`) and the offsets,
  `overflow-*`, `speak`, `speak-as`, `pointer-events`, and the grid lanes properties `grid-lanes-direction`, `grid-lanes-pack`, `fit-tolerance` and `flow-tolerance`, see `cascade.md`). Every other property keeps its value as component values.
- **Licences.** See `THIRD-PARTY-NOTICES.md`.

- **Legacy `-webkit-` aliases.** The names of `LEGACY_ALIASES` in the generator are those Chrome 156 takes for a property of the table and the
  extract does not list as aliases; each gets its target's grammar and longhands. See `cascade.md`, "Legacy -webkit- names".

## CSS-wide keywords and shorthands

- `initial`, `inherit`, `unset`, `revert` and `revert-layer` are recognised only when they are the whole value
  (`CssWideKeywords.Detect`).
- `Shorthands.Expand(name, value)` returns the **leaf** longhands in table order; nested shorthands are flattened and
  reset-only longhands are `initial`. Status is `Expanded`, `Invalid` (the value does not match the grammar),
  `PendingSubstitution` (the value contains `var()` and cannot be split yet), `NotExpanded` (a shorthand without a
  grammar here: keep the value as written) or `NotShorthand`.
- Grammars exist for: shorthands whose value syntax ends in `{1,4}` or `{1,2}` with that many longhands (`margin`,
  `padding`, `inset`, `scroll-margin`, `border-color`, `border-style`, `border-width` and the logical pairs) and
  the two-longhand pair shorthands; shorthands with exactly a `-width`, `-style` and `-color` longhand (`border` and its
  sides, `outline`, `column-rule`); and `text-decoration`, `list-style`, `font`, `background`, `background-position`,
  `transition` and `animation`; and `grid-lanes`. `Shorthands.HasGrammar(name)` says which. Every other shorthand is `NotExpanded`.
- Where the table's syntax ends in `{1,4}` or `{1,2}` the expansion uses the CSS rule for omitted sides.

## Numbers, units and math

- A `CssQuantity` is a number, percentage or dimension as written, or the result of a math function. A literal too
  large for a double is held at the largest finite value; only a math function yields infinity.
- Units: absolute lengths, font-relative (`em ex cap ch ic lh rem rex rcap rch ric rlh`), viewport (`vw vh vi vb vmin
  vmax` and the `s`, `l`, `d` variants), container (`cqw cqh cqi cqb cqmin cqmax`), angle, time, frequency, resolution
  and flex units. `LengthContext` supplies the inputs for relative units; the library never measures fonts. When font
  metrics are unknown, `ex`=0.5em, `ch`=0.5em, `cap`=0.7em and `ic`=1em (Values 4 §6.1.1 fallbacks; cap is this
  library's choice). The root-relative units use the root element's own ratios, `RootExRatio`, `RootCapRatio`,
  `RootChRatio` and `RootIcRatio` (Values 4 §6.1.1); a ratio left at 0 means unset, and the element's ratio of the same
  metric stands in for it, so a caller that sets none sees `rex` = `rfs * ExRatio` as before. The cascade leaves them
  unset. Absolute units use the CSS reference pixel.
- Math functions: `calc min max clamp round mod rem sin cos tan asin acos atan atan2 pow sqrt hypot log exp abs sign`.
  Parsing uses an explicit stack, so nesting never recurses; the expression is capped at 65,536 nodes.
  - Sums and products are flattened (Values 4 §10.13), so each step of a long chain of them, nested or not, copies the operands
    before it. All those copies together may take 262,144 operand slots; an expression that needs more is invalid. A product of
    several hundred factors that do not fold to a number is past it; a sum of constants folds and is not.
  - Type checking follows Values 4 §10.1: sums need the same type; a percentage in a calculation is invalid where the
    property takes no percentage, even when it cancels (`sign(50%)`).
  - Simplification: constants fold; `min`/`max`/`clamp` of constants with the same unit fold, percentages included; a
    sum is sorted number, percentage, then dimensions by unit name (§10.13). A `clamp()` bound written `none` stands
    alone and takes no part in arithmetic.
  - Serialization: a math function that folds to a constant serializes as `calc(<value><unit>)`; NaN and infinity as
    `calc(NaN)`, `calc(infinity)`.
  - **Not implemented:** products of two dimensions (`1px * 1px`) are kept as written rather than simplified,
    `progress()`, `random()`, `random-item()`, `calc-mix()`, `inherit()` and `attr()` in math (Values 5).

## Colors

- Forms: named colors, hex (3, 4, 6, 8 digits), `rgb() rgba() hsl() hsla() hwb() lab() lch() oklab() oklch()`,
  `color()` with the predefined spaces (`display-p3-linear` included), `color-mix()`, `contrast-color()`, relative color syntax,
  `light-dark()`, `currentcolor`, `transparent` and the system colors.
  `light-dark()` and the system colors use the element's used color scheme (CSS Color Adjust 1 section 2): a `color-scheme` naming only `light` or only `dark` (with or without `only`) decides; a list naming both follows `prefers-color-scheme`; `normal` (or no declaration) is the user agent's default, light, whatever the preference. The scheme is inherited. A registered `<color>` custom property is computed under the scheme of the element that declares it, and its children inherit that computed value. System colors have a light and a dark palette (the dark one covers Canvas, CanvasText, Field, FieldText, ButtonFace, ButtonText, GrayText, the link colors, Window, WindowText, Menu, MenuText, InfoBackground and InfoText).
- **Legacy serialization** (hex, named, `rgb()`, `hsl()`, `hwb()`, with no `none`): `rgb(r, g, b)` or
  `rgba(r, g, b, a)` with channels rounded half up to integers 0..255 and the alpha stored as 8 bits and written with
  the two-decimal rule of Color 4 §16.1.1 (`#00000088` is `rgba(0, 0, 0, 0.53)`).
  - css-parsing-tests expects unrounded channels and a six-decimal alpha for these (it predates the 8-bit rule).
    The suite runner accepts a difference within the rounding; the current text wins.
- **Missing components.** `rgb()` with `none` serializes as `color(srgb ...)` with `none` kept; `hsl()` and `hwb()` stay
  in their own function with `none` kept (§16.2.2).
- **Modern forms** print their own function with numbers rounded to six significant digits, shortest form, as Chrome
  writes them (`color(srgb 0.00130719 ...)`, `oklch(0.123457 0.123457 270.123)`); Color 4 section 15.1 leaves the precision to the
  user agent above round-trip. A number whose exponent is below -4 or at least 6 uses an exponent (`1e-07`, `1.23457e+06`), as C's
  `%g` does, and a value within 1e-9 of zero is `0`.
- Parse-time clamps: `lab`/`lch` lightness to 0..100 and `oklab`/`oklch` to 0..1, chroma at least 0, hue taken modulo
  360, `hsl` saturation and lightness to 0..100, `hwb` whiteness and blackness at least 0 (a sum of 100% or more is
  a gray), NaN from math becomes 0, an infinite hue becomes 0. `rgb()` channels clamp to 0..255.
- `color-mix()` operands: a percentage may be a math function that computes to one (`calc(25% + 25%)`; Values 4 section 10.12 clamps it to 0..100%
  instead of rejecting it); a math function of another type is invalid. The interpolation method may be left out and is then `in oklab`.
- **`currentcolor` in a function (CSS Color 5 sections 10.1 and 10.2).** A `color-mix()` or relative color that uses `currentcolor`, at any depth, computes
  to the function, so that every element it is inherited by mixes its own `color`. `CssColor.TryParse` gives `Kind` `ColorKind.CurrentColorFunction` and
  `DependsOnCurrentColor` true; `CssColor.Resolve(color)` computes it for one element (it parses the function again, so keep the result). Its
  components before resolving are what it gives for a transparent `currentcolor`. Supplying `ColorParseOptions.CurrentColor` resolves it while parsing.
  - `ToCss()` writes the computed value: colors that do not depend on `currentcolor` are resolved (`rgb(255, 0, 0)` for `red`, a system color as its
    sRGB value, a `light-dark()` as the chosen branch), `color-mix()` leaves out `in oklab` and the percentages that change nothing (section 11.1), and a
    relative color keeps its channel arguments as written (keywords lower case, angles in degrees, math over channel keywords as written).
  - In the `color` property `currentcolor` is the inherited color, which is known, so `color` computes to a resolved color and children inherit that.
  - `ComputedStyle`'s typed colors and `GetComputedValue` return the color resolved against the element's `color`, as `getComputedStyle` does (CSSOM
    resolved values). A renderer that needs the function parses the property's cascaded tokens (`ComputedStyle.GetValue`) with `CssColor.TryParse`.
  - A registered `<color>` custom property computes to the function and keeps it.
- **`contrast-color()` (CSS Color 5 section 8)** is `rgb(0, 0, 0)` or `rgb(255, 255, 255)`, whichever has the higher contrast as text on the argument,
  and white when they tie. The specification leaves the measure to the user agent: this library uses the WCAG 2 relative-luminance ratio on the
  argument without its alpha, with a luminance outside 0..1 held to that range. With `currentcolor` in the argument it stays a function, as above.
- `color()` channels that a calculation makes NaN are 0.
- `currentcolor` outside a function stays the keyword. System colors inside a mix follow `DarkScheme` like any other use.
- `color-mix()` in `hsl` or `hwb` returns sRGB. Hues interpolate with the four methods. Missing components take the
  other operand's value.
- Relative colors: channel keywords are numbers (`rgb` 0..255, `hsl` and `hwb` percentages as numbers 0..100). The
  result of `rgb()`, `hsl()` or `hwb()` relative syntax is `color(srgb ...)` unless a component is missing, when `hsl`
  and `hwb` keep their function. A keyword used alone keeps its component missing.
- **Analogous components (CSS Color 4 section 12.2).** Converting a color to another space (`CssColor.ConvertTo`, `color-mix()`, relative colors) carries a missing
  (`none`) component into the component of the same role in the target, before interpolation. The roles are red/X, green/Y, blue/Z (every RGB-like
  space and XYZ), lightness (hsl L; lab, lch, oklab, oklch L), colorfulness (hsl S; lch, oklch C), hue (hsl, hwb, lch, oklch), and the opponent
  axes a and b (lab, oklab). HWB whiteness and blackness have no analogue. `ColorSpaces.GetComponentRole` and `ColorSpaces.CarryMissingComponents`
  expose the table so a renderer shares one implementation. Chrome 156 agrees on 264 of 272 recorded mixes (`testdata/chrome/color-mix-156.tsv`,
  recorded by `tools/capture/color_mix_cases.py`); the exceptions are a Lab-family color with a missing lightness or chroma mixed in `hsl` or `hwb`,
  where Chrome's hue is that of the converted gray or black as its arithmetic leaves it, while this library marks it powerless as below, and an
  out-of-gamut `xyz` color mixed in `hwb`.
- **Powerless hues.** Converting into `hsl`, `hwb`, `lch` or `oklch` marks the hue missing when the source chroma is
  at most 0.0015 (lab, lch) or 0.000004 (oklab, oklch), the converted saturation is under 0.001%, or whiteness plus
  blackness is within 0.002% of 100%. An authored color already in the mix space keeps its hue.
- System colors take fixed sRGB values, those Chrome 156 computes on Linux in each color scheme (dark with `ColorParseOptions.DarkScheme`), and keep
  their keyword in `SystemName`; `ToCss()` prints the keyword. A deprecated name has the value of the current color it stands for (CSS Color 4
  section 6.2).

  | Color | Light | Dark | Deprecated names |
  |---|---|---|---|
  | `Canvas` | `#fff` | `#121212` | `ActiveCaption`, `AppWorkspace`, `Background`, `InactiveCaption`, `InfoBackground`, `Menu`, `Scrollbar`, `Window` |
  | `CanvasText` | `#000` | `#fff` | `CaptionText`, `InfoText`, `MenuText`, `WindowText` |
  | `ButtonBorder` | `#000` | `#fff` | `ActiveBorder`, `InactiveBorder`, `ThreeDDarkShadow`, `ThreeDHighlight`, `ThreeDLightShadow`, `ThreeDShadow`, `WindowFrame` |
  | `ButtonFace` | `#efefef` | `#6b6b6b` | `ButtonHighlight`, `ButtonShadow`, `ThreeDFace` |
  | `ButtonText` | `#000` | `#fff` | |
  | `Field`, `FieldText` | `#fff`, `#000` | `#3b3b3b`, `#fff` | |
  | `GrayText` | `#808080` | `#808080` | `InactiveCaptionText` |
  | `LinkText`, `VisitedText`, `ActiveText` | `#00e`, `#551a8b`, `#f00` | `#9e9eff`, `#d0adf0`, `#f00` | |
  | `Highlight`, `HighlightText` | `#0041c6` at 80%, `#fff` | the same | |
  | `SelectedItem`, `SelectedItemText` | `#1967d2`, `#fff` | `#99c8ff`, `#3b3b3b` | |
  | `AccentColor`, `AccentColorText` | `#0075ff`, `#fff` | the same | |
  | `Mark`, `MarkText` | `#ff0`, `#000` | the same | |
- Gamut mapping to sRGB (`ToSrgb`) is the CSS Gamut Mapping algorithm in OKLCH with the JND of 0.02.
- **Not implemented:** `alpha()`, `color-layers()`, single-operand
  `color-mix()`, `color-mix()` with weights that add up to 0% (such a function does not parse; a single 0% weight does), and the specified-value serialization of `color-mix()`, relative colors
  and math functions inside colors (for a color that does not depend on `currentcolor`, `ToCss()` returns the resolved color; `lab(calc(0.5) ...)` prints the number). A
  font-relative or container length inside a color calculation does not parse, because the color parser has no length
  context.

## `var()`

- `VarSubstitution.ResolveCustomProperties` computes custom properties (cycles and references to invalid properties
  become guaranteed-invalid and are left out). `Substitute` replaces `var()` in a value. Both are iterative.
- A cycle is a strongly connected component (Tarjan, iterative) of the graph whose edges are the `var()` references
  in a value, fallbacks included, whether or not the fallback would be used.
- A fallback has its leading whitespace dropped. A substituted value gets `/**/` between two pieces only where two
  name-like characters would fuse into one token.
- **Limits**, checked before the work they guard (`VarLimits`): 1,048,576 characters in one substituted value,
  2,097,152 token visits (every token of every expanded fallback counts, so an empty expansion is bounded too), and
  16,777,216 characters over one `ResolveCustomProperties` call. Exceeding one gives `SubstitutionStatus.LimitExceeded`,
  and the declaration is invalid at computed-value time. A billion-laughs input fails in milliseconds.
- `IsValidSyntax` checks `var()` at parse time (Variables 2): the first argument is one or more tokens, or a single
  non-empty `{}` block; a `{}` block cannot be mixed with other tokens there; whatever follows the first top-level
  comma is the fallback and may be empty. Whether the first argument names a custom property is checked at
  substitution, which accepts only a `--name` identifier (Variables 1).
- The parse-time checks read each token a few times however deep `var()`, `env()` and `attr()` hold each other.

## Media queries

- `MediaQueryList.Parse` follows Media Queries 5: media types, `not`/`only`/`and`/`or`, range syntax (`width >= 400px`,
  `400px < width <= 800px`), `<general-enclosed>` (unknown). `ToCss()` is the canonical text; an invalid query
  serializes and evaluates as `not all`.
- Evaluation is three-valued. A query whose condition is unknown does not match, and `not` of unknown is unknown, so
  `not all and (unknown-feature)` does not match.
- Unclosed blocks, functions and strings are closed at the end of the input, and the canonical text writes those closers
  out so that it parses back to itself.
- Features: `width height device-width device-height aspect-ratio device-aspect-ratio resolution color color-index
  monochrome grid (0 or 1) orientation hover any-hover pointer any-pointer update overflow-block overflow-inline scan
  color-gamut prefers-color-scheme prefers-reduced-motion prefers-reduced-transparency prefers-reduced-data
  prefers-contrast forced-colors scripting display-mode dynamic-range video-dynamic-range inverted-colors nav-controls`
  and `-webkit-device-pixel-ratio`, with its `-webkit-min-device-pixel-ratio` and `-webkit-max-device-pixel-ratio` forms (Compatibility Standard
  section 2.1.1; the value is a `<number>`, and the canonical text keeps the vendor spelling), and
  `-webkit-transform-3d` (Compatibility Standard; `0` or `1`, no `min-`/`max-` forms; it is true, and the unprefixed `transform-3d` is unknown). Other names, and values outside a feature's grammar, are unknown.
- A length in a feature value is resolved against the initial values (Media Queries 4 section 1.3): `em`, `rem` and the other font-relative units use
  the 16px initial font size, whatever the document's styles say. Viewport units (`vw`, `vh`, `vi`, `vb`, `vmin`, `vmax` and their `s`, `l` and `d`
  forms) use the width and height the query is evaluated with, all three forms alike, with a horizontal writing mode; container units, which have no
  container here, are the same as the small viewport's. They are resolved at each evaluation, so one parsed `MediaQueryList` answers for any viewport.
  The canonical text keeps the value as written.
- `overflow-inline` is `scroll` on screen and `none` in print (Media Queries 4 section 6.2: paged media have no inline overflow); `overflow-block` is `paged` in print.
- `@container` queries are parsed as at-rules and are not evaluated (they need layout).

## `StyleContext`

`StyleContext` is an immutable record. Today it holds `MediaFeatures`: media type, width, height, device pixel ratio,
`prefers-color-scheme`, `prefers-reduced-motion`, `-transparency`, `-data`, `prefers-contrast`, `forced-colors`,
`hover`/`any-hover`, `pointer`/`any-pointer`, color bits, and `scripting`. `scripting` is `none` by default, because the
library runs no script; a host that does sets `initial-only` or `enabled` (Media Queries 5). `(scripting)` alone is true
for both, so both apply the user-agent rule that hides `noscript`. Any other value is read as `none`. The parser's
scripting flag (`ParseOptions.ScriptingEnabled`), which decides how `noscript` content is parsed, is a separate setting:
neither follows the other. The defaults are a 1280x720 light-scheme screen. New members get defaults, so existing callers keep
working when the interaction state (focus, hover, `:target`, `:active`) is added.

## `@supports`

`SupportsCondition` parses `not`, `and`, `or`, parentheses, `(property: value)`, `selector(...)`, and
`<general-enclosed>` (false). A condition may nest to any depth: parsing and evaluating it take time and memory in
proportion to its length and never recurse. `SupportsCondition.Parse(string)` is bounded only by the input length and token
limits of `CssParseOptions`. In a style sheet (`@supports`, `@import ... supports()`) the sheet's `MaxNestingDepth` (see
`css-syntax.md`) applies first: blocks nested past it are never closed, so the rule has no body and does not apply, unless
the limit is raised.

`DeclarationSupport.IsSupported(property, value)` is true when:

1. the property is a custom property with a name; or
2. it is in the property table (aliases included) and the value is non-empty and syntactically acceptable (no bad
   strings or URLs, no stray closers, no top-level braces or semicolons), and
   - the value is a CSS-wide keyword or contains `var()`; or
   - the property is typed: its typed parser accepts the value; or
   - the property is a shorthand with a grammar: it expands; or
   - the property's value syntax is only keywords and simple types (`<length>`, `<color>`, ...): the value matches it; or
   - otherwise: nothing more is checked (the value is accepted).

`A track list holds `none`, track sizes, `repeat()`, `subgrid`: the `masonry` keyword of an early CSS Grid 3 draft is not a value (the current draft names
that layout `display: grid-lanes`), so `@supports (grid-template-columns: masonry)` is false, as in Chrome. A math function is accepted wherever its type fits
the property, with percentages only where the property takes them: `(width: calc(1px + 2%))` is true and `(width: calc(1px + 2))` is false.

`selector(...)` is decided by `SupportsOptions.SelectorSupported`, which gets the selector text; without a callback the
text only has to look like one complex selector (selector-shaped tokens, no top-level commas). The selectors
component is meant to supply the real check.

## Linked stylesheets

`WhatwgCssEncodingProvider.Instance` implements the CSS Syntax §3.2 byte-to-text steps with the WHATWG decoders: the
protocol label, the `@charset` rule, then the referrer's encoding and UTF-8. The decoder replaces CR and CRLF with LF.

## Deviations the test suites show

The replay of the web-platform-tests files (`testdata/css/wpt-expectations.txt`) and of css-parsing-tests lists every known
failure with its reason. In short: the specified value of `color-mix()`, relative colors and math in colors is not
kept; Values 5 and Color 6 functions are missing; typed arithmetic on dimensions is not simplified; the analogous-
component carry-forward of Color 4 §12.4 between different spaces is incomplete.
