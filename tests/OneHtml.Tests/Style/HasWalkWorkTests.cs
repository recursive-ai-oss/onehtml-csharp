using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>What finding the reach of <c>:has()</c> rules steps over, and that what it leaves out changes no style.</summary>
public class HasWalkWorkTests
{
    private const int Items = 1000;

    // The nodes a restyle steps over when every item of a long list comes to be beside a change.
    private static int Climbed(string css)
    {
        var html = new StringBuilder("<!doctype html><style>").Append(css).Append("</style><ul id=u><li class=first></li>");
        for (int i = 0; i < Items; i++)
        {
            html.Append("<li></li>");
        }

        MutableDocument m = MutableDocument.Parse(html.Append("</ul>").ToString());
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode list = m.GetElementById("u");
        list.InsertBefore(m.CreateElement("li"), list.FirstChild);
        RestyleWork.Climbed = 0;
        styles.Restyle(m.Commit());
        return RestyleWork.Climbed;
    }

    [Fact]
    public void Earlier_siblings_are_stepped_over_once_however_many_elements_changed()
    {
        int climbed = Climbed("li:has(+ li.x) { color: red } li:first-child ~ li { top: 0 }");

        Assert.InRange(climbed, 1, 6 * Items);
    }

    // The bytes a change of an attribute no rule reads costs, with a number of :has() rules, each with an anchor of its own.
    private static long Allocated(int rules)
    {
        var css = new StringBuilder();
        for (int i = 0; i < rules; i++)
        {
            css.Append(".a").Append(i).Append(":has(.b").Append(i).Append(") { color: red }");
        }

        MutableDocument m = MutableDocument.Parse("<!doctype html><style>" + css + "</style><div class=a1><p id=p class=b1></p></div>");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        long least = long.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            m.GetElementById("p").SetAttribute("title", i % 2 == 0 ? "x" : "y");
            DocumentCommit commit = m.Commit();
            long before = GC.GetAllocatedBytesForCurrentThread();
            styles = styles.Restyle(commit).Styles;
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return least;
    }

    [Fact]
    public void A_change_no_has_rule_can_notice_costs_the_same_however_many_there_are()
    {
        long one = Allocated(2), many = Allocated(1000);

        Assert.True(many - one < 2000, one + " bytes with 2 rules, " + many + " with 1000");
    }

    // The bytes a restyle costs when one item is put into a list and taken out again, with a number of positional selectors of which some
    // can move with it.
    private static long AllocatedByInsert(int rules)
    {
        var css = new StringBuilder("nav:first-child { top: 0 }");
        for (int i = 0; i < rules; i++)
        {
            css.Append("li.c").Append(i).Append(":first-child, li:nth-child(").Append(i + 2).Append(") { color: red }");
        }

        MutableDocument m = MutableDocument.Parse("<!doctype html><style>" + css + "</style><ul id=u><li></li><li></li></ul>");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode list = m.GetElementById("u");
        long least = long.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            MutableNode item = list.AppendChild(m.CreateElement("li"));
            DocumentCommit commit = m.Commit();
            long before = GC.GetAllocatedBytesForCurrentThread();
            styles = styles.Restyle(commit).Styles;
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            item.Remove();
            styles = styles.Restyle(m.Commit()).Styles;
        }

        return least;
    }

    [Fact]
    public void The_selectors_a_change_can_move_are_indexed_once()
    {
        long few = AllocatedByInsert(2), many = AllocatedByInsert(1000);

        Assert.True(many - few < 40000, few + " bytes with 2 rules, " + many + " with 1000");
    }

    [Fact]
    public void Subtrees_beside_a_change_are_not_compared_for_has_rules_whose_anchors_are_inside_them()
    {
        var html = new StringBuilder("<!doctype html><style>li:first-child b { top: 0 } li ~ li b { top: 0 } li:has(.y) b { color: red }</style><ul id=u>");
        for (int i = 0; i < Items; i++)
        {
            html.Append("<li><b></b></li>");
        }

        MutableDocument m = MutableDocument.Parse(html.Append("</ul>").ToString());
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode list = m.GetElementById("u");
        list.InsertBefore(m.CreateElement("li"), list.FirstChild);
        DocumentStyles after = styles.Restyle(m.Commit()).Styles;

        Assert.InRange(after.ComparedElements, 0, 100);
    }

    [Fact]
    public void Subtrees_beside_a_change_are_not_compared_for_selectors_that_read_their_subjects_position()
    {
        var html = new StringBuilder("<!doctype html><style>nav:first-child a { top: 0 } li:nth-child(odd) { color: red } li + li { left: 0 }</style><ul id=u>");
        for (int i = 0; i < Items; i++)
        {
            html.Append("<li><b></b><b></b><b></b></li>");
        }

        MutableDocument m = MutableDocument.Parse(html.Append("</ul>").ToString());
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode list = m.GetElementById("u");
        list.InsertBefore(m.CreateElement("li"), list.FirstChild);
        RestyleWork.Compared = 0;
        styles.Restyle(m.Commit());

        Assert.InRange(RestyleWork.Compared, Items / 2, Items + 100);
    }

    [Fact]
    public void Only_siblings_a_selector_can_read_the_position_of_are_looked_into()
    {
        var html = new StringBuilder("<!doctype html><style>li.x:first-child b { color: red } li ~ li { top: 0 }</style><ul id=u>");
        for (int i = 0; i < Items; i++)
        {
            html.Append("<li><b></b><b></b><b></b></li>");
        }

        MutableDocument m = MutableDocument.Parse(html.Append("</ul>").ToString());
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode list = m.GetElementById("u");
        list.InsertBefore(m.CreateElement("li"), list.FirstChild);
        RestyleWork.Compared = 0;
        styles.Restyle(m.Commit());

        Assert.InRange(RestyleWork.Compared, 0, 2 * Items);
    }

    [Theory]
    [InlineData(".s:first-child", ".s:nth-child(2) > i")]
    [InlineData(".a + .b", ".a ~ .b i")]
    [InlineData(".s:not(:last-child)", ":is(.a:first-child) .t")]
    [InlineData(".s:is(.a + .b)", ".c:not(.a:first-child i)")]
    [InlineData(".s:nth-last-of-type(1)", ".a:has(> .b:first-child)")]
    [InlineData("div:empty", ".a:empty + .b")]
    [InlineData(".a:first-child i", "div.b:nth-child(2) > .t")]
    [InlineData(".a:first-child + .b i", ".a:last-child ~ .b > .c")]
    [InlineData("#x:first-child .t", ".a:empty ~ .b .c")]
    [InlineData(".a:nth-last-child(2) + div i", ".c:only-child .s")]
    public void Selectors_that_read_positions_equal_fresh_styles(string first, string second)
    {
        Random_edits_equal_fresh_styles(first + " { color: red } " + second + " { color: blue }", 5);
    }

    // Turned at the sibling or ancestor first: nothing below or beside it is compared while its compound answers as it did.
    [Theory]
    [InlineData(".box .x:first-of-type > :first-child:empty { color: red } li ~ li b { top: 0 }", "insert")]
    [InlineData(".box .x ~ .x .x:first-of-type > [data-y] > :first-child:empty { color: red } li ~ li b { top: 0 }", "insert")]
    [InlineData("li:nth-child(-n+3) b { color: red } li:last-child b { top: 0 } li:first-child + li b { left: 0 }", "insert")]
    [InlineData("body:has(div > li) b { color: red }", "insert")]
    [InlineData(".a.none li b { color: red } .a.none ~ p b { top: 0 }", "class")]
    public void Nothing_is_compared_below_a_compound_that_answers_as_before(string css, string edit)
    {
        var html = new StringBuilder("<!doctype html><style>" + css + "</style><div id=d><ul class=box id=u>");
        for (int i = 0; i < Items; i++)
        {
            html.Append("<li class=x><b></b><b></b><b></b></li>");
        }

        MutableDocument m = MutableDocument.Parse(html.Append("</ul></div>").ToString());
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        if (edit == "class")
        {
            m.GetElementById("d").SetAttribute("class", "a");
        }
        else
        {
            MutableNode list = m.GetElementById("u");
            list.InsertBefore(m.CreateElement("li"), list.FirstChild);
        }

        RestyleWork.Compared = 0;
        styles.Restyle(m.Commit());

        // A few probes for each sibling that moved, never the three elements inside each.
        Assert.InRange(RestyleWork.Compared, 0, 2 * Items + 20);
    }

    [Theory]
    [InlineData(":disabled + li b { color: red }")]
    [InlineData(":popover-open b { color: red }")]
    public void A_new_id_is_no_change_of_state_without_a_form_attribute(string css)
    {
        var html = new StringBuilder("<!doctype html><style>" + css + "</style><ul id=u>");
        for (int i = 0; i < Items; i++)
        {
            html.Append("<li><b></b></li>");
        }

        MutableDocument m = MutableDocument.Parse(html.Append("</ul>").ToString());
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        m.GetElementById("u").SetAttribute("id", "v");
        RestyleWork.Compared = 0;
        styles.Restyle(m.Commit());

        Assert.InRange(RestyleWork.Compared, 0, 10);
    }

    [Theory]
    [InlineData(".a:first-of-type > :first-child:empty", ".a ~ .b .c:first-child")]
    [InlineData(":nth-child(2 of .a) i", ".s:nth-last-child(1 of .b) > div")]
    [InlineData("div:is(.a ~ .b) > i", ".t:not(:first-child) .a")]
    public void Selectors_turned_at_a_sibling_equal_fresh_styles(string first, string second)
    {
        Random_edits_equal_fresh_styles(first + " { color: red } " + second + " { color: blue }", 13);
    }

    [Theory]
    [InlineData(".a.b i", ".a + .b .c")]
    [InlineData(".a + .b + .c > i", ".a ~ .b > .c")]
    [InlineData(":is(.a + .b) i", ".s:nth-child(1 of .a) ~ .b i")]
    [InlineData(".a:has(.b) + .c i", ".a:has(+ .b) .c")]
    [InlineData(".s:has(.a):first-child i", ".b:has(.c) ~ div .t")]
    [InlineData(".a br:has(+ .b)", ".s:has(> :only-child > .a):first-child i")]
    [InlineData(".b:has(~ .a:first-child) .c", ".s:has(.a:last-child) > .t:nth-child(2)")]
    [InlineData(":is(.a:first-child, :has(> :only-child)) i", ".t:not(:has(+ .b)):last-child .c")]
    public void Selectors_turned_by_an_attribute_or_a_child_equal_fresh_styles(string first, string second)
    {
        Random_edits_equal_fresh_styles(first + " { color: red } " + second + " { color: blue }", 17);
    }

    [Theory]
    [InlineData(".s:has(:is(.a .b))")]
    [InlineData(".s:has(> :is(.a ~ .b))")]
    [InlineData(".s:has(:not(.a > div))")]
    [InlineData(".s:has(:is(.a:first-child .b))")]
    [InlineData(".s:has(input:disabled)")]
    [InlineData(".s:has(input:checked)")]
    public void An_argument_that_looks_outside_its_anchor_equals_fresh_styles(string has)
    {
        Random_edits_equal_fresh_styles(has + " { color: red } " + has + " > i { color: blue } .a:first-child ~ .c i { color: green }", 11);
    }

    [Theory]
    [InlineData(":has(.a + .b)")]
    [InlineData(":has(> .a ~ .b)")]
    [InlineData(":has(.a ~ .b > .c)")]
    [InlineData(":has(> .a + .b .c)")]
    [InlineData(":has(+ .a .b ~ .c)")]
    [InlineData(":has(~ .a > .b)")]
    [InlineData(":has(.a + .b:last-child)")]
    public void A_sibling_combinator_in_the_argument_equals_fresh_styles(string has)
    {
        Random_edits_equal_fresh_styles(".s" + has + " { color: red } .s" + has + " > i { color: blue } .s" + has + " ~ .t { color: green }", 7);
    }

    private static void Random_edits_equal_fresh_styles(string css, int seed)
    {
        MutableDocument m = MutableDocument.Parse(
            "<!doctype html><style>" + css + "</style>"
            + "<div class=s><div class=s><i></i><div></div></div><div></div></div><div class=t></div><div class=s></div>");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        var random = new Random(seed);
        string[] names = ["a", "b", "c", "s", "t"];
        MutableNode body = m.DocumentElement.LastChild;
        for (int step = 0; step < 600; step++)
        {
            List<MutableNode> all = [.. Below(body)];
            MutableNode target = all.Count == 0 ? body : all[random.Next(all.Count)];
            int what = random.Next(5);
            if (what == 0 && all.Count < 40)
            {
                MutableNode made = m.CreateElement(random.Next(4) == 0 ? random.Next(2) == 0 ? "i" : "input" : random.Next(6) == 0 ? "fieldset" : "div");
                if (random.Next(3) == 0)
                {
                    made.SetAttribute(random.Next(2) == 0 ? "disabled" : "checked", "");
                }

                made.SetAttribute("class", names[random.Next(names.Length)]);
                target.InsertBefore(made, random.Next(2) == 0 ? target.FirstChild : default);
            }
            else if (what == 1 && all.Count > 3)
            {
                target.Remove();
            }
            else
            {
                target.SetAttribute("class", names[random.Next(names.Length)] + " " + names[random.Next(names.Length)]);
            }

            DocumentCommit commit = m.Commit();
            if (commit.Changes.IsEmpty)
            {
                continue;
            }

            styles = styles.Restyle(commit).Styles;
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, m.CreateStyleSourceOptions(commit.Snapshot));
            Assert.Equal(Colors(fresh), Colors(styles));
        }
    }

    private static IEnumerable<MutableNode> Below(MutableNode node)
    {
        for (MutableNode c = node.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element)
            {
                yield return c;
                foreach (MutableNode inner in Below(c))
                {
                    yield return inner;
                }
            }
        }
    }

    private static string Colors(DocumentStyles styles) =>
        string.Join(';', styles.Document.DocumentElement.DescendantElements.Select(e => styles.GetStyle(e).GetPropertyValue("color")));
}
