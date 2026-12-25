using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><see cref="RestyleResult.CustomPropertiesOnly"/>: the restyled elements whose other properties all stayed.</summary>
public class CustomPropertiesOnlyTests
{
    private static (MutableDocument Doc, DocumentStyles Styles) Page(string html)
    {
        var doc = MutableDocument.Parse(html);
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
        styles.ComputeAll();
        return (doc, styles);
    }

    private static string[] Ids(RestyleResult result) =>
        [.. result.CustomPropertiesOnly.Select(i => result.Styles.Document.GetNode(i).GetAttribute("id")).OfType<string>().Order(System.StringComparer.Ordinal)];

    [Fact]
    public void A_root_variable_few_elements_use_lists_all_the_others()
    {
        var rules = new StringBuilder(":root{--v0:black;--v1:green}[data-mode=dark]{--v0:white}");
        var body = new StringBuilder();
        for (int i = 0; i < 40; i++)
        {
            rules.Append(".c").Append(i).Append(" a span{color:var(--v").Append(i % 2).Append(");margin:").Append(i % 5).Append("px}");
            body.Append("<div class='c").Append(i).Append("'><a href=#>item <span>x</span></a><svg width=8 height=8><path d='M0 0h8v8z'/></svg><button>go</button></div>");
        }

        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><html data-mode=light><head><style>" + rules + "</style></head><body>" + body);
        doc.DocumentElement.SetAttribute("data-mode", "dark");
        RestyleResult result = styles.Restyle(doc.Commit());

        // Every element but the 20 spans that show --v0.
        Assert.Equal(result.RestyledElements.Count - 20, result.CustomPropertiesOnly.Count);
        Assert.True(result.CustomPropertiesOnly.Count > 200);
        Assert.Contains(result.Styles.Document.DocumentElement.Index, result.CustomPropertiesOnly);
        Assert.Equal(result.CustomPropertiesOnly.Order(), result.CustomPropertiesOnly);
        Assert.Subset(result.RestyledElements.ToHashSet(), result.CustomPropertiesOnly.ToHashSet());
    }

    [Theory]
    [InlineData("#t{color:var(--v)}", false)]
    [InlineData("#t{margin:var(--m) 3px}", true)]
    [InlineData("#t{border:1px solid var(--v)}", true)]
    [InlineData("#t{font-size:var(--m)}", false)]
    [InlineData("#t{--a:var(--v);color:var(--a)}", false)]
    [InlineData("#t{color:var(--none,var(--v))}", false)]
    [InlineData("#t{color:var(--v);border-top:solid currentcolor}", false)]
    [InlineData("#t{font-size:var(--m);width:2em}", false)]
    [InlineData("#t{width:var(--none,var(--m))}", true)]
    [InlineData("#t{text-indent:var(--m)}", false)]
    [InlineData("#t{writing-mode:var(--w,horizontal-tb)}", false)]
    [InlineData("#t{color:var(--gone,inherit);letter-spacing:var(--l)}", false)]
    public void An_element_that_shows_the_variable_is_not_listed_and_nor_is_what_inherits_from_it(string rule, bool childTakesNothing)
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><html id=root><head><style>:root{--v:black;--m:10px}"
            + "[data-mode=b]{--v:red;--m:30px;--w:vertical-rl;--l:2px}" + rule + "</style></head>"
            + "<body id=body><div id=t><i id=child style='width:3em'>x</i></div><p id=beside>y</p>");
        doc.DocumentElement.SetAttribute("data-mode", "b");
        RestyleResult result = styles.Restyle(doc.Commit());

        string[] expected = childTakesNothing ? ["beside", "body", "child", "root"] : ["beside", "body", "root"];
        Assert.Equal(expected, Ids(result));
    }

    [Fact]
    public void A_change_of_something_else_lists_nothing()
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><style>:root{--v:1}.on{color:red}</style><body><div><p>x</p></div>");
        doc.DocumentElement.LastChild.SetAttribute("class", "on");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.NotEmpty(result.RestyledElements);
        Assert.Empty(result.CustomPropertiesOnly);
    }

    [Fact]
    public void A_new_element_is_not_listed()
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><html><style>:root{--v:1}[data-mode]{--v:2}</style><body id=body><p id=old>x</p>");
        MutableNode added = doc.CreateElement("div");
        added.SetAttribute("id", "added");
        doc.DocumentElement.LastChild.AppendChild(added);
        doc.DocumentElement.SetAttribute("data-mode", "b");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.Equal(["body", "old"], Ids(result));
    }

    [Fact]
    public void Sheets_gathered_again_list_what_kept_its_values()
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><html><head><style>body{color:black}p{margin:0}</style></head><body id=body><div id=a><p id=p>x</p></div>");
        // The body declares what it had by inheritance or as the initial value: its declarations are new, its values are not.
        doc.DocumentElement.FirstChild.FirstChild.SetTextContent("body{color:black;float:none}p{margin:0}");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.False(result.FullRecompute);
        Assert.Equal([result.Styles.Document.GetElementById("body").Index], result.RestyledElements);
        // What is below it keeps its style; the body itself hangs where it did, and is not looked at.
        Assert.Empty(Ids(result));
    }

    [Fact]
    public void Sheets_gathered_again_do_not_list_what_reads_a_changed_value()
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><html><head><style>:root{--v:1}#p{z-index:var(--v)}</style></head><body id=body><p id=p>x</p>");
        doc.DocumentElement.FirstChild.FirstChild.SetTextContent(":root{--v:2}#p{z-index:var(--v)}");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.Equal(["body"], Ids(result));
        Assert.Contains(result.Styles.Document.GetElementById("p").Index, result.RestyledElements);
    }

    [Fact]
    public void A_border_on_body_lists_everything_below_it_but_what_inherits_the_border()
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><style>.i,.i::before{border-top:inherit}.i::before{content:'a'}</style>"
            + "<body id=body><div id=a><p id=p>x <span id=s>y</span></p></div><div id=b class=i><p id=q class=i>z</p><p id=r>w</p></div>"
            + "<div id=c><p id=t class=i>v</p></div>");
        doc.DocumentElement.LastChild.SetAttribute("style", "border-top:2px solid");
        RestyleResult result = styles.Restyle(doc.Commit());

        // b takes the border and q takes it from b; t takes it from c, which has none.
        Assert.Equal(["a", "c", "p", "r", "s", "t"], Ids(result));
        Assert.DoesNotContain(doc.DocumentElement.LastChild, Listed(doc, result));
    }

    [Theory]
    [InlineData("color:red")]
    [InlineData("font-size:20px")]
    [InlineData("writing-mode:vertical-rl")]
    [InlineData("font-weight:bolder")]
    public void What_is_below_a_change_of_something_inherited_is_not_listed(string style)
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><body><div><p>x <span>y</span></p></div>");
        doc.DocumentElement.LastChild.SetAttribute("style", style);
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.NotEmpty(result.RestyledElements);
        Assert.Empty(result.CustomPropertiesOnly);
    }

    private static MutableNode[] Listed(MutableDocument doc, RestyleResult result)
    {
        WorkingSnapshot snapshot = doc.Snapshot();
        return [.. result.CustomPropertiesOnly.Select(i => snapshot.ToMutable(result.Styles.Document.GetNode(i)))];
    }

    private static readonly string[] Declarations =
    [
        "border-top:1px solid", "border-top:2px dashed red", "border-top:inherit", "border:inherit", "border-color:currentcolor", "margin:1em", "margin:inherit",
        "width:inherit", "width:2em", "width:50%", "height:unset", "background-color:currentcolor", "background-color:inherit", "display:flex", "display:inherit",
        "position:absolute", "float:left", "opacity:.5", "opacity:inherit", "all:unset", "all:inherit", "all:revert", "padding:revert", "color:red", "color:inherit",
        "color:currentcolor", "color:unset", "font-size:2em", "font-size:20px", "font-size:inherit", "font-weight:bolder", "font-weight:700", "line-height:2",
        "line-height:2lh", "writing-mode:vertical-rl", "direction:rtl", "text-align:match-parent", "text-align:center", "color-scheme:dark", "--v:1px", "--v:inherit",
        "--w:red", "border-top-width:var(--v)", "outline-color:var(--w,inherit)", "margin-left:var(--none,inherit)", "margin-inline-start:3px", "width:1rem",
    ];

    private static string Random(System.Random random, int count) =>
        string.Join(";", Enumerable.Range(0, count).Select(_ => Declarations[random.Next(Declarations.Length)]));

    [Fact]
    public void Listed_elements_have_every_property_as_before_after_random_changes()
    {
        int listed = 0, alone = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            var random = new System.Random(seed);
            var html = new StringBuilder("<!doctype html><style>");
            for (int i = 0; i < 6; i++)
            {
                html.Append(".c").Append(i).Append('{').Append(Random(random, 1 + random.Next(2))).Append('}');
            }

            html.Append(".c6::before{content:'a';border-top:inherit}</style><body>");
            int open = 0;
            for (int i = 0; i < 40; i++)
            {
                if (open > 0 && random.Next(3) == 0)
                {
                    html.Append("</div>");
                    open--;
                }

                html.Append("<div class='c").Append(random.Next(14)).Append("'>");
                open++;
            }

            (MutableDocument doc, DocumentStyles styles) = Page(html.ToString());
            MutableNode[] nodes = Below(doc.DocumentElement);
            for (int step = 0; step < 8; step++)
            {
                MutableNode target = random.Next(3) == 0 ? (random.Next(2) == 0 ? doc.DocumentElement : doc.DocumentElement.LastChild) : nodes[random.Next(nodes.Length)];
                if (random.Next(3) == 0)
                {
                    target.SetAttribute("class", "c" + random.Next(10));
                }
                else
                {
                    target.SetAttribute("style", Random(random, random.Next(3)));
                }

                DocumentStyles before = styles;
                DocumentCommit commit = doc.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                RestyleResult result = styles.Restyle(commit);
                styles = result.Styles;
                Assert.False(result.FullRecompute);
                listed += result.CustomPropertiesOnly.Count;
                alone += result.CustomPropertiesOnly.Count(i => styles.GetStyle(styles.Document.GetNode(i)).CustomProperties.Count == 0);
                AssertNothingElseDiffers(before, result, "seed " + seed + " step " + step);
            }
        }

        // The check means something only if elements are listed, also ones that have no custom property at all.
        Assert.True(listed > 200, "listed " + listed);
        Assert.True(alone > 60, "without custom properties " + alone);
    }

    private static MutableNode[] Below(MutableNode root)
    {
        var found = new System.Collections.Generic.List<MutableNode>();
        var pending = new System.Collections.Generic.Stack<MutableNode>([root]);
        while (pending.TryPop(out MutableNode node))
        {
            for (MutableNode child = node.FirstChild; !child.IsNull; child = child.NextSibling)
            {
                if (child.LocalName == "div")
                {
                    found.Add(child);
                }

                pending.Push(child);
            }
        }

        return [.. found];
    }

    // Only attributes change, so the elements keep their indices.
    private static void AssertNothingElseDiffers(DocumentStyles before, RestyleResult result, string where)
    {
        foreach (int i in result.CustomPropertiesOnly)
        {
            ComputedStyle old = before.GetStyle(before.Document.GetNode(i)), now = result.Styles.GetStyle(result.Styles.Document.GetNode(i));
            foreach (PropertyInfo property in PropertyTable.All)
            {
                string name = property.Name;
                Assert.True(old.GetComputedValue(name) == now.GetComputedValue(name) && old.IsDeclared(name) == now.IsDeclared(name)
                    && old.IsExplicitInherit(name) == now.IsExplicitInherit(name) && old.GetSpecified(name).Equals(now.GetSpecified(name)),
                    where + " #" + i + " " + name + ": " + old.GetComputedValue(name) + " -> " + now.GetComputedValue(name));
            }
        }
    }
}
