using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using RecursiveAI.OneHtml.Accessibility.Rendered;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Differential;

/// <summary>
/// <c>components</c>: compares our computed styles with Chrome's for every element of the flat tree of a page whose scripts built its
/// shadow trees (see <c>tools/components</c>). The capture's DOM is Chrome's serialization with declarative shadow roots; Chrome's
/// <c>CSS.getComputedStyleForNode</c> values come from <c>styles.json.gz</c>. Chrome's backend node ids are paired with our nodes
/// through the DOMSnapshot adapter, exactly as the <c>ax</c> command does. The accessibility comparison for the same captures is the
/// <c>ax</c> command's.
/// </summary>
internal static class ComponentsCommand
{
    /// <summary>
    /// Properties whose computed value in Chrome is the used value (it needs layout): the comparison reports them apart, because our
    /// side has no layout. Everything else is compared as a string.
    /// </summary>
    private static readonly HashSet<string> s_layoutResolved = new(StringComparer.Ordinal)
    {
        "width", "height", "inline-size", "block-size", "top", "right", "bottom", "left", "inset-block-start", "inset-block-end",
        "inset-inline-start", "inset-inline-end", "margin-top", "margin-right", "margin-bottom", "margin-left", "margin-block-start",
        "margin-block-end", "margin-inline-start", "margin-inline-end", "padding-top", "padding-right", "padding-bottom", "padding-left",
        "padding-block-start", "padding-block-end", "padding-inline-start", "padding-inline-end", "perspective-origin", "transform-origin",
        "grid-template-columns", "grid-template-rows", "x", "y", "cx", "cy", "r", "rx", "ry", "translate", "rotate", "scale", "transform",
        "min-width", "min-height", "max-width", "max-height", "min-inline-size", "min-block-size", "max-inline-size", "max-block-size",
        "-webkit-box-flex", "border-spacing", "-webkit-border-horizontal-spacing", "-webkit-border-vertical-spacing", "scroll-padding-block-start",
    };

    private sealed class Tally
    {
        public int Compared;
        public int Mismatched;
        /// <summary>Mismatches left after the value-form normalization (see <see cref="Normalize"/>).</summary>
        public int Residual;
        public readonly List<string> Examples = [];
    }

    /// <summary>One value that still differs after normalization.</summary>
    private sealed record Residual(string Property, string Ours, string Chrome, string Where, bool Layout);

    private sealed class PageResult
    {
        public readonly List<Residual> Residuals = [];
        public string Name = string.Empty;
        public string Status = "ok";
        public string Detail = string.Empty;
        public int Elements;
        public int Unmapped;
        /// <summary>With the negative control, the Chrome values replaced and how many of them the comparison reported.</summary>
        public int Perturbed;
        public int PerturbedReported;
        public readonly List<string> UnmappedTags = [];
        public int ElementsWithMismatch;
        public readonly Dictionary<string, Tally> Props = new(StringComparer.Ordinal);
        public readonly Dictionary<string, Tally> Other = new(StringComparer.Ordinal);
        public readonly Dictionary<string, Tally> Custom = new(StringComparer.Ordinal);
    }

    public static int Run(Options o)
    {
        List<AxCommand.CaptureRef> captures = AxCommand.FindCaptures(o.Corpus);
        if (o.Pages is { } pages)
        {
            captures.RemoveAll(c => !pages.Any(p => c.Sha.StartsWith(p, StringComparison.Ordinal)));
        }

        var results = new List<PageResult>();
        foreach (AxCommand.CaptureRef cap in captures)
        {
            var r = new PageResult { Name = cap.Sha };
            (PageResult? _, string? failure) = Guard.Run(ct => { Compare(cap, r, o.NegativeControl, ct); return r; }, Math.Max(o.TimeoutSeconds, 120));
            if (failure is not null)
            {
                r.Status = "error";
                r.Detail = failure;
            }

            results.Add(r);
            Console.WriteLine($"components: {r.Name} {r.Status} {r.Detail} ({r.Elements} elements, {r.Unmapped} unmapped)");
        }

        Directory.CreateDirectory(o.Out);
        Write(o, results);
        if (o.NegativeControl)
        {
            int perturbed = results.Sum(x => x.Perturbed);
            int reported = results.Sum(x => x.PerturbedReported);
            Console.WriteLine($"components negative control: {reported} of {perturbed} perturbed Chrome values reported");
            return perturbed > 0 && reported == perturbed ? 0 : 1;
        }

        return 0;
    }

    private static void Compare(AxCommand.CaptureRef cap, PageResult r, bool negativeControl, CancellationToken ct)
    {
        byte[]? meta = AxCommand.ReadFile(cap.Dir, "meta");
        byte[]? snapJson = AxCommand.ReadFile(cap.Dir, "snapshot");
        byte[]? domJson = AxCommand.ReadFile(cap.Dir, "dom");
        byte[]? stylesJson = AxCommand.ReadFile(cap.Dir, "styles");
        if (meta is null || snapJson is null || domJson is null || stylesJson is null)
        {
            r.Status = "skipped";
            r.Detail = "capture incomplete";
            return;
        }

        double width = 1280;
        double height = 800;
        string baseUrl = string.Empty;
        using (JsonDocument m = JsonDocument.Parse(meta))
        {
            if (m.RootElement.TryGetProperty("viewport", out JsonElement vp))
            {
                width = vp.GetProperty("width").GetDouble();
                height = vp.GetProperty("height").GetDouble();
            }

            baseUrl = m.RootElement.TryGetProperty("final_url", out JsonElement fu) && fu.ValueKind == JsonValueKind.String ? fu.GetString()! : string.Empty;
        }

        using JsonDocument domDoc = JsonDocument.Parse(domJson);
        string outer = domDoc.RootElement.GetProperty("outerHTML").GetString() ?? string.Empty;
        string doctype = domDoc.RootElement.TryGetProperty("doctype", out JsonElement dt) && dt.ValueKind == JsonValueKind.String ? dt.GetString()! : string.Empty;
        Document doc = Document.Parse(doctype + outer, cancellationToken: ct);
        var context = StyleContext.Default.WithMedia(MediaFeatures.Default with { Width = width, Height = height, DevicePixelRatio = 1 });
        DocumentStyles styles = DocumentStyles.Create(doc, context, new StyleSourceOptions { BaseUrl = baseUrl }, ct);

        DomSnapshotMapResult map = DomSnapshotAdapter.Map(DomSnapshot.Parse(snapJson), doc, new DomSnapshotMapOptions { ViewportWidth = width, ViewportHeight = height, Context = context }, ct);
        if (!map.Succeeded)
        {
            r.Status = "refused";
            r.Detail = map.Refusal is { } rf ? rf.Reason + ": " + rf.Message : "refused";
            return;
        }

        RenderedFacts facts = map.Facts!;
        var backendToDom = new Dictionary<long, int>();
        for (int i = 0; i < doc.NodeCount; i++)
        {
            if (facts.TryGet(doc.GetNode(i), out NodeFacts nf) && nf.BackendNodeId >= 0)
            {
                backendToDom[nf.BackendNodeId] = i;
            }
        }

        // The properties the capture tool asks DOMSnapshot for are the ones the rest of the differentials use.
        var listed = new HashSet<string>(StringComparer.Ordinal);
        using (JsonDocument sj = JsonDocument.Parse(snapJson))
        {
            foreach (JsonElement p in sj.RootElement.GetProperty("format").GetProperty("parameters").GetProperty("computedStyles").EnumerateArray())
            {
                listed.Add(p.GetString()!);
            }
        }

        using JsonDocument sd = JsonDocument.Parse(stylesJson);
        JsonElement names = sd.RootElement.GetProperty("names");
        var propNames = new string[names.GetArrayLength()];
        for (int i = 0; i < propNames.Length; i++)
        {
            propNames[i] = names[i].GetString()!;
        }

        int perturbCounter = 0;
        foreach (JsonElement row in sd.RootElement.GetProperty("nodes").EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            r.Elements++;
            long backend = row[0].GetInt64();
            string tag = row[1].GetString()!;
            if (!backendToDom.TryGetValue(backend, out int di) || doc.GetNode(di) is not { IsElement: true } node || !string.Equals(node.LocalName, tag, StringComparison.Ordinal))
            {
                r.Unmapped++;
                r.UnmappedTags.Add(tag);
                continue;
            }

            ComputedStyle cs = styles.GetStyle(node);
            bool any = false;
            JsonElement values = row[2];
            for (int i = 0; i < propNames.Length; i++)
            {
                JsonElement v = values[i];
                if (v.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                string name = propNames[i];
                string chrome = v.GetString()!;
                bool perturbed = negativeControl && listed.Contains(name) && !s_layoutResolved.Contains(name) && ++perturbCounter % 50 == 0;
                if (perturbed)
                {
                    // A control character no normalization maps away, so the value must come out as a difference.
                    chrome += "\u0002control";
                    r.Perturbed++;
                }

                string ours = cs.GetComputedValue(name);
                bool same = string.Equals(ours, chrome, StringComparison.Ordinal);
                bool residual = !same && !string.Equals(Normalize(name, ours, cs, node, styles), Normalize(name, chrome, null, node, styles), StringComparison.Ordinal);
                any |= residual && listed.Contains(name) && !s_layoutResolved.Contains(name);
                if (perturbed && residual)
                {
                    r.PerturbedReported++;
                }

                Add(listed.Contains(name) ? r.Props : r.Other, name, same, residual, () => $"{r.Name}:{Describe(node)} ours='{Cut(ours)}' chrome='{Cut(chrome)}'");
                if (residual && listed.Contains(name))
                {
                    r.Residuals.Add(new Residual(name, Normalize(name, ours, cs, node, styles), Normalize(name, chrome, null, node, styles), Describe(node), s_layoutResolved.Contains(name)));
                }
            }

            foreach (JsonProperty cp in row[3].EnumerateObject())
            {
                string chrome = (cp.Value.GetString() ?? string.Empty).Trim();
                string ours = cs.TryGetCustomProperty(cp.Name, out string cv) ? cv.Trim() : "<missing>";
                bool same = string.Equals(ours, chrome, StringComparison.Ordinal);
                any |= !same;
                Add(r.Custom, cp.Name, same, true, () => $"{r.Name}:{Describe(node)} ours='{Cut(ours)}' chrome='{Cut(chrome)}'");
            }

            if (any)
            {
                r.ElementsWithMismatch++;
            }
        }
    }

    private static void Add(Dictionary<string, Tally> d, string name, bool same, bool residual, Func<string> example)
    {
        if (!d.TryGetValue(name, out Tally? t))
        {
            d[name] = t = new Tally();
        }

        t.Compared++;
        if (!same)
        {
            t.Mismatched++;
            if (!residual)
            {
                return;
            }

            t.Residual++;
            if (t.Examples.Count < 3)
            {
                t.Examples.Add(example());
            }
        }
    }


    private static readonly System.Text.RegularExpressions.Regex s_zero = new(@"(?<![\w.%#-])0(?![\w.%-])", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex s_space = new(@"\s+", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex s_color = new(@"(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\((?:[^()]|\([^()]*\))*\)|#[0-9a-fA-F]{3,8}(?![\w-])", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex s_bracketSpace = new(@"(?<=\()\s+|\s+(?=\))|\s*(,)\s*(?=\S)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex s_calcNumber = new(@"calc\(\s*(-?[0-9]*\.?[0-9]+)\s*\)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly HashSet<string> s_lengthProperties = new(StringComparer.Ordinal)
    {
        "text-indent", "-webkit-text-stroke-width", "outline-offset", "outline-width", "letter-spacing", "word-spacing", "border-top-width", "border-right-width",
        "border-bottom-width", "border-left-width", "margin-top", "margin-right", "margin-bottom", "margin-left", "padding-top", "padding-right", "padding-bottom",
        "padding-left", "min-width", "min-height", "max-width", "max-height", "top", "right", "bottom", "left", "box-shadow", "text-shadow", "clip-path",
        "border-spacing", "scroll-margin-top", "scroll-padding-top", "column-gap", "row-gap", "gap",
    };

    /// <summary>
    /// Brings the two sides' text to one form where they say the same thing in different words, so that what is left is a difference of
    /// meaning. The rules (each is a documented difference of serialization, not of cascade): whitespace runs are one space; a bare zero
    /// length is <c>0px</c> (ours keeps the unitless zero an author wrote; Chrome resolves it); a colour function or hex colour is the
    /// library's serialization of the colour (Chrome writes <c>rgb()</c>/<c>rgba()</c>); our <c>currentcolor</c> is the element's resolved
    /// <c>color</c> (Chrome reports the used colour); a unitless <c>line-height</c> is multiplied by the font size (Chrome reports the used
    /// length); <c>word-spacing: normal</c> is <c>0px</c>.
    /// </summary>
    private static string Normalize(string name, string value, ComputedStyle? ours, Node node, DocumentStyles styles)
    {
        string v = s_space.Replace(value.Trim(), " ");
        ComputedStyle cs = styles.GetStyle(node);
        if (ours is not null && v.Contains("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            v = v.Replace("currentcolor", cs.GetComputedValue("color"), StringComparison.OrdinalIgnoreCase);
        }

        switch (name)
        {
            case "line-height":
                v = LineHeightPx(v, cs, styles.GetStyle(node.Document!.DocumentElement));
                break;
            case "word-spacing" when v == "normal":
                v = "0px";
                break;
            case "font-family":
                v = v.Replace("\"", string.Empty, StringComparison.Ordinal).Replace("'", string.Empty, StringComparison.Ordinal);
                break;
            case "user-select" when ours is not null && v == "auto":
                v = ResolveUserSelect(node, styles);
                break;
            case "display" when ours is not null:
                // A flex or grid container's children are blockified (CSS Display 3 section 2.7); the library keeps the specified display.
                if (LayoutParentDisplay(node, styles) is "flex" or "inline-flex" or "grid" or "inline-grid")
                {
                    v = v switch { "inline" or "inline-block" or "flow-root" => "block", "inline-flex" => "flex", "inline-grid" => "grid", "inline-table" => "table", _ => v };
                }

                break;
            case "border-top-width" or "border-right-width" or "border-bottom-width" or "border-left-width" when ours is not null:
                // CSS Backgrounds 3 section 4.1: the computed width is 0 when the border style is none or hidden.
                if (cs.GetComputedValue(name.Replace("width", "style", StringComparison.Ordinal)) is "none" or "hidden")
                {
                    v = "0px";
                }

                break;
        }

        if (name is "box-shadow" or "text-shadow")
        {
            v = ShadowForm(v);
        }

        // Spaces inside brackets and around commas are not part of a value's meaning (the library keeps the author's, Chrome writes its own).
        v = s_bracketSpace.Replace(v, "$1");
        v = s_calcNumber.Replace(v, "$1");

        // Colours are the library's serialization of the colour; protect them while zeros are normalized.
        var colours = new List<string>();
        if (name is "box-shadow" or "text-shadow" or "background-image" or "clip-path" || name.Contains("color", StringComparison.Ordinal) || name.StartsWith("-webkit-text-", StringComparison.Ordinal))
        {
            if (name.Contains("color", StringComparison.Ordinal) && CssColor.TryParse(v, out CssColor whole))
            {
                v = whole.ToCss();
            }

            v = s_color.Replace(v, m =>
            {
                colours.Add(CssColor.TryParse(m.Value, out CssColor c) ? c.ToCss() : m.Value);
                return "\u0001" + (colours.Count - 1).ToString(CultureInfo.InvariantCulture) + "\u0001";
            });
        }

        if (s_lengthProperties.Contains(name))
        {
            v = s_zero.Replace(v, "0px");
        }

        for (int i = 0; i < colours.Count; i++)
        {
            v = v.Replace("\u0001" + i.ToString(CultureInfo.InvariantCulture) + "\u0001", colours[i], StringComparison.Ordinal);
        }

        return v;
    }

    /// <summary>The display of the nearest flat-tree ancestor that has a box of its own (a <c>display: contents</c> parent, such as a slot, passes its children up).</summary>
    private static string LayoutParentDisplay(Node node, DocumentStyles styles)
    {
        int guard = 0;
        for (Node p = node.FlatParent; !p.IsNull && guard++ < 4096; p = p.FlatParent)
        {
            if (!p.IsElement)
            {
                continue;
            }

            string d = styles.GetStyle(p).GetComputedValue("display");
            if (d != "contents")
            {
                return d;
            }
        }

        return string.Empty;
    }

    private static string LineHeightPx(string v, ComputedStyle cs, ComputedStyle root)
    {
        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
        {
            return (n * cs.FontSizePx).ToString("0.####", CultureInfo.InvariantCulture) + "px";
        }

        if (v.EndsWith("rem", StringComparison.Ordinal) && double.TryParse(v[..^3], NumberStyles.Float, CultureInfo.InvariantCulture, out double rem))
        {
            return (rem * root.FontSizePx).ToString("0.####", CultureInfo.InvariantCulture) + "px";
        }

        if (v.EndsWith("em", StringComparison.Ordinal) && double.TryParse(v[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out double em))
        {
            return (em * cs.FontSizePx).ToString("0.####", CultureInfo.InvariantCulture) + "px";
        }

        return v;
    }

    /// <summary>CSS UI 4 section 6.2: <c>auto</c> is the parent's value when that is <c>none</c> or <c>all</c> (the used value), otherwise <c>text</c>; Chrome reports the used value.</summary>
    private static string ResolveUserSelect(Node node, DocumentStyles styles)
    {
        int guard = 0;
        for (Node p = node.FlatParent; !p.IsNull && guard++ < 4096; p = p.FlatParent)
        {
            if (!p.IsElement)
            {
                continue;
            }

            string pv = styles.GetStyle(p).GetComputedValue("user-select");
            if (pv != "auto")
            {
                return pv is "none" or "all" ? pv : "text";
            }
        }

        return "text";
    }

    /// <summary>Chrome writes each shadow as colour, offsets, blur, spread (always four lengths), then <c>inset</c>; the library keeps the author's order and omits what was omitted.</summary>
    private static string ShadowForm(string v)
    {
        var parts = new List<string>();
        foreach (string one in SplitTop(v, ','))
        {
            string colour = string.Empty;
            var lengths = new List<string>();
            bool inset = false;
            foreach (string tok in SplitTop(one, ' '))
            {
                if (tok == "inset")
                {
                    inset = true;
                }
                else if (tok.Length > 0 && (char.IsDigit(tok[0]) || tok[0] is '-' or '.' or '+'))
                {
                    lengths.Add(tok == "0" ? "0px" : tok);
                }
                else if (tok.Length > 0)
                {
                    colour = tok;
                }
            }

            while (lengths.Count < 4 && lengths.Count >= 2)
            {
                lengths.Add("0px");
            }

            parts.Add(string.Join(' ', new[] { colour }.Concat(lengths).Append(inset ? "inset" : string.Empty).Where(x => x.Length > 0)));
        }

        return string.Join(", ", parts);
    }

    private static List<string> SplitTop(string v, char sep)
    {
        var list = new List<string>();
        int depth = 0;
        int start = 0;
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i] == '(')
            {
                depth++;
            }
            else if (v[i] == ')')
            {
                depth--;
            }
            else if (v[i] == sep && depth == 0)
            {
                list.Add(v[start..i].Trim());
                start = i + 1;
            }
        }

        list.Add(v[start..].Trim());
        return list;
    }

    private static string Cut(string s) => s.Length > 90 ? s[..90] + "…" : s;

    private static string Describe(Node n)
    {
        var sb = new StringBuilder(n.LocalName);
        string id = n.GetAttribute("id") ?? string.Empty;
        if (id.Length > 0)
        {
            sb.Append('#').Append(id);
        }

        string cls = n.GetAttribute("class") ?? string.Empty;
        if (cls.Length > 0)
        {
            sb.Append('.').Append(cls.Replace(' ', '.'));
        }

        // The host chain tells which component the element belongs to.
        for (Node p = n.ParentElement; !p.IsNull; p = p.ParentElement)
        {
            if (p.LocalName.Contains('-', StringComparison.Ordinal))
            {
                sb.Append(" in <").Append(p.LocalName).Append('>');
                break;
            }
        }

        return sb.ToString();
    }

    private static string Library(string page) =>
        page.StartsWith("dialogs", StringComparison.Ordinal) ? "Modal dialogs" : page.StartsWith("lit", StringComparison.Ordinal) ? "Lit" : page.StartsWith("shoelace", StringComparison.Ordinal) ? "Shoelace" : page.StartsWith("material", StringComparison.Ordinal) ? "Material Web" : "Light DOM control";

    private static void Write(Options o, List<PageResult> results)
    {
        var ok = results.Where(r => r.Status == "ok").ToList();
        // What also differs in plain light-DOM markup is not a shadow-DOM finding: the control page's differences, by (property, our value, Chrome's).
        var controlPairs = new HashSet<string>(StringComparer.Ordinal);
        var controlProps = new HashSet<string>(StringComparer.Ordinal);
        foreach (Residual x in ok.Where(r => Library(r.Name) == "Light DOM control").SelectMany(r => r.Residuals))
        {
            controlPairs.Add(x.Property + "|" + x.Ours + "|" + x.Chrome);
            controlProps.Add(x.Property);
        }

        var core = new Dictionary<string, Tally>(StringComparer.Ordinal);
        var other = new Dictionary<string, Tally>(StringComparer.Ordinal);
        var customs = new Dictionary<string, Tally>(StringComparer.Ordinal);
        foreach (PageResult r in ok)
        {
            foreach ((string name, Tally t) in r.Props)
            {
                Merge(core, name, t);
            }

            foreach ((string name, Tally t) in r.Other)
            {
                Merge(other, name, t);
            }

            foreach ((string name, Tally t) in r.Custom)
            {
                Merge(customs, name, t);
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine("# Component style parity\n");
        sb.AppendLine("Residual = still differs after value-form normalization. Shared = the same (property, our value, Chrome's value) also differs on the light-DOM control page. Open = differs, and not seen on the control page.\n");
        sb.AppendLine("| library | pages | elements | values compared (differential set) | differ raw | differ normalized | shared with control | open |\n|---|---|---|---|---|---|---|---|");
        foreach (IGrouping<string, PageResult> g in ok.GroupBy(r => Library(r.Name)).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            int cmp = g.Sum(r => r.Props.Where(kv => !s_layoutResolved.Contains(kv.Key)).Sum(kv => kv.Value.Compared));
            int raw = g.Sum(r => r.Props.Where(kv => !s_layoutResolved.Contains(kv.Key)).Sum(kv => kv.Value.Mismatched));
            var res = g.SelectMany(r => r.Residuals).Where(x => !x.Layout).ToList();
            int shared = res.Count(x => controlPairs.Contains(x.Property + "|" + x.Ours + "|" + x.Chrome));
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {g.Key} | {g.Count()} | {g.Sum(r => r.Elements - r.Unmapped)} | {cmp} | {raw} | {res.Count} ({(cmp == 0 ? 0 : 100.0 * res.Count / cmp):0.00}%) | {shared} | {res.Count - shared} ({(cmp == 0 ? 0 : 100.0 * (res.Count - shared) / cmp):0.00}%) |");
        }

        sb.AppendLine("\n| page | status | elements | unmapped | elements with a residual |\n|---|---|---|---|---|");
        foreach (PageResult r in results)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {r.Name} | {r.Status} {r.Detail} | {r.Elements} | {r.Unmapped}{(r.Unmapped > 0 ? " (" + string.Join(",", r.UnmappedTags.Distinct()) + ")" : string.Empty)} | {r.ElementsWithMismatch} |");
        }

        sb.AppendLine("\n## Differential set, by property (layout-resolved properties excluded)\n");
        sb.AppendLine("| property | compared | differ raw | residual | shared with control | open | open examples |\n|---|---|---|---|---|---|---|");
        IEnumerable<IGrouping<string, Residual>> byProp = ok.Where(r => Library(r.Name) != "Light DOM control").SelectMany(r => r.Residuals).Where(x => !x.Layout).GroupBy(x => x.Property, StringComparer.Ordinal);
        foreach (IGrouping<string, Residual> g in byProp.OrderByDescending(g => g.Count(x => !controlPairs.Contains(x.Property + "|" + x.Ours + "|" + x.Chrome))).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            List<Residual> open = g.Where(x => !controlPairs.Contains(x.Property + "|" + x.Ours + "|" + x.Chrome)).ToList();
            Tally t = core[g.Key];
            string ex = string.Join(" ; ", open.GroupBy(x => x.Ours + "→" + x.Chrome).OrderByDescending(x => x.Count()).Take(3).Select(x => $"{x.Count()}× ours='{Cut(x.First().Ours)}' chrome='{Cut(x.First().Chrome)}' e.g. {x.First().Where}")).Replace("|", "\\|", StringComparison.Ordinal);
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {g.Key} | {t.Compared} | {t.Mismatched} | {g.Count()} | {g.Count() - open.Count} | {open.Count} | {ex} |");
        }

        sb.AppendLine("\n## Properties that differ on the light-DOM control page (not shadow findings)\n");
        sb.AppendLine("| property | residual on the control page | example |\n|---|---|---|");
        foreach (IGrouping<string, Residual> g in ok.Where(r => Library(r.Name) == "Light DOM control").SelectMany(r => r.Residuals).GroupBy(x => x.Property, StringComparer.Ordinal).OrderByDescending(g => g.Count()))
        {
            Residual e = g.First();
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {g.Key} | {g.Count()} | ours='{Cut(e.Ours)}' chrome='{Cut(e.Chrome)}' {e.Where} |");
        }

        int ocmp = other.Sum(kv => kv.Value.Compared);
        int obad = other.Sum(kv => kv.Value.Residual);
        sb.AppendLine(CultureInfo.InvariantCulture, $"\n## Other properties Chrome reports (informational): {obad} of {ocmp} differ after normalization; {other.Count(kv => kv.Value.Residual > 0)} of {other.Count} properties");
        sb.AppendLine(CultureInfo.InvariantCulture, $"\n## Custom properties: {customs.Sum(kv => kv.Value.Mismatched)} of {customs.Sum(kv => kv.Value.Compared)} differ ({customs.Count} names)");
        foreach ((string name, Tally t) in customs.Where(kv => kv.Value.Mismatched > 0).OrderByDescending(kv => kv.Value.Mismatched).Take(o.Top))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- {name}: {t.Mismatched} of {t.Compared}; {string.Join(" ; ", t.Examples)}");
        }

        File.WriteAllText(System.IO.Path.Combine(o.Out, "summary.md"), sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine(string.Join('\n', sb.ToString().Split('\n').Where(l => l.StartsWith("| Lit", StringComparison.Ordinal) || l.StartsWith("| Shoelace", StringComparison.Ordinal) || l.StartsWith("| Material", StringComparison.Ordinal) || l.StartsWith("| Light", StringComparison.Ordinal) || l.StartsWith("##", StringComparison.Ordinal))));
    }

    private static void Merge(Dictionary<string, Tally> d, string name, Tally t)
    {
        if (!d.TryGetValue(name, out Tally? m))
        {
            d[name] = m = new Tally();
        }

        m.Compared += t.Compared;
        m.Mismatched += t.Mismatched;
        m.Residual += t.Residual;
        foreach (string e in t.Examples)
        {
            if (m.Examples.Count < 3)
            {
                m.Examples.Add(e);
            }
        }
    }
}
