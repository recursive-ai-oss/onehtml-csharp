using System;
using System.Collections.Generic;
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
            case "columns":
            {
                string w = ReadLonghand("column-width", "auto");
                string c = ReadLonghand("column-count", "auto");
                string h = ReadLonghand("column-height", "auto");
                string left = w == "auto" && c == "auto" ? "auto" : (w == "auto" ? string.Empty : w) + (w != "auto" && c != "auto" ? " " : string.Empty) + (c == "auto" ? string.Empty : c);
                return h == "auto" ? left : left + " / " + h;
            }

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
    private static bool IsLoneIdent(string line) => line.Length > 0 && line != "auto" && line.IndexOf(' ', StringComparison.Ordinal) < 0 && !char.IsAsciiDigit(line[0]) && line[0] != '-' && line[0] != '+' && line != "span" && !line.StartsWith("calc(", StringComparison.Ordinal);

    private string GridPair(string startName, string endName)
    {
        string start = ReadLonghand(startName, "auto");
        string end = ReadLonghand(endName, "auto");
        bool omit = IsLoneIdent(start) ? end == start : end == "auto";
        return omit ? start : start + " / " + end;
    }

    private string GridArea()
    {
        string rs = ReadLonghand("grid-row-start", "auto");
        string cs = ReadLonghand("grid-column-start", "auto");
        string re = ReadLonghand("grid-row-end", "auto");
        string ce = ReadLonghand("grid-column-end", "auto");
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
}
