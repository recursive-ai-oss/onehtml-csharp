using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Tests.Events;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// State read across a shadow boundary (<c>::slotted()</c>, <c>::part()</c>, <c>:host()</c>, <c>:host-context()</c>): restyled styles equal
/// freshly computed ones after form state and interaction changes, and only what the change can reach is compared.
/// </summary>
public class ScopedFormStateTests
{
    private const string Body = """
        <form id=f><fieldset id=fs><div id=w class=w><x-h id=h><template shadowrootmode=open><style>SHADOW</style>
        <input type=checkbox id=s><div class=panel><slot></slot></div><p part=p id=pt><span>t</span></p><input type=checkbox part=c id=pc></template>
        <input type=checkbox id=i class=in><span id=sp><input id=inner type=checkbox></span><fieldset id=ifs><input id=ii></fieldset></x-h></div></fieldset></form>
        """;

    private static readonly string[] Ids = ["i", "inner", "s", "pc", "fs", "ifs", "f", "ii"];

    public static TheoryData<string, bool> Rules()
    {
        var data = new TheoryData<string, bool>();
        foreach (string css in new[]
        {
            "::slotted(input:checked){margin-left:9px}",
            "::slotted(:checked){margin-left:9px}",
            "::slotted(:disabled){margin-left:9px}",
            "::slotted(input:checked)::before{content:'x'}",
            "::slotted(:has(:checked)){margin-left:9px}",
            "::slotted(:invalid){margin-left:9px}",
            "input:checked ~ .panel slot::slotted(*){margin-left:9px}",
            "input:checked ~ .panel slot::slotted(*)::after{content:'x'}",
            ".panel:has(~ #pc:checked) slot::slotted(span){margin-left:9px}",
            "#s:checked + div > slot::slotted(span){margin-left:9px}",
            ":nth-child(1 of :checked) ~ .panel slot::slotted(span){margin-left:9px}",
            ":host(:has(#inner:checked)) slot::slotted(input){margin-left:9px}",
            ":host(:has(input:checked)){margin-left:9px}",
            ":host(:has(#s:checked))::before{content:'x'}",
            ":host(:has(input:disabled)){margin-left:9px}",
            ":host-context(fieldset:disabled) p{margin-left:9px}",
            ":host-context(fieldset:disabled){margin-left:9px}",
            ":host-context(fieldset:disabled) slot::slotted(*){margin-left:9px}",
            ":host-context(form:invalid) slot::slotted(span){margin-left:9px}",
            ":host-context(form:invalid) p{margin-left:9px}",
            ":host-context(:has(.in:checked)) p{margin-left:9px}",
            ":host-context(.w:hover) p{margin-left:9px}",
            ":host-context(.w:hover){margin-left:9px}",
            ":host-context(.w:hover) slot::slotted(span){margin-left:9px}",
            "::slotted(:hover){margin-left:9px}",
            "::slotted(:paused){margin-left:9px}",
            ":host(:has(:paused)){margin-left:9px}",
            ":host(:muted) p{margin-left:9px}",
            "::slotted(:is(fieldset:disabled *)){margin-left:9px}",
            "::slotted(:not(:has(~ :checked))){margin-left:9px}",
        })
        {
            data.Add(css, false);
        }

        foreach (string css in new[]
        {
            "x-h::part(c):checked{margin-left:9px}",
            "x-h::part(c):paused{margin-left:9px}",
            "x-h > input:paused{margin-left:9px} x-h:paused > span{margin-left:8px}",
            "x-h:paused::part(p){margin-left:9px}",
            "x-h::part(c):checked::after{content:'x'}",
            "form:has(:checked) x-h::part(p){margin-left:9px}",
            "fieldset:disabled x-h::part(p){margin-left:9px}",
            "x-h:has(.in:checked)::part(p){margin-left:9px}",
            "div:has(> x-h > :checked)::before{content:'x'} .w:has(#inner:checked) > x-h::part(p)::before{content:'y'}",
        })
        {
            data.Add(css, true);
        }

        return data;
    }

    private static string Page(string css, bool outer) =>
        "<!DOCTYPE html><html><head><style>" + (outer ? css : "") + "</style></head><body>" + Body.Replace("SHADOW", outer ? "" : css) + "</body></html>";

    private static IEnumerable<Node> Every(Document doc)
    {
        var stack = new Stack<Node>();
        stack.Push(doc.DocumentElement);
        while (stack.TryPop(out Node n))
        {
            yield return n;
            foreach (Node c in n.Children)
            {
                stack.Push(c);
            }

            if (!n.ShadowRoot.IsNull)
            {
                foreach (Node c in n.ShadowRoot.Children)
                {
                    stack.Push(c);
                }
            }
        }
    }

    private static Node ById(Document doc, string id) => Every(doc).First(e => e.GetAttribute("id") == id);

    private static List<FormStateChange[]> Script(Document doc)
    {
        var steps = new List<FormStateChange[]>();
        foreach (string id in new[] { "i", "inner", "s", "pc" })
        {
            Node e = ById(doc, id);
            steps.Add([FormStateChange.Checked(e, true)]);
            steps.Add([FormStateChange.Checked(e, false)]);
        }

        foreach (string id in new[] { "fs", "i", "ifs" })
        {
            steps.Add([FormStateChange.Disabled(ById(doc, id), true)]);
            steps.Add([FormStateChange.Disabled(ById(doc, id), false)]);
        }

        foreach (string id in new[] { "i", "pc", "h" })
        {
            steps.Add([FormStateChange.Paused(ById(doc, id), true)]);
            steps.Add([FormStateChange.Muted(ById(doc, id), true)]);
            steps.Add([FormStateChange.Paused(ById(doc, id), false), FormStateChange.Muted(ById(doc, id), false)]);
        }

        foreach (string id in Ids.Where(x => x is "i" or "ii" or "s"))
        {
            steps.Add([FormStateChange.Valid(ById(doc, id), false)]);
            steps.Add([FormStateChange.Valid(ById(doc, id), true)]);
        }

        return steps;
    }

    private static string Differences(Document doc, DocumentStyles fresh, System.Func<Node, ComputedStyle> style, System.Func<Node, PseudoElementKind, ComputedStyle?> pseudo)
    {
        var found = new List<string>();
        foreach (Node e in Every(doc))
        {
            if (style(e).FirstComputedDifference(fresh.GetStyle(e)) is { } p)
            {
                found.Add($"{e.LocalName}#{e.GetAttribute("id")} {p}");
            }

            foreach (PseudoElementKind kind in new[] { PseudoElementKind.Before, PseudoElementKind.After })
            {
                ComputedStyle? a = pseudo(e, kind), b = fresh.GetPseudoStyle(e, kind);
                if ((a is null) != (b is null) || (a is not null && a.FirstComputedDifference(b!) is not null))
                {
                    found.Add($"{e.LocalName}#{e.GetAttribute("id")}::{kind}");
                }
            }
        }

        return string.Join(", ", found);
    }

    private static List<int> Moved(Document doc, DocumentStyles before, DocumentStyles after) =>
        [.. Every(doc).Where(e => before.GetStyle(e).FirstComputedDifference(after.GetStyle(e)) is not null).Select(e => e.Index).Order()];

    private static IEnumerable<Node> Above(Node e)
    {
        for (Node a = e.FlatParent; !a.IsNull; a = a.FlatParent)
        {
            yield return a;
        }
    }

    private static void CheckLive(LiveDocumentStyles live, DocumentStyles before, DocumentStyles fresh, string step)
    {
        Document doc = fresh.Document;
        string differs = Differences(doc, fresh, live.GetStyle, live.GetPseudoStyle);
        Assert.True(differs.Length == 0, step + differs);
        int[] listed = live.ChangedElementIndices.ToArray();
        List<int> moved = Moved(doc, before, fresh);
        // A listed element has another value, or inherits from one that does and so has a new style with the same values.
        Assert.True(
            moved.All(listed.Contains) && listed.All(i => moved.Contains(i) || Above(doc.GetNode(i)).Any(a => moved.Contains(a.Index))),
            $"{step}changed [{string.Join(",", moved)}] listed [{string.Join(",", listed)}]");
        DocumentStyles snapshot = live.ToSnapshot();
        Assert.Equal("", Differences(doc, fresh, snapshot.GetStyle, snapshot.GetPseudoStyle));
    }

    [Theory]
    [InlineData("::slotted(:checked){color:red}", 1)]
    [InlineData("::slotted(:hover){color:red}", 0)]
    [InlineData(":host(:has(:checked)) p{color:red}", 0)]
    [InlineData(":host(:has(:checked)){color:red}", 1)]
    [InlineData("input:checked ~ slot::slotted(*){color:red}", 3)]
    [InlineData("slot:has(:checked)::slotted(*){color:red}", 3)]
    public void A_ticked_box_compares_only_what_it_reaches(string css, int most)
    {
        const int Components = 200;
        string component = "<x-h><template shadowrootmode=open><style>" + css + "</style><slot></slot></template><input type=checkbox><i></i><b></b></x-h>";
        Document doc = Document.Parse("<!DOCTYPE html><body>" + string.Concat(Enumerable.Repeat(component, Components)));
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        Node box = Every(doc).First(e => e.LocalName == "input");
        int before = RestyleWork.Compared;
        live.ApplyFormState([FormStateChange.Checked(box, true)]);
        Assert.InRange(RestyleWork.Compared - before, 0, most);
        Assert.Equal("", Differences(doc, DocumentStyles.Create(doc, live.GetContext()), live.GetStyle, live.GetPseudoStyle));
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Live_and_derived_styles_follow_form_state(string css, bool outer)
    {
        Document doc = Document.Parse(Page(css, outer));
        DocumentStyles start = DocumentStyles.Create(doc);
        start.ComputeAll();
        LiveDocumentStyles live = LiveDocumentStyles.Create(start);
        Assert.Equal("", Differences(doc, start, live.GetStyle, live.GetPseudoStyle));
        DocumentStyles before = start;
        int step = 0;
        foreach (FormStateChange[] changes in Script(doc))
        {
            step++;
            live.ApplyFormState(changes);
            DocumentStyles fresh = DocumentStyles.Create(doc, live.GetContext());
            CheckLive(live, before, fresh, $"step {step}: ");
            DocumentStyles derived = before.WithContext(live.GetContext());
            string differs = Differences(doc, fresh, derived.GetStyle, derived.GetPseudoStyle);
            Assert.True(differs.Length == 0, $"WithContext step {step} {changes[0].Kind} {changes[0].Value} {changes[0].Element.GetAttribute("id")}: {differs}");
            before = fresh;
        }
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Live_styles_follow_the_hover(string css, bool outer)
    {
        Document doc = Document.Parse(Page(css, outer));
        DocumentStyles before = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(before);
        foreach (string id in new[] { "i", "w", "pt", "fs", "sp" })
        {
            live.ApplyState(ElementStateChange.Hover(ById(doc, id)));
            DocumentStyles fresh = DocumentStyles.Create(doc, live.GetContext());
            CheckLive(live, before, fresh, id + ": ");
            before = fresh;
        }
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Restyle_follows_form_state(string css, bool outer)
    {
        MutableDocument d = MutableDocument.Parse(Page(css, outer));
        WorkingSnapshot snap = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snap.Document, null, d.CreateStyleSourceOptions(snap));
        styles.ComputeAll();
        foreach ((string id, FormStateKind kind, bool value) in new[]
        {
            ("i", FormStateKind.Checked, true), ("inner", FormStateKind.Checked, true), ("s", FormStateKind.Checked, true), ("pc", FormStateKind.Checked, true),
            ("i", FormStateKind.Checked, false), ("fs", FormStateKind.Disabled, true), ("fs", FormStateKind.Disabled, false),
            ("ii", FormStateKind.Valid, false), ("ii", FormStateKind.Valid, true), ("s", FormStateKind.Checked, false),
            ("i", FormStateKind.Paused, true), ("pc", FormStateKind.Paused, true), ("h", FormStateKind.Paused, true), ("h", FormStateKind.Muted, true),
            ("i", FormStateKind.Paused, false), ("h", FormStateKind.Paused, false),
        })
        {
            MutableNode node = EV.In(d, id);
            d.SetFormState(node, kind, value);
            DocumentCommit commit = d.Commit();
            styles = styles.Restyle(commit.Changes, snap, commit.Snapshot).Styles;
            snap = commit.Snapshot;
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, styles.Context, d.CreateStyleSourceOptions(commit.Snapshot));
            Assert.Equal("", Differences(commit.Snapshot.Document, fresh, styles.GetStyle, styles.GetPseudoStyle));
        }
    }
}
