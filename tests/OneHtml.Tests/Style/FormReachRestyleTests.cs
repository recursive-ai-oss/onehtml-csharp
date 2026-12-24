using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Form controls that come, go, move and change state: the restyle compares only what they can reach, however large the page is, and gives the
/// styles of a fresh document.
/// </summary>
public class FormReachRestyleTests
{
    private const string StateRules = "input:checked + label{color:red} input:disabled + label{color:gray} input:focus + label{color:blue} " +
        "input:hover + label{color:lime} input:enabled + label{opacity:.5} li.done input + label{width:1px}";

    private const string ValidityRules = " form:invalid .v{color:red} fieldset:valid > p{color:blue} :default + i{height:2px} input:indeterminate + i{margin:1px}";

    private const string ShadowStyle = "<style>:host(:disabled) b{color:red} :host([data-done]) label{color:gray} :host(:hover){color:red} input:checked + label{color:green}</style>";

    public static TheoryData<string> Pages => new() { "plain", "controls", "form", "shadow" };

    [Theory]
    [MemberData(nameof(Pages))]
    public void One_item_compares_as_many_elements_on_a_large_page_as_on_a_small_one(string page)
    {
        foreach (bool validity in new[] { false, true })
        {
            List<int> small = Journey(page, validity, 20);
            List<int> large = Journey(page, validity, 400);
            Assert.Equal(small, large);
            Assert.All(large, count => Assert.InRange(count, 0, 40));
        }
    }

    // The elements compared by each step: an item with a checkbox and a button comes, gets its box checked and unchecked, its class toggled, and goes.
    private static List<int> Journey(string page, bool validity, int rows)
    {
        var html = new StringBuilder("<!DOCTYPE html><style>" + StateRules + (validity ? ValidityRules : "") + "</style><body>");
        html.Append(page == "form" ? "<form><fieldset><ul id=list></ul>" : "<ul id=list></ul>");
        for (int i = 0; i < rows; i++)
        {
            html.Append(page switch
            {
                "controls" or "form" => "<div><input type=checkbox><label>b</label><button>c</button></div>",
                "shadow" => "<x-item><template shadowrootmode=open>" + ShadowStyle + "<input type=checkbox><label>x</label></template></x-item>",
                _ => "<div><span>a</span><i>c</i></div>",
            });
        }

        MutableDocument doc = MutableDocument.Parse(html.ToString());
        WorkingSnapshot snap = doc.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(snap.Document);
        styles.ComputeAll();
        MutableNode list = doc.GetElementById("list");
        var counts = new List<int>();
        void Step(Action change)
        {
            change();
            DocumentCommit commit = doc.Commit();
            snap = commit.Snapshot;
            styles = styles.Restyle(commit).Styles;
            counts.Add(styles.ComparedElements);
            AssertFresh(styles, page);
        }

        MutableNode Item()
        {
            MutableNode li = doc.CreateElement("li");
            li.SetInnerHtml("<input type=checkbox><label>item</label><button>x</button>");
            list.AppendChild(li);
            return li;
        }

        for (int i = 0; i < 3; i++)
        {
            Step(() => Item());
        }

        MutableNode box = list.FirstChild.FirstChild;
        Step(() => box.SetAttribute("checked", ""));
        Step(() => box.RemoveAttribute("checked"));
        Step(() => list.FirstChild.SetAttribute("class", "done"));
        foreach (bool value in new[] { true, false })
        {
            doc.SetCheckedOverride(box, value);
            styles = styles.WithContext(styles.Context.WithFormState(doc.GetFormStateOverrides(snap)));
            counts.Add(styles.ComparedElements);
            AssertFresh(styles, page + " checked");
        }

        while (!list.FirstChild.IsNull)
        {
            Step(() => list.LastChild.Remove());
        }

        return counts;
    }

    private static void AssertFresh(DocumentStyles styles, string what)
    {
        DocumentStyles fresh = DocumentStyles.Create(styles.Document, styles.Context);
        var stack = new Stack<Node>();
        stack.Push(styles.Document.DocumentElement);
        while (stack.TryPop(out Node e))
        {
            string? diff = styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e));
            Assert.True(diff is null, $"{what}: <{e.LocalName}> #{e.Index} differs in {diff}");
            foreach (Node c in e.Children)
            {
                stack.Push(c);
            }

            if (!e.ShadowRoot.IsNull)
            {
                foreach (Node c in e.ShadowRoot.Children)
                {
                    stack.Push(c);
                }
            }
        }
    }

    [Fact]
    public void A_moved_host_is_styled_for_its_new_ancestors()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><form><input required></form><x-a><template shadowrootmode=open>" +
            "<style>:host-context(form:invalid) b{height:1px}</style><b>b</b></template></x-a>");
        WorkingSnapshot snap = doc.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(snap.Document);
        styles.ComputeAll();

        MutableNode body = doc.DocumentElement.LastChild;
        body.FirstChild.AppendChild(body.LastChild);
        DocumentStyles restyled = styles.Restyle(doc.Commit()).Styles;

        AssertFresh(restyled, "moved");
    }

    private const string Sheet = """
        :checked{color:green} :checked + span{width:1px} :disabled{opacity:.5} :disabled + p{width:2px} :enabled ~ span{height:1px}
        :valid{outline-style:solid} :invalid{display:inline-block} form:valid i{color:red} form:invalid ~ p{color:blue} fieldset:invalid > legend{color:red}
        fieldset:valid ~ div span{width:3px} :default{margin-left:1px} :default + span{margin-top:1px} :indeterminate + span{padding-left:1px}
        option:checked{color:red} select:invalid + span{width:4px} :placeholder-shown + span{width:5px} :required ~ i{height:2px}
        div:has(:checked) p{width:6px} form:has(:invalid) h1{width:7px} body:has(:default) footer{width:8px} :has(> :disabled){letter-spacing:1px}
        x-a:disabled::part(p){width:9px} x-a:invalid + p{width:10px} input:checked ~ x-b::part(p){height:3px}
        """;

    private const string Component = "<template shadowrootmode=open><style>:host(:disabled) b{color:red} :host(:invalid) b{width:1px} :host([data-k]) i{color:red} " +
        ":host-context(form:invalid) b{height:1px} ::slotted(input:checked){width:2px} ::slotted(:disabled){height:2px} input:default + b{margin-left:2px}</style>" +
        "<b part=p>b</b><i>i</i><input type=checkbox><b>c</b><slot></slot></template>";

    private static readonly string[] Fragments =
    [
        "<input type=checkbox>", "<input type=checkbox checked>", "<input type=radio name=g>", "<input type=radio name=g checked>", "<input type=radio name=h required>",
        "<input required>", "<input placeholder=x>", "<input form=f1 required>", "<input type=radio name=g form=f1>", "<button form=f1>b</button>", "<button>b</button>",
        "<input type=submit>", "<legend><input></legend>", "<legend>l</legend>", "<fieldset disabled><legend><input required></legend><input required></fieldset>",
        "<fieldset><input required></fieldset>", "<select required><option value=''>-</option><option>a</option></select>", "<option selected>b</option>",
        "<option value=''>c</option>", "<optgroup disabled><option>d</option></optgroup>", "<textarea required></textarea>", "<form id=f1><input></form>",
        "<div id=f1></div>", "<div><input type=checkbox><span>s</span><p>p</p></div>", "<span>s</span>", "<i>i</i>", "<p>p</p>",
    ];

    private static readonly string[] Attributes = ["checked", "disabled", "required", "value", "id", "form", "type", "name", "selected", "data-k", "dir", "multiple", "placeholder"];

    [Fact]
    public void Random_changes_to_forms_restyle_to_what_a_fresh_document_gets()
    {
        int seeds = int.TryParse(Environment.GetEnvironmentVariable("ONEHTML_FORM_SEEDS"), out int asked) ? asked : 60;
        int first = int.TryParse(Environment.GetEnvironmentVariable("ONEHTML_FORM_FIRST"), out int from) ? from : 0;
        for (int seed = first; seed < first + seeds; seed++)
        {
            var r = new Random(seed);
            string body = "<h1>h</h1><form id=f0><fieldset><legend>l</legend><input required value=1><i>i</i><button>go</button></fieldset><span>s</span><p>p</p></form>" +
                "<form id=f1></form><p>p</p><div><input type=radio name=g><span>s</span><p>p</p></div><fieldset disabled><input></fieldset><i>i</i>" +
                (seed % 2 == 0 ? "<x-a>" + Component + "<input></x-a><p>p</p><x-b>" + Component + "</x-b>" : "") + "<footer>f</footer>";
            MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><style>" + Sheet + "</style><body>" + body);
            WorkingSnapshot snap = doc.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(snap.Document);
            styles.ComputeAll();
            for (int step = 0; step < 30; step++)
            {
                var elements = new List<MutableNode>();
                Collect(doc.DocumentElement.LastChild, elements);
                MutableNode n = elements[r.Next(elements.Count)];
                string what;
                if (r.Next(6) == 0)
                {
                    bool? v = r.Next(3) switch { 0 => null, 1 => true, _ => false };
                    int kind = r.Next(3);
                    what = $"override {kind}={v} on <{n.LocalName}>";
                    if (kind == 0)
                    {
                        doc.SetCheckedOverride(n, v);
                    }
                    else if (kind == 1)
                    {
                        doc.SetDisabledOverride(n, v);
                    }
                    else
                    {
                        doc.SetIndeterminateOverride(n, v);
                    }

                    styles = styles.WithContext(styles.Context.WithFormState(doc.GetFormStateOverrides(snap)));
                }
                else
                {
                    switch (r.Next(6))
                    {
                        case 0 or 1:
                        {
                            string fragment = Fragments[r.Next(Fragments.Length)];
                            what = $"insert {fragment} into <{n.LocalName}>";
                            MutableNode holder = doc.CreateElement("div");
                            holder.SetInnerHtml(fragment);
                            MutableNode made = holder.FirstChild;
                            if (made.IsNull || n.LocalName is "input")
                            {
                                continue;
                            }

                            if (r.Next(2) == 0 && !n.FirstChild.IsNull)
                            {
                                n.InsertBefore(made, n.FirstChild);
                            }
                            else
                            {
                                n.AppendChild(made);
                            }

                            break;
                        }

                        case 2 when elements.Count > 8 && n != elements[0]:
                            what = $"remove <{n.LocalName}>";
                            n.Remove();
                            break;
                        case 3 when n != elements[0]:
                        {
                            MutableNode to = elements[r.Next(elements.Count)];
                            what = $"move <{n.LocalName}> into <{to.LocalName}>";
                            if (to.LocalName == "input" || Holds(n, to))
                            {
                                continue;
                            }

                            to.AppendChild(n);
                            break;
                        }

                        default:
                        {
                            string name = Attributes[r.Next(Attributes.Length)];
                            string value = name switch { "id" or "form" => "f" + r.Next(2), "type" => r.Next(2) == 0 ? "radio" : "text", "name" => "g", "dir" => "auto", _ => r.Next(2) == 0 ? "" : r.Next(9).ToString(CultureInfo.InvariantCulture) };
                            what = $"attribute {name}={value} on <{n.LocalName}>";
                            if (n.HasAttribute(name) && r.Next(2) == 0)
                            {
                                n.RemoveAttribute(name);
                            }
                            else
                            {
                                n.SetAttribute(name, value);
                            }

                            break;
                        }
                    }

                    DocumentCommit commit = doc.Commit();
                    if (commit.IsEmpty)
                    {
                        continue;
                    }

                    snap = commit.Snapshot;
                    styles = styles.Restyle(commit).Styles;
                }

                if (Environment.GetEnvironmentVariable("ONEHTML_FORM_TRACE") is not null)
                {
                    Console.Error.WriteLine($"{step} {what}");
                }

                AssertFresh(styles, $"seed {seed} step {step} {what}");
            }
        }
    }

    private static bool Holds(MutableNode outer, MutableNode inner)
    {
        for (MutableNode p = inner; !p.IsNull; p = p.Parent)
        {
            if (p == outer)
            {
                return true;
            }
        }

        return false;
    }

    private static void Collect(MutableNode n, List<MutableNode> into)
    {
        into.Add(n);
        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element)
            {
                Collect(c, into);
            }
        }
    }
}
