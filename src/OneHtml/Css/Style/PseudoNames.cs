using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>Names and cache keys of the pseudo-elements that <see cref="DocumentStyles.GetPseudoStyle(Node, PseudoElementKind)"/> serves.</summary>
internal static class PseudoNames
{
    public static string Of(PseudoElementKind kind) => kind switch
    {
        PseudoElementKind.Before => "before",
        PseudoElementKind.After => "after",
        PseudoElementKind.Marker => "marker",
        PseudoElementKind.Selection => "selection",
        PseudoElementKind.Placeholder => "placeholder",
        PseudoElementKind.SliderThumb => "slider-thumb",
        PseudoElementKind.SliderTrack => "slider-track",
        PseudoElementKind.SliderFill => "slider-fill",
        PseudoElementKind.FirstLine => "first-line",
        PseudoElementKind.FirstLetter => "first-letter",
        PseudoElementKind.ScrollMarkerGroup => "scroll-marker-group",
        PseudoElementKind.SpellingError => "spelling-error",
        PseudoElementKind.GrammarError => "grammar-error",
        PseudoElementKind.FileSelectorButton => "file-selector-button",
        PseudoElementKind.DetailsContent => "details-content",
        PseudoElementKind.WebkitColorSwatchWrapper => "-webkit-color-swatch-wrapper",
        PseudoElementKind.WebkitColorSwatch => "-webkit-color-swatch",
        PseudoElementKind.WebkitInnerSpinButton => "-webkit-inner-spin-button",
        PseudoElementKind.WebkitSearchCancelButton => "-webkit-search-cancel-button",
        PseudoElementKind.Backdrop => "backdrop",
        PseudoElementKind.BeforeMarker => "before::marker",
        PseudoElementKind.AfterMarker => "after::marker",
        PseudoElementKind.ScrollMarker => "scroll-marker",
        PseudoElementKind.Column => "column",
        PseudoElementKind.ColumnScrollMarker => "column::scroll-marker",
        PseudoElementKind.ColumnScrollMarkerGroup => "column::scroll-marker-group",
        >= PseudoElementKind.WebkitScrollbar and <= PseudoElementKind.WebkitResizer => ScrollbarNames[kind - PseudoElementKind.WebkitScrollbar],
        >= PseudoElementKind.ScrollButtonUp and <= PseudoElementKind.ScrollButtonNext => ScrollButtonNames[kind - PseudoElementKind.ScrollButtonUp],
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    // In PseudoElementKind order.
    private static readonly string[] ScrollbarNames =
    [
        "-webkit-scrollbar", "-webkit-scrollbar-thumb", "-webkit-scrollbar-track", "-webkit-scrollbar-track-piece", "-webkit-scrollbar-button",
        "-webkit-scrollbar-corner", "-webkit-resizer",
    ];

    /// <summary>Whether a lower-cased pseudo-element name is one of the scrollbar family.</summary>
    public static bool IsScrollbarName(string? name) => name is not null && Array.IndexOf(ScrollbarNames, name) >= 0;

    /// <summary>Throws unless the kind is one of the scrollbar family.</summary>
    public static void CheckScrollbar(PseudoElementKind kind)
    {
        if (kind is < PseudoElementKind.WebkitScrollbar or > PseudoElementKind.WebkitResizer)
        {
            throw new ArgumentException("A scrollbar state is given only with a scrollbar pseudo-element.", nameof(kind));
        }
    }

    // The direction keywords of ::scroll-button() (CSS Overflow 5), in PseudoElementKind order, and the index names built from them.
    private static readonly string[] Directions = ["up", "down", "left", "right", "block-start", "block-end", "inline-start", "inline-end", "prev", "next"];

    private static readonly string[] ScrollButtonNames = [.. Array.ConvertAll(Directions, d => "scroll-button(" + d + ")")];

    /// <summary>Whether a keyword is a direction <c>::scroll-button()</c> takes (lower case; <c>*</c> is handled apart).</summary>
    public static bool IsScrollButtonDirection(string lower) => Array.IndexOf(Directions, lower) >= 0;

    /// <summary>Whether the kind is one of the ten <c>::scroll-button()</c> directions.</summary>
    public static bool IsScrollButton(PseudoElementKind kind) => kind is >= PseudoElementKind.ScrollButtonUp and <= PseudoElementKind.ScrollButtonNext;

    /// <summary>The scroll button kind an index name (<c>scroll-button(up)</c>) stands for, or -1 for any other name.</summary>
    public static int ScrollButtonKindOf(string indexName)
    {
        int i = Array.IndexOf(ScrollButtonNames, indexName);
        return i < 0 ? -1 : (int)PseudoElementKind.ScrollButtonUp + i;
    }

    /// <summary>True for the highlight pseudo-elements, whose style inherits from the parent element's highlight style and takes only highlight properties.</summary>
    public static bool IsHighlight(PseudoElementKind kind) => kind is PseudoElementKind.Selection or PseudoElementKind.SpellingError or PseudoElementKind.GrammarError;

    /// <summary>
    /// The index names a pseudo-element simple selector files its rule under: one for most, every direction for <c>::scroll-button(*)</c>,
    /// none when no style is served for it.
    /// </summary>
    public static IReadOnlyList<string> Canonicals(Simple[] parts)
    {
        // The columns of a generated box (::before::column) are not served: only the element's own multicol columns have a style.
        for (int i = 1; i < parts.Length; i++)
        {
            if (parts[i] is { Kind: SimpleKind.PseudoElement, Name: "column" } && parts[i - 1] is { Kind: SimpleKind.PseudoElement, Name: "before" or "after" })
            {
                return [];
            }

            // The scrollbar of a details element's content box is not served either.
            if (parts[i - 1] is { Kind: SimpleKind.PseudoElement, Name: "details-content" } && parts[i] is { Kind: SimpleKind.PseudoElement } after && IsScrollbarName(after.Name))
            {
                return [];
            }
        }

        // ::before::marker and ::after::marker are the markers of generated boxes, a style of their own (CSS Pseudo-Elements 4 section 4.2).
        if (parts.Length >= 2 && parts[^1] is { Kind: SimpleKind.PseudoElement, Name: "marker" } && parts[^2] is { Kind: SimpleKind.PseudoElement, Name: "before" or "after" } generated)
        {
            return [generated.Name + "::marker"];
        }

        // ::column::scroll-marker and ::column::scroll-marker-group (CSS Multicol 2) style the markers of a multicol container's columns.
        if (parts.Length >= 2 && parts[^2] is { Kind: SimpleKind.PseudoElement, Name: "column" } && parts[^1] is { Kind: SimpleKind.PseudoElement, Name: "scroll-marker" or "scroll-marker-group" } inner)
        {
            return ["column::" + inner.Name];
        }

        return Canonicals(parts[^1]);
    }

    public static IReadOnlyList<string> Canonicals(Simple s)
    {
        if (s.Name == "scroll-button")
        {
            string arg = s.ArgText ?? "";
            if (arg == "*")
            {
                return ScrollButtonNames;
            }

            int i = Array.IndexOf(Directions, arg);
            return i < 0 ? [] : [ScrollButtonNames[i]];
        }

        // ::highlight(<custom-ident>) is indexed per name (CSS Pseudo-Elements 4 section 3.1); the name is case-sensitive.
        if (s.Name == "highlight")
        {
            return s.Strings is { Length: 1 } ? [HighlightIndexName(s.Strings[0])] : [];
        }

        return Canonical(s.Name) is { } n ? [n] : [];
    }

    /// <summary>The most distinct highlight names one style view caches; a name past that is computed without being kept.</summary>
    public const int MaxCachedHighlightNames = 4096;

    /// <summary>
    /// The index name of the highlight <c>GetHighlightStyle</c> was asked for: <c>::selection</c>, <c>::spelling-error</c>, <c>::grammar-error</c> and
    /// <c>::target-text</c> (written with their colons, ASCII case-insensitive) name the user agent's highlights, anything else is the name of a custom
    /// highlight, as <c>::highlight(name)</c> writes it (case-sensitive).
    /// </summary>
    public static string HighlightIndexNameOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0)
        {
            throw new ArgumentException("A highlight name is not empty.", nameof(name));
        }

        if (name.StartsWith("::", StringComparison.Ordinal))
        {
            string rest = name.Substring(2);
            foreach (string ua in UserAgentHighlights)
            {
                if (string.Equals(rest, ua, StringComparison.OrdinalIgnoreCase))
                {
                    return ua;
                }
            }
        }

        return HighlightIndexName(name);
    }

    private static readonly string[] UserAgentHighlights = ["selection", "spelling-error", "grammar-error", "target-text"];

    /// <summary>The name a custom highlight's rules are indexed under.</summary>
    public static string HighlightIndexName(string customIdent) => "highlight(" + customIdent + ")";

    /// <summary>True for the index name of a highlight pseudo-element that has no <see cref="PseudoElementKind"/>: <c>::highlight()</c> and <c>::target-text</c>.</summary>
    public static bool IsNamedHighlightIndex(string indexName) => indexName == "target-text" || indexName.StartsWith("highlight(", StringComparison.Ordinal);

    /// <summary>
    /// The name a style is indexed under for a pseudo-element written in a selector (lowercased), or null when no style is served for it.
    /// Chrome's and Firefox's names for the placeholder and the range slider parts are aliases of the standard ones. Chrome rejects the standard
    /// <c>::slider-*</c> names and the <c>-moz-</c> ones; they are accepted here so that one stylesheet written for any browser styles the parts.
    /// </summary>
    public static string? Canonical(string? selectorName) => selectorName switch
    {
        "before" or "after" or "marker" or "selection" or "placeholder" or "slider-thumb" or "slider-track" or "slider-fill" or "first-line" or "first-letter"
            or "scroll-marker-group" or "scroll-marker" or "column" or "spelling-error" or "grammar-error" or "target-text" or "file-selector-button" or "details-content" or "backdrop" => selectorName,
        "-webkit-color-swatch-wrapper" or "-webkit-color-swatch" or "-webkit-inner-spin-button" or "-webkit-search-cancel-button" => selectorName,
        "-webkit-file-upload-button" => "file-selector-button",
        "-webkit-input-placeholder" => "placeholder",
        "-webkit-slider-thumb" or "-moz-range-thumb" => "slider-thumb",
        "-webkit-slider-runnable-track" or "-moz-range-track" => "slider-track",
        "-moz-range-progress" or "-webkit-meter-optimum-value" or "-webkit-meter-suboptimum-value" or "-webkit-meter-even-less-good-value" => "slider-fill",
        "-webkit-meter-bar" => "slider-track",
        _ when IsScrollbarName(selectorName) => selectorName,
        _ => null,
    };

    /// <summary>True when the element cannot have a box for the pseudo-element whatever the rules say: <c>::placeholder</c> needs a text control with a placeholder, the slider parts a range input.</summary>
    public static bool IsMissingBox(Node element, PseudoElementKind kind) => kind switch
    {
        PseudoElementKind.Placeholder => !ElementState.HasPlaceholderBox(element),
        PseudoElementKind.SliderThumb => !ElementState.HasRangeBox(element),
        PseudoElementKind.SliderTrack or PseudoElementKind.SliderFill => !ElementState.HasRangeBox(element) && !ElementState.IsMeter(element),
        PseudoElementKind.FileSelectorButton => ElementState.GetInputType(element) != InputType.File,
        PseudoElementKind.DetailsContent => !ElementState.IsDetails(element),
        PseudoElementKind.WebkitColorSwatchWrapper or PseudoElementKind.WebkitColorSwatch => ElementState.GetInputType(element) != InputType.Color,
        PseudoElementKind.WebkitInnerSpinButton => ElementState.GetInputType(element) != InputType.Number,
        PseudoElementKind.WebkitSearchCancelButton => ElementState.GetInputType(element) != InputType.Search,
        _ => false,
    };

    /// <summary>Whether the element is in the top layer, as far as the state says: a popover that is showing, or a modal dialog or fullscreen element (CSS Positioned Layout 4 section 5.2).</summary>
    public static bool InTopLayer(Node element, SelectorMatchOptions? options) =>
        options?.State?.FormState is { } f && (f.GetPopoverOpen(element) is true || f.GetModal(element) is true || f.GetFullscreen(element) is true);

    /// <summary>Whether a <c>::before</c> or <c>::after</c> with this style, or none, has a box (CSS Pseudo-Elements 4 section 4.1).</summary>
    public static bool MakesBox(ComputedStyle? style) => style?.Content is { IsNone: false, IsNormal: false };

    public static void CheckGenerated(PseudoElementKind kind)
    {
        if (kind is not (PseudoElementKind.Before or PseudoElementKind.After))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only ::before and ::after are asked about.");
        }
    }

    public static long Key(int elementIndex, PseudoElementKind kind) => ((long)elementIndex << 6) | (long)kind;

    /// <summary>
    /// False for the kinds whose style a later view computes for itself: it hangs on more than the element (the highlight or the generated box
    /// above it) or on state the host sets per box.
    /// </summary>
    public static bool CarriesOver(PseudoElementKind kind) => !IsHighlight(kind) && !IsScrollButton(kind)
        && kind is not (PseudoElementKind.BeforeMarker or PseudoElementKind.AfterMarker or PseudoElementKind.SliderThumb or PseudoElementKind.SliderFill
            or PseudoElementKind.WebkitColorSwatch or PseudoElementKind.ColumnScrollMarker or PseudoElementKind.ColumnScrollMarkerGroup);

    /// <summary>
    /// True when rules of a shadow tree can reach the element (CSS Scoping 1 and CSS Shadow Parts 1): it is in one, hosts one, or is a child of
    /// a host. Such a rule reads more than the document rules do.
    /// </summary>
    public static bool InShadowScope(Document document, int index)
    {
        if (!document.Shadow.HasRoots)
        {
            return false;
        }

        Arena a = document.Arena;
        int parent = a.Parent[index];
        return a.Kind[Node.RootIndex(a, index)] == (byte)NodeKind.ShadowRoot || new Node(document, index).IsShadowHost
            || (parent >= 0 && a.Kind[parent] == (byte)NodeKind.Element && new Node(document, parent).IsShadowHost);
    }
}

/// <summary>
/// The properties that apply to highlight pseudo-elements such as <c>::selection</c> (CSS Pseudo-Elements 4 section 3.1, "Highlight Pseudo-elements"):
/// the colours and decorations of the highlighted text and the paint properties of SVG text, plus custom properties. The list is what Chrome 156
/// applied when each property was set on <c>::selection</c> in turn; <c>caret-color</c>, the <c>-webkit-text-*</c> paints, <c>text-emphasis</c> and
/// every layout, font and box property had no effect there.
/// </summary>
internal static class HighlightProperties
{
    private static readonly string[] Names =
    [
        "color", "background-color", "text-decoration-line", "text-decoration-style", "text-decoration-color", "text-decoration-thickness",
        "text-underline-offset", "text-shadow", "fill", "stroke", "stroke-width",
    ];

    /// <summary>The ids of the properties that apply, ascending.</summary>
    public static readonly int[] Ids = BuildIds();

    private static readonly bool[] Allowed = BuildFlags();

    /// <summary>Whether a declared value is for a property that applies to highlights (custom properties always do).</summary>
    public static bool Applies(StyleValue v) => v.CustomName is not null || ((uint)v.PropertyId < (uint)Allowed.Length && Allowed[v.PropertyId]);

    private static int[] BuildIds()
    {
        var ids = new List<int>();
        foreach (string n in Names)
        {
            int id = PropertyIds.Get(n);
            if (id >= 0)
            {
                ids.Add(id);
            }
        }

        ids.Sort();
        return [.. ids];
    }

    private static bool[] BuildFlags()
    {
        var flags = new bool[PropertyIds.Count];
        foreach (int id in Ids)
        {
            flags[id] = true;
        }

        return flags;
    }
}

/// <summary>
/// The properties that apply to <c>::first-line</c> and <c>::first-letter</c> (CSS Pseudo-Elements 4 sections 2.1 and 2.2): the inline-level text
/// properties (fonts, color, opacity, backgrounds, spacing, text decoration, transform, shadow, emphasis, <c>line-height</c>, <c>vertical-align</c>),
/// and for <c>::first-letter</c> also the box properties of a floated initial letter (margins, padding, borders, <c>float</c>, <c>initial-letter</c>,
/// <c>box-decoration-break</c>). A declaration of any other property in a rule for these pseudo-elements has no effect. Custom properties always apply.
/// </summary>
internal static class FormattedPartProperties
{
    private static readonly string[] Prefixes =
    [
        "font", "background", "text-decoration", "text-underline", "text-emphasis", "text-shadow", "text-transform", "-webkit-text-fill", "-webkit-text-stroke", "-webkit-text-",
    ];

    private static readonly string[] Exact = ["color", "opacity", "word-spacing", "letter-spacing", "line-height", "vertical-align", "text-box-trim", "text-box-edge"];

    private static readonly string[] LetterPrefixes = ["margin", "padding", "border", "float", "initial-letter", "box-decoration-break"];

    private static readonly bool[] Line = Build(false);

    private static readonly bool[] Letter = Build(true);

    /// <summary>Whether a declared value applies to the pseudo-element (<paramref name="letter"/> true for <c>::first-letter</c>).</summary>
    public static bool Applies(StyleValue v, bool letter)
    {
        bool[] flags = letter ? Letter : Line;
        return v.CustomName is not null || ((uint)v.PropertyId < (uint)flags.Length && flags[v.PropertyId]);
    }

    private static bool[] Build(bool letter)
    {
        var flags = new bool[PropertyIds.Count];
        for (int i = 0; i < flags.Length; i++)
        {
            string n = PropertyIds.Info[i].Name;
            bool ok = Array.IndexOf(Exact, n) >= 0;
            foreach (string p in Prefixes)
            {
                ok |= n.StartsWith(p, StringComparison.Ordinal);
            }

            if (letter)
            {
                foreach (string p in LetterPrefixes)
                {
                    ok |= n.StartsWith(p, StringComparison.Ordinal) && n is not ("border-collapse" or "border-spacing");
                }
            }

            flags[i] = ok;
        }

        return flags;
    }
}
