using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

// text-box (CSS Inline 3), grid-template and grid (CSS Grid 2 section 7.4 and 7.8), mask (CSS Masking 1 section 6.4) and offset (CSS Motion Path 1
// section 2.7). Each part of a value is cut at component boundaries and checked against the longhand's own value definition (ValueGrammar), so a
// shorthand accepts exactly what its longhands accept.
public static partial class Shorthands
{
    private static ValueGrammar.Outcome Check(string syntax, TokenRange r) => ValueGrammar.Validate(syntax, r, 1);

    private static bool Fits(string syntax, TokenRange r) => !r.IsEmpty && Check(syntax, r) != ValueGrammar.Outcome.NoMatch;

    private static string Squash(TokenRange r) => string.Join(' ', ComponentTexts(r));

    private static List<string> ComponentTexts(TokenRange r)
    {
        var list = new List<string>();
        foreach ((int from, int to) in Components(r))
        {
            list.Add(r.Sub(from, to).RawText());
        }

        return list;
    }

    // --- text-box --------------------------------------------------------------------------------------------------------------

    private static readonly FrozenSet<string> TextBoxTrims = ValueKinds.Set("none", "trim-start", "trim-end", "trim-both");

    // normal | [ <'text-box-trim'> || <'text-box-edge'> ]. `normal` is `none auto`; an edge without a trim is `trim-both` (CSS Inline 3 section 5.3).
    // A text-edge whose second keyword is `text` is written with the first only, as the longhand's shortest form.
    private static bool TextBox(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<(int From, int To)> c = Components(r);
        if (c.Count == 1 && r.IsIdent(c[0].From, "normal"))
        {
            slots["text-box-trim"] = new Slot { Text = "none" };
            slots["text-box-edge"] = new Slot { Text = "auto" };
            return true;
        }

        string? trim = null, edge = null;
        int k = 0;
        while (k < c.Count)
        {
            if (trim is null && r.Kind(c[k].From) == CssTokenKind.Ident && ValueKinds.In(TextBoxTrims, r.Name(c[k].From, out _)))
            {
                trim = r.IdentString(c[k].From).AsciiLower();
                k++;
                continue;
            }

            if (edge is not null)
            {
                return false;
            }

            if (r.IsIdent(c[k].From, "auto"))
            {
                edge = "auto";
                k++;
                continue;
            }

            if (k + 1 < c.Count && Check("<text-edge>", r.Sub(c[k].From, c[k + 1].To)) == ValueGrammar.Outcome.Match)
            {
                string second = r.IdentString(c[k + 1].From).AsciiLower();
                edge = r.IdentString(c[k].From).AsciiLower() + (second == "text" ? string.Empty : " " + second);
                k += 2;
                continue;
            }

            if (Check("<text-edge>", r.Sub(c[k].From, c[k].To)) != ValueGrammar.Outcome.Match)
            {
                return false;
            }

            edge = r.IdentString(c[k].From).AsciiLower();
            k++;
        }

        if (trim is null && edge is null)
        {
            return false;
        }

        slots["text-box-trim"] = new Slot { Text = trim ?? "trim-both" };
        slots["text-box-edge"] = new Slot { Text = edge ?? "auto" };
        return true;
    }

    // --- grid-template and grid ----------------------------------------------------------------------------------------------------

    // Tracks written back as the longhand holds them: an empty <line-names> is dropped and adjacent ones merge into one (they name one line);
    // a subgrid list keeps its names as written, since there every block is a line of its own.
    private static string CanonTracks(TokenRange r)
    {
        List<(int From, int To)> c = Components(r);
        if (c.Count == 1 && r.IsIdent(c[0].From, "none"))
        {
            return "none";
        }

        if (c.Count > 0 && (r.IsIdent(c[0].From, "subgrid")))
        {
            return Squash(r);
        }

        var sb = new StringBuilder();
        var names = new List<string>();
        foreach ((int from, int to) in c)
        {
            if (r.Kind(from) == CssTokenKind.LeftBracket)
            {
                AddNames(r, from, names);
            }
            else
            {
                FlushNames(sb, names);
                sb.Append(sb.Length == 0 ? string.Empty : " ").Append(r.Sub(from, to).RawText());
            }
        }

        FlushNames(sb, names);
        return sb.ToString();
    }

    private static void AddNames(TokenRange r, int open, List<string> names)
    {
        int close = r.Close(open);
        for (int j = open + 1; j < close; j++)
        {
            if (r.Kind(j) == CssTokenKind.Ident)
            {
                names.Add(r.IdentString(j));
            }
        }
    }

    private static void FlushNames(StringBuilder sb, List<string> names)
    {
        if (names.Count == 0)
        {
            return;
        }

        sb.Append(sb.Length == 0 ? string.Empty : " ").Append('[').AppendJoin(' ', names).Append(']');
        names.Clear();
    }

    // CSS Grid 2 section 7.3: every string has the same number of cell tokens (names or runs of dots), and the cells of one name form a rectangle.
    private static bool ValidAreas(List<string[]> rows)
    {
        int width = rows[0].Length;
        var extent = new Dictionary<string, (int Top, int Left, int Bottom, int Right, int Count)>(StringComparer.Ordinal);
        for (int y = 0; y < rows.Count; y++)
        {
            if (rows[y].Length != width)
            {
                return false;
            }

            for (int x = 0; x < width; x++)
            {
                string cell = rows[y][x];
                if (cell.AsSpan().ContainsAnyExcept('.'))
                {
                    extent[cell] = extent.TryGetValue(cell, out var e) ? (e.Top, Math.Min(e.Left, x), y, Math.Max(e.Right, x), e.Count + 1) : (y, x, y, x, 1);
                }
            }
        }

        foreach ((int top, int left, int bottom, int right, int count) in extent.Values)
        {
            if ((bottom - top + 1) * (right - left + 1) != count)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsCellToken(string cell)
    {
        if (cell.Length == 0)
        {
            return false;
        }

        if (cell.AsSpan().IndexOfAnyExcept('.') < 0)
        {
            return true;
        }

        for (int i = 0; i < cell.Length; i++)
        {
            char ch = cell[i];
            bool ok = char.IsAsciiLetter(ch) || ch == '_' || ch > '\u007F' || (i > 0 && (char.IsAsciiDigit(ch) || ch == '-')) || (i == 0 && ch == '-' && cell.Length > 1 && !char.IsAsciiDigit(cell[1]));
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    // none | <grid-tracks> / <grid-tracks> | [ <line-names>? <string> <track-size>? <line-names>? ]+ [ / <explicit-track-list> ]?
    private static bool GridTemplate(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<(int From, int To)> c = Components(r);
        if (c.Count == 0)
        {
            return false;
        }

        bool hasString = c.Exists(x => r.Kind(x.From) == CssTokenKind.QuotedString);
        if (!hasString)
        {
            if (c.Count == 1 && r.IsIdent(c[0].From, "none"))
            {
                slots["grid-template-rows"] = new Slot { Text = "none" };
                slots["grid-template-columns"] = new Slot { Text = "none" };
                slots["grid-template-areas"] = new Slot { Text = "none" };
                return true;
            }

            List<TokenRange> sides = SplitSlashes(r);
            if (sides.Count != 2 || !Fits("<grid-tracks>", sides[0]) || !Fits("<grid-tracks>", sides[1]))
            {
                return false;
            }

            slots["grid-template-rows"] = new Slot { Text = CanonTracks(sides[0]) };
            slots["grid-template-columns"] = new Slot { Text = CanonTracks(sides[1]) };
            slots["grid-template-areas"] = new Slot { Text = "none" };
            return true;
        }

        List<TokenRange> parts = SplitSlashes(r);
        if (parts.Count > 2)
        {
            return false;
        }

        TokenRange left = parts[0];
        List<(int From, int To)> lc = Components(left);
        var rows = new StringBuilder();
        var names = new List<string>();
        var areaRows = new List<string[]>();
        int idx = 0;
        while (idx < lc.Count)
        {
            // Between two rows the trailing names of one and the leading names of the next are at most one block each; before the first row, one.
            int blocks = 0;
            while (idx < lc.Count && left.Kind(lc[idx].From) == CssTokenKind.LeftBracket)
            {
                if (!Fits("<line-names>", left.Sub(lc[idx].From, lc[idx].To)))
                {
                    return false;
                }

                AddNames(left, lc[idx].From, names);
                blocks++;
                idx++;
            }

            if (idx >= lc.Count)
            {
                if (blocks > 1 || areaRows.Count == 0)
                {
                    return false;
                }

                break;
            }

            if (blocks > (areaRows.Count == 0 ? 1 : 2) || left.Kind(lc[idx].From) != CssTokenKind.QuotedString)
            {
                return false;
            }

            string[] cells = left.StringValue(lc[idx].From).Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries);
            if (cells.Length == 0 || Array.Exists(cells, x => !IsCellToken(x)))
            {
                return false;
            }

            areaRows.Add(cells);
            idx++;
            string size = "auto";
            if (idx < lc.Count && left.Kind(lc[idx].From) is not (CssTokenKind.LeftBracket or CssTokenKind.QuotedString))
            {
                TokenRange t = left.Sub(lc[idx].From, lc[idx].To);
                if (!Fits("<track-size>", t))
                {
                    return false;
                }

                size = t.RawText();
                idx++;
            }

            FlushNames(rows, names);
            rows.Append(rows.Length == 0 ? string.Empty : " ").Append(size);
        }

        FlushNames(rows, names);
        if (areaRows.Count == 0 || !ValidAreas(areaRows))
        {
            return false;
        }

        string columns = "none";
        if (parts.Count == 2)
        {
            if (!Fits("<explicit-track-list>", parts[1]))
            {
                return false;
            }

            columns = CanonTracks(parts[1]);
        }

        var areas = new StringBuilder();
        foreach (string[] row in areaRows)
        {
            areas.Append(areas.Length == 0 ? string.Empty : " ").Append('"').AppendJoin(' ', row).Append('"');
        }

        slots["grid-template-rows"] = new Slot { Text = rows.ToString() };
        slots["grid-template-columns"] = new Slot { Text = columns };
        slots["grid-template-areas"] = new Slot { Text = areas.ToString() };
        return true;
    }

    // [ auto-flow && dense? ] at the start of a part; returns the index after it, or -1 when the part does not start with auto-flow.
    private static int AutoFlowPrefix(TokenRange r, out bool dense)
    {
        dense = false;
        bool auto = false;
        int i = r.SkipWs(r.From);
        while (i < r.To)
        {
            if (!auto && r.IsIdent(i, "auto-flow"))
            {
                auto = true;
            }
            else if (!dense && r.IsIdent(i, "dense"))
            {
                dense = true;
            }
            else
            {
                break;
            }

            i = r.SkipWs(i + 1);
        }

        return auto ? i : -1;
    }

    // <grid-template> | <'grid-template-rows'> / [ auto-flow && dense? ] <'grid-auto-columns'>? | [ auto-flow && dense? ] <'grid-auto-rows'>? / <'grid-template-columns'>.
    // The auto-flow forms leave the template areas `none` and the other axis's tracks `none`; the template form leaves the implicit tracks and
    // auto-flow at their initial values (CSS Grid 2 section 7.8).
    private static bool Grid(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<(int From, int To)> c = Components(r);
        bool hasString = c.Exists(x => r.Kind(x.From) == CssTokenKind.QuotedString);
        List<TokenRange> sides = hasString ? [] : SplitSlashes(r);
        if (hasString || sides.Count != 2)
        {
            return GridTemplate(r, slots);
        }

        int rightFlow = AutoFlowPrefix(sides[1], out bool rightDense);
        int leftFlow = AutoFlowPrefix(sides[0], out bool leftDense);
        if (rightFlow < 0 && leftFlow < 0)
        {
            return GridTemplate(r, slots);
        }

        if (rightFlow >= 0 && leftFlow >= 0)
        {
            return false;
        }

        bool columnsFlow = rightFlow >= 0;
        TokenRange tracks = columnsFlow ? sides[0] : sides[1];
        TokenRange auto = columnsFlow ? sides[1] : sides[0];
        int after = columnsFlow ? rightFlow : leftFlow;
        bool dense = columnsFlow ? rightDense : leftDense;
        TokenRange sizes = auto.Sub(after, auto.To).Trim();
        if (!Fits("<grid-tracks>", tracks) || (!sizes.IsEmpty && !Fits("<track-size>+", sizes)))
        {
            return false;
        }

        slots["grid-template-areas"] = new Slot { Text = "none" };
        slots[columnsFlow ? "grid-template-rows" : "grid-template-columns"] = new Slot { Text = CanonTracks(tracks) };
        slots[columnsFlow ? "grid-template-columns" : "grid-template-rows"] = new Slot { Text = "none" };
        if (!sizes.IsEmpty)
        {
            slots[columnsFlow ? "grid-auto-columns" : "grid-auto-rows"] = new Slot { Text = Squash(sizes) };
        }

        // grid-auto-flow serializes `row dense` as `dense` (CSS Grid 2 section 7.7).
        slots["grid-auto-flow"] = new Slot { Text = columnsFlow ? (dense ? "column dense" : "column") : (dense ? "dense" : "row") };
        return true;
    }

    // --- mask ---------------------------------------------------------------------------------------------------------------------------

    private static readonly FrozenSet<string> MaskBoxes = ValueKinds.Set("content-box", "padding-box", "border-box", "fill-box", "stroke-box", "view-box");
    private static readonly FrozenSet<string> MaskOperators = ValueKinds.Set("add", "subtract", "intersect", "exclude");
    private static readonly FrozenSet<string> MaskModes = ValueKinds.Set("alpha", "luminance", "match-source");

    // CSS Fragmentation 3 section 3.4: page-break-before, -after and -inside are legacy shorthands of the break-* property of the same name, and
    // their `always` is `page`.
    private static bool PageBreak(TokenRange r, PropertyInfo info, Dictionary<string, Slot> slots)
    {
        if (r.Kind(r.From) != CssTokenKind.Ident || r.Next(r.From) != r.To)
        {
            return false;
        }

        bool inside = info.Name.EndsWith("inside", StringComparison.Ordinal);
        string word = r.IdentString(r.From).AsciiLower();
        string? standard = word switch
        {
            "auto" or "avoid" => word,
            "left" or "right" when !inside => word,
            "always" when !inside => "page",
            _ => null,
        };
        if (standard is null)
        {
            return false;
        }

        slots[info.Longhands[0]] = new Slot { Text = standard };
        return true;
    }

    // <mask-layer># where a layer is <mask-reference> || <position> [ / <bg-size> ]? || <repeat-style> || <geometry-box> || [ <geometry-box> | no-clip ] ||
    // <compositing-operator> || <masking-mode>. Every longhand gets one value per layer, so the lists have equal length (Masking 1 section 6.4).
    // One box sets both origin and clip, except that `no-clip` alone leaves the origin at border-box; two boxes are origin then clip.
    private static bool Mask(TokenRange r, Dictionary<string, Slot> slots, bool legacy)
    {
        string[] names = ["mask-image", "mask-position", "mask-size", "mask-repeat", "mask-origin", "mask-clip", "mask-composite", "mask-mode"];
        string[] defaults = ["none", "0% 0%", "auto", "repeat", "border-box", "border-box", "add", "match-source"];
        List<TokenRange> layers = SplitCommas(r);
        var cells = new string?[names.Length][];
        for (int k = 0; k < names.Length; k++)
        {
            cells[k] = new string?[layers.Count];
        }

        for (int li = 0; li < layers.Count; li++)
        {
            TokenRange lr = layers[li];
            if (lr.IsEmpty)
            {
                return false;
            }

            string? image = null, pos = null, size = null, rep = null, composite = null, mode = null, box1 = null, box2 = null;
            bool textClip = false;
            int i = lr.SkipWs(lr.From);
            while (i < lr.To)
            {
                int next = lr.Next(i);
                string text = lr.Sub(i, next).RawText();

                // Under -webkit-mask only: `text` clips to the glyphs, and content, padding and border name their boxes.
                string? oldBox = null;
                if (legacy && lr.Kind(i) == CssTokenKind.Ident)
                {
                    if (!textClip && lr.IsIdent(i, "text"))
                    {
                        textClip = true;
                        i = lr.SkipWs(next);
                        continue;
                    }

                    oldBox = lr.IsIdent(i, "content") ? "content-box" : lr.IsIdent(i, "padding") ? "padding-box" : lr.IsIdent(i, "border") ? "border-box" : null;
                }

                if (image is null && ValueKinds.Image(lr, i) is > 0)
                {
                    image = text;
                }
                else if (rep is null && lr.Kind(i) == CssTokenKind.Ident && (lr.IsIdent(i, "repeat-x") || lr.IsIdent(i, "repeat-y") || ValueKinds.In(RepeatWords, lr.Name(i, out _))))
                {
                    rep = text.AsciiLower();
                    int j = lr.SkipWs(next);
                    if (!lr.IsIdent(i, "repeat-x") && !lr.IsIdent(i, "repeat-y") && j < lr.To && lr.Kind(j) == CssTokenKind.Ident && ValueKinds.In(RepeatWords, lr.Name(j, out _)))
                    {
                        rep += " " + lr.IdentString(j).AsciiLower();
                        next = j + 1;
                    }
                }
                else if (box2 is null && lr.Kind(i) == CssTokenKind.Ident && (oldBox is not null || ValueKinds.In(MaskBoxes, lr.Name(i, out _)) || lr.IsIdent(i, "no-clip")))
                {
                    text = oldBox ?? text;
                    if (box1 is null)
                    {
                        box1 = text.AsciiLower();
                    }
                    else if (box1 == "no-clip")
                    {
                        return false; // no-clip is only the clip, so it cannot be the origin
                    }
                    else
                    {
                        box2 = text.AsciiLower();
                    }
                }
                else if (composite is null && lr.Kind(i) == CssTokenKind.Ident && ValueKinds.In(MaskOperators, lr.Name(i, out _)))
                {
                    composite = text.AsciiLower();
                }
                else if (mode is null && lr.Kind(i) == CssTokenKind.Ident && ValueKinds.In(MaskModes, lr.Name(i, out _)))
                {
                    mode = text.AsciiLower();
                }
                else if (pos is null && PositionAt(lr, i))
                {
                    var comps = new List<(int From, int To)>();
                    int j = i;
                    while (j < lr.To && comps.Count < 4 && PositionAt(lr, j))
                    {
                        int e = lr.Next(j);
                        comps.Add((j, e));
                        j = lr.SkipWs(e);
                    }

                    while (comps.Count > 0 && !PositionPair(lr, comps, out _, out _))
                    {
                        comps.RemoveAt(comps.Count - 1);
                    }

                    if (comps.Count == 0)
                    {
                        return false;
                    }

                    pos = lr.Sub(comps[0].From, comps[^1].To).RawText();
                    next = comps[^1].To;
                    int s = lr.SkipWs(next);
                    if (ValueKinds.IsSlash(lr, s))
                    {
                        s = lr.SkipWs(s + 1);
                        int se = SizeAt(lr, s);
                        if (se < 0)
                        {
                            return false;
                        }

                        size = lr.Sub(s, se).RawText();
                        next = se;
                    }
                }
                else
                {
                    return false;
                }

                i = lr.SkipWs(next);
            }

            // With `text` as the clip, a box can only be the origin.
            if (textClip && box2 is not null)
            {
                return false;
            }

            // box1 is the origin unless it is no-clip; a lone box also clips.
            string? origin = box1 is null or "no-clip" ? null : box1;
            string? clip = textClip ? "text" : box2 ?? box1;
            cells[0][li] = image;
            cells[1][li] = pos;
            cells[2][li] = size;
            cells[3][li] = rep;
            cells[4][li] = origin;
            cells[5][li] = clip;
            cells[6][li] = composite;
            cells[7][li] = mode;
        }

        for (int k = 0; k < names.Length; k++)
        {
            var sb = new StringBuilder();
            for (int li = 0; li < layers.Count; li++)
            {
                sb.Append(li == 0 ? string.Empty : ", ").Append(cells[k][li] ?? defaults[k]);
            }

            slots[names[k]] = new Slot { Text = sb.ToString() };
        }

        return true;
    }

    // --- offset ------------------------------------------------------------------------------------------------------------------------

    // [ <'offset-position'>? [ <'offset-path'> [ <'offset-distance'> || <'offset-rotate'> ]? ]! ]! [ / <'offset-anchor'> ]? (Motion Path 1 section 2.7).
    // The position comes first and is cut greedily; the path is one or two components (a shape and a box in either order); then a distance and
    // a rotation in either order. A position is written as the longhand holds it, horizontal edge first (`top right` is `right top`). An omitted
    // distance is `0px`, as the longhand's computed value is written.
    private static bool Offset(TokenRange r, Dictionary<string, Slot> slots)
    {
        List<TokenRange> halves = SplitSlashes(r);
        if (halves.Count > 2)
        {
            return false;
        }

        string? anchor = null;
        if (halves.Count == 2)
        {
            if (!OffsetPosition(halves[1], allowNormal: false, out anchor, out int used) || used != halves[1].To)
            {
                return false;
            }
        }

        TokenRange left = halves[0];
        int i = left.SkipWs(left.From);
        string? position = null, path = null, distance = null, rotate = null;
        if (i < left.To && OffsetPosition(left, i, allowNormal: true, out position, out int afterPos))
        {
            i = left.SkipWs(afterPos);
        }

        if (i < left.To)
        {
            int e1 = left.Next(i);
            int e2 = e1 < left.To ? left.SkipWs(e1) : e1;
            int e2end = e2 < left.To ? left.Next(e2) : e2;
            string shape;
            if (e2end > e2 && Check("<offset-path-value>", left.Sub(i, e2end)) == ValueGrammar.Outcome.Match && !left.IsIdent(i, "none"))
            {
                shape = left.Sub(i, e2end).RawText();
                i = left.SkipWs(e2end);
            }
            else if (Check("<offset-path-value>", left.Sub(i, e1)) == ValueGrammar.Outcome.Match)
            {
                shape = left.Sub(i, e1).RawText();
                i = left.SkipWs(e1);
            }
            else
            {
                return false;
            }

            path = shape;
            for (int round = 0; round < 2 && i < left.To; round++)
            {
                int n1 = left.Next(i);
                if (distance is null && Fits("<length-percentage>", left.Sub(i, n1)))
                {
                    distance = left.Sub(i, n1).RawText();
                    i = left.SkipWs(n1);
                    continue;
                }

                if (rotate is null)
                {
                    int n2 = n1 < left.To ? left.Next(left.SkipWs(n1)) : n1;
                    if (n2 > n1 && Check("<offset-rotate-value>", left.Sub(i, n2)) == ValueGrammar.Outcome.Match)
                    {
                        rotate = left.Sub(i, n2).RawText();
                        i = left.SkipWs(n2);
                        continue;
                    }

                    if (Check("<offset-rotate-value>", left.Sub(i, n1)) == ValueGrammar.Outcome.Match)
                    {
                        rotate = left.Sub(i, n1).RawText();
                        i = left.SkipWs(n1);
                        continue;
                    }
                }

                return false;
            }
        }

        if (i < left.To || (position is null && path is null))
        {
            return false;
        }

        slots["offset-position"] = new Slot { Text = position ?? "normal" };
        slots["offset-path"] = new Slot { Text = path ?? "none" };
        slots["offset-distance"] = new Slot { Text = distance ?? "0px" };
        slots["offset-rotate"] = new Slot { Text = rotate ?? "auto" };
        slots["offset-anchor"] = new Slot { Text = anchor ?? "auto" };
        return true;
    }

    private static bool OffsetPosition(TokenRange r, bool allowNormal, out string? text, out int used) => OffsetPosition(r, r.SkipWs(r.From), allowNormal, out text, out used);

    // `normal` and `auto` stand alone; otherwise one to four position components, the longest run that forms a <position>.
    private static bool OffsetPosition(TokenRange r, int start, bool allowNormal, out string? text, out int used)
    {
        text = null;
        used = start;
        if (start >= r.To)
        {
            return false;
        }

        if (r.IsIdent(start, "auto") || (allowNormal && r.IsIdent(start, "normal")))
        {
            text = r.IdentString(start).AsciiLower();
            used = start + 1;
            return true;
        }

        var comps = new List<(int From, int To)>();
        int j = start;
        while (j < r.To && comps.Count < 4 && PositionAt(r, j))
        {
            int e = r.Next(j);
            comps.Add((j, e));
            j = r.SkipWs(e);
        }

        while (comps.Count > 0)
        {
            if (PositionPair(r, comps, out string x, out string y))
            {
                text = x + " " + y;
                used = comps[^1].To;
                return true;
            }

            comps.RemoveAt(comps.Count - 1);
        }

        return false;
    }
}
