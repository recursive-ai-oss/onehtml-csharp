using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

// Shorthands whose longhands are alignment, grid placement, multi-column and font features:
// place-content / place-items / place-self (CSS Box Alignment 3 section 8), columns (CSS Multi-column 1 section 3),
// grid-area / grid-row / grid-column (CSS Grid 2 section 8.4), font-variant and font-synthesis (CSS Fonts 4 sections 6.6 and 6.3),
// and the system-font form of font (CSS Fonts 4 section 2.3).
public static partial class Shorthands
{
    // --- splitting on top-level slashes ------------------------------------------------------------------------------------------

    private static List<TokenRange> SplitSlashes(TokenRange r)
    {
        var parts = new List<TokenRange>();
        int start = r.From;
        int i = r.From;
        while (i < r.To)
        {
            if (r.IsDelim(i, '/'))
            {
                parts.Add(r.Sub(start, i).Trim());
                start = i + 1;
                i++;
            }
            else
            {
                i = r.Next(i);
            }
        }

        parts.Add(r.Sub(start, r.To).Trim());
        return parts;
    }

    // --- place-content, place-items, place-self -------------------------------------------------------------------------------

    // <'align-X'> <'justify-X'>?. The value is cut after each component and both halves are matched against the longhands' grammars;
    // a single value is tried whole first, then copied to the second longhand. Section 8: if the second value is omitted it is a copy
    // of the first, except that a baseline position falls back for the second longhand where that longhand has no baseline
    // (place-content: `start`; the items and self properties accept baseline in both axes and copy it).
    private static bool Place(TokenRange r, PropertyInfo info, Dictionary<string, Slot> slots)
    {
        string alignName = info.Longhands[0];
        string justifyName = info.Longhands[1];
        string? alignGrammar = DeclarationSupport.AlignmentGrammar(alignName);
        string? justifyGrammar = DeclarationSupport.AlignmentGrammar(justifyName);
        if (alignGrammar is null || justifyGrammar is null)
        {
            return false;
        }

        List<(int From, int To)> c = Components(r);
        if (c.Count is 0 or > 6)
        {
            return false;
        }

        foreach ((int from, _) in c)
        {
            if (r.Kind(from) != CssTokenKind.Ident)
            {
                return false;
            }
        }

        if (ValueGrammar.Validate(alignGrammar, r, 0) != ValueGrammar.Outcome.NoMatch)
        {
            string a = AlignText(r);
            string j;
            if (ValueGrammar.Validate(justifyGrammar, r, 0) != ValueGrammar.Outcome.NoMatch)
            {
                j = AlignText(r);
            }
            else if (a.EndsWith("baseline", StringComparison.Ordinal))
            {
                j = "start";
            }
            else
            {
                return false;
            }

            slots[alignName] = new Slot { Text = a };
            slots[justifyName] = new Slot { Text = j };
            return true;
        }

        for (int k = 1; k < c.Count; k++)
        {
            TokenRange first = r.Sub(c[0].From, c[k - 1].To);
            TokenRange second = r.Sub(c[k].From, c[^1].To);
            if (ValueGrammar.Validate(alignGrammar, first, 0) != ValueGrammar.Outcome.NoMatch
                && ValueGrammar.Validate(justifyGrammar, second, 0) != ValueGrammar.Outcome.NoMatch)
            {
                slots[alignName] = new Slot { Text = AlignText(first) };
                slots[justifyName] = new Slot { Text = AlignText(second) };
                return true;
            }
        }

        return false;
    }

    // The longhand's canonical text: lower-case keywords, `first baseline` as `baseline` (the same value), and `legacy` before its
    // left/right/center companion.
    private static string AlignText(TokenRange r)
    {
        var words = new List<string>();
        foreach ((int from, _) in Components(r))
        {
            words.Add(r.IdentString(from).AsciiLower());
        }

        if (words.Count == 2 && words[0] == "first" && words[1] == "baseline")
        {
            return "baseline";
        }

        if (words.Count == 2 && words[1] == "legacy")
        {
            return "legacy " + words[0];
        }

        return string.Join(' ', words);
    }

    // --- columns ---------------------------------------------------------------------------------------------------------------

    // [ <'column-width'> || <'column-count'> ] [ / <'column-height'> ]?  An `auto` stands for whichever of the two is still unset;
    // the other keeps its initial value `auto`.
    private static bool Columns(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<TokenRange> halves = SplitSlashes(r);
        if (halves.Count > 2 || halves[0].IsEmpty)
        {
            return false;
        }

        TokenRange left = halves[0];
        List<(int From, int To)> c = Components(left);
        if (c.Count > 2)
        {
            return false;
        }

        int autos = 0;
        foreach ((int from, int to) in c)
        {
            if (left.IsIdent(from, "auto") && to == from + 1)
            {
                autos++;
            }
            else if (ValueKinds.Length(left, from, nonNegative: true) == to && !slots.ContainsKey("column-width"))
            {
                slots["column-width"] = new Slot { From = from, To = to };
            }
            else if (PositiveIntegerAt(left, from) == to && !slots.ContainsKey("column-count"))
            {
                slots["column-count"] = new Slot { From = from, To = to };
            }
            else
            {
                return false;
            }
        }

        // Every component is one of the two longhands, so `auto auto` and `10px auto` both fit; a third kind of component cannot.
        if (slots.Count + autos > 2)
        {
            return false;
        }

        if (halves.Count == 2)
        {
            TokenRange h = halves[1];
            List<(int From, int To)> hc = Components(h);
            if (hc.Count != 1)
            {
                return false;
            }

            if (h.IsIdent(hc[0].From, "auto") || ValueKinds.Length(h, hc[0].From, nonNegative: true) == hc[0].To)
            {
                slots["column-height"] = new Slot { From = hc[0].From, To = hc[0].To };
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static int PositiveIntegerAt(TokenRange r, int i)
    {
        if (i >= r.To || !CssQuantity.TryParse(r, i, QuantityKinds.Number | QuantityKinds.IntegerOnly, null, out _, out int next))
        {
            return -1;
        }

        return r.Kind(i) == CssTokenKind.Number && r.Number(i) < 1 ? -1 : next;
    }

    // --- grid-area, grid-row, grid-column ------------------------------------------------------------------------------------------

    private static readonly FrozenSet<string> GridLineReserved = ValueKinds.Set("auto", "span", "initial", "inherit", "unset", "revert", "revert-layer", "default");

    // <grid-line> = auto | <custom-ident> | [ <integer> && <custom-ident>? ] | [ span && [ <integer> || <custom-ident> ] ].
    // Returns the canonical text (integer before identifier, `span` first, a span of 1 written without the number when an identifier follows,
    // as the longhand serializes) or null. `ident` is set for a line that is only a custom identifier, which the shorthand copies.
    private static string? GridLine(TokenRange r, out string? ident)
    {
        ident = null;
        List<(int From, int To)> c = Components(r);
        if (c.Count is 0 or > 3)
        {
            return null;
        }

        if (c.Count == 1 && r.IsIdent(c[0].From, "auto"))
        {
            return "auto";
        }

        bool span = false;
        string? name = null;
        string? integer = null;
        bool integerIsPlain = false;
        double integerValue = 0;
        foreach ((int from, int to) in c)
        {
            if (r.Kind(from) == CssTokenKind.Ident)
            {
                string word = r.IdentString(from);
                if (word.Equals("span", StringComparison.OrdinalIgnoreCase))
                {
                    if (span)
                    {
                        return null;
                    }

                    span = true;
                }
                else if (GridLineReserved.Contains(word) || name is not null)
                {
                    return null;
                }
                else
                {
                    // Written back with CSSOM "serialize an identifier", so an identifier such as `\31 23` keeps its escape.
                    name = CssSerializer.SerializeIdentifier(word);
                }

                continue;
            }

            if (integer is not null || !CssQuantity.TryParse(r, from, QuantityKinds.Number | QuantityKinds.IntegerOnly, null, out _, out int next) || next != to)
            {
                return null;
            }

            integerIsPlain = r.Kind(from) == CssTokenKind.Number;
            if (integerIsPlain)
            {
                integerValue = r.Number(from);
                integer = integerValue.ToString("0", CultureInfo.InvariantCulture);
            }
            else
            {
                integer = SpecifiedValueText.Serialize(r.Sub(from, to).ToList());
            }
        }

        if (!span && integer is null)
        {
            ident = name;
            return name;
        }

        if (span && integer is null && name is null)
        {
            return null;
        }

        if (integerIsPlain && (integerValue == 0 || (span && integerValue < 1)))
        {
            return null;
        }

        var sb = new StringBuilder();
        if (span)
        {
            sb.Append("span");
            if (integer is not null && !(name is not null && integerIsPlain && integerValue == 1))
            {
                sb.Append(' ').Append(integer);
            }
        }
        else
        {
            sb.Append(integer);
        }

        if (name is not null)
        {
            sb.Append(' ').Append(name);
        }

        return sb.ToString();
    }

    // Whether a value is one <grid-line> (the value of grid-row-start and its three siblings; CSS Grid 2 section 8.3).
    internal static bool IsGridLine(TokenRange r) => GridLine(r.Trim(), out _) is not null;

    // The longhands of grid-area are, in order, row-start, column-start, row-end, column-end. An omitted line copies the line before it
    // in that order when that is a lone custom identifier, else it is auto (section 8.4).
    private static bool GridPlacement(TokenRange r, PropertyInfo info, Dictionary<string, Slot> slots)
    {
        List<TokenRange> parts = SplitSlashes(r);
        int max = info.Name == "grid-area" ? 4 : 2;
        if (parts.Count > max)
        {
            return false;
        }

        var lines = new string[parts.Count];
        var idents = new string?[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].IsEmpty || GridLine(parts[i], out idents[i]) is not { } text)
            {
                return false;
            }

            lines[i] = text;
        }

        if (info.Name == "grid-area")
        {
            string rs = lines[0];
            string cs = lines.Length > 1 ? lines[1] : idents[0] ?? "auto";
            string re = lines.Length > 2 ? lines[2] : idents[0] ?? "auto";
            string? csIdent = lines.Length > 1 ? idents[1] : idents[0];
            string ce = lines.Length > 3 ? lines[3] : csIdent ?? "auto";
            slots["grid-row-start"] = new Slot { Text = rs };
            slots["grid-column-start"] = new Slot { Text = cs };
            slots["grid-row-end"] = new Slot { Text = re };
            slots["grid-column-end"] = new Slot { Text = ce };
            return true;
        }

        string end = lines.Length > 1 ? lines[1] : idents[0] ?? "auto";
        slots[info.Longhands[0]] = new Slot { Text = lines[0] };
        slots[info.Longhands[1]] = new Slot { Text = end };
        return true;
    }

    // --- font-variant -----------------------------------------------------------------------------------------------------------

    private static readonly (string Longhand, FrozenSet<string> Words)[] FontVariantGroups =
    [
        ("font-variant-ligatures", ValueKinds.Set("common-ligatures", "no-common-ligatures", "discretionary-ligatures", "no-discretionary-ligatures", "historical-ligatures", "no-historical-ligatures", "contextual", "no-contextual")),
        ("font-variant-caps", ValueKinds.Set("small-caps", "all-small-caps", "petite-caps", "all-petite-caps", "unicase", "titling-caps")),
        ("font-variant-alternates", ValueKinds.Set("historical-forms", "stylistic(", "styleset(", "character-variant(", "swash(", "ornaments(", "annotation(")),
        ("font-variant-numeric", ValueKinds.Set("lining-nums", "oldstyle-nums", "proportional-nums", "tabular-nums", "diagonal-fractions", "stacked-fractions", "ordinal", "slashed-zero")),
        ("font-variant-east-asian", ValueKinds.Set("jis78", "jis83", "jis90", "jis04", "simplified", "traditional", "full-width", "proportional-width", "ruby")),
        ("font-variant-position", ValueKinds.Set("sub", "super")),
        ("font-variant-emoji", ValueKinds.Set("text", "emoji", "unicode")),
    ];

    // normal | none | [ the sub-properties' values in any order, each sub-property at most once ]. `normal` sets every sub-property to normal;
    // `none` sets font-variant-ligatures to none and the rest to normal. A component belongs to the sub-property whose keywords or functions
    // it names, and each group must be a valid value of that sub-property.
    private static bool FontVariant(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<(int From, int To)> c = Components(r);
        if (c.Count == 1 && r.Kind(c[0].From) == CssTokenKind.Ident)
        {
            string word = r.IdentString(c[0].From).AsciiLower();
            if (word is "normal" or "none")
            {
                foreach ((string longhand, _) in FontVariantGroups)
                {
                    slots[longhand] = new Slot { Text = word == "none" && longhand == "font-variant-ligatures" ? "none" : "normal" };
                }

                return true;
            }
        }

        var groups = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        foreach ((int from, int to) in c)
        {
            if (!FontVariantKey(r, from, out string key))
            {
                return false;
            }

            string? target = null;
            foreach ((string longhand, FrozenSet<string> words) in FontVariantGroups)
            {
                if (words.Contains(key))
                {
                    target = longhand;
                    break;
                }
            }

            if (target is null)
            {
                return false;
            }

            if (!groups.TryGetValue(target, out StringBuilder? sb))
            {
                groups[target] = sb = new StringBuilder();
            }

            sb.Append(sb.Length == 0 ? string.Empty : " ").Append(r.Kind(from) == CssTokenKind.Function ? r.Sub(from, to).RawText() : key);
        }

        if (groups.Count == 0)
        {
            return false;
        }

        foreach ((string longhand, StringBuilder text) in groups)
        {
            if (!IsFontVariantLonghand(longhand, TokenRange.Parse(text.ToString())))
            {
                return false;
            }

            slots[longhand] = new Slot { Text = text.ToString() };
        }

        foreach ((string longhand, _) in FontVariantGroups)
        {
            if (!slots.ContainsKey(longhand))
            {
                slots[longhand] = new Slot { Text = "normal" };
            }
        }

        return true;
    }

    // The lookup key of one font-variant component: a lower-case keyword, or a lower-case function name followed by `(`.
    private static bool FontVariantKey(TokenRange r, int i, out string key)
    {
        key = string.Empty;
        if (r.Kind(i) == CssTokenKind.Ident)
        {
            key = r.IdentString(i).AsciiLower();
            return true;
        }

        if (r.Kind(i) == CssTokenKind.Function)
        {
            key = r.IdentString(i).AsciiLower() + "(";
            return true;
        }

        return false;
    }

    // Whether a value is valid for one of the font-variant sub-properties. Written out because their value definitions name types
    // (<common-lig-values>, <numeric-figure-values>, ...) the matcher has no definition for: `normal` alone, `none` alone for
    // ligatures, otherwise the sub-property's keywords and functions, each opposite pair or function at most once (CSS Fonts 4 section 6).
    internal static bool IsFontVariantLonghand(string name, TokenRange r)
    {
        FrozenSet<string>? words = null;
        foreach ((string longhand, FrozenSet<string> set) in FontVariantGroups)
        {
            if (longhand == name)
            {
                words = set;
            }
        }

        r = r.Trim();
        if (words is null || r.IsEmpty)
        {
            return false;
        }

        List<(int From, int To)> c = Components(r);
        if (c.Count == 1 && r.Kind(c[0].From) == CssTokenKind.Ident)
        {
            string only = r.IdentString(c[0].From).AsciiLower();
            if (only == "normal" || (only == "none" && name == "font-variant-ligatures"))
            {
                return true;
            }
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach ((int from, int to) in c)
        {
            if (!FontVariantKey(r, from, out string key) || !words.Contains(key) || !seen.Add(FontVariantClass(key)))
            {
                return false;
            }

            if (r.Kind(from) == CssTokenKind.Function && !FontFeatureNames(r.Inner(from), listAllowed: key is "styleset(" or "character-variant("))
            {
                return false;
            }
        }

        return true;
    }

    // <font-feature-value-name> (one identifier), or for styleset() and character-variant() a comma-separated list of them.
    private static bool FontFeatureNames(TokenRange r, bool listAllowed)
    {
        r = r.Trim();
        if (r.IsEmpty)
        {
            return false;
        }

        List<TokenRange> items = SplitCommas(r);
        if (items.Count > 1 && !listAllowed)
        {
            return false;
        }

        foreach (TokenRange item in items)
        {
            List<(int From, int To)> c = Components(item);
            if (c.Count != 1 || item.Kind(c[0].From) != CssTokenKind.Ident)
            {
                return false;
            }
        }

        return true;
    }

    // The value grammars pair each keyword with its opposite (<common-lig-values> is one of two, and so on) and allow each pair once;
    // keywords of the single-keyword sub-properties and each alternates function also appear once.
    private static string FontVariantClass(string key) => key switch
    {
        "common-ligatures" or "no-common-ligatures" => "common",
        "discretionary-ligatures" or "no-discretionary-ligatures" => "discretionary",
        "historical-ligatures" or "no-historical-ligatures" => "historical",
        "contextual" or "no-contextual" => "contextual",
        "lining-nums" or "oldstyle-nums" => "figure",
        "proportional-nums" or "tabular-nums" => "spacing",
        "diagonal-fractions" or "stacked-fractions" => "fraction",
        "jis78" or "jis83" or "jis90" or "jis04" or "simplified" or "traditional" => "variant",
        "full-width" or "proportional-width" => "width",
        "small-caps" or "all-small-caps" or "petite-caps" or "all-petite-caps" or "unicase" or "titling-caps" => "caps",
        "sub" or "super" => "position",
        "text" or "emoji" or "unicode" => "emoji",
        _ => key,
    };

    // --- font-synthesis ---------------------------------------------------------------------------------------------------------

    // none | [ weight || [ style | oblique-only ] || small-caps || position ]: a listed kind is auto (oblique-only for style when spelled so), an unlisted one none. The property table's longhand
    // list stops at small-caps; font-synthesis-position is also reset (see ExtraLonghands).
    private static bool FontSynthesis(TokenRange r, Dictionary<string, Slot> slots)
    {
        string[] kinds = ["weight", "style", "small-caps", "position"];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool obliqueOnly = false;
        List<(int From, int To)> c = Components(r);
        foreach ((int from, int to) in c)
        {
            if (r.Kind(from) != CssTokenKind.Ident || to != from + 1)
            {
                return false;
            }

            string word = r.IdentString(from).AsciiLower();
            if (word == "none")
            {
                if (c.Count != 1)
                {
                    return false;
                }

                continue;
            }

            // `style` and `oblique-only` are two spellings of one slot.
            if (word == "oblique-only")
            {
                obliqueOnly = true;
                word = "style";
            }

            if (Array.IndexOf(kinds, word) < 0 || !seen.Add(word))
            {
                return false;
            }
        }

        foreach (string kind in kinds)
        {
            slots["font-synthesis-" + kind] = new Slot { Text = seen.Contains(kind) ? (kind == "style" && obliqueOnly ? "oblique-only" : "auto") : "none" };
        }

        return true;
    }

    // Longhands a shorthand resets that the generated property table does not list.
    private static string[] ExtraLonghands(PropertyInfo info) => info.Name == "font-synthesis" ? ["font-synthesis-position"] : [];

    // --- border-radius -------------------------------------------------------------------------------------------------------------

    private static readonly string[] CornerLonghands = ["border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius"];

    // <length-percentage [0,inf]>{1,4} [ / <length-percentage [0,inf]>{1,4} ]? (CSS Backgrounds 3 section 5.5). The values before the slash are the horizontal
    // radii of top-left, top-right, bottom-right and bottom-left, copied around as for margin; the ones after it are the vertical radii, which
    // default to the horizontal ones. Each corner longhand then holds "horizontal vertical", or one value when they are equal.
    private static bool BorderRadius(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<TokenRange> parts = SplitSlashes(r);
        if (parts.Count is 0 or > 2)
        {
            return false;
        }

        var axes = new List<string[]>(2);
        foreach (TokenRange part in parts)
        {
            List<(int From, int To)> c = Components(part);
            if (c.Count is < 1 or > 4)
            {
                return false;
            }

            var values = new string[c.Count];
            for (int k = 0; k < c.Count; k++)
            {
                if (ValueKinds.LengthPercentage(part, c[k].From, nonNegative: true) != c[k].To)
                {
                    return false;
                }

                values[k] = part.Sub(c[k].From, c[k].To).RawText();
            }

            int[] map = c.Count switch { 1 => [0, 0, 0, 0], 2 => [0, 1, 0, 1], 3 => [0, 1, 2, 1], _ => [0, 1, 2, 3] };
            axes.Add([values[map[0]], values[map[1]], values[map[2]], values[map[3]]]);
        }

        string[] horizontal = axes[0];
        string[] vertical = axes.Count > 1 ? axes[1] : axes[0];
        for (int k = 0; k < 4; k++)
        {
            slots[CornerLonghands[k]] = new Slot { Text = horizontal[k] == vertical[k] ? horizontal[k] : horizontal[k] + " " + vertical[k] };
        }

        return true;
    }

    // border-top-radius and the other side forms (CSS Borders 4 section 4.4): <length-percentage [0,inf]>{1,2} [ / <length-percentage [0,inf]>{1,2} ]?. The
    // two values before the slash are the horizontal radii of the side's two corners in the order the table lists them, a lone value serving both; the
    // values after it are the vertical radii and default to the horizontal ones.
    private static bool SideRadius(TokenRange r, PropertyInfo info, Dictionary<string, Slot> slots)
    {
        List<TokenRange> parts = SplitSlashes(r);
        if (parts.Count is 0 or > 2)
        {
            return false;
        }

        var axes = new List<string[]>(2);
        foreach (TokenRange part in parts)
        {
            List<(int From, int To)> c = Components(part);
            if (c.Count is < 1 or > 2)
            {
                return false;
            }

            var values = new string[c.Count];
            for (int k = 0; k < c.Count; k++)
            {
                if (ValueKinds.LengthPercentage(part, c[k].From, nonNegative: true) != c[k].To)
                {
                    return false;
                }

                values[k] = part.Sub(c[k].From, c[k].To).RawText();
            }

            axes.Add([values[0], values[^1]]);
        }

        string[] horizontal = axes[0];
        string[] vertical = axes.Count > 1 ? axes[1] : axes[0];
        for (int k = 0; k < 2; k++)
        {
            slots[info.Longhands[k]] = new Slot { Text = horizontal[k] == vertical[k] ? horizontal[k] : horizontal[k] + " " + vertical[k] };
        }

        return true;
    }

    // --- corner, corner-top, corner-top-left and the logical forms -------------------------------------------------------------------

    // CSS Borders 4 section 5: <'corner-*-shape'> || <'border-*-radius'> (corner-shape is {1,4} and border-radius is the whole border-radius value; a side takes
    // {1,2} shapes and the side radius value; one corner takes one shape and a radius of one or two values, or two values around a slash). A component that is
    // omitted resets to its initial value, because the shorthand sets every longhand it names. The two parts may come in either order, each once.
    private static bool Corner(TokenRange r, PropertyInfo info, Dictionary<string, Slot> slots)
    {
        string shapeName = info.Longhands[0].EndsWith("-shape", StringComparison.Ordinal) ? info.Longhands[0] : info.Longhands[1];
        string radiusName = shapeName == info.Longhands[0] ? info.Longhands[1] : info.Longhands[0];
        PropertyInfo? shapeInfo = PropertyTable.TryGet(shapeName, out PropertyInfo? sp) && sp.IsShorthand ? sp : null;
        PropertyInfo? radiusInfo = PropertyTable.TryGet(radiusName, out PropertyInfo? rp) && rp.IsShorthand ? rp : null;
        int maxShapes = shapeInfo?.Longhands.Length ?? 1;

        List<(int From, int To)> c = Components(r);
        int shapeFrom = -1, shapeTo = -1, radiusFrom = -1, radiusTo = -1;
        int i = 0;
        while (i < c.Count)
        {
            bool shape = IsShapeComponent(r, c[i].From);
            if ((shape ? shapeFrom : radiusFrom) >= 0)
            {
                return false;
            }

            int j = i;
            while (j < c.Count && IsShapeComponent(r, c[j].From) == shape)
            {
                j++;
            }

            if (shape)
            {
                if (j - i > maxShapes)
                {
                    return false;
                }

                for (int k = i; k < j; k++)
                {
                    if (!ValueGrammar.ValidateNamed("corner-shape-value", r.Sub(c[k].From, c[k].To)))
                    {
                        return false;
                    }
                }

                (shapeFrom, shapeTo) = (c[i].From, c[j - 1].To);
            }
            else
            {
                (radiusFrom, radiusTo) = (c[i].From, c[j - 1].To);
            }

            i = j;
        }

        if (shapeFrom >= 0)
        {
            slots[shapeName] = new Slot { Text = r.Sub(shapeFrom, shapeTo).RawText() };
        }

        if (radiusFrom < 0)
        {
            return true;
        }

        TokenRange radius = r.Sub(radiusFrom, radiusTo);
        var scratch = new Dictionary<string, Slot>(StringComparer.Ordinal);
        if (radiusName == "border-radius")
        {
            slots[radiusName] = new Slot { Text = radius.RawText() };
            return BorderRadius(radius, scratch);
        }

        if (radiusInfo is not null)
        {
            slots[radiusName] = new Slot { Text = radius.RawText() };
            return SideRadius(radius, radiusInfo, scratch);
        }

        // One corner: one or two values, or exactly one value on each side of a slash (which the corner's longhand holds as "horizontal vertical").
        List<TokenRange> parts = SplitSlashes(radius);
        var values = new List<string>(2);
        foreach (TokenRange part in parts)
        {
            List<(int From, int To)> pc = Components(part);
            if (parts.Count > 2 || (parts.Count == 2 ? pc.Count != 1 : pc.Count is < 1 or > 2))
            {
                return false;
            }

            foreach ((int from, int to) in pc)
            {
                if (ValueKinds.LengthPercentage(part, from, nonNegative: true) != to)
                {
                    return false;
                }

                values.Add(part.Sub(from, to).RawText());
            }
        }

        slots[radiusName] = new Slot { Text = values.Count == 2 && values[0] == values[1] ? values[0] : string.Join(' ', values) };
        return true;
    }

    // A component that can only be a corner shape: a keyword or superellipse(). Anything else (numbers, lengths, calc()) belongs to the radius.
    private static bool IsShapeComponent(TokenRange r, int i) =>
        r.Kind(i) == CssTokenKind.Ident || r.Kind(i) == CssTokenKind.Function && r.Name(i, out _).Equals("superellipse", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Writes the four corner values (each "horizontal" or "horizontal vertical") back as one <c>border-radius</c> value in the shortest form (CSSOM
    /// 6.7.2): per axis, values equal to their mirror are left out, and the vertical list follows a slash only when it differs from the horizontal one.
    /// Returns the empty string when a corner is not one or two plain components (a value still waiting for <c>var()</c>, say).
    /// </summary>
    internal static string SerializeBorderRadius(string topLeft, string topRight, string bottomRight, string bottomLeft)
    {
        var h = new string[4];
        var v = new string[4];
        string[] corners = [topLeft, topRight, bottomRight, bottomLeft];
        for (int k = 0; k < 4; k++)
        {
            List<(int From, int To)> c = Components(TokenRange.Of(CssTree.ParseComponentValueList(corners[k]).Values));
            if (c.Count is < 1 or > 2)
            {
                return string.Empty;
            }

            TokenRange tr = TokenRange.Of(CssTree.ParseComponentValueList(corners[k]).Values);
            h[k] = tr.Sub(c[0].From, c[0].To).RawText();
            v[k] = c.Count == 2 ? tr.Sub(c[1].From, c[1].To).RawText() : h[k];
        }

        string hs = Shortest(h);
        string vs = Shortest(v);
        return hs == vs ? hs : hs + " / " + vs;
    }

    // One to four values in the shortest form that copies back to all of them: [a b] is "a b" (or "a" when equal), four values follow the margin rules.
    internal static string ShortestCopies(string[] values) => values.Length switch
    {
        1 => values[0],
        2 => values[0] == values[1] ? values[0] : values[0] + " " + values[1],
        _ => Shortest(values),
    };

    /// <summary>
    /// Writes the radii of one corner, a side or all four corners (each "horizontal" or "horizontal vertical") as one value: the horizontal list, then after
    /// a slash the vertical list when it differs. A lone corner has no slash: "horizontal vertical", or "horizontal" when they are equal. Returns the empty
    /// string when a corner is not one or two plain components (a value still waiting for <c>var()</c>, say).
    /// </summary>
    internal static string SerializeRadiiList(string[] corners)
    {
        var h = new string[corners.Length];
        var v = new string[corners.Length];
        for (int k = 0; k < corners.Length; k++)
        {
            TokenRange tr = TokenRange.Of(CssTree.ParseComponentValueList(corners[k]).Values);
            List<(int From, int To)> c = Components(tr);
            if (c.Count is < 1 or > 2)
            {
                return string.Empty;
            }

            h[k] = tr.Sub(c[0].From, c[0].To).RawText();
            v[k] = c.Count == 2 ? tr.Sub(c[1].From, c[1].To).RawText() : h[k];
        }

        if (corners.Length == 1)
        {
            return h[0] == v[0] ? h[0] : h[0] + " " + v[0];
        }

        string hs = ShortestCopies(h);
        string vs = ShortestCopies(v);
        return hs == vs ? hs : hs + " / " + vs;
    }

    // Four side values written as one to four values: a value equal to the one two places before is left out, from the end.
    internal static string Shortest(string[] four)
    {
        int n = 4;
        if (four[3] == four[1])
        {
            n = 3;
            if (four[2] == four[0])
            {
                n = 2;
                if (four[1] == four[0])
                {
                    n = 1;
                }
            }
        }

        return string.Join(' ', four.Take(n));
    }

    // --- font: system fonts ------------------------------------------------------------------------------------------------------

    // CSS Fonts 4 section 2.3: a system font sets font-style, font-variant, font-weight, font-stretch and line-height to their initial
    // values and font-size and font-family to the platform's. The platform here is a fixed choice, what headless Chrome 156 on Linux reports
    // for all six keywords: 16px Arial. (Its menus and form controls use 13.3333px, but that is the control style sheet's choice, not the
    // system font keywords'.) The other font longhands are reset to initial, as for any font declaration.
    private static void SystemFont(Dictionary<string, Slot> slots)
    {
        slots["font-style"] = new Slot { Text = "normal" };
        slots["font-weight"] = new Slot { Text = "normal" };
        slots["font-stretch"] = new Slot { Text = "normal" };
        slots["font-size"] = new Slot { Text = "16px" };
        slots["font-family"] = new Slot { Text = "Arial" };
        slots["line-height"] = new Slot { Text = "normal" };
    }
}
