using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A page built from components: open and closed shadow trees with slots, tree-scoped <c>@keyframes</c> and <c>@layer</c>s of their
/// own. Inserting and removing nodes, hosts included, renumbers the shadow roots and must still restyle only what the change reaches.
/// </summary>
public class ComponentRestyleTests
{
    private const string CardStyle = """
        <style>@layer base, theme; @layer theme { p { color: green } } @layer base { p { color: red } }
        @keyframes spin { to { opacity: 0 } } .in { animation-name: spin } .in + .in { margin-top: 1px } .wrap:has(.hot) { padding-top: 2px }
        :host { display: block } ::slotted(span) { font-weight: bold } slot { display: block }</style>
        """;

    private const string Card = "<template shadowrootmode=open>" + CardStyle + "<div class=wrap><p class=in>a</p><slot></slot></div></template><span>s</span>";

    private static string Page() => "<!DOCTYPE html><html><head><style>@layer a, b; @layer b { .x { color: red } } @layer a { .x { color: blue } } "
        + "@keyframes fade { to { opacity: 0 } } .app .item { margin-left: 3px } .item + .item { margin-right: 4px } x-card::part(t) { color: gray }</style></head>"
        + "<body><div class=app><ul><li class=item>1</li><li class=item>2</li></ul><x-card id=one>" + Card + "</x-card>"
        + "<x-card id=two>" + Card.Replace("shadowrootmode=open", "shadowrootmode=closed") + "</x-card><p class=x>end</p></div>"
        + string.Concat(Enumerable.Repeat("<div class=filler><p>filler</p></div>", 30)) + "</body></html>";

    private sealed class Session
    {
        public readonly MutableDocument Doc = MutableDocument.Parse(Page());
        public DocumentStyles Styles;

        public Session()
        {
            Styles = DocumentStyles.Create(Doc.Snapshot().Document);
            Styles.ComputeAll();
        }

        public MutableNode App => Doc.DocumentElement.LastChild.FirstChild;

        public MutableNode Host(string id) => Doc.GetElementById(id);

        public List<MutableNode> Elements()
        {
            var all = new List<MutableNode>();
            var stack = new Stack<MutableNode>();
            stack.Push(Doc.DocumentElement);
            while (stack.Count > 0)
            {
                MutableNode n = stack.Pop();
                if (n.Kind == NodeKind.Element)
                {
                    all.Add(n);
                }

                for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    stack.Push(c);
                }

                if (!n.ShadowRoot.IsNull)
                {
                    stack.Push(n.ShadowRoot);
                }
            }

            return all;
        }

        // Commits, restyles, and holds the result to a fresh compute: every element's style and keyframes.
        public RestyleResult Restyle(string what)
        {
            DocumentCommit commit = Doc.Commit();
            RestyleResult result = Styles.Restyle(commit);
            Assert.False(result.FullRecompute, what + ": " + result.Reason);
            Assert.Equal(FullRecomputeReason.None, result.Reason);
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
            foreach (MutableNode n in Elements())
            {
                Node e = commit.Snapshot.ToNode(n);
                ComputedStyle mine = result.Styles.GetStyle(e), theirs = fresh.GetStyle(e);
                string? diff = mine.FirstComputedDifference(theirs);
                Assert.True(diff is null, $"{what}: <{e.LocalName} class='{e.GetAttribute("class")}'> #{e.Index} differs in {diff}");
                Assert.Equal(fresh.GetAnimationKeyframes(theirs).Count(k => k is not null), result.Styles.GetAnimationKeyframes(mine).Count(k => k is not null));
            }

            Styles = result.Styles;
            return result;
        }
    }

    private static MutableNode Element(MutableDocument doc, string name, string @class)
    {
        MutableNode e = doc.CreateElement(name);
        e.SetAttribute("class", @class);
        return e;
    }

    [Fact]
    public void Inserts_and_removals_around_and_inside_shadow_trees_restyle_narrowly()
    {
        var s = new Session();
        MutableNode list = s.App.FirstChild;

        list.AppendChild(Element(s.Doc, "li", "item"));
        RestyleResult r = s.Restyle("append to a list before the hosts");
        Assert.Empty(r.ChangedKeyframes);
        Assert.InRange(r.RestyledElements.Count, 0, 4);

        s.App.InsertBefore(Element(s.Doc, "p", "x"), s.App.FirstChild);
        Assert.InRange(s.Restyle("insert before everything").RestyledElements.Count, 0, 4);

        list.FirstChild.Remove();
        Assert.InRange(s.Restyle("remove").RestyledElements.Count, 0, 4);

        foreach (string id in new[] { "one", "two" })
        {
            MutableNode wrap = s.Host(id).ShadowRoot.LastChild;
            wrap.InsertBefore(Element(s.Doc, "p", "in hot"), wrap.FirstChild);
            Assert.InRange(s.Restyle("insert inside " + id).RestyledElements.Count, 0, 6);
            wrap.FirstChild.Remove();
            Assert.InRange(s.Restyle("remove inside " + id).RestyledElements.Count, 0, 6);
        }

        s.Host("one").AppendChild(Element(s.Doc, "span", "late"));
        Assert.InRange(s.Restyle("append a slotted child").RestyledElements.Count, 0, 4);

        // Elements move between trees, and back.
        MutableNode moved = list.FirstChild;
        s.Host("one").ShadowRoot.LastChild.AppendChild(moved);
        s.Restyle("move into a shadow tree");
        list.AppendChild(moved);
        s.Restyle("move out of a shadow tree");
    }

    [Fact]
    public void Adding_and_removing_hosts_with_their_own_sheets_keeps_the_others()
    {
        var s = new Session();
        for (int i = 0; i < 3; i++)
        {
            MutableNode host = s.Doc.CreateElement("x-card");
            s.App.InsertBefore(host, s.Host("one"));
            MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
            MutableNode style = s.Doc.CreateElement("style");
            style.SetTextContent("@layer one, two; @layer two { b { color: red } } @keyframes spin { to { opacity: .5 } } b { animation-name: spin } :host { display: flex }");
            root.AppendChild(style);
            root.AppendChild(s.Doc.CreateElement("b"));
            RestyleResult added = s.Restyle("add a host " + i);
            Assert.InRange(added.RestyledElements.Count, 0, 10);
        }

        s.Host("one").Remove();
        Assert.InRange(s.Restyle("remove a host").RestyledElements.Count, 0, 8);
        s.App.FirstChild.Remove();
        s.Restyle("remove the list");
    }

    [Fact]
    public void A_class_change_and_an_insert_in_one_commit_match_the_shadow_sheet_where_its_root_now_is()
    {
        var s = new Session();
        MutableNode wrap = s.Host("two").ShadowRoot.LastChild;
        wrap.FirstChild.SetAttribute("class", "in hot");
        s.App.InsertBefore(Element(s.Doc, "div", "y"), s.App.FirstChild);
        RestyleResult r = s.Restyle("class and insert");
        Assert.InRange(r.RestyledElements.Count, 0, 6);
    }

    [Fact]
    public void Random_edits_in_and_between_the_trees_restyle_to_what_a_fresh_document_gets()
    {
        string[] classes = ["item", "x", "in", "hot", "wrap", "app"];
        for (int seed = 0; seed < 40; seed++)
        {
            var r = new Random(seed);
            var s = new Session();
            for (int step = 0; step < 30; step++)
            {
                var what = new List<string>();
                for (int i = r.Next(4) == 0 ? 3 : 1; i > 0; i--)
                {
                    List<MutableNode> all = [.. s.Elements().Where(e => e.LocalName is not ("html" or "head" or "body" or "style") && e.Parent.LocalName != "head")];
                    MutableNode n = all[r.Next(all.Count)], other = all[r.Next(all.Count)];
                    switch (r.Next(6))
                    {
                        case 0:
                            string c = classes[r.Next(classes.Length)];
                            n.ClassList.Toggle(c);
                            what.Add("toggle " + c + " on " + n.LocalName);
                            break;
                        case 1:
                            n.AppendChild(Element(s.Doc, r.Next(2) == 0 ? "p" : "span", classes[r.Next(classes.Length)]));
                            what.Add("append to " + n.LocalName);
                            break;
                        case 2 when !n.Parent.IsNull && !n.Parent.IsShadowRoot:
                            n.Parent.InsertBefore(Element(s.Doc, "li", "item"), n);
                            what.Add("insert before " + n.LocalName);
                            break;
                        case 3:
                            n.Remove();
                            what.Add("remove " + n.LocalName);
                            break;
                        case 4 when !Contains(n, other):
                            other.AppendChild(n);
                            what.Add("move " + n.LocalName + " into " + other.LocalName);
                            break;
                        default:
                            n.SetAttribute("part", r.Next(2) == 0 ? "t" : "u");
                            what.Add("part on " + n.LocalName);
                            break;
                    }

                    if (s.Elements().Count < 12)
                    {
                        break;
                    }
                }

                if (s.Elements().Count < 12)
                {
                    break;
                }

                if (s.Doc.Snapshot().Document != s.Styles.Document)
                {
                    s.Restyle($"seed {seed} step {step} [{string.Join("; ", what)}]");
                }
            }
        }
    }

    // Whether the node is, or holds (shadow trees included), the other one.
    private static bool Contains(MutableNode node, MutableNode other)
    {
        for (MutableNode p = other; !p.IsNull; p = p.IsShadowRoot ? p.Host : p.Parent)
        {
            if (p == node)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void An_append_beside_a_shadow_tree_with_keyframes_is_incremental()
    {
        MutableDocument document = MutableDocument.Parse("<!doctype html><body><div><template shadowrootmode=open><style>@keyframes k{to{opacity:0}}</style><span>x</span></template></div><ul id=list><li>a</li></ul>");
        WorkingSnapshot from = document.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(from.Document, options: from.Source.CreateStyleSourceOptions(from, null));
        styles.ComputeAll();
        document.GetElementById("list").AppendChild(document.CreateElement("li"));
        DocumentCommit commit = document.Commit();
        RestyleResult result = styles.Restyle(commit);

        Assert.False(result.FullRecompute, result.Reason.ToString());
        Assert.Empty(result.RestyledElements);
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
        foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
        {
            Assert.Null(result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
        }
    }

    [Theory]
    [InlineData("@layer a, b; @layer a { p { color: red } } @layer b { p { color: green } }", "@layer b, a; @layer a { p { color: red } } @layer b { p { color: green } }")]
    [InlineData("@property --w { syntax: '<length>'; inherits: false; initial-value: 1px }", "")]
    [InlineData("@property --w { syntax: '<length>'; inherits: false; initial-value: 1px }", "@property --w { syntax: '<length>'; inherits: false; initial-value: 2px }")]
    public void A_sheet_change_that_any_style_can_depend_on_is_compared_in_place(string before, string after)
    {
        const string Rules = " p { margin-top: var(--w, 7px) } p::before { content: 'a'; width: var(--w, 3px) } i { color: blue }";
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><style>" + before + Rules + "</style><div><p>x</p></div><i>y</i>");
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        styles.ComputeAll();
        doc.DocumentElement.FirstChild.FirstChild.SetTextContent(after + Rules);
        DocumentCommit commit = doc.Commit();
        RestyleResult r = styles.Restyle(commit);

        Assert.False(r.FullRecompute, r.Reason.ToString());
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
        var listed = new HashSet<int>(r.RestyledElements);
        foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
        {
            ComputedStyle old = styles.GetStyle(styles.Document.GetNode(e.Index)), now = fresh.GetStyle(e);
            Assert.Null(r.Styles.GetStyle(e).FirstComputedDifference(now));
            Assert.True(listed.Contains(e.Index) || old.FirstComputedDifference(now) is null, e.LocalName);
            if (e.LocalName == "p")
            {
                Assert.Contains(e.Index, listed);
                Assert.Equal(fresh.GetPseudoStyle(e, PseudoElementKind.Before)!.GetPropertyValue("width"), r.Styles.GetPseudoStyle(e, PseudoElementKind.Before)!.GetPropertyValue("width"));
            }
        }
    }

    [Theory]
    [InlineData("@property --w { syntax: '<length>'; inherits: false; initial-value: 1px }")]
    [InlineData("@property --w { syntax: '<length>'; inherits: true; initial-value: 1px }")]
    [InlineData("@property --w { syntax: '*'; inherits: false }")]
    [InlineData("@property --c { syntax: '<color>'; inherits: false; initial-value: transparent }")]
    public void Added_registrations_are_restyled_and_compared_with_the_styles_before(string added)
    {
        const string Sheet = "div { --w: 2em; --c: red } p { margin-top: var(--w, 0); color: var(--c, blue) } p::before { content: 'a'; width: var(--w, 3px) }";
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><style>" + Sheet + "</style><div><p>x</p></div><p>y</p><input><span style='--w: 5px'>z</span>");
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        styles.ComputeAll();
        doc.DocumentElement.FirstChild.FirstChild.SetTextContent(added + " " + Sheet);
        DocumentCommit commit = doc.Commit();
        RestyleResult r = styles.Restyle(commit);

        Assert.False(r.FullRecompute, r.Reason.ToString());
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
        var customOnly = new HashSet<int>(r.CustomPropertiesOnly);
        var listed = new HashSet<int>(r.RestyledElements);
        foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
        {
            ComputedStyle before = styles.GetStyle(styles.Document.GetNode(e.Index)), after = r.Styles.GetStyle(e);
            Assert.Contains(e.Index, listed);
            Assert.Null(after.FirstComputedDifference(fresh.GetStyle(e)));
            Assert.Equal(fresh.GetStyle(e).CustomProperties.OrderBy(p => p.Key, StringComparer.Ordinal), after.CustomProperties.OrderBy(p => p.Key, StringComparer.Ordinal));
            if (customOnly.Contains(e.Index))
            {
                Assert.Null(before.FirstDifference(after) is { } name && !name.StartsWith("--", StringComparison.Ordinal) ? name : null);
            }

            if (e.LocalName == "p")
            {
                Assert.Equal(fresh.GetPseudoStyle(e, PseudoElementKind.Before)!.GetPropertyValue("width"), r.Styles.GetPseudoStyle(e, PseudoElementKind.Before)!.GetPropertyValue("width"));
            }
        }
    }

    [Fact]
    public void A_layer_order_change_inside_a_shadow_tree_is_compared_in_place()
    {
        var s = new Session();
        s.Host("one").ShadowRoot.FirstChild.SetTextContent("@layer theme, base; @layer theme { p { color: green } } @layer base { p { color: red } }");
        DocumentCommit commit = s.Doc.Commit();
        RestyleResult r = s.Styles.Restyle(commit);
        Assert.False(r.FullRecompute, r.Reason.ToString());
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, s.Doc.CreateStyleSourceOptions(commit.Snapshot));
        foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
        {
            Assert.Null(r.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
        }
    }

    [Fact]
    public void Another_quirks_mode_and_a_missing_node_map_recompute_and_say_why()
    {
        Document standard = Document.Parse("<!DOCTYPE html><p>x</p>"), quirks = Document.Parse("<p>x</p>");
        DocumentStyles styles = DocumentStyles.Create(standard);

        RestyleResult noMap = styles.Restyle(quirks, new StyleChange());
        Assert.Equal(FullRecomputeReason.NoNodeMap, noMap.Reason);
        Assert.True(noMap.FullRecompute);

        int[] gone = [.. Enumerable.Repeat(-1, standard.NodeCount)];
        RestyleResult mode = styles.Restyle(quirks, new StyleChange { OldToNew = gone, SheetsChanged = true });
        Assert.Equal(FullRecomputeReason.QuirksModeChanged, mode.Reason);
    }

    [Fact]
    public void Live_styles_start_from_the_styles_already_computed()
    {
        MutableDocument doc = MutableDocument.Parse(Page());
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        doc.DocumentElement.FirstChild.FirstChild.SetTextContent("@layer b, a; .x { color: red }");
        DocumentCommit commit = doc.Commit();
        RestyleResult r = styles.Restyle(commit);
        r.Styles.ComputeAll();

        LiveDocumentStyles live = LiveDocumentStyles.Create(r.Styles);
        foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
        {
            Assert.Same(r.Styles.GetStyle(e), live.GetStyle(e));
        }
    }
}
