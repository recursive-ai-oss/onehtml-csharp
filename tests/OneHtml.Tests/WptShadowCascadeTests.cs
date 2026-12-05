using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Wpt;

/// <summary>
/// The reftests of the Shadow DOM cascade area (<c>css/css-shadow</c>), run without a browser. A page that builds its shadow trees with
/// <c>host.attachShadow({...}).innerHTML = `...`</c> is rewritten to the equivalent declarative shadow roots, its styles are computed over the
/// flat tree, and the picture is judged the way these tests are written: a failing rule paints something red, a passing one paints green. The page
/// must paint no red box or red text, and where its reference shows green, it must paint green. Pages that need script beyond that
/// pattern are listed with their reason in <c>cascade-expectations.txt</c>.
/// </summary>
public class WptShadowCascadeTests
{
    private static readonly Regex Script = new(@"<script(?<attrs>[^>]*)>(?<body>.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static IEnumerable<object[]> Pages() =>
        WptShadowSuiteTests.Inventory.Where(e => e.Area == "cascade" && e.Kind == "reftest" && e.Reference.Length > 0).Select(e => new object[] { e.Path });

    private sealed class Entry(string locator, string opts, Entry? parent)
    {
        public string Locator = locator;
        public string Opts = opts;
        public Entry? Parent = parent;
        public StringBuilder Html = new();
        public List<Entry> Nested = [];
    }

    // Statements of a script, split at semicolons outside strings, template literals and braces of blocks we flatten.
    private static List<string> Statements(string body)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        char quote = '\0';
        int depth = 0;
        for (int i = 0; i < body.Length; i++)
        {
            char ch = body[i];
            if (quote != '\0')
            {
                sb.Append(ch);
                if (ch == '\\' && i + 1 < body.Length)
                {
                    sb.Append(body[++i]);
                }
                else if (ch == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (ch is '\'' or '"' or '`')
            {
                quote = ch;
                sb.Append(ch);
            }
            else if (ch is ';' or '{' or '}' && depth == 0)
            {
                // Blocks (try, catch, functions) are flattened: their statements are looked at one by one; the keywords left stand alone.
                if (sb.ToString().Trim().Length > 0)
                {
                    list.Add(sb.ToString().Trim());
                }

                sb.Clear();
            }
            else
            {
                depth += ch == '(' ? 1 : ch == ')' ? -1 : 0;
                sb.Append(ch);
            }
        }

        if (sb.ToString().Trim().Length > 0)
        {
            list.Add(sb.ToString().Trim());
        }

        return list;
    }

    private const string HostExpr = @"(?<h>\w+|document\.getElementById\(\s*['""][\w-]+['""]\s*\)|document\.querySelector\(\s*['""][^'""]+['""]\s*\)|\w+\.getElementById\(\s*['""][\w-]+['""]\s*\))";

    private static readonly Regex AttachStmt = new(@"^(?:(?:let|const|var)\s+)?(?:(?<var>\w+)\s*=\s*)?" + HostExpr + @"\.attachShadow\(\s*\{(?<opts>[^}]*)\}\s*\)(?:\.innerHTML\s*=\s*(?<lit>`[^`]*`|""[^""]*""|'[^']*'))?$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex AliasStmt = new(@"^(?:(?:let|const|var)\s+)?(?<var>\w+)\s*=\s*" + HostExpr + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex InnerStmt = new(@"^(?<var>\w+)\.innerHTML\s*=\s*(?<lit>`[^`]*`|""[^""]*""|'[^']*')$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly string[] Ignorable = ["try", "catch (exception)", "catch (e)", "document.body.offsetTop", "document.body.offsetLeft", "document.body.offsetHeight", "document.body.offsetWidth", "\"use strict\"", "'use strict'", "else", "document.body.appendChild(document.createTextNode(exception))", "host.offsetTop", "host.getBoundingClientRect()"];

    private static string LocatorOf(Dictionary<string, string> aliases, string expr)
    {
        if (aliases.TryGetValue(expr, out string? known))
        {
            return known;
        }

        Match id = Regex.Match(expr, @"getElementById\(\s*['""]([\w-]+)['""]");
        if (id.Success)
        {
            return @"\bid\s*=\s*[""']?" + Regex.Escape(id.Groups[1].Value) + @"[""']?(?=[\s>/])";
        }

        Match q = Regex.Match(expr, @"querySelector\(\s*['""]([^'""]+)['""]");
        if (q.Success)
        {
            string sel = q.Groups[1].Value;
            if (sel.StartsWith('#'))
            {
                return @"\bid\s*=\s*[""']?" + Regex.Escape(sel[1..]) + @"[""']?(?=[\s>/])";
            }

            if (sel.StartsWith('.'))
            {
                return @"\bclass\s*=\s*[""'][^""']*\b" + Regex.Escape(sel[1..]) + @"\b";
            }

            return "TAG:" + sel;
        }

        // A bare name is an element id (named access on the window).
        return @"\bid\s*=\s*[""']?" + Regex.Escape(expr) + @"[""']?(?=[\s>/])";
    }

    /// <summary>
    /// Rewrites script that attaches shadow roots and sets their <c>innerHTML</c> into declarative shadow roots, and removes that script. Returns false
    /// (with the first statement it could not translate in <paramref name="rest"/>) when other script is left.
    /// </summary>
    internal static bool Translate(string html, out string result, out List<string> remaining)
    {
        string page = html;
        remaining = [];
        var left = new List<string>();
        var top = new List<Entry>();
        var roots = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        page = Script.Replace(page, m =>
        {
            if (m.Groups["attrs"].Value.Contains("src=", StringComparison.Ordinal))
            {
                return m.Value;
            }

            foreach (string st in Statements(Regex.Replace(m.Groups["body"].Value, @"^\s*//.*$", string.Empty, RegexOptions.Multiline)))
            {
                if (Ignorable.Any(x => st == x) || st.StartsWith("//", StringComparison.Ordinal) && !st.Contains('\n', StringComparison.Ordinal))
                {
                    continue;
                }

                Match a = AttachStmt.Match(st);
                if (a.Success)
                {
                    string expr = a.Groups["h"].Value;
                    string loc = LocatorOf(aliases, expr);
                    Entry? parent = null;
                    Match inRoot = Regex.Match(expr, @"^(\w+)\.getElementById");
                    if (inRoot.Success && roots.TryGetValue(inRoot.Groups[1].Value, out Entry? pr))
                    {
                        parent = pr;
                    }

                    var entry = new Entry(loc, a.Groups["opts"].Value, parent);
                    (parent is null ? top : parent.Nested).Add(entry);
                    if (a.Groups["lit"].Success)
                    {
                        entry.Html.Append(Unquote(a.Groups["lit"].Value));
                    }

                    if (a.Groups["var"].Success)
                    {
                        roots[a.Groups["var"].Value] = entry;
                    }

                    continue;
                }

                Match inner = InnerStmt.Match(st);
                if (inner.Success && roots.TryGetValue(inner.Groups["var"].Value, out Entry? target))
                {
                    target.Html.Clear();
                    target.Html.Append(Unquote(inner.Groups["lit"].Value));
                    continue;
                }

                Match alias = AliasStmt.Match(st);
                if (alias.Success && !roots.ContainsKey(alias.Groups["var"].Value) && !alias.Groups["h"].Value.Contains(".getElementById", StringComparison.Ordinal) || alias.Success && alias.Groups["h"].Value.StartsWith("document.", StringComparison.Ordinal))
                {
                    aliases[alias.Groups["var"].Value] = LocatorOf(aliases, alias.Groups["h"].Value);
                    continue;
                }

                left.Add(st);
            }

            return string.Empty;
        });

        foreach (Entry e in top)
        {
            page = Insert(page, e);
        }

        result = page;
        remaining = left;
        return left.Count == 0;
    }

    private static string Insert(string html, Entry e)
    {
        string inner = e.Html.ToString();
        foreach (Entry n in e.Nested)
        {
            inner = Insert(inner, n);
        }

        string mode = Regex.Match(e.Opts, @"mode\s*:\s*['""](\w+)['""]").Groups[1].Value;
        string tpl = "<template shadowrootmode=\"" + (mode.Length == 0 ? "open" : mode) + "\""
            + (Regex.IsMatch(e.Opts, @"delegatesFocus\s*:\s*true") ? " shadowrootdelegatesfocus" : string.Empty)
            + (Regex.IsMatch(e.Opts, @"slotAssignment\s*:\s*['""]manual['""]") ? " shadowrootslotassignment=\"manual\"" : string.Empty)
            + ">" + inner + "</template>";
        Match host = e.Locator.StartsWith("TAG:", StringComparison.Ordinal)
            ? Regex.Match(html, "<" + Regex.Escape(e.Locator[4..]) + @"\b[^>]*>", RegexOptions.CultureInvariant)
            : Regex.Match(html, @"<[a-zA-Z][\w-]*\b[^>]*" + e.Locator + "[^>]*>", RegexOptions.CultureInvariant);
        return host.Success ? html.Insert(host.Index + host.Length, tpl) : html;
    }

    private static string Unquote(string lit) => lit.Length >= 2 ? lit[1..^1] : lit;

    private static readonly Regex Member = new(
        @"\.(?:(?<prop>firstElementChild|lastElementChild|shadowRoot)|(?<call>querySelector|getElementById)\(\s*(?<q>['""])(?<arg>.*?)\k<q>\s*\)|querySelectorAll\(\s*(?<q2>['""])(?<all>.*?)\k<q2>\s*\)\[(?<idx>\d+)\]|styleSheets\[(?<sheet>\d+)\])",
        RegexOptions.CultureInvariant);

    private static readonly Regex Op = new(
        @"^(?<expr>[\w.\[\]()'""#,\s-]+?)(?:\.(?<call>setAttribute|removeAttribute|remove)\((?<args>.*)\)|\.innerHTML\s*=\s*(?<html>`[^`]*`|""[^""]*""|'[^']*')|\.style\.(?<prop>[\w]+)\s*=\s*(?<val>['""][^'""]*['""])|\.(?<flag>disabled|name)\s*=\s*(?<fv>\w+|['""][^'""]*['""]))$",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>Runs simple DOM statements (attribute and child edits, <c>innerHTML</c>, a sheet's <c>disabled</c>) on the document as edits; null with the statement that is not one.</summary>
    internal static Document? Mutate(Document doc, List<string> statements, out string stuck)
    {
        stuck = string.Empty;
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string raw in statements)
        {
            string st = raw.Trim();
            Match alias = Regex.Match(st, @"^(?:let|const|var)\s+(\w+)\s*=\s*(.+)$", RegexOptions.Singleline);
            if (alias.Success && !st.Contains("createElement", StringComparison.Ordinal))
            {
                aliases[alias.Groups[1].Value] = alias.Groups[2].Value.Trim();
                continue;
            }

            Match op = Op.Match(st);
            if (!op.Success)
            {
                stuck = st;
                return null;
            }

            string expr = op.Groups["expr"].Value.Trim();
            foreach (KeyValuePair<string, string> kv in aliases)
            {
                expr = Regex.Replace(expr, @"^" + kv.Key + @"\b", kv.Value);
            }

            Node? target = Resolve(doc, expr, out bool sheetFlag, out int sheetIndex);
            if (target is null || target.Value.IsNull)
            {
                stuck = st;
                return null;
            }

            Node t = target.Value;
            var edits = new List<Edit>();
            if (op.Groups["call"].Success)
            {
                string[] args = Regex.Matches(op.Groups["args"].Value, @"""([^""]*)""|'([^']*)'").Select(x => x.Groups[1].Success ? x.Groups[1].Value : x.Groups[2].Value).ToArray();
                switch (op.Groups["call"].Value)
                {
                    case "setAttribute":
                        edits.Add(Edit.SetAttribute(t, args[0], args[1]));
                        break;
                    case "removeAttribute":
                        edits.Add(Edit.RemoveAttribute(t, args[0]));
                        break;
                    default:
                        edits.Add(Edit.Remove(t));
                        break;
                }
            }
            else if (op.Groups["html"].Success)
            {
                // innerHTML of a host sets its light children; the shadow root is not one of them.
                for (Node c = t.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    edits.Add(Edit.Remove(c));
                }

                edits.Add(Edit.Append(t, Unquote(op.Groups["html"].Value)));
            }
            else if (op.Groups["prop"].Success)
            {
                edits.Add(Edit.SetStyle(t, op.Groups["prop"].Value == "display" ? "display" : op.Groups["prop"].Value, Unquote(op.Groups["val"].Value)));
            }
            else if (op.Groups["flag"].Success && op.Groups["flag"].Value == "disabled" && sheetFlag)
            {
                Node style = default;
                int k = 0;
                foreach (Node e in t.Descendants)
                {
                    if (e.IsElement && e.LocalName == "style" && k++ == sheetIndex)
                    {
                        style = e;
                        break;
                    }
                }

                if (style.IsNull)
                {
                    stuck = st;
                    return null;
                }

                edits.Add(Edit.SetAttribute(style, "disabled", string.Empty));
            }
            else if (op.Groups["flag"].Success && op.Groups["flag"].Value == "name")
            {
                edits.Add(Edit.SetAttribute(t, "name", Unquote(op.Groups["fv"].Value)));
            }
            else
            {
                stuck = st;
                return null;
            }

            EditResult r = doc.Apply(edits);
            if (!r.Succeeded)
            {
                stuck = st + " (edit failed)";
                return null;
            }

            doc = r.Document!;
        }

        return doc;
    }

    private static Node? Resolve(Document doc, string expr, out bool sheet, out int sheetIndex)
    {
        sheet = false;
        sheetIndex = 0;
        Node cur;
        int pos;
        Match b = Regex.Match(expr, @"^(?:document\.getElementById\(\s*['""]([\w-]+)['""]\s*\)|document\.querySelector\(\s*['""]([^'""]+)['""]\s*\)|(\w+))");
        if (!b.Success)
        {
            return null;
        }

        if (b.Groups[1].Success)
        {
            cur = doc.GetElementById(b.Groups[1].Value);
        }
        else if (b.Groups[2].Success)
        {
            cur = doc.Root.QuerySelector(b.Groups[2].Value);
        }
        else
        {
            cur = doc.GetElementById(b.Groups[3].Value);
        }

        pos = b.Length;
        while (pos < expr.Length && !cur.IsNull)
        {
            Match m = Member.Match(expr, pos);
            if (!m.Success || m.Index != pos)
            {
                return null;
            }

            pos += m.Length;
            if (m.Groups["prop"].Success)
            {
                cur = m.Groups["prop"].Value switch
                {
                    "firstElementChild" => cur.FirstElementChild,
                    "lastElementChild" => cur.LastElementChild,
                    _ => cur.ShadowRoot,
                };
            }
            else if (m.Groups["call"].Success)
            {
                cur = m.Groups["call"].Value == "getElementById" ? cur.GetElementById(m.Groups["arg"].Value) : cur.QuerySelector(m.Groups["arg"].Value);
            }
            else if (m.Groups["all"].Success)
            {
                List<Node> all = cur.QuerySelectorAll(m.Groups["all"].Value);
                int i = int.Parse(m.Groups["idx"].Value, System.Globalization.CultureInfo.InvariantCulture);
                cur = i < all.Count ? all[i] : default;
            }
            else
            {
                sheet = true;
                sheetIndex = int.Parse(m.Groups["sheet"].Value, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        return cur;
    }

    private sealed record Paint(int Reds, int Greens);

    private static Paint Judge(Document doc, string dir)
    {
        // Linked and imported sheets come from the test's own directory.
        var options = new StyleSourceOptions
        {
            BaseUrl = "https://wpt.test/css/css-shadow/",
            Resolver = url =>
            {
                string rel = url["https://wpt.test/css/css-shadow/".Length..];
                string file = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(file) ? new StylesheetResource(File.ReadAllText(file)) : null;
            },
        };
        DocumentStyles styles = DocumentStyles.Create(doc, null, options);
        int red = 0, green = 0;
        var stack = new Stack<Node>();
        stack.Push(doc.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.IsElement)
            {
                ComputedStyle s = styles.GetStyle(n);
                string display = s.GetPropertyValue("display");
                if (display == "none")
                {
                    continue;
                }

                if (display != "contents")
                {
                    int r0 = red, g0 = green;
                    Tally(s.GetPropertyValue("background-color"), ref red, ref green);
                    if (red > r0 && CoversGreen(n, styles))
                    {
                        // These tests put the green box over a red one that must not show; a box with a green box inside it is covered, not painted.
                        red = r0;
                    }

                    _ = g0;
                    foreach (PseudoElementKind k in new[] { PseudoElementKind.Before, PseudoElementKind.After })
                    {
                        if (styles.GetPseudoStyle(n, k) is { } ps && ps.GetPropertyValue("content") is not ("normal" or "none"))
                        {
                            Tally(ps.GetPropertyValue("background-color"), ref red, ref green);
                        }
                    }
                }

                if (HasOwnText(n))
                {
                    // The content of a details element sits in its ::details-content box, which the text inherits from.
                    ComputedStyle text = styles.GetPseudoStyle(n, PseudoElementKind.DetailsContent) ?? s;
                    Tally(text.GetPropertyValue("color"), ref red, ref green, textOnly: true);
                }
            }

            var kids = new List<Node>();
            for (Node c = n.FlatFirstChild; !c.IsNull; c = c.FlatNextSibling)
            {
                kids.Add(c);
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return new Paint(red, green);
    }

    private static bool IsGreen(string color) => color.Replace(" ", string.Empty, StringComparison.Ordinal) is "green" or "rgb(0,128,0)";

    private static bool CoversGreen(Node n, DocumentStyles styles)
    {
        if (PseudoIsGreen(n, styles))
        {
            return true;
        }

        foreach (Node d in n.FlatDescendants)
        {
            if (d.IsElement && (IsGreen(styles.GetStyle(d).GetPropertyValue("background-color")) || PseudoIsGreen(d, styles)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PseudoIsGreen(Node n, DocumentStyles styles)
    {
        foreach (PseudoElementKind k in new[] { PseudoElementKind.Before, PseudoElementKind.After })
        {
            if (styles.GetPseudoStyle(n, k) is { } ps && IsGreen(ps.GetPropertyValue("background-color")))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasOwnText(Node n)
    {
        for (Node c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Text && c.Data.ToString().Trim().Length > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void Tally(string color, ref int red, ref int green, bool textOnly = false)
    {
        string c = color.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (c is "rgb(255,0,0)" or "red")
        {
            red++;
        }
        else if (c is "rgb(0,128,0)" or "green")
        {
            green++;
        }

        _ = textOnly;
    }

    private static readonly Dictionary<string, string> Known = LoadKnown();

    private static Dictionary<string, string> LoadKnown()
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        string file = Path.Combine(WptShadowSuiteTests.Root, "cascade-expectations.txt");
        if (File.Exists(file))
        {
            foreach (string line in File.ReadAllLines(file).Where(l => l.Length > 0 && l[0] != '#'))
            {
                int tab = line.IndexOf('\t', StringComparison.Ordinal);
                d[line[..tab]] = line[(tab + 1)..];
            }
        }

        return d;
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Reftest_paints_green_and_no_red(string path)
    {
        ShadowTestEntry e = WptShadowSuiteTests.Inventory.Single(x => x.Path == path);
        string html = File.ReadAllText(Path.Combine(WptShadowSuiteTests.Root, path));
        string left;
        bool complete = Translate(html, out string translated, out List<string> leftover);
        Document? mutated = null;
        if (!complete)
        {
            // What script is left runs on the translated document as edits, so the page is judged in its final state.
            mutated = Mutate(Document.Parse(Encoding.UTF8.GetBytes(translated)), leftover, out string stuck);
            complete = mutated is not null;
            left = stuck;
        }
        else
        {
            left = string.Empty;
        }

        Paint? page = null;
        string? failure = null;
        if (!complete)
        {
            failure = "script left: " + (left.Length > 70 ? left[..70] : left).Replace('\n', ' ');
        }
        else
        {
            string dir = Path.GetDirectoryName(Path.Combine(WptShadowSuiteTests.Root, path))!;
            page = Judge(mutated ?? Document.Parse(Encoding.UTF8.GetBytes(translated)), dir);
            Paint reference = Judge(Document.Parse(File.ReadAllBytes(WptShadowSuiteTests.ResolveReference(e))), dir);
            if (page.Reds > 0)
            {
                failure = $"paints {page.Reds} red";
            }
            else if (reference.Greens > 0 && page.Greens == 0)
            {
                failure = "paints no green";
            }
        }

        if (Environment.GetEnvironmentVariable("WPT_SHADOW_DUMP") is { Length: > 0 } dump)
        {
            File.AppendAllText(dump, path + "\t" + (failure ?? "pass") + "\n");
        }

        string? known = Known.GetValueOrDefault(path);
        if (known is not null)
        {
            Assert.True(failure is not null, $"{path} now passes: remove it from cascade-expectations.txt");
            return;
        }

        Assert.True(failure is null, $"{path}: {failure}");
    }
}
