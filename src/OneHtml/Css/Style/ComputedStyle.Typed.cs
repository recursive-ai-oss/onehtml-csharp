using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    private delegate bool TryParser<T>(ComponentValueList value, out T result);

    private const int KDisplay = 0, KVisibility = 1, KOpacity = 2, KBackgroundColor = 3, KOutlineColor = 4, KFontStyle = 5, KFontFamily = 6,
        KPosition = 7, KTop = 8, KRight = 9, KBottom = 10, KLeft = 11, KOverflowX = 12, KOverflowY = 13, KPointerEvents = 14, KSpeak = 15,
        KContent = 16, KClip = 17, KOutlineStyle = 18, KOutlineWidth = 19, KOutlineOffset = 20, KClipPath = 21, KBackgroundImage = 22,
        KSpeakAs = 23, KRunningName = 24, KZoom = 25, KOutlineOffsetInset = 26, KOutlineColorAuto = 27, KForcedColorAdjust = 28, KAppRegion = 29, KCount = 30;

    internal const int DeclColor = 1, DeclFontSize = 2, DeclFontWeight = 4;

    private object?[]? _typed;
    private object? _color;
    private double _fontSize = double.NaN;
    private double _fontWeight = double.NaN;

    /// <summary>The style of the root element this style belongs to the tree of.</summary>
    // Kept, not walked to: font-relative units ask on every read, and a tree may be thousands of elements deep.
    internal ComputedStyle Root { get; private set; }

    private object?[] Typed => Volatile.Read(ref _typed) ?? (Interlocked.CompareExchange(ref _typed, new object?[KCount], null) ?? _typed!);

    private T Parse<T>(int propertyId, int key, TryParser<T> parser, T fallback, string initialText)
    {
        object?[] cache = Typed;
        object? o = Volatile.Read(ref cache[key]);
        if (o is T t)
        {
            return t;
        }

        StyleValue v = Get(propertyId);
        T result;
        if (!parser(v.Tokens, out result!))
        {
            // The initial text is the table's own; an unparsable value cannot come from a validated declaration.
            result = initialText.Length > 0 && parser(CssTree.ParseComponentValueList(initialText).Values.Trimmed(), out T init) ? init : fallback;
        }

        cache[key] = result;
        return result;
    }

    private ColorParseOptions ColorOptions => UsedDarkScheme ? Basis.DarkColors : Basis.LightColors;

    /// <summary>Whether the element's used color scheme is dark, which <c>light-dark()</c> and the system colors follow (CSS Color Adjust 1 section 2.1, CSS Color 5 section 4).</summary>
    internal bool UsedDarkScheme => Basis.UsedDark(Get(StyleEngine.ColorSchemeId).Text);

    /// <summary>
    /// The element's computed <c>display</c>: the declared value, blockified as CSS Display 3 section 2.7 requires for an element that is
    /// absolutely positioned or floated. (Children of flex and grid containers are blockified by the specification too; the accessible
    /// name computation does not treat them as block-level, as Chrome's output shows, so this property leaves them alone.) Defaults to
    /// <c>inline</c> if the stored value does not parse.
    /// </summary>
    public DisplayValue Display
    {
        get
        {
            DisplayValue d = Parse<DisplayValue>(PropertyIds.Display, KDisplay, DisplayValue.TryParse, default, "inline");
            if (d.Kind == DisplayKind.Box && d.Inside == DisplayInside.WebkitBox && IsLegacyLineClamp)
            {
                // A -webkit-box that clamps its lines (an integer -webkit-line-clamp over a vertical -webkit-box-orient) is an ordinary block container
                // as far as display goes: Chrome 156 reports flow-root, or inline-block for -webkit-inline-box, and the clamp is the renderer's to apply.
                d = new DisplayValue(DisplayKind.Box, d.Outside, DisplayInside.FlowRoot, false, null);
            }

            if (d.Kind == DisplayKind.Box && d.Outside != DisplayOutside.Block || d.Kind == DisplayKind.Internal)
            {
                if (Position is PositionValue.Absolute or PositionValue.Fixed || GetPropertyValue(PropertyIds.Float) is { } fl && fl.Length > 0 && fl != "none")
                {
                    return d.Blockified();
                }
            }

            return d;
        }
    }

    private static readonly int LineClampId = PropertyIds.Get("-webkit-line-clamp");
    private static readonly int BoxOrientId = PropertyIds.Get("-webkit-box-orient");

    /// <summary>
    /// True when <c>-webkit-line-clamp</c> is an integer and <c>-webkit-box-orient</c> is <c>vertical</c> or <c>block-axis</c>: the legacy form of line
    /// clamping (Compatibility Standard section 5.2), which applies to a <c>-webkit-box</c> or <c>-webkit-inline-box</c>.
    /// </summary>
    public bool IsLegacyLineClamp =>
        LineClampId >= 0 && BoxOrientId >= 0 && Get(LineClampId).Text.Trim() is { Length: > 0 } clamp && clamp[0] is >= '0' and <= '9'
        && Get(BoxOrientId).Text.Trim() is "vertical" or "block-axis";

    /// <summary>The element's <c>visibility</c>.</summary>
    public VisibilityValue Visibility => Parse<VisibilityValue>(PropertyIds.Visibility, KVisibility, TypedProperties.TryParseVisibility, default, "visible");

    /// <summary>The element's <c>opacity</c> in 0 to 1 (clamped); 1 by default.</summary>
    public double Opacity => Parse<double>(PropertyIds.Opacity, KOpacity, TypedProperties.TryParseOpacity, 1, "1");

    /// <summary>
    /// The element's <c>zoom</c> (CSS Viewport 1, "zoom"): a number, with a percentage converted to the equivalent number; 1 by default. The property does
    /// not inherit. Its effect on box sizes (the effective zoom a box is laid out at) belongs to layout, which this library does not do.
    /// </summary>
    public double Zoom => Parse<double>(PropertyIds.Zoom, KZoom, TypedProperties.TryParseZoom, 1, "1");

    /// <summary>
    /// The element's <c>position</c>. <c>running(&lt;custom-ident&gt;)</c> (CSS GCPM 3 §1) is <see cref="PositionValue.Running"/>, with the name
    /// in <see cref="RunningName"/>; <see cref="GetPropertyValue(string)"/> gives its text, <c>running(name)</c>.
    /// </summary>
    public PositionValue Position => Parse<PositionValue>(PropertyIds.Position, KPosition, TypedProperties.TryParsePosition, default, "static");

    /// <summary>The name of a running element: the identifier of <c>position: running(name)</c>, case-sensitive; null when <see cref="Position"/> is not <see cref="PositionValue.Running"/>.</summary>
    public string? RunningName
    {
        get
        {
            if (Position != PositionValue.Running)
            {
                return null;
            }

            object?[] cache = Typed;
            if (Volatile.Read(ref cache[KRunningName]) is not string name)
            {
                string? parsed = null;
                if (!TypedProperties.TryParsePosition(Get(PropertyIds.Position).Tokens, out _, out parsed))
                {
                    parsed = null;
                }

                cache[KRunningName] = name = parsed ?? string.Empty;
            }

            return name.Length == 0 ? null : name;
        }
    }

    /// <summary>The <c>top</c> offset as specified (percentages and <c>auto</c> are not resolved).</summary>
    public LengthPercentageOrAuto Top => Parse<LengthPercentageOrAuto>(PropertyIds.Top, KTop, TypedProperties.TryParseOffset, default, "auto");

    /// <summary>The <c>right</c> offset as specified.</summary>
    public LengthPercentageOrAuto Right => Parse<LengthPercentageOrAuto>(PropertyIds.Right, KRight, TypedProperties.TryParseOffset, default, "auto");

    /// <summary>The <c>bottom</c> offset as specified.</summary>
    public LengthPercentageOrAuto Bottom => Parse<LengthPercentageOrAuto>(PropertyIds.Bottom, KBottom, TypedProperties.TryParseOffset, default, "auto");

    /// <summary>The <c>left</c> offset as specified.</summary>
    public LengthPercentageOrAuto Left => Parse<LengthPercentageOrAuto>(PropertyIds.Left, KLeft, TypedProperties.TryParseOffset, default, "auto");

    /// <summary>The <c>overflow-x</c> keyword.</summary>
    public OverflowValue OverflowX => Parse<OverflowValue>(PropertyIds.OverflowX, KOverflowX, TypedProperties.TryParseOverflow, default, "visible");

    /// <summary>The <c>overflow-y</c> keyword.</summary>
    public OverflowValue OverflowY => Parse<OverflowValue>(PropertyIds.OverflowY, KOverflowY, TypedProperties.TryParseOverflow, default, "visible");

    /// <summary>The <c>pointer-events</c> keyword.</summary>
    public PointerEventsValue PointerEvents => Parse<PointerEventsValue>(PropertyIds.PointerEvents, KPointerEvents, TypedProperties.TryParsePointerEvents, default, "auto");

    /// <summary>
    /// The computed <c>forced-color-adjust</c> (CSS Color Adjust 1 section 3.1): inherited, <c>auto</c> by default. A renderer's forced-colors pass leaves an element
    /// alone unless this is <see cref="ForcedColorAdjustValue.Auto"/>.
    /// </summary>
    public ForcedColorAdjustValue ForcedColorAdjust => Parse<ForcedColorAdjustValue>(PropertyIds.ForcedColorAdjust, KForcedColorAdjust, TypedProperties.TryParseForcedColorAdjust, default, "auto");

    /// <summary>The <c>app-region</c> of the element (non-standard; see <see cref="AppRegionValue"/>). Not inherited; <see cref="AppRegionValue.None"/> by default.</summary>
    public AppRegionValue AppRegion => Parse<AppRegionValue>(PropertyIds.AppRegion, KAppRegion, TypedProperties.TryParseAppRegion, default, "none");

    /// <summary>The <c>speak</c> keyword (<c>auto</c>, <c>never</c> or <c>always</c>).</summary>
    public string Speak => Parse<string>(PropertyIds.Speak, KSpeak, TypedProperties.TryParseSpeak, "auto", "auto");

    /// <summary>The <c>content</c> value, or null when the stored value does not parse.</summary>
    public ContentValue? Content => Parse<ContentValue?>(PropertyIds.Content, KContent, ContentValue.TryParse, null, "normal");

    /// <summary>The <c>clip</c> value.</summary>
    public ClipValue Clip => Parse<ClipValue>(PropertyIds.Clip, KClip, TypedProperties.TryParseClip, default, "auto");

    /// <summary>The kind of shape the <c>clip-path</c> names.</summary>
    public ClipPathKind ClipPath => Parse<ClipPathKind>(PropertyIds.ClipPath, KClipPath, TypedProperties.TryParseClipPath, default, "none");

    /// <summary>The kinds of the <c>background-image</c> layers.</summary>
    public IReadOnlyList<ImageKind> BackgroundImage => Parse<ImageKind[]>(PropertyIds.BackgroundImage, KBackgroundImage, TypedProperties.TryParseBackgroundImage, [], "none");

    /// <summary>The <c>speak-as</c> value.</summary>
    public SpeakAsValue SpeakAs => Parse<SpeakAsValue>(PropertyIds.SpeakAs, KSpeakAs, TypedProperties.TryParseSpeakAs, default, "normal");

    /// <summary>The <c>font-style</c> value.</summary>
    public FontStyleValue FontStyle => Parse<FontStyleValue>(PropertyIds.FontStyle, KFontStyle, TypedProperties.TryParseFontStyle, default, "normal");

    /// <summary>The <c>font-family</c> list, or null when the stored value does not parse.</summary>
    public FontFamilyValue? FontFamily => Parse<FontFamilyValue?>(PropertyIds.FontFamily, KFontFamily, TypedProperties.TryParseFontFamily, null, string.Empty);

    /// <summary>The <c>outline-style</c> keyword.</summary>
    public string OutlineStyle => Parse<string>(PropertyIds.OutlineStyle, KOutlineStyle, TypedProperties.TryParseOutlineStyle, "none", "none");

    /// <summary>The used <c>outline-width</c> in px (a style of <c>none</c> or <c>hidden</c> makes it 0, CSS UI 4 §5.1).</summary>
    public double OutlineWidthPx
    {
        get
        {
            string style = OutlineStyle;
            if (style is "none" or "hidden")
            {
                return 0;
            }

            LineWidthValue? w = Parse<LineWidthValue?>(PropertyIds.OutlineWidth, KOutlineWidth, TypedProperties.TryParseLineWidth, null, "medium");
            return w?.ResolvePx(LengthContextFor(FontSizePx)) ?? 3;
        }
    }

    /// <summary>
    /// The <c>outline-offset</c> in px. For the keyword <c>inset</c> (<see cref="OutlineOffsetIsInset"/>) it is the negative of <see cref="OutlineWidthPx"/>, which
    /// CSS UI 4 section 3.5 gives as the equivalent; the renderer that draws a UA default outline for <c>auto</c> uses its own thickness instead.
    /// </summary>
    public double OutlineOffsetPx
    {
        get
        {
            if (OutlineOffsetIsInset)
            {
                double w = OutlineWidthPx;
                return w == 0 ? 0 : -w;
            }

            CssQuantity q = Parse<CssQuantity>(PropertyIds.OutlineOffset, KOutlineOffset, TypedProperties.TryParseOutlineOffset, default, "0");
            return q.Resolve(LengthContextFor(FontSizePx));
        }
    }

    /// <summary>True when <c>outline-offset</c> is the keyword <c>inset</c>, which computes to itself (CSS UI 4 section 3.5) and is not an absolute length.</summary>
    public bool OutlineOffsetIsInset => Parse<bool>(PropertyIds.OutlineOffset, KOutlineOffsetInset, TryParseInsetOffset, false, string.Empty);

    private static bool TryParseInsetOffset(ComponentValueList value, out bool inset)
    {
        inset = TypedProperties.TryParseOutlineOffset(value, out _, out bool keyword) && keyword;
        return true;
    }

    /// <summary>
    /// True when <c>outline-color</c> is <c>auto</c> and <c>outline-style</c> is <c>auto</c>: the colour then computes to <c>auto</c> and stands for the accent colour
    /// (CSS UI 4 section 3.4). With any other style, <c>auto</c> computes to <c>currentcolor</c>, which <see cref="OutlineColor"/> gives.
    /// </summary>
    public bool OutlineColorIsAuto => OutlineStyle == "auto" && Parse<bool>(PropertyIds.OutlineColor, KOutlineColorAuto, TryParseAutoColor, false, string.Empty);

    private static bool TryParseAutoColor(ComponentValueList value, out bool isAuto)
    {
        isAuto = TypedProperties.TryParseOutlineColor(value, out _, out bool keyword) && keyword;
        return true;
    }

    internal LengthContext LengthContextFor(double fontSizePx)
    {
        LengthContext context = ContextWithoutLineHeight(fontSizePx);
        return context with { LineHeight = InContext(LineHeightPx), RootLineHeight = InContext(Root.LineHeightPx) };
    }

    private LengthContext ContextWithoutLineHeight(double fontSizePx)
    {
        ComputedStyle root = Root;
        return WithContainer(Basis.BaseLength with
        {
            FontSize = fontSizePx,
            // On the root element too, rem is its own computed size; only its font-size reads the initial value (CSS Values 4 section 6.1.1),
            // and that is worked out in FontSizePx.
            RootFontSize = ReferenceEquals(root, this) ? fontSizePx : root.FontSizePx,
            VerticalWritingMode = (_mode >> 1) != 0,
        });
    }

    /// <summary>The computed <c>font-size</c> in px: keywords, <c>em</c>, <c>rem</c>, percentages and <c>calc()</c> resolved along the parent chain, from a 16px medium.</summary>
    public double FontSizePx
    {
        get
        {
            double d = Volatile.Read(ref _fontSize);
            if (!double.IsNaN(d))
            {
                return d;
            }

            var pending = new List<ComputedStyle>();
            ComputedStyle? s = this;
            while (s is not null && double.IsNaN(Volatile.Read(ref s._fontSize)))
            {
                pending.Add(s);
                s = s.Parent;
            }

            double parentPx = s is null ? 16 : s._fontSize;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                ComputedStyle st = pending[i];
                StyleValue v = st.Get(PropertyIds.FontSize);
                double px;
                if (st.Parent is not null && (st._declared & DeclFontSize) == 0)
                {
                    px = parentPx;
                }
                else
                {
                    FontSizeValue? fs;
                    if (TypedProperties.TryParseFontSize(v.Tokens, out fs) && fs is not null)
                    {
                        LengthContext ctx = st.WithContainer(Basis.BaseLength with
                        {
                            FontSize = parentPx,
                            RootFontSize = st.Parent is null ? 16 : st.Root._fontSize is var r && !double.IsNaN(r) ? r : 16,
                            VerticalWritingMode = (st._mode >> 1) != 0,
                        });
                        if (v.UsesLineHeightUnit)
                        {
                            ctx = st.WithParentLineHeights(ctx);
                        }

                        px = fs.ResolvePx(in ctx);
                    }
                    else
                    {
                        px = parentPx;
                    }
                }

                Volatile.Write(ref st._fontSize, px);
                parentPx = px;
            }

            return _fontSize;
        }
    }

    /// <summary>The computed <c>font-weight</c> as a number (1 to 1000); <c>bolder</c> and <c>lighter</c> resolved against the parent (CSS Fonts 4 §2.2).</summary>
    public double FontWeight
    {
        get
        {
            double d = Volatile.Read(ref _fontWeight);
            if (!double.IsNaN(d))
            {
                return d;
            }

            var pending = new List<ComputedStyle>();
            ComputedStyle? s = this;
            while (s is not null && double.IsNaN(Volatile.Read(ref s._fontWeight)))
            {
                pending.Add(s);
                s = s.Parent;
            }

            double parentWeight = s is null ? 400 : s._fontWeight;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                ComputedStyle st = pending[i];
                StyleValue v = st.Get(PropertyIds.FontWeight);
                double w;
                if (st.Parent is not null && (st._declared & DeclFontWeight) == 0)
                {
                    w = parentWeight;
                }
                else if (TypedProperties.TryParseFontWeight(v.Tokens, out FontWeightValue? fw) && fw is not null)
                {
                    w = fw.Resolve(parentWeight);
                }
                else
                {
                    w = parentWeight;
                }

                Volatile.Write(ref st._fontWeight, w);
                parentWeight = w;
            }

            return _fontWeight;
        }
    }

    /// <summary>
    /// The computed <c>color</c>. <c>currentcolor</c> on <c>color</c> itself means the inherited color; the root's inherited
    /// color is the initial <c>CanvasText</c> of the context's color scheme.
    /// </summary>
    public CssColor Color
    {
        get
        {
            if (Volatile.Read(ref _color) is CssColor c)
            {
                return c;
            }

            var pending = new List<ComputedStyle>();
            ComputedStyle? s = this;
            while (s is not null && Volatile.Read(ref s._color) is null)
            {
                pending.Add(s);
                s = s.Parent;
            }

            CssColor parentColor = s is null ? ParseColorOr(InitialOf(PropertyIds.Color).Tokens, CssColor.Create(ColorSpace.Srgb, 0, 0, 0)) : (CssColor)s._color!;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                ComputedStyle st = pending[i];
                StyleValue v = st.Get(PropertyIds.Color);
                CssColor result;
                if (st.Parent is not null && (st._declared & DeclColor) == 0)
                {
                    result = parentColor;
                }
                else
                {
                    result = CssColor.TryParse(v.Tokens, out CssColor parsed, st.ColorOptions) ? parsed.Resolve(parentColor) : parentColor;
                }

                Volatile.Write(ref st._color, result);
                parentColor = result;
            }

            return (CssColor)_color!;
        }
    }

    private CssColor ParseColorOr(ComponentValueList tokens, CssColor fallback) =>
        CssColor.TryParse(tokens, out CssColor c, ColorOptions) ? c : fallback;

    /// <summary>The computed <c>background-color</c> with <c>currentcolor</c> replaced by <see cref="Color"/>. Transparent by default.</summary>
    public CssColor BackgroundColor => ResolvedColor(PropertyIds.BackgroundColor, KBackgroundColor, CssColor.Transparent);

    /// <summary>The computed <c>outline-color</c> with <c>currentcolor</c> replaced by <see cref="Color"/>.</summary>
    public CssColor OutlineColor => ResolvedColor(PropertyIds.OutlineColor, KOutlineColor, CssColor.CurrentColor);

    private CssColor ResolvedColor(int propertyId, int key, CssColor fallback)
    {
        object?[] cache = Typed;
        if (Volatile.Read(ref cache[key]) is CssColor cached)
        {
            return cached;
        }

        ComponentValueList toks = Get(propertyId).Tokens;
        CssColor c = CssColor.TryParse(toks, out CssColor pc, ColorOptions) ? pc : fallback;
        if (c.DependsOnCurrentColor)
        {
            c = c.Resolve(Color);
        }

        cache[key] = c;
        return c;
    }

    /// <summary>
    /// The computed value of a property as <c>getComputedStyle</c> would serialize it, for the typed set (colors as
    /// resolved colors, lengths of font size, outline and offsets in px with relative units resolved, font weight as a
    /// number, keywords lower case). Other properties return their cascaded value text (CSS Cascade 5 §4.4: they are
    /// kept as token lists), and custom properties their substituted text. Layout-dependent values stay as specified.
    /// </summary>
    /// <param name="property">A property name.</param>
    /// <returns>The text, or the empty string for an unknown property.</returns>
    public string GetComputedValue(string property) => GetComputedValue(property, concreteColors: true);

    // Keyframes keep a system color as its name (an animation's computed keyframe is not the resolved value), so they ask for concreteColors false.
    // Longer values than this are computed once per style. Writing a value out reads all of it, several times over, and every element that shares the
    // style asks again.
    private const int LongValue = 1024;

    private bool _keepsLongValues;

    /// <summary>
    /// As <see cref="GetComputedValue(string)"/> of the property's name, by id (<see cref="PropertyTable.IdOf"/>): no name is looked up.
    /// </summary>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <returns>The text, or the empty string for an id that is not a property.</returns>
    public string GetComputedValue(int propertyId) =>
        (uint)propertyId < (uint)PropertyIds.Count ? ComputedText(propertyId, PropertyIds.Info[propertyId].Name, concreteColors: true) : string.Empty;

    internal string GetComputedValue(string property, bool concreteColors)
    {
        ArgumentNullException.ThrowIfNull(property);
        return ComputedText(PropertyIds.Get(property), property, concreteColors);
    }

    // The id is -1 for a custom property and for an unknown name.
    private string ComputedText(int id, string property, bool concreteColors)
    {
        if (id >= 0 && Unchanged(id, concreteColors) is { } unchanged)
        {
            return unchanged;
        }

        if (_keepsLongValues && Basis.LongValues.TryGet((this, property, concreteColors), out string kept))
        {
            return kept;
        }

        string value = WriteComputedValue(id, property, concreteColors);
        if (value.Length > LongValue || (id >= 0 && Get(id).Tokens.Raw.Length > LongValue))
        {
            Basis.LongValues.Add((this, property, concreteColors), value);
            _keepsLongValues = true;
        }

        return value;
    }

    internal string WriteComputedValue(int pid, string property, bool concreteColors)
    {
        RestyleWork.ValuesWritten++;
        if (pid < 0)
        {
            return property.StartsWith("--", StringComparison.Ordinal) && TryGetCustomProperty(property, out string cv) ? cv : string.Empty;
        }

        // Colors and numbers in a computed value are written as Chrome writes them (the used color forms, six significant digits); a keyframe keeps the
        // author's text.
        string text = ComputeValue(pid, concreteColors);
        if (!concreteColors)
        {
            return text;
        }

        string pname = PropertyIds.Info[pid].Name;
        text = pname switch
        {
            "box-shadow" => ShadowText(text, true),
            "text-shadow" => ShadowText(text, false),
            "aspect-ratio" => AspectRatioText(text),
            "text-decoration-line" => DecorationLineText(text),
            _ when HoldsColors(pname) => NormalizeColors(text),
            _ => text,
        };
        return ComputedNumbers.Round(text);
    }

    private string ComputeValue(int id, bool concreteColors)
    {
        id = LogicalMap.Physical(id, Mode) is var p and >= 0 ? p : id;
        string name = PropertyIds.Info[id].Name;
        if (concreteColors && ComputedBorderShorthand(name) is { } border)
        {
            return ComputedNumbers.Round(border);
        }

        if (concreteColors && ComputedFormShorthand(name) is { } form)
        {
            return ComputedNumbers.Round(form);
        }

        if (ShorthandText(id, name) is { } serialized)
        {
            return serialized;
        }

        switch (name)
        {
            case "color":
                return concreteColors ? Concrete(Color).ToCss() : Color.ToCss();
            case "background-color":
                return concreteColors ? Concrete(BackgroundColor).ToCss() : BackgroundColor.ToCss();
            case "outline-color":
                return concreteColors ? Concrete(OutlineColor).ToCss() : OutlineColor.ToCss();
            case "font-size":
                return CssUnits.FormatNumber(Math.Max(0, FontSizePx)) + "px";
            case "font-weight":
                return CssUnits.FormatNumber(FontWeight);
            case "font-style":
                return FontStyle.ToCss();
            case "font-family" when FontFamily is { } ff:
                return ff.ToCss();
            case "font-family" when Get(id).Text.Trim().Length == 0:
                // The initial value is "depends on user agent" (CSS Fonts 4 section 2.1): the context names the platform's default.
                return Basis.DefaultFontFamily;
            case "display":
                return Display.ToCss();
            case "-webkit-box-orient":
                // inline-axis and block-axis are the same orientations as horizontal and vertical (Compatibility Standard section 5.2).
                return Get(id).Text.Trim() switch { "inline-axis" => "horizontal", "block-axis" => "vertical", var t => t.Length == 0 ? "horizontal" : t };
            case "visibility":
                return Visibility switch { VisibilityValue.Visible => "visible", VisibilityValue.Hidden => "hidden", _ => "collapse" };
            case "opacity":
                return CssUnits.FormatNumber(Opacity);
            case "zoom":
                return CssUnits.FormatNumber(Zoom);
            case "position":
                return TypedProperties.PositionToCss(Position, RunningName);
            case "top":
                return OffsetText(Top, id);
            case "right":
                return OffsetText(Right, id);
            case "bottom":
                return OffsetText(Bottom, id);
            case "left":
                return OffsetText(Left, id);
            case "overflow-x":
                return OverflowName(ComputedOverflowX);
            case "overflow-y":
                return OverflowName(ComputedOverflowY);
            case "overflow":
                return ComputedOverflowX == ComputedOverflowY ? OverflowName(ComputedOverflowX) : OverflowName(ComputedOverflowX) + " " + OverflowName(ComputedOverflowY);
            case "position-visibility":
                return TypedProperties.PositionVisibilityText(Get(id).Tokens) ?? Get(id).Text;
            case "outline-style":
                return OutlineStyle;
            case "outline-width":
                // CSS Values 4 §7.4 / CSS UI 4 §4.1: a line width is never negative and snaps down to whole device pixels (at least 1). Chrome keeps the
                // width when the style is `none` (the used width is zero then), so a computed value does not show the style.
                return LineWidthText(PropertyIds.OutlineWidth, -1);
            case "border-top-width" when concreteColors:
                return LineWidthText(PropertyIds.BorderTopWidth, PropertyIds.BorderTopStyle);
            case "border-right-width" when concreteColors:
                return LineWidthText(PropertyIds.BorderRightWidth, PropertyIds.BorderRightStyle);
            case "border-bottom-width" when concreteColors:
                return LineWidthText(PropertyIds.BorderBottomWidth, PropertyIds.BorderBottomStyle);
            case "border-left-width" when concreteColors:
                return LineWidthText(PropertyIds.BorderLeftWidth, PropertyIds.BorderLeftStyle);
            case "border-top-color" or "border-right-color" or "border-bottom-color" or "border-left-color" or "column-rule-color" or "text-decoration-color"
                or "text-emphasis-color" or "-webkit-text-fill-color" or "-webkit-text-stroke-color" or "caret-color" or "accent-color" or "fill" or "stroke"
                or "flood-color" or "stop-color" or "lighting-color" when concreteColors:
                return ColorText(Get(id), concreteColors);
            case "scrollbar-color" when concreteColors:
                return ScrollbarColorText(Get(id), concreteColors);
            case "column-rule-width" when concreteColors:
                return LineWidthText(PropertyIds.ColumnRuleWidth, -1);
            case "line-height" when concreteColors:
                return LineHeightText(Get(id));
            case "-webkit-border-horizontal-spacing" or "-webkit-border-vertical-spacing" when concreteColors:
                return SpacingText(Get(id));
            case "font-stretch" or "font-width" when concreteColors:
                return StretchText(Get(id).Text.Trim());
            case "column-width" when concreteColors:
                return Get(id).Text.Trim() is { Length: > 0 } cw && cw != "auto" ? LengthOrPercentageText(cw) : "auto";
            case "column-count" when concreteColors && Get(id).Text.Trim().Length == 0:
                return "auto";
            case "background-repeat" or "background-attachment" or "background-origin" or "background-clip" or "background-size" or "background-position-x"
                or "background-position-y" when concreteColors:
                return BackgroundLonghandText(name);

            case "outline-offset" when Get(id).Text.Trim().Equals("inset", StringComparison.OrdinalIgnoreCase):
                return "inset";
            case "outline-offset":
            {
                // Chrome snaps the offset to whole device pixels like a line width: truncated toward zero, at least one pixel either way for a non-zero offset.
                double offset = OutlineOffsetPx;
                return CssUnits.FormatNumber(offset == 0 ? 0 : Math.CopySign(Math.Max(1, Math.Floor(Math.Abs(offset))), offset)) + "px";
            }
            case "shape-image-threshold" when TypedProperties.TryParseOpacity(Get(id).Tokens, out double threshold):
                // CSS Shapes 1 section 3.3: the computed value is the specified number clamped to [0,1]; a percentage (the opacity-value of the
                // table) is that fraction as a number.
                return CssUnits.FormatNumber(threshold);
            case "corner-top-left-shape" or "corner-top-right-shape" or "corner-bottom-right-shape" or "corner-bottom-left-shape":
                return CornerShapeText(Get(id).Text);
            case "speak":
                return Speak;
            case "grid-lanes-direction":
                return TypedProperties.TryParseGridLanesDirection(Get(id).Tokens, out _, out string directionText) ? directionText : Get(id).Text;
            case "grid-lanes-pack":
                return TypedProperties.TryParseGridLanesPack(Get(id).Tokens, out string packText) ? packText : Get(id).Text;
            case "clip":
                return ClipText(Get(id));
            case "fit-tolerance" or "flow-tolerance":
                return FitToleranceText(Get(id));
            case "vertical-align" when concreteColors && RelativeLengthText(Get(id), "<length>") is { } alignPx:
                return alignPx;
            case "word-spacing" when concreteColors && Get(id).Text.Trim().Equals("normal", StringComparison.OrdinalIgnoreCase):
                // CSS Text 3 section 8.2: `normal` is zero extra spacing, and the computed value is an absolute length.
                return "0px";
            default:
            {
                StyleValue raw = Get(id);
                string text = ComputedMath(raw, name, PropertyIds.Info[id].Syntax);
                if (name is "animation-delay" && text.Length == 0)
                {
                    // The table files animation-delay as a shorthand of -start and -end (CSS Animations 2), so an unset or invalid-at-computed-value-time
                    // value reads empty; it is one list of times in browsers, and its initial value is 0s.
                    text = "0s";
                }
                else if (name.StartsWith("animation-", StringComparison.Ordinal) || name.StartsWith("transition-", StringComparison.Ordinal))
                {
                    // A list of animation or transition values is written with a comma and a space between the items, whatever the author wrote, a duration
                    // or delay in the canonical unit of times, seconds (CSS Values 4 section 7.2), and a timing function in its canonical form. An `auto`
                    // animation duration reads 0s, as in Chrome (CSS Animations 1 section 3.8).
                    bool times = name is "animation-delay" or "animation-duration" or "transition-delay" or "transition-duration";
                    bool timing = name.EndsWith("-timing-function", StringComparison.Ordinal);
                    if ((times && text != "0s") || timing || text.IndexOf(',', StringComparison.Ordinal) > 0)
                    {
                        text = string.Join(", ", SplitLayers(text).Select(item => times ? (item == "auto" ? "0s" : InSeconds(item)) : timing ? CanonicalTiming(item) : item));
                    }
                }

                if (!concreteColors)
                {
                    return text;
                }

                if (ReferenceEquals(text, raw.Text) && RelativeLengthText(raw, PropertyIds.Info[id].Syntax) is { } resolved)
                {
                    return resolved;
                }

                // CSS Values 4 section 6.1 lets a bare 0 stand for a length, and a computed length always has its unit (`0px`). A property that also takes a
                // number or an integer keeps `0`.
                return text == "0" && IsLengthOnly(PropertyIds.Info[id].Syntax) ? "0px" : text;
            }
        }
    }

    private static bool IsLengthOnly(string? syntax) =>
        syntax is not null && (syntax.Contains("<length", StringComparison.Ordinal) || syntax.Contains("<border-radius", StringComparison.Ordinal))
        && !syntax.Contains("<number", StringComparison.Ordinal) && !syntax.Contains("<integer", StringComparison.Ordinal);

    // CSS Values 4 section 5.2: a font-relative, viewport or physical length computes to an absolute length, written in px. Only a lone length is
    // resolved here; a property that also takes a number keeps its text, since a unitless value there is not a length.
    private string? RelativeLengthText(StyleValue v, string? syntax)
    {
        // The syntax is searched last: few values are a lone length.
        TokenRange r = TokenRange.Of(v.Tokens).Trim();
        if (r.IsEmpty || r.Next(r.From) != r.To || r.Kind(r.From) != CssTokenKind.Dimension || !r.TryUnit(r.From, out CssUnit unit)
            || CssUnits.GetDimension(unit) != CssDimension.Length || unit == CssUnit.Px || !IsLengthOnly(syntax))
        {
            return null;
        }

        return CssQuantity.TryParse(v.Tokens, QuantityKinds.Length, out CssQuantity q) ? CssUnits.FormatNumber(q.Resolve(LengthContextFor(FontSizePx))) + "px" : null;
    }

    // A border or outline width: a keyword or length, in px, snapped down to a whole pixel and at least one for any visible width (CSS Backgrounds 3 section 4.2);
    // a border whose style is `none` or `hidden` has no width.
    private string LineWidthText(int propertyId, int zeroWhenNone)
    {
        if (zeroWhenNone >= 0 && Get(zeroWhenNone).Text.Trim() is { } st && (st.Equals("none", StringComparison.OrdinalIgnoreCase) || st.Equals("hidden", StringComparison.OrdinalIgnoreCase)))
        {
            return "0px";
        }

        StyleValue v = Get(propertyId);
        if (!TypedProperties.TryParseLineWidth(v.Tokens, out LineWidthValue? w) || w is null)
        {
            return v.Text;
        }

        double px = w.ResolvePx(LengthContextFor(FontSizePx));
        return CssUnits.FormatNumber(px <= 0 ? 0 : Math.Max(1, Math.Floor(px))) + "px";
    }

    // A color that may be `currentcolor` or a system color: the used color, as Chrome shows it (CSS Color 4 section 4.4: currentcolor computes to itself and is
    // resolved at used-value time, but getComputedStyle reports the resolved color).
    private string ColorText(StyleValue v, bool concreteColors) => ColorText(v.Tokens, v.Text, concreteColors);

    private string ColorText(ComponentValueList tokens, string text, bool concreteColors)
    {
        if (!CssColor.TryParse(tokens, out CssColor c, ColorOptions))
        {
            return text;
        }

        if (c.IsCurrentColor)
        {
            // Chrome resolves it only for an element that has a box: on a `display: none` element the value stays as written.
            return concreteColors && Display.IsRendered ? Concrete(Color).ToCss() : text;
        }

        if (c.DependsOnCurrentColor && concreteColors)
        {
            // The computed value is the function (CSS Color 5 section 10); getComputedStyle reports the color it resolves to here.
            c = c.Resolve(Color);
        }

        // Every color computes to the form of its color space (CSS Color 4 section 4.4): `red` is rgb(255, 0, 0), `lab(50% 20 -30)` is lab(50 20 -30), a
        // color-mix() is its result. A keyframe keeps what was written.
        return concreteColors ? Concrete(c).ToCss() : text;
    }

    // A value that is one math function computes to its simplified form (CSS Values 4 section 10.10): a length without a percentage resolves to px
    // (font-relative units against this element's font), anything else keeps its simplified calc() text. Other values stay as cascaded.
    private string ComputedMath(StyleValue v, string property = "", string? syntax = null)
    {
        TokenRange r = TokenRange.Of(v.Tokens).Trim();
        if (r.IsEmpty || !ContainsMathFunction(r))
        {
            return v.Text;
        }

        // Relative lengths are made absolute before a function is simplified, so terms that share a unit do not fold in it.
        LengthContext context = LengthContextFor(FontSizePx);
        if (r.Kind(r.From) != CssTokenKind.Function || r.Next(r.From) != r.To || !CalcParser.IsMathFunctionName(r.Name(r.From, out _))
            || r.Close(r.From) >= r.To || !CalcParser.TryParse(r, r.From, null, out CalcParser.Result res, context))
        {
            // A math function inside another value (`inset(0 calc(100% - 2 * 4px))`, a gradient stop `min(40%, 0%)`) is simplified in place (CSS Values 4 section 10.10);
            // the text around it stays as cascaded.
            return SpecifiedValueText.Serialize(v.Tokens, context);
        }

        if (res.Type.Dimension == CssDimension.Length)
        {
            if (res.IsConstant)
            {
                return CssUnits.FormatNumber(ClampToRange(res.Value, property, syntax, CssDimension.Length, false)) + "px";
            }

            if (res.Expression is { ContainsPercentage: false } e)
            {
                return CssUnits.FormatNumber(ClampToRange(e.Resolve(context), property, syntax, CssDimension.Length, false)) + "px";
            }
        }

        if (res.IsConstant && double.IsFinite(res.Value))
        {
            // A calculation that folds to one number is that number with its canonical unit (CSS Values 4 section 10.10: "simplified"; section 10.12:
            // a computed calculation is clamped to the property's range), written without the calc() wrapper as Chrome does.
            bool percent = res.Unit == CssUnit.Percent;
            double v0 = ClampToRange(res.Value, property, syntax, percent ? CssDimension.Percent : res.Type.Dimension ?? CssDimension.Number, percent);
            return new CssQuantity(v0, res.Unit, null, false).ToCss();
        }

        return SpecifiedValueText.TryMath(r, r.From, out string? text, context) ? text! : v.Text;
    }

    // CSS Values 4 section 10.12: the computed value of a calculation that is out of the range its property allows is the nearest value in range.
    // The ranges come from the property's value definition (`<length-percentage [0,∞]>`, `[0s,∞]`) and, for the box-size and corner-radius types the
    // table writes by name, from the property itself.
    private static double ClampToRange(double value, string property, string? syntax, CssDimension dimension, bool percent)
    {
        if (value >= 0 || double.IsNaN(value))
        {
            return value;
        }

        bool lengthLike = dimension is CssDimension.Length or CssDimension.Percent;
        bool byName = lengthLike && (property is "width" or "height" or "min-width" or "min-height" or "max-width" or "max-height" or "flex-basis"
            || property.StartsWith("padding-", StringComparison.Ordinal) || property.StartsWith("border-", StringComparison.Ordinal) && property.EndsWith("-radius", StringComparison.Ordinal))
            || dimension == CssDimension.Number && property is "animation-iteration-count" or "flex-grow" or "flex-shrink";
        if (byName)
        {
            return 0;
        }

        if (syntax is null)
        {
            return value;
        }

        string[] types = dimension switch
        {
            CssDimension.Length => ["length", "length-percentage"],
            CssDimension.Percent => ["percentage", "length-percentage"],
            CssDimension.Time => ["time"],
            CssDimension.Angle => ["angle"],
            CssDimension.Number => ["number", "integer"],
            _ => [],
        };
        foreach (string t in types)
        {
            if (syntax.Contains("<" + t + " [0,\u221E]>", StringComparison.Ordinal) || syntax.Contains("<" + t + " [0s,\u221E]>", StringComparison.Ordinal))
            {
                return 0;
            }
        }

        return value;
    }


    private string InSeconds(string item)
    {
        // Nearly every element has the initial duration and delay, which computes to itself: no need to read it as CSS.
        if (item == "0s")
        {
            return item;
        }

        ComponentValueList values = CssTree.ParseComponentValueList(item).Values;
        TokenRange r = TokenRange.Of(values).Trim();
        if (r.IsEmpty || r.Kind(r.From) != CssTokenKind.Dimension || r.Next(r.From) != r.To || !CssQuantity.TryParse(values, QuantityKinds.Time, out CssQuantity q) || q.Calc is not null)
        {
            return item;
        }

        return CssUnits.FormatNumber(q.Resolve(LengthContextFor(FontSizePx))) + "s";
    }

    private static bool ContainsMathFunction(TokenRange r)
    {
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) == CssTokenKind.Function && CalcParser.IsMathFunctionName(r.Name(i, out _)))
            {
                return true;
            }
        }

        return false;
    }

    // CSS Masking 1 section 7.1 (the deprecated `clip` property): `rect()` takes four <length> or `auto` values, written with commas or spaces; a computed
    // length is absolute, so the unitless zero of the legacy syntax computes to `0px`. Chrome writes the values joined by a comma and a space.
    private string ClipText(StyleValue v)
    {
        TokenRange r = TokenRange.Of(v.Tokens).Trim();
        if (r.IsEmpty || r.Kind(r.From) != CssTokenKind.Function || r.Next(r.From) != r.To || !r.Name(r.From, out _).Equals("rect", StringComparison.OrdinalIgnoreCase))
        {
            return ComputedMath(v);
        }

        var parts = new List<string>(4);
        TokenRange inner = r.Inner(r.From);
        for (int i = inner.SkipWs(inner.From); i < inner.To; i = inner.SkipWs(inner.Next(i)))
        {
            if (inner.Kind(i) == CssTokenKind.Comma)
            {
                continue;
            }

            if (inner.Kind(i) == CssTokenKind.Number && inner.Number(i) == 0)
            {
                parts.Add("0px");
            }
            else if (inner.Kind(i) == CssTokenKind.Function && CalcParser.IsMathFunctionName(inner.Name(i, out _)) && SpecifiedValueText.TryMath(inner, i, out string? math, LengthContextFor(FontSizePx)))
            {
                parts.Add(math!);
            }
            else
            {
                parts.Add(inner.Tree.Text.Substring(inner.Tree.Tokens[i].Start, inner.Tree.Tokens[inner.Next(i) - 1].End - inner.Tree.Tokens[i].Start));
            }
        }

        return parts.Count == 4 ? "rect(" + string.Join(", ", parts) + ")" : v.Text;
    }

    // A system color computes to the sRGB color the user agent gives it (CSS Color 4 section 6.2), so a computed value never names one.
    internal static CssColor Concrete(CssColor c)
    {
        if (c.SystemName is null)
        {
            return c;
        }

        (byte r, byte g, byte b, double a) = c.ToRgba8();
        return CssColor.FromRgb(r, g, b, a);
    }

    private static string OverflowName(OverflowValue v) => v.ToString().AsciiLower();

    // CSS Overflow 3 §3.1: visible computes to auto when the other axis scrolls (hidden, scroll or auto).
    private OverflowValue ComputedOverflowX => AdjustOverflow(OverflowX, OverflowY);

    private OverflowValue ComputedOverflowY => AdjustOverflow(OverflowY, OverflowX);

    private static OverflowValue AdjustOverflow(OverflowValue self, OverflowValue other) =>
        self == OverflowValue.Visible && other is OverflowValue.Hidden or OverflowValue.Scroll or OverflowValue.Auto ? OverflowValue.Auto : self;

    private string OffsetText(LengthPercentageOrAuto v, int id)
    {
        // An offset that uses anchor() or anchor-size() cannot be resolved without layout: its computed text is the specified text.
        if (v.IsAuto || v.NeedsAnchorResolution)
        {
            return v.ToCss();
        }

        if (v.Value.IsPercentage)
        {
            // Beside a percentage a calculation stays one, with its lengths absolute.
            return v.Value.Calc is null ? v.ToCss() : ComputedMath(Get(id));
        }

        double px = v.Value.Resolve(LengthContextFor(FontSizePx));
        return CssUnits.FormatNumber(px) + "px";
    }

    // CSS Grid Layout 3 4.2: fit-tolerance computes to a computed <length-percentage> (a length in px, a percentage kept, calc() mixes
    // kept as calc() with its lengths resolved); a negative result of calc() is clamped to zero (CSS Values 4 10.9.1).
    private string FitToleranceText(StyleValue v)
    {
        if (!TypedProperties.TryParseFitTolerance(v.Tokens, out string? keyword, out CssQuantity q))
        {
            return v.Text;
        }

        if (keyword is not null)
        {
            return keyword;
        }

        if (q.IsPercentage)
        {
            return q.Calc is null ? q.ToCss() : ComputedMath(v);
        }

        return CssUnits.FormatNumber(Math.Max(0, q.Resolve(LengthContextFor(FontSizePx)))) + "px";
    }
}
