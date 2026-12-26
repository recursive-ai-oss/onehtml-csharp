using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A change of the style sheets parses, files and reads only the rules it brought or took away, however many there are. Counted in
/// rules; and the styles equal freshly computed ones.
/// </summary>
public class GatherWorkTests
{
    private const int Many = 300;

    private static string Rules(string prefix = "r", int count = Many) =>
        string.Join('\n', Enumerable.Range(0, count).Select(i => $".{prefix}{i} > span:hover, .{prefix}{i}[data-k] ~ em {{ margin-left: {i % 7}px }}"));

    private sealed class Page
    {
        public readonly MutableDocument Document;
        public DocumentStyles Styles;

        public Page(string html, StyleSourceOptions? options = null)
        {
            Document = MutableDocument.Parse("<!doctype html>" + html);
            WorkingSnapshot snapshot = Document.Commit().Snapshot;
            Styles = DocumentStyles.Create(snapshot.Document, null, Document.CreateStyleSourceOptions(snapshot, options));
            Styles.ComputeAll();

            // The first change after the styles are made builds what later ones take over.
            MutableNode style = Head.AppendChild(Document.CreateElement("style"));
            style.SetTextContent(".warm { color: red }");
            Step();
            style.Remove();
            Step();
        }

        public MutableNode Head => First(Document.Root, "head");

        public MutableNode Body => First(Document.Root, "body");

        public MutableNode Style(string id) => Document.GetElementById(id);

        public MutableNode NewStyle(string css)
        {
            MutableNode style = Document.CreateElement("style");
            style.SetTextContent(css);
            return style;
        }

        public MutableNode Component(string css, string html = "<div class=r1><span>in</span></div>")
        {
            MutableNode host = Body.InsertBefore(Document.CreateElement("div"), Body.FirstChild);
            MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            root.AdoptedStyleSheets = [ConstructedStyleSheet.Create(css)];
            root.SetInnerHtml(html);
            return host;
        }

        /// <summary>Restyles after the changes made so far, checks every value against fresh styles and says what the gather did.</summary>
        public (int Parsed, int Indexed, int Mapped) Step()
        {
            DocumentCommit commit = Document.Commit();
            RuleDatabase old = Styles.Database;
            int mapped = old.RulesMapped;
            Styles = Styles.Restyle(commit).Styles;
            DocumentStyles full = DocumentStyles.Create(commit.Snapshot.Document, null, Document.CreateStyleSourceOptions(commit.Snapshot, Styles.SourceOptions));
            var work = new Stack<Node>([commit.Snapshot.Document.Root]);
            while (work.TryPop(out Node node))
            {
                if (node.IsElement)
                {
                    Assert.Null(Styles.GetStyle(node).FirstComputedDifference(full.GetStyle(node)));
                    if (!node.ShadowRoot.IsNull)
                    {
                        work.Push(node.ShadowRoot);
                    }
                }

                foreach (Node child in node.ChildNodes)
                {
                    work.Push(child);
                }
            }

            RuleDatabase now = Styles.Database;
            return ReferenceEquals(old, now) ? (0, 0, 0) : (now.RulesParsed, now.RulesIndexed, now.RulesMapped + old.RulesMapped - mapped);
        }

        private static MutableNode First(MutableNode node, string name)
        {
            for (MutableNode c = node.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Element && c.LocalName == name)
                {
                    return c;
                }

                MutableNode found = First(c, name);
                if (!found.IsNull)
                {
                    return found;
                }
            }

            return default;
        }
    }

    // Each rule is read for the two halves of the invalidation map.
    private static void AtMost(int added, int removed, (int Parsed, int Indexed, int Mapped) work) =>
        Assert.True(work.Parsed <= added && work.Indexed <= added && work.Mapped <= 2 * (added + removed), $"parsed {work.Parsed}, indexed {work.Indexed}, mapped {work.Mapped}");

    private const string Body = "<body><div class=r1 data-k><span>a</span></div><em>b</em><p class='x y'><b>c</b></p><div class=r299><span>d</span></div></body>";

    [Theory]
    [InlineData("")]
    [InlineData("@namespace svg url(http://www.w3.org/2000/svg);\n")]
    public void A_rule_that_is_inserted_removed_or_edited_is_the_only_one_read(string head)
    {
        var lines = Rules().Split('\n').ToList();
        var page = new Page($"<style id=s>{head}{string.Join('\n', lines)}</style>{Body}");
        void Set() => page.Style("s").OwnSheet = ElementSheet.FromText(head + string.Join('\n', lines));
        foreach (int at in (int[])[0, Many / 2, Many])
        {
            lines.Insert(Math.Min(at, lines.Count), $".x.y {{ color: rgb({at % 250}, 0, 0) }}");
            Set();
            AtMost(1, 0, page.Step());
        }

        lines.RemoveAt(0);
        Set();
        AtMost(0, 1, page.Step());
        lines[5] = ".r299 > span { color: blue }";
        Set();
        AtMost(1, 1, page.Step());

        // The same text again.
        Set();
        AtMost(0, 0, page.Step());
    }

    [Fact]
    public void Sheets_added_one_after_another_to_a_large_page_cost_their_own_rules()
    {
        var page = new Page($"<style id=s>{Rules()}</style>{Body}");
        for (int i = 0; i < 24; i++)
        {
            page.Head.AppendChild(page.NewStyle($".r{i} {{ padding-left: {i}px }} .x {{ margin-top: {i}px }}"));
            (int parsed, int indexed, _) = page.Step();

            // The small sheets are filed again now and then, to let go of the documents they came with; the large one is not.
            Assert.True(parsed <= 2 && indexed <= 2 * (i + 1), $"{i}: parsed {parsed}, indexed {indexed}");
        }
    }

    [Fact]
    public void Style_elements_that_share_texts_come_go_and_move()
    {
        string[] texts = [".r1 { color: red }", ".x { color: blue }", ".r1 { color: green }"];
        var page = new Page($"<style id=s>{Rules()}</style>{Body}");
        var random = new Random(7);
        var added = new List<MutableNode>();
        for (int i = 0; i < 60; i++)
        {
            if (added.Count < 3 || random.Next(3) != 0)
            {
                MutableNode style = page.NewStyle(texts[random.Next(texts.Length)]);
                page.Head.InsertBefore(style, added.Count > 0 && random.Next(2) == 0 ? added[random.Next(added.Count)] : default);
                added.Add(style);
            }
            else
            {
                int at = random.Next(added.Count);
                if (random.Next(2) == 0)
                {
                    added[at].Remove();
                    added.RemoveAt(at);
                }
                else
                {
                    added[at].SetTextContent(texts[random.Next(texts.Length)]);
                }
            }

            // Equal texts are one sheet, parsed once.
            Assert.InRange(page.Step().Parsed, 0, 1);
            List<Stylesheet> sheets = [.. page.Styles.Sheets.Where(x => !x.Owner.IsNull && x.Sheet.Text.Length < 40).Select(x => x.Sheet)];
            Assert.Equal(sheets.Select(x => x.Text).Distinct().Count(), sheets.Distinct().Count());
        }
    }

    [Fact]
    public void Sheets_added_one_at_a_time_do_not_flatten_the_others_again()
    {
        var page = new Page($"<style id=s>{Rules()}</style>{Body}");
        for (int i = 0; i < 24; i++)
        {
            page.Head.AppendChild(page.NewStyle($".added{i} > b {{ color: red }}"));
            var before = new HashSet<object>(page.Styles.Database.Rules, ReferenceEqualityComparer.Instance);
            page.Step();
            Assert.Equal(1, page.Styles.Database.Rules.Count(r => !before.Contains(r)));
        }
    }

    [Fact]
    public void The_text_of_a_style_element_that_changes_by_a_rule_costs_that_rule()
    {
        var page = new Page($"<style id=s>{Rules()}</style>{Body}");
        page.Style("s").SetTextContent(Rules() + "\np > b { color: green }");
        AtMost(1, 0, page.Step());
    }

    [Theory]
    [InlineData("@media (min-width: 1px) {{ {0} }}", ".x {{ color: red }}")]
    [InlineData("@layer a, b; @layer b {{ {0} }} @layer a {{ .x {{ color: blue }} }}", ".y {{ color: red }}")]
    [InlineData("@scope (body) {{ {0} }}", ".x {{ color: red }}")]
    [InlineData("p {{ color: black; & b {{ color: blue }} }} .r1 {{ {0} }}", "& span {{ color: red }}")]
    [InlineData("@property --a {{ syntax: '*'; inherits: true }} {0}", ".x {{ color: red }}")]
    [InlineData("@import url(https://example.test/in.css); {0}", ".x {{ color: red }}")]
    [InlineData("@supports (color: red) {{ {0} }} @keyframes k {{ to {{ color: red }} }}", ".x {{ animation-name: k }}")]
    public void Grouping_and_nesting_rules_keep_to_the_rule_that_changed(string sheet, string rule)
    {
        var imported = new StylesheetResource(Rules("i"));
        var options = new StyleSourceOptions { BaseUrl = "https://example.test/", Resolver = _ => imported };
        string Text(string extra) => string.Format(System.Globalization.CultureInfo.InvariantCulture, sheet, Rules() + extra);
        var page = new Page($"<style id=s>{Text(string.Empty)}</style>{Body}", options);
        string added = string.Format(System.Globalization.CultureInfo.InvariantCulture, rule);
        page.Style("s").OwnSheet = ElementSheet.FromText(Text("\n" + added));
        AtMost(1, 0, page.Step());
        page.Style("s").OwnSheet = ElementSheet.FromText(Text(string.Empty));
        AtMost(0, 1, page.Step());
    }

    [Fact]
    public void A_style_sheet_that_comes_or_goes_is_the_only_one_read()
    {
        var page = new Page($"<style id=a>{Rules("a")}</style><style id=b>{Rules()}</style>{Body}");
        MutableNode last = page.Head.AppendChild(page.NewStyle(".x { color: red }"));
        AtMost(1, 0, page.Step());
        MutableNode middle = page.Head.InsertBefore(page.NewStyle(".y { color: blue } em { color: red }"), page.Style("b"));
        AtMost(2, 0, page.Step());
        middle.Remove();
        AtMost(0, 2, page.Step());
        last.Remove();
        AtMost(0, 1, page.Step());

        MutableNode document = page.Document.Root;
        document.AdoptedStyleSheets = [ConstructedStyleSheet.Create(Rules("c"))];
        AtMost(Many, 0, page.Step());
        document.AdoptedStyleSheets = [ConstructedStyleSheet.Create(Rules("c") + " b { color: red }")];
        AtMost(1, 0, page.Step());
    }

    [Fact]
    public void A_gather_that_takes_the_same_rules_keeps_their_list_and_its_parsed_media_queries()
    {
        var page = new Page($"<style media='(min-width: 1px)'>{Rules()}</style>{Body}");
        RuleDatabase before = page.Styles.Database;
        page.Head.AppendChild(page.NewStyle("/* no rules */"));
        AtMost(0, 0, page.Step());
        Assert.NotSame(before, page.Styles.Database);
        Assert.Same(before.Rules, page.Styles.Database.Rules);
        Assert.Same(before.ParsedQueries.Values.Single(), page.Styles.Database.ParsedQueries.Values.Single());

        // A rule more, at the end or in front, is a list of its own.
        page.Head.AppendChild(page.NewStyle(".x { color: red }"));
        AtMost(1, 0, page.Step());
        Assert.NotSame(before.Rules, page.Styles.Database.Rules);
        Assert.Equal(before.Rules.Count + 1, page.Styles.Database.Rules.Count);
    }

    [Theory]
    [InlineData(".n { color: red }", 1)]
    [InlineData("@layer a { .r1 { color: red } } :host { color: blue } ::slotted(*) { color: red }", 3)]
    public void A_component_that_comes_or_goes_is_the_only_one_read(string css, int rules)
    {
        var page = new Page($"<style>{Rules()}</style>{Body}");
        for (int i = 0; i < 8; i++)
        {
            page.Component(i % 2 == 0 ? Rules("s", 20) : "@layer z { .r1 { color: green } } :host { display: block }");
            page.Step();
        }

        // Before the others, so that every tree after it changes its place in the document and its rank.
        MutableNode added = page.Component(css);
        AtMost(rules, 0, page.Step());
        added.Remove();
        AtMost(0, rules, page.Step());
    }

    [Fact]
    public void A_component_that_changes_its_sheet_leaves_the_other_trees_alone()
    {
        var page = new Page($"<style>{Rules()}</style>{Body}");
        page.Component(Rules("s", 50));
        page.Step();
        MutableNode host = page.Component(".n { color: red }");
        page.Step();
        MutableNode root = host.ShadowRoot;
        root.AdoptedStyleSheets = [ConstructedStyleSheet.Create(".n { color: red } .r1 { color: blue }")];
        AtMost(1, 0, page.Step());
    }

    // A page that links the same sheets twice and gains a small sheet between the two runs: the large copy stays taken over.
    [Fact]
    public void A_sheet_that_comes_between_copies_of_the_same_sheets_is_the_only_one_read()
    {
        var sheets = new Dictionary<string, string>
        {
            ["https://example.test/big.css"] = Rules(),
            ["https://example.test/small.css"] = Rules("s", 10),
            ["https://example.test/other.css"] = Rules("o", 20),
        };
        var options = new StyleSourceOptions { Resolver = url => sheets.TryGetValue(url, out string? text) ? new StylesheetResource(text) : null };
        static string Link(string name) => $"<link rel=stylesheet href=https://example.test/{name}.css>";
        var page = new Page(Link("big") + Link("big") + Link("small") + Body, options);

        MutableNode MakeLink(string name)
        {
            MutableNode link = page.Document.CreateElement("link");
            link.SetAttribute("rel", "stylesheet");
            link.SetAttribute("href", $"https://example.test/{name}.css");
            return link;
        }

        MutableNode Linked(int at)
        {
            MutableNode n = page.Head.FirstChild;
            for (int i = 0; i < at; i++)
            {
                n = n.NextSibling;
            }

            return n;
        }

        MutableNode second = Linked(1);
        MutableNode between = page.Head.InsertBefore(MakeLink("small"), second);
        AtMost(10, 0, page.Step());

        // With a copy gone, what follows is read again at most once over.
        page.Head.AppendChild(MakeLink("other"));
        page.Step();
        second.Remove();
        page.Step();
        between.Remove();
        page.Step();
    }

    // A style kept from before a change of the sheets was made from the earlier rules' declarations. Making it again from the
    // present ones, with the same values, is no change.
    [Theory]
    [InlineData(":root { --gap: 1px; color: black }")]
    [InlineData("html { margin-top: 1px }")]
    public void An_element_computed_again_after_its_sheet_was_read_again_keeps_its_style(string rule)
    {
        var page = new Page($"<style id=s>{rule}</style>{Body}");
        page.Style("s").OwnSheet = ElementSheet.FromText(rule + " .nothing { color: red }");
        page.Step();

        page.Document.DocumentElement.SetAttribute("aria-busy", "true");
        DocumentCommit commit = page.Document.Commit();
        RestyleResult result = page.Styles.Restyle(commit);

        Assert.Empty(result.RestyledElements);
    }

    [Fact]
    public void Rules_that_change_again_and_again_keep_costing_one_rule_and_nothing_piles_up()
    {
        var page = new Page($"<style id=s>{Rules()}</style>{Body}");
        for (int i = 0; i < 40; i++)
        {
            page.Style("s").OwnSheet = ElementSheet.FromText(Rules() + $"\n.x{i}:hover {{ color: red }}");
            AtMost(1, 1, page.Step());
            MutableNode host = page.Component("@layer a" + i + " { .r1 { color: red } }");
            AtMost(1, 0, page.Step());
            host.Remove();
            AtMost(0, 1, page.Step());
        }

        RuleDatabase db = page.Styles.Database;
        Assert.True(db.Layers.Numbers <= (2 * db.Layers.Count) + 260, $"{db.Layers.Numbers} layer numbers for {db.Layers.Count} layers");
        Assert.True(db.FocusAnchors!.Count <= (2 * db.FocusAnchorIndex!.Count) + 260, $"{db.FocusAnchors.Count} anchors, {db.FocusAnchorIndex.Count} filed");
        Assert.True(db.NextRuleId <= (2 * db.Rules.Count) + 4200);
    }
}
