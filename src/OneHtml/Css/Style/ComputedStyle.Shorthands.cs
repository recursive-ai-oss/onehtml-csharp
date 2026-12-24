using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // A longhand's text, or `initial` when nothing sets it.
    private string ReadLonghand(string name, string initial)
    {
        string v = GetPropertyValue(name).Trim();
        return v.Length == 0 ? initial : v;
    }

    private string ReadLonghand(int propertyId, string initial)
    {
        string v = GetPropertyValue(propertyId).Trim();
        return v.Length == 0 ? initial : v;
    }

    // The alignment, grid placement, multi-column and font-feature shorthands written back from their longhands, in the shortest form that
    // reads as the same values (CSSOM 6.7.2 "serialize a CSS declaration block", shorthand step). Null for any other property. An empty string
    // means the longhands cannot be written as one value.
    private string? SerializePlacementShorthand(string property)
    {
        switch (property.AsciiLower())
        {
            case "place-content":
                return Pair("align-content", "justify-content", "normal");
            case "place-items":
                return Pair("align-items", "justify-items", "normal");
            case "place-self":
                return Pair("align-self", "justify-self", "auto");
            case "grid-row":
                return GridPair("grid-row-start", "grid-row-end");
            case "grid-column":
                return GridPair("grid-column-start", "grid-column-end");
            case "grid-area":
                return GridArea();
            case "overflow":
            {
                // CSS Overflow 3 section 3.1: two equal values serialize as one. Section 3.2: when one axis is neither visible nor clip, a visible
                // value computes to auto (a clip value stays, as in the WPT computed-value tests).
                string x = ReadLonghand(PropertyIds.OverflowX, "visible");
                string y = ReadLonghand(PropertyIds.OverflowY, "visible");
                // The legacy keyword `overlay` computes as `auto` (CSS Overflow 3 section 3.1).
                x = x == "overlay" ? "auto" : x;
                y = y == "overlay" ? "auto" : y;
                bool scrolls = x is not ("visible" or "clip") || y is not ("visible" or "clip");
                if (scrolls)
                {
                    x = x == "visible" ? "auto" : x;
                    y = y == "visible" ? "auto" : y;
                }

                return x == y ? x : x + " " + y;
            }

            case "text-decoration":
                // CSS Text Decoration 4 section 2: line, style and colour; the thickness is left out while it is auto.
                return ReadLonghand(PropertyIds.TextDecorationLine, "none") + " " + ReadLonghand(PropertyIds.TextDecorationStyle, "solid") + " " + ReadLonghand(PropertyIds.TextDecorationColor, "currentcolor")
                    + (ReadLonghand(PropertyIds.TextDecorationThickness, "auto") is { } t && t != "auto" ? " " + t : string.Empty);
            case "columns":
            {
                string w = ReadLonghand(PropertyIds.ColumnWidth, "auto");
                string c = ReadLonghand(PropertyIds.ColumnCount, "auto");
                string h = ReadLonghand(PropertyIds.ColumnHeight, "auto");
                string left = w == "auto" && c == "auto" ? "auto" : (w == "auto" ? string.Empty : w) + (w != "auto" && c != "auto" ? " " : string.Empty) + (c == "auto" ? string.Empty : c);
                return h == "auto" ? left : left + " / " + h;
            }

            case "border-radius":
                return Shorthands.SerializeBorderRadius(ReadLonghand(PropertyIds.BorderTopLeftRadius, "0"), ReadLonghand(PropertyIds.BorderTopRightRadius, "0"), ReadLonghand(PropertyIds.BorderBottomRightRadius, "0"), ReadLonghand(PropertyIds.BorderBottomLeftRadius, "0"));
            case "border-image":
                return SerializeBorderImage(n => GetPropertyValue(n).Trim());
            case "text-box":
                return SerializeTextBox();
            case "offset":
                return SerializeOffset();
            case "mask":
                return SerializeMask();
            case "background":
                return SerializeBackground();
            case "grid-template":
                return SerializeGridTemplate();
            case "grid":
                return SerializeGrid();
            case "font-synthesis":
            {
                string[] kinds = ["weight", "style", "small-caps", "position"];
                var on = new List<string>();
                foreach (string k in kinds)
                {
                    string v = ReadLonghand("font-synthesis-" + k, "auto");
                    if (v == "auto" || (v == "oblique-only" && k == "style"))
                    {
                        on.Add(v == "auto" ? k : v);
                    }
                    else if (v != "none")
                    {
                        return string.Empty;
                    }
                }

                return on.Count == 0 ? "none" : string.Join(' ', on);
            }

            case "font-variant":
            {
                string[] longhands = ["font-variant-ligatures", "font-variant-caps", "font-variant-alternates", "font-variant-numeric", "font-variant-east-asian", "font-variant-position", "font-variant-emoji"];
                var parts = new List<string>();
                bool noneLigatures = false;
                foreach (string l in longhands)
                {
                    string v = ReadLonghand(l, "normal");
                    if (v == "normal")
                    {
                        continue;
                    }

                    if (v == "none" && l == "font-variant-ligatures")
                    {
                        noneLigatures = true;
                        continue;
                    }

                    parts.Add(v);
                }

                if (noneLigatures)
                {
                    return parts.Count == 0 ? "none" : string.Empty;
                }

                return parts.Count == 0 ? "normal" : string.Join(' ', parts);
            }
        }

        return null;
    }

    private string Pair(string first, string second, string initial)
    {
        string a = ReadLonghand(first, initial);
        string b = ReadLonghand(second, initial);
        return a == b ? a : a + " " + b;
    }

    // A line that is a lone identifier is copied into an omitted end, so it can be left out; any other end is left out only when it is auto.
    // An escape such as `\31 23` holds a space that belongs to the identifier, so only a space outside an escape separates components.
    private static bool IsLoneIdent(string line)
    {
        if (line.Length == 0 || line == "auto" || line == "span" || char.IsAsciiDigit(line[0]) || line[0] == '-' || line[0] == '+' || line.StartsWith("calc(", StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '\\')
            {
                int j = i + 1;
                int hex = 0;
                while (j < line.Length && hex < 6 && char.IsAsciiHexDigit(line[j]))
                {
                    j++;
                    hex++;
                }

                // A hex escape ends at one optional space; any other escape is the next character itself.
                i = hex > 0 ? (j < line.Length && line[j] == ' ' ? j : j - 1) : j;
            }
            else if (line[i] == ' ')
            {
                return false;
            }
        }

        return true;
    }

    private string GridPair(string startName, string endName)
    {
        string start = ReadLonghand(startName, "auto");
        string end = ReadLonghand(endName, "auto");
        bool omit = IsLoneIdent(start) ? end == start : end == "auto";
        return omit ? start : start + " / " + end;
    }

    private string GridArea()
    {
        string rs = ReadLonghand(PropertyIds.GridRowStart, "auto");
        string cs = ReadLonghand(PropertyIds.GridColumnStart, "auto");
        string re = ReadLonghand(PropertyIds.GridRowEnd, "auto");
        string ce = ReadLonghand(PropertyIds.GridColumnEnd, "auto");
        bool ceOmit = IsLoneIdent(cs) ? ce == cs : ce == "auto";
        bool reOmit = ceOmit && (IsLoneIdent(rs) ? re == rs : re == "auto");
        bool csOmit = reOmit && (IsLoneIdent(rs) ? cs == rs : cs == "auto");
        var sb = new StringBuilder(rs);
        if (!csOmit)
        {
            sb.Append(" / ").Append(cs);
        }

        if (!reOmit)
        {
            sb.Append(" / ").Append(re);
        }

        if (!ceOmit)
        {
            sb.Append(" / ").Append(ce);
        }

        return sb.ToString();
    }

    // --- text-box, offset, mask, background, grid-template and grid ---------------------------------------------------------------------
    // Each is written in the shortest form that reads back as the same longhands (CSSOM 6.7.2); an empty string means the longhands cannot be
    // written as one value.

    private string SerializeTextBox()
    {
        string trim = ReadLonghand(PropertyIds.TextBoxTrim, "none");
        string edge = ReadLonghand(PropertyIds.TextBoxEdge, "auto");
        if (edge == "auto")
        {
            return trim == "none" ? "normal" : trim;
        }

        return trim == "trim-both" ? edge : trim + " " + edge;
    }

    private string SerializeOffset()
    {
        string position = ReadLonghand(PropertyIds.OffsetPosition, "normal");
        string path = ReadLonghand(PropertyIds.OffsetPath, "none");
        string distance = ReadLonghand(PropertyIds.OffsetDistance, "0");
        string rotate = ReadLonghand(PropertyIds.OffsetRotate, "auto");
        string anchor = ReadLonghand(PropertyIds.OffsetAnchor, "auto");
        bool zero = distance is "0" or "0px" or "0%";
        var parts = new List<string>();
        if (position != "normal")
        {
            parts.Add(position);
        }

        if (path != "none" || !zero || rotate != "auto")
        {
            parts.Add(path);
            if (!zero)
            {
                parts.Add(distance);
            }

            if (rotate != "auto")
            {
                parts.Add(rotate);
            }
        }

        string text = parts.Count == 0 ? "normal" : string.Join(' ', parts);
        return anchor == "auto" ? text : text + " / " + anchor;
    }

    // Splits a comma-separated list at the commas outside parentheses, brackets and strings.
    private static List<string> SplitLayers(string text)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        char quote = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (quote != '\0')
            {
                if (ch == '\\')
                {
                    i++;
                }
                else if (ch == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            switch (ch)
            {
                case '"' or '\'':
                    quote = ch;
                    break;
                case '(' or '[':
                    depth++;
                    break;
                case ')' or ']':
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(text[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        parts.Add(text[start..].Trim());
        return parts;
    }

    // One value per layer from each of the longhands, or null when the lists differ in length (a longhand with fewer or more values than
    // images cycles or is cut at use, which no shorthand value can say).
    private List<string>[]? LayerLists(string[] longhands, string[] initials)
    {
        var lists = new List<string>[longhands.Length];
        for (int k = 0; k < longhands.Length; k++)
        {
            lists[k] = SplitLayers(ReadLonghand(longhands[k], initials[k]));
            if (k > 0 && lists[k].Count == 1 && lists[0].Count > 1)
            {
                // One value repeats over every layer.
                string only = lists[k][0];
                lists[k] = [.. Enumerable.Repeat(only, lists[0].Count)];
            }

            if (lists[k].Count != lists[0].Count)
            {
                return null;
            }
        }

        return lists;
    }

    private string SerializeMask()
    {
        if (ReadLonghand(PropertyIds.MaskBorderSource, "none") != "none" || ReadLonghand(PropertyIds.MaskBorderSlice, "0") != "0" || ReadLonghand(PropertyIds.MaskBorderWidth, "auto") != "auto"
            || ReadLonghand(PropertyIds.MaskBorderOutset, "0") != "0" || ReadLonghand(PropertyIds.MaskBorderRepeat, "stretch") != "stretch")
        {
            return string.Empty;
        }

        List<string>[]? l = LayerLists(
            ["mask-image", "mask-position", "mask-size", "mask-repeat", "mask-origin", "mask-clip", "mask-composite", "mask-mode"],
            ["none", "0% 0%", "auto", "repeat", "border-box", "border-box", "add", "match-source"]);
        if (l is null)
        {
            return string.Empty;
        }

        var layers = new List<string>();
        for (int i = 0; i < l[0].Count; i++)
        {
            var parts = new List<string>();
            if (l[0][i] != "none")
            {
                parts.Add(l[0][i]);
            }

            if (l[1][i] != "0% 0%" || l[2][i] != "auto")
            {
                parts.Add(l[2][i] == "auto" ? l[1][i] : l[1][i] + " / " + l[2][i]);
            }

            if (l[3][i] != "repeat")
            {
                parts.Add(l[3][i]);
            }

            string origin = l[4][i], clip = l[5][i];
            if (origin == clip)
            {
                if (origin != "border-box")
                {
                    parts.Add(origin);
                }
            }
            else if (origin == "border-box" && clip == "no-clip")
            {
                parts.Add("no-clip");
            }
            else
            {
                parts.Add(origin + " " + clip);
            }

            if (l[6][i] != "add")
            {
                parts.Add(l[6][i]);
            }

            if (l[7][i] != "match-source")
            {
                parts.Add(l[7][i]);
            }

            layers.Add(parts.Count == 0 ? "none" : string.Join(' ', parts));
        }

        return string.Join(", ", layers);
    }

    private string SerializeBackground()
    {
        List<string>[]? l = LayerLists(
            ["background-image", "background-position-x", "background-position-y", "background-size", "background-repeat", "background-attachment", "background-origin", "background-clip"],
            ["none", "0%", "0%", "auto", "repeat", "scroll", "padding-box", "border-box"]);
        if (l is null || ReadLonghand(PropertyIds.BackgroundBlendMode, "normal") != "normal")
        {
            return string.Empty;
        }

        string color = ReadLonghand(PropertyIds.BackgroundColor, "transparent");
        var layers = new List<string>();
        for (int i = 0; i < l[0].Count; i++)
        {
            var parts = new List<string>();
            if (l[0][i] != "none")
            {
                parts.Add(l[0][i]);
            }

            string position = l[1][i] + " " + l[2][i];
            if (position != "0% 0%" || l[3][i] != "auto")
            {
                parts.Add(l[3][i] == "auto" ? position : position + " / " + l[3][i]);
            }

            if (l[4][i] != "repeat")
            {
                parts.Add(l[4][i]);
            }

            if (l[5][i] != "scroll")
            {
                parts.Add(l[5][i]);
            }

            string origin = l[6][i], clip = l[7][i];
            if (origin == clip)
            {
                parts.Add(origin);
            }
            else if (origin != "padding-box" || clip != "border-box")
            {
                parts.Add(origin + " " + clip);
            }

            if (i == l[0].Count - 1 && color != "transparent")
            {
                parts.Add(color);
            }

            layers.Add(parts.Count == 0 ? "none" : string.Join(' ', parts));
        }

        return string.Join(", ", layers);
    }

    // The row tracks of a grid-template with areas, as (leading names, size) per row plus the names after the last row; null when the rows
    // cannot be paired with the area strings (a repeat(), or a different number of tracks).
    private static bool PairRows(string rows, int areaRows, out List<(string Names, string Size)> pairs, out string trailing)
    {
        pairs = [];
        trailing = string.Empty;
        if (rows.Contains("repeat(", StringComparison.OrdinalIgnoreCase) || rows.StartsWith("subgrid", StringComparison.Ordinal))
        {
            return false;
        }

        string names = string.Empty;
        foreach (string item in SplitTracks(rows))
        {
            if (item.StartsWith('['))
            {
                names = names.Length == 0 ? item : names + " " + item;
                continue;
            }

            pairs.Add((names, item));
            names = string.Empty;
        }

        trailing = names;
        return pairs.Count == areaRows;
    }

    // Whitespace-separated track items; a function or a names block is one item.
    private static List<string> SplitTracks(string text)
    {
        var items = new List<string>();
        int depth = 0, start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            char ch = i < text.Length ? text[i] : ' ';
            if (char.IsWhiteSpace(ch) && depth == 0)
            {
                if (start >= 0)
                {
                    items.Add(text[start..i]);
                    start = -1;
                }

                continue;
            }

            if (start < 0)
            {
                start = i;
            }

            if (ch is '(' or '[')
            {
                depth++;
            }
            else if (ch is ')' or ']')
            {
                depth--;
            }
            else if (ch == '"')
            {
                // An area string is one item, spaces included.
                int close = text.IndexOf('"', i + 1);
                i = close < 0 ? text.Length : close;
            }
        }

        return items;
    }

    private string SerializeGridTemplate()
    {
        string rows = ReadLonghand(PropertyIds.GridTemplateRows, "none");
        string columns = ReadLonghand(PropertyIds.GridTemplateColumns, "none");
        string areas = ReadLonghand(PropertyIds.GridTemplateAreas, "none");
        if (areas == "none")
        {
            return rows == "none" && columns == "none" ? "none" : rows + " / " + columns;
        }

        if (columns.Contains("repeat(", StringComparison.OrdinalIgnoreCase) || columns.StartsWith("subgrid", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        List<string> strings = SplitTracks(areas);
        if (!PairRows(rows == "none" ? string.Empty : rows, strings.Count, out List<(string Names, string Size)> pairs, out string trailing))
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        for (int i = 0; i < strings.Count; i++)
        {
            sb.Append(i == 0 ? string.Empty : " ");
            if (pairs[i].Names.Length > 0)
            {
                sb.Append(pairs[i].Names).Append(' ');
            }

            sb.Append(strings[i]);
            if (pairs[i].Size != "auto")
            {
                sb.Append(' ').Append(pairs[i].Size);
            }
        }

        if (trailing.Length > 0)
        {
            sb.Append(' ').Append(trailing);
        }

        return columns == "none" ? sb.ToString() : sb + " / " + columns;
    }

    private string SerializeGrid()
    {
        string autoRows = ReadLonghand(PropertyIds.GridAutoRows, "auto");
        string autoColumns = ReadLonghand(PropertyIds.GridAutoColumns, "auto");
        string flow = ReadLonghand(PropertyIds.GridAutoFlow, "row");
        bool dense = flow.Contains("dense", StringComparison.Ordinal);
        bool column = flow.StartsWith("column", StringComparison.Ordinal);
        if (autoRows == "auto" && autoColumns == "auto" && !column && !dense)
        {
            return SerializeGridTemplate();
        }

        string rows = ReadLonghand(PropertyIds.GridTemplateRows, "none");
        string columns = ReadLonghand(PropertyIds.GridTemplateColumns, "none");
        if (ReadLonghand(PropertyIds.GridTemplateAreas, "none") != "none")
        {
            return string.Empty;
        }

        string flowText = "auto-flow" + (dense ? " dense" : string.Empty);
        if (column && columns == "none" && autoRows == "auto")
        {
            return rows + " / " + flowText + (autoColumns == "auto" ? string.Empty : " " + autoColumns);
        }

        if (!column && rows == "none" && autoColumns == "auto")
        {
            return flowText + (autoRows == "auto" ? string.Empty : " " + autoRows) + " / " + columns;
        }

        return string.Empty;
    }
}
