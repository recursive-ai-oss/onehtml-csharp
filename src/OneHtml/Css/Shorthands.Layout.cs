using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

// Shorthands for flexible boxes, sizing, scroll-driven animation ranges and border images:
// flex and flex-flow (CSS Flexbox 1 sections 7.1 and 5.3), size (CSS Sizing 4), animation-range (Scroll-driven Animations 1 section 4.3)
// and border-image (CSS Backgrounds 3 section 6.1).
public static partial class Shorthands
{
    private static bool IsNumberAt(TokenRange r, int i, out double value)
    {
        value = 0;
        if (r.Kind(i) == CssTokenKind.Function && ValueKinds.Number(r, i, nonNegative: false) == r.Next(i))
        {
            // A math function that gives a number is a flex factor too (its value is clamped to zero when negative).
            value = 1;
            return true;
        }

        if (r.Kind(i) != CssTokenKind.Number)
        {
            return false;
        }

        value = r.Number(i);
        return value >= 0;
    }

    // none | [ <'flex-grow'> <'flex-shrink'>? || <'flex-basis'> ]. A unitless number is a flex factor; a shrink factor must follow the grow factor
    // directly, and a unitless zero after both factors is the basis (section 7.1.1). An omitted basis is 0%, as the flex-basis of `flex: 1`.
    private static bool Flex(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<(int From, int To)> c = Components(r);
        if (c.Count is 0 or > 3)
        {
            return false;
        }

        if (c.Count == 1 && r.IsIdent(c[0].From, "none"))
        {
            slots["flex-grow"] = new Slot { Text = "0" };
            slots["flex-shrink"] = new Slot { Text = "0" };
            slots["flex-basis"] = new Slot { Text = "auto" };
            return true;
        }

        int grow = -1;
        int shrink = -1;
        int basis = -1;
        for (int k = 0; k < c.Count; k++)
        {
            (int from, int to) = c[k];
            bool number = IsNumberAt(r, from, out double v);
            if (number && grow < 0)
            {
                grow = k;
            }
            else if (number && grow == k - 1 && shrink < 0 && grow >= 0)
            {
                shrink = k;
            }
            else if (basis < 0 && ValueGrammar.Validate("content | <'width'>", r.Sub(from, to), 0) != ValueGrammar.Outcome.NoMatch && !(number && v != 0))
            {
                basis = k;
            }
            else
            {
                return false;
            }
        }

        if (grow >= 0)
        {
            slots["flex-grow"] = new Slot { From = c[grow].From, To = c[grow].To };
        }
        else
        {
            slots["flex-grow"] = new Slot { Text = "1" };
        }

        slots["flex-shrink"] = shrink >= 0 ? new Slot { From = c[shrink].From, To = c[shrink].To } : new Slot { Text = "1" };
        slots["flex-basis"] = basis >= 0 ? new Slot { From = c[basis].From, To = c[basis].To } : new Slot { Text = "0%" };
        return true;
    }

    // <'flex-direction'> || <'flex-wrap'>
    private static bool FlexFlow(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<(int From, int To)> c = Components(r);
        if (c.Count is 0 or > 2)
        {
            return false;
        }

        foreach ((int from, int to) in c)
        {
            if (r.Kind(from) != CssTokenKind.Ident)
            {
                return false;
            }

            string w = r.IdentString(from).AsciiLower();
            string name;
            if (w is "row" or "row-reverse" or "column" or "column-reverse")
            {
                name = "flex-direction";
            }
            else if (w is "nowrap" or "wrap" or "wrap-reverse")
            {
                name = "flex-wrap";
            }
            else
            {
                return false;
            }

            if (slots.ContainsKey(name))
            {
                return false;
            }

            slots[name] = new Slot { From = from, To = to };
        }

        return true;
    }

    // <'width'> <'height'>?  (the second value is a copy of the first when omitted).
    // CSS Conditional 5 section 5.3: <'container-name'> [ / <'container-type'> ]?. An omitted type is the initial value (normal).
    private static bool ContainerShorthand(TokenRange r, Dictionary<string, Slot> slots)
    {
        int slash = -1;
        for (int i = r.From; i < r.To; i = r.Next(i))
        {
            if (r.IsDelim(i, '/'))
            {
                slash = i;
                break;
            }
        }

        TokenRange name = slash < 0 ? r : r.Sub(r.From, slash).Trim();
        if (name.IsEmpty || ValueGrammar.Validate("<'container-name'>", name, 0) == ValueGrammar.Outcome.NoMatch)
        {
            return false;
        }

        slots["container-name"] = new Slot { From = name.From, To = name.To };
        if (slash >= 0)
        {
            TokenRange type = r.Sub(slash + 1, r.To).Trim();
            if (type.IsEmpty || ValueGrammar.Validate("<'container-type'>", type, 0) == ValueGrammar.Outcome.NoMatch)
            {
                return false;
            }

            slots["container-type"] = new Slot { From = type.From, To = type.To };
        }

        return true;
    }

    private static bool Size(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<(int From, int To)> c = Components(r);
        if (c.Count is 0 or > 2)
        {
            return false;
        }

        foreach ((int from, int to) in c)
        {
            if (ValueGrammar.Validate("<'width'>", r.Sub(from, to), 0) == ValueGrammar.Outcome.NoMatch)
            {
                return false;
            }
        }

        slots["width"] = new Slot { From = c[0].From, To = c[0].To };
        (int f, int t) = c.Count == 2 ? c[1] : c[0];
        slots["height"] = new Slot { From = f, To = t };
        return true;
    }

    // [ <'animation-range-start'> <'animation-range-end'>? ]#. Each edge is normal, a length-percentage, or a range name with an optional
    // length-percentage. An omitted end repeats a start that names a range and is `normal` otherwise. The longhands drop the default offsets
    // (0% for a start, 100% for an end).
    private static bool AnimationRange(TokenRange r, Dictionary<string, Slot> slots)
    {
        var starts = new List<string>();
        var ends = new List<string>();
        foreach (TokenRange layer in SplitCommas(r))
        {
            List<(int From, int To)> c = Components(layer);
            int k = 0;
            if (!RangeEdge(layer, c, ref k, out string? startName, out string? startOffset))
            {
                return false;
            }

            string? endName = null;
            string? endOffset = null;
            if (k < c.Count && !RangeEdge(layer, c, ref k, out endName, out endOffset))
            {
                return false;
            }

            if (k != c.Count)
            {
                return false;
            }

            if (endName is null && endOffset is null)
            {
                if (startName is not null && startName != "normal")
                {
                    endName = startName;
                }
                else
                {
                    endName = "normal";
                }
            }

            starts.Add(EdgeText(startName, startOffset, "0%"));
            ends.Add(EdgeText(endName, endOffset, "100%"));
        }

        slots["animation-range-start"] = new Slot { Text = string.Join(", ", starts) };
        slots["animation-range-end"] = new Slot { Text = string.Join(", ", ends) };
        return true;
    }

    private static string EdgeText(string? name, string? offset, string defaultOffset)
    {
        if (name is null)
        {
            return offset ?? "normal";
        }

        return offset is null || offset == defaultOffset ? name : name + " " + offset;
    }

    private static bool RangeEdge(TokenRange r, List<(int From, int To)> c, ref int k, out string? name, out string? offset)
    {
        name = null;
        offset = null;
        if (k >= c.Count)
        {
            return false;
        }

        (int from, int to) = c[k];
        if (r.Kind(from) == CssTokenKind.Ident)
        {
            string w = r.IdentString(from).AsciiLower();
            if (w is not ("normal" or "cover" or "contain" or "entry" or "exit" or "entry-crossing" or "exit-crossing"))
            {
                return false;
            }

            name = w;
            k++;
            if (w != "normal" && k < c.Count && ValueKinds.LengthPercentage(r, c[k].From) == c[k].To)
            {
                offset = r.Sub(c[k].From, c[k].To).RawText();
                k++;
            }

            return true;
        }

        if (ValueKinds.LengthPercentage(r, from) == to)
        {
            offset = r.Sub(from, to).RawText();
            k++;
            return true;
        }

        return false;
    }

    // <'border-image-source'> || <'border-image-slice'> [ / <'border-image-width'> | / <'border-image-width'>? / <'border-image-outset'> ]? ||
    // <'border-image-repeat'>. The slice, width and outset groups are runs of up to four values each, joined by slashes.
    private static bool BorderImage(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<(int From, int To)> c = Components(r);
        int k = 0;
        while (k < c.Count)
        {
            (int from, int to) = c[k];
            if (r.Kind(from) == CssTokenKind.Ident && r.IdentString(from).AsciiLower() is "stretch" or "repeat" or "round" or "space")
            {
                if (slots.ContainsKey("border-image-repeat"))
                {
                    return false;
                }

                int end = to;
                int n = k + 1;
                if (n < c.Count && r.Kind(c[n].From) == CssTokenKind.Ident && r.IdentString(c[n].From).AsciiLower() is "stretch" or "repeat" or "round" or "space")
                {
                    end = c[n].To;
                    n++;
                }

                slots["border-image-repeat"] = new Slot { From = from, To = end };
                k = n;
            }
            else if (ValueKinds.Image(r, from) == to && !slots.ContainsKey("border-image-source"))
            {
                slots["border-image-source"] = new Slot { From = from, To = to };
                k++;
            }
            else if (!slots.ContainsKey("border-image-slice"))
            {
                var parts = new List<string>();
                int count = 0;
                bool fill = false;
                bool numbersDone = false;
                while (k < c.Count)
                {
                    (int f, int t) = c[k];
                    if (r.IsIdent(f, "fill") && !fill)
                    {
                        // `fill` may come first or last, not between the numbers.
                        fill = true;
                        numbersDone = count > 0;
                    }
                    else if (count < 4 && !numbersDone && IsNumberOrPercentage(r, f, t))
                    {
                        count++;
                        parts.Add(r.Sub(f, t).RawText());
                    }
                    else
                    {
                        break;
                    }

                    k++;
                }

                if (count == 0)
                {
                    return false;
                }

                // The longhand writes `fill` last.
                slots["border-image-slice"] = new Slot { Text = string.Join(' ', parts) + (fill ? " fill" : string.Empty) };
                if (k < c.Count && r.IsDelim(c[k].From, '/'))
                {
                    k++;
                    int widthFrom = -1;
                    int widthEnd = -1;
                    int widths = 0;
                    while (k < c.Count && widths < 4 && (r.IsIdent(c[k].From, "auto") || ValueKinds.LengthPercentage(r, c[k].From, nonNegative: true) == c[k].To || IsNumberAt(r, c[k].From, out _)))
                    {
                        widthFrom = widthFrom < 0 ? c[k].From : widthFrom;
                        widthEnd = c[k].To;
                        widths++;
                        k++;
                    }

                    if (widths > 0)
                    {
                        slots["border-image-width"] = new Slot { From = widthFrom, To = widthEnd };
                    }

                    if (k < c.Count && r.IsDelim(c[k].From, '/'))
                    {
                        k++;
                        int outFrom = -1;
                        int outEnd = -1;
                        int outs = 0;
                        while (k < c.Count && outs < 4 && (ValueKinds.Length(r, c[k].From, nonNegative: true) == c[k].To || IsNumberAt(r, c[k].From, out _)))
                        {
                            outFrom = outFrom < 0 ? c[k].From : outFrom;
                            outEnd = c[k].To;
                            outs++;
                            k++;
                        }

                        if (outs == 0)
                        {
                            return false;
                        }

                        slots["border-image-outset"] = new Slot { From = outFrom, To = outEnd };
                    }
                    else if (widths == 0)
                    {
                        return false;
                    }
                }
            }
            else
            {
                return false;
            }
        }

        return slots.Count > 0;
    }

    private static bool IsNumberOrPercentage(TokenRange r, int f, int t) =>
        t == r.Next(f) && (r.Kind(f) is CssTokenKind.Percentage || IsNumberAt(r, f, out _)) && (r.Kind(f) != CssTokenKind.Percentage || r.Number(f) >= 0);
}
