using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // Shorthands as getComputedStyle writes them: built from the computed values of their longhands, in the shortest form the shorthand's grammar
    // allows, and empty when the longhands cannot be written as one value (CSSOM 6.7.2 "serialize a CSS declaration block"). Each form is the one Chrome 156
    // gives. Null for any other property, so the caller goes on to the ordinary paths.
    private string? ComputedFormShorthand(string name)
    {
        switch (name)
        {
            case "margin" or "padding" or "scroll-margin" or "scroll-padding":
                return Shorthands.Shortest([Read(name + "-top"), Read(name + "-right"), Read(name + "-bottom"), Read(name + "-left")]);
            case "inset":
                return Shorthands.Shortest([Read("top"), Read("right"), Read("bottom"), Read("left")]);
            case "margin-block" or "margin-inline" or "padding-block" or "padding-inline" or "inset-block" or "inset-inline" or "scroll-margin-block"
                or "scroll-margin-inline" or "scroll-padding-block" or "scroll-padding-inline":
                return Pair2(Read(name + "-start"), Read(name + "-end"));
            case "gap" or "grid-gap":
                return Pair2(Read("row-gap"), Read("column-gap"));
            case "overscroll-behavior":
                return Pair2(Read("overscroll-behavior-x"), Read("overscroll-behavior-y"));
            case "contain-intrinsic-size":
                return Pair2(Read("contain-intrinsic-width"), Read("contain-intrinsic-height"));
            case "flex":
                return Read("flex-grow") + " " + Read("flex-shrink") + " " + Read("flex-basis");
            case "flex-flow":
                return Read("flex-direction") + " " + Read("flex-wrap");
            case "outline":
                // Chrome writes the color first and leaves nothing out, even a `none` style.
                return Read("outline-color") + " " + Read("outline-style") + " " + Read("outline-width");
            case "column-rule":
            {
                string style = Read("column-rule-style");
                return Read("column-rule-width") + (style == "none" ? string.Empty : " " + style) + " " + Read("column-rule-color");
            }

            case "list-style":
                return Read("list-style-position") + " " + Read("list-style-image") + " " + Read("list-style-type");
            case "text-decoration":
                return SerializeTextDecoration();
            case "container":
            {
                string type = Read("container-type");
                return Read("container-name") + (type == "normal" ? string.Empty : " / " + type);
            }

            case "animation":
                return SerializeAnimation();
            case "transition":
                return SerializeTransition();
            case "font":
                return SerializeFont();
            case "background":
                return SerializeBackgroundComputed();
            case "background-position":
                return BackgroundPositionText();
            case "columns":
            {
                string w = Read("column-width"), c = Read("column-count");
                return w == "auto" && c == "auto" ? "auto" : string.Join(' ', new[] { w, c }.Where(v => v != "auto"));
            }

            default:
                return null;
        }

        string Read(string longhand) => GetComputedValue(longhand);
    }

    private static string Pair2(string a, string b) => a == b ? a : a + " " + b;

    // CSS Text Decoration 3 section 2: line, then the style, thickness and color, each left out at its initial value; `none` when nothing is left.
    private string SerializeTextDecoration()
    {
        string line = GetComputedValue("text-decoration-line");
        if (line.Contains("spelling-error", StringComparison.Ordinal) || line.Contains("grammar-error", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var parts = new List<string>();
        if (line != "none")
        {
            parts.Add(line);
        }

        string style = GetComputedValue("text-decoration-style");
        if (style != "solid")
        {
            parts.Add(style);
        }

        string thickness = GetComputedValue("text-decoration-thickness");
        if (thickness != "auto")
        {
            parts.Add(thickness);
        }

        string colorText = Get(PropertyIds.Get("text-decoration-color")).Text.Trim();
        if (colorText.Length != 0 && !colorText.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            parts.Add(GetComputedValue("text-decoration-color"));
        }

        return parts.Count == 0 ? "none" : string.Join(' ', parts);
    }

    // The list longhands of a shorthand with one item per name: a longhand with fewer values repeats, one with more is cut (CSS Animations 1 section 4.2,
    // CSS Transitions 1 section 2.1). Raw text, so `auto` and the other keywords stay visible.
    private List<string> ListOf(string longhand, string initial, int count)
    {
        List<string> list = SplitLayers(ReadLonghand(longhand, initial));
        return [.. Enumerable.Range(0, count).Select(i => list[i % list.Count])];
    }

    // CSS Animations 1 section 3.9 / CSS Animations 2: duration, timing function, delay, iteration count, direction, fill mode, play state, then the name; every
    // part at its initial value is left out, and an item with nothing left is `none`. A timeline, range or other non-initial longhand the shorthand also
    // resets cannot be written, so the value is empty then.
    private string SerializeAnimation()
    {
        if (ReadLonghand("animation-timeline", "auto") != "auto" || ReadLonghand("animation-range-start", "normal") != "normal"
            || ReadLonghand("animation-range-end", "normal") != "normal")
        {
            return string.Empty;
        }

        List<string> names = SplitLayers(ReadLonghand("animation-name", "none"));
        int n = names.Count;
        List<string> duration = ListOf("animation-duration", "auto", n), timing = ListOf("animation-timing-function", "ease", n),
            delay = ListOf("animation-delay", "0s", n), count = ListOf("animation-iteration-count", "1", n), direction = ListOf("animation-direction", "normal", n),
            fill = ListOf("animation-fill-mode", "none", n), state = ListOf("animation-play-state", "running", n);
        var items = new List<string>();
        for (int i = 0; i < n; i++)
        {
            var parts = new List<string>();
            // An omitted duration is read back as 0s (the shorthand fills it in), so a zero duration is not written either.
            string dur = duration[i] == "auto" ? "0s" : InSeconds(duration[i]);
            if (dur != "0s")
            {
                parts.Add(dur);
            }

            string t = CanonicalTiming(timing[i]);
            if (t != "ease")
            {
                parts.Add(t);
            }

            string d = InSeconds(delay[i]);
            if (d != "0s")
            {
                parts.Add(d);
            }

            AddUnlessInitial(parts, count[i], "1");
            AddUnlessInitial(parts, direction[i], "normal");
            AddUnlessInitial(parts, fill[i], "none");
            AddUnlessInitial(parts, state[i], "running");
            if (names[i] != "none" || parts.Count == 0)
            {
                parts.Add(names[i]);
            }

            items.Add(string.Join(' ', parts));
        }

        return string.Join(", ", items);
    }

    // CSS Transitions 1 section 2: the property (`all` is left out), duration, timing function, delay and behavior, each at its initial value left out; `all` when
    // nothing is left.
    private string SerializeTransition()
    {
        List<string> props = SplitLayers(ReadLonghand("transition-property", "all"));
        int n = props.Count;
        List<string> duration = ListOf("transition-duration", "0s", n), timing = ListOf("transition-timing-function", "ease", n),
            delay = ListOf("transition-delay", "0s", n), behavior = ListOf("transition-behavior", "normal", n);
        var items = new List<string>();
        for (int i = 0; i < n; i++)
        {
            var parts = new List<string>();
            if (props[i] != "all")
            {
                parts.Add(props[i]);
            }

            string dur = InSeconds(duration[i]);
            if (dur != "0s")
            {
                parts.Add(dur);
            }

            string t = CanonicalTiming(timing[i]);
            if (t != "ease")
            {
                parts.Add(t);
            }

            string d = InSeconds(delay[i]);
            if (d != "0s")
            {
                parts.Add(d);
            }

            AddUnlessInitial(parts, behavior[i], "normal");
            items.Add(parts.Count == 0 ? "all" : string.Join(' ', parts));
        }

        return string.Join(", ", items);
    }

    private static void AddUnlessInitial(List<string> parts, string value, string initial)
    {
        if (value != initial)
        {
            parts.Add(value);
        }
    }

    // CSS Easing 2 sections 2.2 to 2.4 as Chrome writes a computed timing function: `step-start` and `step-end` are steps(1, start) and steps(1), the default
    // jump-end position of steps() is left out, a cubic-bezier() has ", " between its numbers, and linear() gives every stop its position.
    internal static string CanonicalTiming(string item)
    {
        item = item.Trim();
        string lower = item.AsciiLower();
        switch (lower)
        {
            case "step-start":
                return "steps(1, start)";
            case "step-end":
                return "steps(1)";
        }

        int open = item.IndexOf('(', StringComparison.Ordinal);
        if (open < 0 || !item.EndsWith(')'))
        {
            return lower is "ease" or "linear" or "ease-in" or "ease-out" or "ease-in-out" ? lower : item;
        }

        string fn = lower[..open];
        List<string> args = SplitLayers(item[(open + 1)..^1]);
        switch (fn)
        {
            case "steps":
                if (args.Count == 2 && args[1].AsciiLower() is "jump-end" or "end")
                {
                    return "steps(" + args[0] + ")";
                }

                return "steps(" + string.Join(", ", args.Select(a => a.AsciiLower() is "start" or "jump-start" or "jump-none" or "jump-both" ? a.AsciiLower() : a)) + ")";
            case "cubic-bezier":
                return "cubic-bezier(" + string.Join(", ", args) + ")";
            case "linear":
                return CanonicalLinear(args) ?? item;
            default:
                return item;
        }
    }

    // linear(): a stop is `<number> <percentage>{0,2}`; two percentages are two stops. The first stop at 0% and the last at 100% when unplaced, a stop before
    // the largest position so far is raised to it, and the unplaced ones in between are spread evenly (CSS Easing 2 section 2.2, "linear() easing function").
    private static string? CanonicalLinear(List<string> args)
    {
        var values = new List<string>();
        var positions = new List<double?>();
        foreach (string arg in args)
        {
            string[] words = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length is < 1 or > 3 || !double.TryParse(words[0], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                return null;
            }

            for (int w = 1; w < words.Length; w++)
            {
                if (!words[w].EndsWith('%') || !double.TryParse(words[w][..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double p))
                {
                    return null;
                }

                values.Add(words[0]);
                positions.Add(p);
            }

            if (words.Length == 1)
            {
                values.Add(words[0]);
                positions.Add(null);
            }
        }

        if (values.Count == 0)
        {
            return null;
        }

        positions[0] ??= 0;
        positions[^1] ??= Math.Max(100, positions.Max() ?? 100);
        double largest = double.NegativeInfinity;
        for (int i = 0; i < positions.Count; i++)
        {
            if (positions[i] is double p)
            {
                largest = Math.Max(largest, p);
                positions[i] = largest;
            }
        }

        for (int i = 1; i < positions.Count - 1; i++)
        {
            if (positions[i] is not null)
            {
                continue;
            }

            int j = i;
            while (positions[j] is null)
            {
                j++;
            }

            double from = positions[i - 1]!.Value, to = positions[j]!.Value;
            for (int k = i; k < j; k++)
            {
                positions[k] = from + ((to - from) * (k - i + 1) / (j - i + 1));
            }

            i = j;
        }

        return "linear(" + string.Join(", ", values.Select((v, i) => v + " " + ComputedNumbers.Format(positions[i]!.Value) + "%")) + ")";
    }

    // CSS Fonts 4 section 2.1.3 (`font`): [style || variant-caps || weight || stretch]? size [/ line-height]? family. Left out at their initial values: a normal
    // style, weight 400, stretch 100% and a `normal` line height. A longhand the shorthand resets that is not initial (ligatures, kerning, feature settings, a
    // size adjustment, a caps variant other than small-caps ...) cannot be written, and the value is empty then.
    private string SerializeFont()
    {
        foreach ((string name, string initial) in new[]
        {
            ("font-variant-ligatures", "normal"), ("font-variant-alternates", "normal"), ("font-variant-numeric", "normal"), ("font-variant-east-asian", "normal"),
            ("font-variant-position", "normal"), ("font-variant-emoji", "normal"), ("font-size-adjust", "none"), ("font-kerning", "auto"),
            ("font-feature-settings", "normal"), ("font-variation-settings", "normal"), ("font-optical-sizing", "auto"), ("font-language-override", "normal"),
        })
        {
            if (ReadLonghand(name, initial) != initial)
            {
                return string.Empty;
            }
        }

        string caps = ReadLonghand("font-variant-caps", "normal");
        if (caps is not ("normal" or "small-caps"))
        {
            return string.Empty;
        }

        string stretch = GetComputedValue("font-stretch");
        string? stretchKeyword = stretch switch
        {
            "100%" => null,
            "50%" => "ultra-condensed",
            "62.5%" => "extra-condensed",
            "75%" => "condensed",
            "87.5%" => "semi-condensed",
            "112.5%" => "semi-expanded",
            "125%" => "expanded",
            "150%" => "extra-expanded",
            "200%" => "ultra-expanded",
            _ => string.Empty,
        };
        if (stretchKeyword is { Length: 0 })
        {
            return string.Empty;
        }

        var parts = new List<string>();
        string style = GetComputedValue("font-style");
        if (style != "normal")
        {
            parts.Add(style);
        }

        if (caps == "small-caps")
        {
            parts.Add(caps);
        }

        string weight = GetComputedValue("font-weight");
        if (weight != "400")
        {
            parts.Add(weight);
        }

        if (stretchKeyword is not null)
        {
            parts.Add(stretchKeyword);
        }

        string lineHeight = GetComputedValue("line-height");
        parts.Add(GetComputedValue("font-size") + (lineHeight == "normal" ? string.Empty : " / " + lineHeight));
        parts.Add(GetComputedValue("font-family"));
        return string.Join(' ', parts);
    }

    // CSS Fonts 4 section 2.4: the named stretch keywords are percentages (normal is 100%).
    private static string StretchText(string keyword) => keyword.AsciiLower() switch
    {
        "ultra-condensed" => "50%",
        "extra-condensed" => "62.5%",
        "condensed" => "75%",
        "semi-condensed" => "87.5%",
        "normal" => "100%",
        "semi-expanded" => "112.5%",
        "expanded" => "125%",
        "extra-expanded" => "150%",
        "ultra-expanded" => "200%",
        _ => keyword,
    };

    // CSS Inline Layout 3 section 3.1 as getComputedStyle shows it: a number or percentage line height is the used length of this element's font
    // size, so `1.5` on a 12px font is 12 * 1.5 = 18px; `normal` stays.
    private string LineHeightText(StyleValue v)
    {
        string text = v.Text.Trim();
        if (text.Length == 0 || text.Equals("normal", StringComparison.OrdinalIgnoreCase)
            || !CssQuantity.TryParse(v.Tokens, QuantityKinds.Number | QuantityKinds.Percentage | QuantityKinds.Length, out CssQuantity q) || q.Calc is not null)
        {
            return text;
        }

        double px = q.Unit switch
        {
            CssUnit.Percent => FontSizePx * q.Value / 100,
            CssUnit.None => FontSizePx * q.Value,
            _ => q.Resolve(LengthContextFor(FontSizePx)),
        };
        return CssUnits.FormatNumber(px) + "px";
    }

    // Two lengths, or one when both are equal: the computed form of border-spacing (CSS Tables 3 section 2.4: horizontal then vertical).
    private string BorderSpacingText(StyleValue v)
    {
        string[] words = v.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is < 1 or > 2)
        {
            return v.Text;
        }

        var px = new string[words.Length];
        for (int i = 0; i < words.Length; i++)
        {
            if (words[i] == "0")
            {
                px[i] = "0px";
                continue;
            }

            ComponentValueList list = CssTree.ParseComponentValueList(words[i]).Values;
            if (!CssQuantity.TryParse(list, QuantityKinds.Length, out CssQuantity q) || q.IsPercentage)
            {
                return v.Text;
            }

            // Chrome keeps whole pixels of the spacing (1.123456789px is 1px).
            px[i] = CssUnits.FormatNumber(Math.Floor(q.Resolve(LengthContextFor(FontSizePx)))) + "px";
        }

        return px.Length == 1 ? px[0] : Pair2(px[0], px[1]);
    }

    // Splits a value at the spaces outside parentheses and strings.
    private static List<string> SplitSpaces(string text)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            char ch = i < text.Length ? text[i] : ' ';
            if (ch == '(')
            {
                depth++;
            }
            else if (ch == ')')
            {
                depth--;
            }
            else if (ch == ' ' && depth == 0)
            {
                if (i > start)
                {
                    parts.Add(text[start..i]);
                }

                start = i + 1;
            }
        }

        return parts;
    }

    // scrollbar-color: two colors, each written as the computed color it is.
    private string ScrollbarColorText(StyleValue v, bool concreteColors)
    {
        List<string> words = SplitSpaces(v.Text.Trim());
        if (words.Count != 2)
        {
            return v.Text;
        }

        var sb = new StringBuilder();
        foreach (string w in words)
        {
            sb.Append(sb.Length == 0 ? string.Empty : " ").Append(ColorText(CssTree.ParseComponentValueList(w).Values, w, concreteColors));
        }

        return sb.ToString();
    }
}
