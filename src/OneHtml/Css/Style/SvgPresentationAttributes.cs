using System;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// SVG presentation attributes as the declarations they stand for (SVG 2 §6.6 "Presentation attributes" and the property tables of the specs that
/// define each property). They join the cascade the way HTML's presentational hints do: author-level declarations of zero specificity that lose to
/// every author rule and to <c>style=""</c> (CSS Cascade 5 §6.3 "presentational hints").
/// </summary>
internal static class SvgPresentationAttributes
{
    // SVG 2 §6.6: the attributes that map to a property of the same name. The geometry properties and transform are handled separately because
    // they apply to some elements only.
    private static readonly FrozenSet<string> Plain = FrozenSet.ToFrozenSet(
    [
        "alignment-baseline", "baseline-shift", "clip", "clip-path", "clip-rule", "color", "color-interpolation", "color-interpolation-filters",
        "color-rendering", "cursor", "direction", "display", "dominant-baseline", "fill", "fill-opacity", "fill-rule", "filter", "flood-color",
        "flood-opacity", "font-family", "font-size", "font-size-adjust", "font-stretch", "font-style", "font-variant", "font-weight",
        "glyph-orientation-horizontal", "glyph-orientation-vertical", "image-rendering", "letter-spacing", "lighting-color", "marker-end",
        "marker-mid", "marker-start", "mask", "mask-type", "opacity", "overflow", "paint-order", "pointer-events", "shape-rendering",
        "stop-color", "stop-opacity", "stroke", "stroke-dasharray", "stroke-dashoffset", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit",
        "stroke-opacity", "stroke-width", "text-anchor", "text-decoration", "text-overflow", "text-rendering", "transform-origin", "unicode-bidi",
        "vector-effect", "visibility", "white-space", "word-spacing", "writing-mode",
    ], StringComparer.Ordinal);

    // Properties whose value an SVG attribute may give as a bare number, a user-space length in px (SVG 2 §8.9 "User units").
    private static readonly FrozenSet<string> UnitlessLength = FrozenSet.ToFrozenSet(
    [
        "baseline-shift", "stroke-width", "stroke-dashoffset", "font-size", "letter-spacing", "word-spacing", "cx", "cy", "r", "rx", "ry", "x", "y",
        "width", "height",
    ], StringComparer.Ordinal);

    // The same for properties whose value is a list of lengths.
    private static readonly FrozenSet<string> UnitlessLengthList = FrozenSet.ToFrozenSet(["stroke-dasharray", "transform-origin"], StringComparer.Ordinal);

    /// <summary>Appends the declarations of an SVG element's presentation attributes to <paramref name="sb"/>.</summary>
    public static void Append(Node element, ref StringBuilder? sb)
    {
        string tag = element.LocalName;
        foreach (Attr a in element.Attributes)
        {
            if (a.Namespace != AttributeNamespace.None)
            {
                continue;
            }

            string name = a.LocalName;
            string property;
            if (Plain.Contains(name))
            {
                // SVG 2 §6.6: fill on the animation elements is the animation's fill mode, not a paint.
                if (name == "fill" && tag is "animate" or "animateMotion" or "animateTransform" or "set")
                {
                    continue;
                }

                property = name;
            }
            else
            {
                string? mapped = Special(tag, name);
                if (mapped is null)
                {
                    continue;
                }

                property = mapped;
            }

            string raw = a.Value.ToString().Trim(' ', '\t', '\n', '\r', '\f');
            if (raw.Length == 0 || !IsSafe(raw))
            {
                continue;
            }

            string? value = property switch
            {
                "transform" => Transform(raw),
                "d" => PathData(raw),
                _ => raw,
            };
            if (value is null)
            {
                continue;
            }

            if (UnitlessLength.Contains(property))
            {
                value = IsNumber(value) ? Px(value) : value;
            }
            else if (UnitlessLengthList.Contains(property))
            {
                value = ListWithPx(value);
            }

            if (!Plausible(property, value))
            {
                continue;
            }

            sb ??= new StringBuilder();
            sb.Append(property).Append(": ").Append(value).Append("; ");
        }
    }

    // Properties whose value cannot be negative (SVG 2 and CSS Fonts: a negative value is invalid, so the attribute is ignored).
    private static readonly FrozenSet<string> NonNegative = FrozenSet.ToFrozenSet(
        ["stroke-width", "font-size", "r", "rx", "ry", "width", "height", "stroke-dasharray", "stroke-miterlimit"], StringComparer.Ordinal);

    // The checks the library's value tables do not make for these properties: <paint> is not in them, and their lengths are not range-checked.
    private static bool Plausible(string property, string value)
    {
        if (value.Contains("var(", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (NonNegative.Contains(property))
        {
            foreach (string token in value.Split([' ', ',', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (token[0] == '-')
                {
                    return false;
                }
            }
        }

        return property is "fill" or "stroke" ? IsPaint(value) : true;
    }

    // SVG 2 section 13.2: <paint> = none | <color> | <url> [none | <color>]? | context-fill | context-stroke.
    private static bool IsPaint(string v)
    {
        if (v.Equals("none", StringComparison.OrdinalIgnoreCase) || v.Equals("context-fill", StringComparison.OrdinalIgnoreCase)
            || v.Equals("context-stroke", StringComparison.OrdinalIgnoreCase) || CssWideKeywords.FromName(v) != CssWideKeyword.None || CssColor.TryParse(v, out _))
        {
            return true;
        }

        if (!v.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int close;
        if (v.Length > 4 && v[4..].TrimStart() is { Length: > 0 } inner && inner[0] is '"' or '\'')
        {
            int open = v.IndexOf(inner[0], 4);
            int end = v.IndexOf(inner[0], open + 1);
            close = end < 0 ? -1 : v.IndexOf(')', end);
        }
        else
        {
            close = v.IndexOf(')');
        }

        if (close < 0)
        {
            return false;
        }

        string rest = v[(close + 1)..].Trim();
        return rest.Length == 0 || rest.Equals("none", StringComparison.OrdinalIgnoreCase) || CssColor.TryParse(rest, out _);
    }

    // The attributes that apply to particular elements (SVG 2 §6.6 and the geometry properties of SVG 2 §8). The element sets are those Chrome 156 maps.
    private static string? Special(string tag, string attribute) => attribute switch
    {
        "cx" or "cy" => tag is "circle" or "ellipse" ? attribute : null,
        "r" => tag == "circle" ? attribute : null,
        "rx" or "ry" => tag is "rect" or "ellipse" ? attribute : null,
        "x" or "y" => tag is "rect" or "image" or "foreignObject" or "svg" or "use" or "symbol" or "mask" ? attribute : null,
        // SVG 2 §8.2: width and height are not presentation attributes of the inner svg element (svgwg issue 1057).
        "width" or "height" => tag is "rect" or "image" or "foreignObject" ? attribute : null,
        "d" => tag == "path" ? "d" : null,
        // SVG 2 §6.6: the transform property has a different attribute on each element.
        "transform" => tag is "pattern" or "linearGradient" or "radialGradient" ? null : "transform",
        "patternTransform" => tag == "pattern" ? "transform" : null,
        "gradientTransform" => tag is "linearGradient" or "radialGradient" ? "transform" : null,
        _ => null,
    };

    // A value is spliced into a declaration list, so it must not be able to end its declaration or swallow the ones after it: no semicolon, brace,
    // bang or comment, no escape, and balanced brackets and quotes. Anything else the property's own grammar decides.
    private static bool IsSafe(string v)
    {
        Span<char> stack = stackalloc char[16];
        int depth = 0;
        char quote = '\0';
        foreach (char c in v)
        {
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
                else if (c is '\\' or '\n')
                {
                    return false;
                }

                continue;
            }

            switch (c)
            {
                case '"' or '\'':
                    quote = c;
                    break;
                case ';' or '{' or '}' or '!' or '\\':
                    return false;
                case '(' or '[':
                    if (depth == stack.Length)
                    {
                        return false;
                    }

                    stack[depth++] = c == '(' ? ')' : ']';
                    break;
                case ')' or ']':
                    if (depth == 0 || stack[--depth] != c)
                    {
                        return false;
                    }

                    break;
            }
        }

        return quote == '\0' && depth == 0 && !v.Contains("/*", StringComparison.Ordinal);
    }

    private static bool IsNumber(string s)
    {
        int i = 0;
        if (i < s.Length && s[i] is '+' or '-')
        {
            i++;
        }

        int digits = 0;
        while (i < s.Length && s[i] is >= '0' and <= '9')
        {
            i++;
            digits++;
        }

        if (i < s.Length && s[i] == '.')
        {
            i++;
            int frac = 0;
            while (i < s.Length && s[i] is >= '0' and <= '9')
            {
                i++;
                frac++;
            }

            if (frac == 0)
            {
                return false;
            }

            digits += frac;
        }

        if (digits == 0)
        {
            return false;
        }

        if (i < s.Length && s[i] is 'e' or 'E')
        {
            i++;
            if (i < s.Length && s[i] is '+' or '-')
            {
                i++;
            }

            int e = 0;
            while (i < s.Length && s[i] is >= '0' and <= '9')
            {
                i++;
                e++;
            }

            if (e == 0)
            {
                return false;
            }
        }

        return i == s.Length;
    }

    // A bare number as a CSS length, written canonically ("+2", ".5" and "1e1" are valid numbers in an attribute but not the forms the cascade stores).
    private static string Px(string number) =>
        double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && double.IsFinite(d) ? Num(d) + "px" : number + "px";

    private static string ListWithPx(string value)
    {
        var sb = new StringBuilder(value.Length + 4);
        int i = 0;
        while (i < value.Length)
        {
            char c = value[i];
            if (c is ' ' or '\t' or '\n' or '\r' or '\f' or ',')
            {
                sb.Append(c);
                i++;
                continue;
            }

            int start = i;
            int depth = 0;
            while (i < value.Length && (depth > 0 || value[i] is not (' ' or '\t' or '\n' or '\r' or '\f' or ',')))
            {
                depth += value[i] == '(' ? 1 : value[i] == ')' ? -1 : 0;
                i++;
            }

            string token = value[start..i];
            sb.Append(IsNumber(token) ? Px(token) : token);
        }

        return sb.ToString();
    }

    // ---- transform ----

    /// <summary>SVG 1.1 §7.4 / SVG 2 "transform list" syntax as a CSS transform: bare numbers for lengths and angles, comma or space separated.</summary>
    private static string? Transform(string raw)
    {
        if (raw == "none")
        {
            return raw;
        }

        var sb = new StringBuilder();
        int i = 0;
        var args = new double[6];
        while (true)
        {
            // SVG 1.1 §7.4: transforms are separated by whitespace, a comma, or nothing.
            SkipSeparators(raw, ref i, allowComma: sb.Length > 0);
            if (i >= raw.Length)
            {
                break;
            }

            int start = i;
            while (i < raw.Length && raw[i] is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
            {
                i++;
            }

            string fn = raw[start..i];
            SkipSeparators(raw, ref i, allowComma: false);
            if (i >= raw.Length || raw[i] != '(')
            {
                return null;
            }

            i++;
            int n = 0;
            while (true)
            {
                SkipSeparators(raw, ref i, allowComma: n > 0);
                if (i < raw.Length && raw[i] == ')')
                {
                    i++;
                    break;
                }

                if (n == args.Length || !TryNumber(raw, ref i, out args[n]))
                {
                    return null;
                }

                n++;
            }

            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            switch (fn)
            {
                case "matrix" when n == 6:
                    sb.Append("matrix(");
                    for (int k = 0; k < 6; k++)
                    {
                        sb.Append(k > 0 ? ", " : "").Append(Num(args[k]));
                    }

                    sb.Append(')');
                    break;
                case "translate" when n is 1 or 2:
                    sb.Append("translate(").Append(Num(args[0])).Append("px, ").Append(Num(n == 2 ? args[1] : 0)).Append("px)");
                    break;
                case "scale" when n is 1 or 2:
                    sb.Append("scale(").Append(Num(args[0])).Append(", ").Append(Num(n == 2 ? args[1] : args[0])).Append(')');
                    break;
                case "rotate" when n == 1:
                    sb.Append("rotate(").Append(Num(args[0])).Append("deg)");
                    break;
                case "rotate" when n == 3:
                    // SVG: rotate(a cx cy) is translate(cx, cy) rotate(a) translate(-cx, -cy).
                    sb.Append("translate(").Append(Num(args[1])).Append("px, ").Append(Num(args[2])).Append("px) rotate(").Append(Num(args[0]))
                        .Append("deg) translate(").Append(Num(-args[1])).Append("px, ").Append(Num(-args[2])).Append("px)");
                    break;
                case "skewX" when n == 1:
                    sb.Append("skewX(").Append(Num(args[0])).Append("deg)");
                    break;
                case "skewY" when n == 1:
                    sb.Append("skewY(").Append(Num(args[0])).Append("deg)");
                    break;
                default:
                    return null;
            }
        }

        return sb.Length == 0 ? null : sb.ToString();
    }

    private static string Num(double d) => d.ToString("R", CultureInfo.InvariantCulture);

    private static void SkipSeparators(string s, ref int i, bool allowComma)
    {
        while (i < s.Length && s[i] is ' ' or '\t' or '\n' or '\r' or '\f')
        {
            i++;
        }

        if (allowComma && i < s.Length && s[i] == ',')
        {
            i++;
            while (i < s.Length && s[i] is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                i++;
            }
        }
    }

    private static bool TryNumber(string s, ref int i, out double value)
    {
        int start = i;
        if (i < s.Length && s[i] is '+' or '-')
        {
            i++;
        }

        while (i < s.Length && s[i] is >= '0' and <= '9')
        {
            i++;
        }

        if (i < s.Length && s[i] == '.')
        {
            i++;
            while (i < s.Length && s[i] is >= '0' and <= '9')
            {
                i++;
            }
        }

        if (i < s.Length && s[i] is 'e' or 'E' && i + 1 < s.Length && (s[i + 1] is >= '0' and <= '9' || s[i + 1] is '+' or '-'))
        {
            i += 2;
            while (i < s.Length && s[i] is >= '0' and <= '9')
            {
                i++;
            }
        }

        return double.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value) && i > start;
    }

    // ---- path data ----

    /// <summary>
    /// SVG 2 §9.3 path data as the string the <c>d</c> property takes (<c>none | &lt;string&gt;</c> in the property table). Path data with a grammar
    /// error makes the declaration invalid (the property takes no partial path), so it is checked here against the grammar of §9.3.9.
    /// </summary>
    private static string? PathData(string raw)
    {
        if (!IsValidPath(raw))
        {
            return null;
        }

        var sb = new StringBuilder(raw.Length + 8);
        sb.Append('"');
        foreach (char c in raw)
        {
            if (c is '"' or '\\')
            {
                sb.Append('\\');
            }

            sb.Append(c == '\n' || c == '\r' || c == '\f' ? ' ' : c);
        }

        return sb.Append('"').ToString();
    }

    private static int PathArity(char command) => (command is >= 'A' and <= 'Z' ? (char)(command | 0x20) : command) switch
    {
        'm' or 'l' or 't' => 2,
        'h' or 'v' => 1,
        'c' => 6,
        's' or 'q' => 4,
        'a' => 7,
        'z' => 0,
        _ => -1,
    };

    private static bool IsValidPath(string d)
    {
        int i = 0;
        bool first = true;
        while (true)
        {
            SkipPathSpace(d, ref i);
            if (i >= d.Length)
            {
                return !first;
            }

            char cmd = d[i];
            int arity = PathArity(cmd);
            // §9.3.9: the data starts with a moveto.
            if (arity < 0 || first && cmd is not ('M' or 'm'))
            {
                return false;
            }

            first = false;
            i++;
            if (arity == 0)
            {
                continue;
            }

            int groups = 0;
            while (true)
            {
                SkipPathSpace(d, ref i);
                if (groups > 0 && (i >= d.Length || PathArity(d[i]) >= 0 && !(d[i] is 'e' or 'E')))
                {
                    break;
                }

                if (groups == 0 && i >= d.Length)
                {
                    return false;
                }

                for (int k = 0; k < arity; k++)
                {
                    if (k > 0 || groups > 0)
                    {
                        SkipPathSpace(d, ref i);
                        if (i < d.Length && d[i] == ',')
                        {
                            i++;
                            SkipPathSpace(d, ref i);
                        }
                    }

                    if ((cmd | 0x20) == 'a' && k is 3 or 4)
                    {
                        // The arc flags are single 0 or 1 characters and need no separator after them.
                        if (i >= d.Length || d[i] is not ('0' or '1'))
                        {
                            return false;
                        }

                        i++;
                        continue;
                    }

                    if (!SkipNumber(d, ref i))
                    {
                        return false;
                    }
                }

                groups++;
            }
        }
    }

    // What TryNumber accepts, without working the value out: path data is mostly numbers, and converting each cost several times the rest of
    // the check. Only an exponent or a very long mantissa can overflow, and those are converted.
    private static bool SkipNumber(string s, ref int i)
    {
        int start = i;
        if (i < s.Length && s[i] is '+' or '-')
        {
            i++;
        }

        int digits = 0;
        while (i < s.Length && char.IsAsciiDigit(s[i]))
        {
            i++;
            digits++;
        }

        if (i < s.Length && s[i] == '.')
        {
            i++;
            while (i < s.Length && char.IsAsciiDigit(s[i]))
            {
                i++;
                digits++;
            }
        }

        if (digits == 0)
        {
            return false;
        }

        if (i - start < 300 && !(i + 1 < s.Length && (s[i] | 0x20) == 'e' && (char.IsAsciiDigit(s[i + 1]) || s[i + 1] is '+' or '-')))
        {
            return true;
        }

        i = start;
        return TryNumber(s, ref i, out _);
    }

    private static void SkipPathSpace(string s, ref int i)
    {
        while (i < s.Length && s[i] is ' ' or '\t' or '\n' or '\r' or '\f')
        {
            i++;
        }
    }
}
