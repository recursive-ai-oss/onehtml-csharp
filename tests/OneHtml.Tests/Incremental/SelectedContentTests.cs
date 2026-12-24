using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>The DOM steps that fill a select's selectedcontent elements (HTML 4.10.7, 4.10.10, 4.10.17), for edits a script makes and for the parser.</summary>
public class SelectedContentTests
{
    private static MutableNode Find(MutableDocument d, string name)
    {
        var stack = new System.Collections.Generic.Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.LocalName == name)
            {
                return n;
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        return default;
    }

    private static string Content(MutableDocument d) => d.SerializeChildren(Find(d, "selectedcontent"));

    private static MutableDocument Parsed(string html)
    {
        var p = new IncrementalParser();
        p.Feed(html.AsSpan());
        p.End();
        return p.Document;
    }

    // The parser remembers where a select's selectedcontent elements are between options; a script between two writes changes that.
    [Fact]
    public void Options_written_one_by_one_follow_selectedcontent_elements_that_come_and_go()
    {
        var p = new IncrementalParser();
        p.Feed("<select><button><selectedcontent></selectedcontent></button><option selected>a</option><option selected>b</option>".AsSpan());
        MutableDocument d = p.Document;
        MutableNode button = Find(d, "button");
        MutableNode first = Find(d, "selectedcontent");
        Assert.Equal("b", Content(d));

        MutableNode added = d.CreateElement("selectedcontent");
        button.AppendChild(added);
        p.Feed("<option selected>c</option>".AsSpan());
        Assert.Equal("c", d.SerializeChildren(first));
        Assert.Equal("c", d.SerializeChildren(added));

        button.RemoveChild(first);
        p.Feed("<option selected>d</option>".AsSpan());
        Assert.Equal("c", d.SerializeChildren(first));
        Assert.Equal("d", d.SerializeChildren(added));

        // Moved out of the select with its parent, then back.
        MutableNode select = button.Parent;
        select.RemoveChild(button);
        p.Feed("<option selected>e</option>".AsSpan());
        Assert.Equal("d", d.SerializeChildren(added));
        select.PrependChild(button);
        p.Feed("<option selected>f</option></select>".AsSpan());
        p.End();
        Assert.Equal("f", d.SerializeChildren(added));
    }

    // Each option used to walk the whole select again; 30,000 of them took half a minute.
    [Fact]
    public void A_long_run_of_selected_options_is_parsed_in_time()
    {
        var html = new StringBuilder("<select><button><selectedcontent></selectedcontent></button>");
        for (int i = 0; i < 40_000; i++)
        {
            html.Append("<option selected>x</option>");
        }

        var timer = Stopwatch.StartNew();
        MutableDocument d = Parsed(html.Append("<option selected>last").ToString());
        Assert.Equal("last", Content(d));
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(20), timer.Elapsed.ToString());
    }

    // Taking the node from its old place refills the selectedcontent; were that done at once, the reference child would be gone before the node
    // is linked beside it, and the list of children would be left broken.
    [Theory]
    [InlineData("insertBefore", false)]
    [InlineData("insertBefore", true)]
    [InlineData("replaceChild", false)]
    [InlineData("replaceChild", true)]
    [InlineData("replaceChildren", false)]
    [InlineData("textContent", false)]
    public void Moving_an_option_into_selectedcontent_leaves_sound_children(string how, bool observed)
    {
        MutableDocument d = Parsed("<select><button><selectedcontent></button><option selected>a<b>b</b></option><option>c</select>");
        if (observed)
        {
            new MutationObserver((_, _) => { }).Observe(d.Root, new MutationObserverInit { ChildList = true, Subtree = true });
        }

        MutableNode content = Find(d, "selectedcontent");
        MutableNode option = Find(d, "option");
        switch (how)
        {
            case "insertBefore":
                content.InsertBefore(option, content.FirstChild);
                break;
            case "replaceChild":
                content.ReplaceChild(option, content.FirstChild);
                break;
            case "replaceChildren":
                content.ReplaceChildren([option, d.CreateElement("i")]);
                break;
            default:
                content.SetTextContent("z");
                break;
        }

        int children = 0;
        for (MutableNode c = content.FirstChild; !c.IsNull && children < 100; c = c.NextSibling)
        {
            Assert.Equal(content, c.Parent);
            children++;
        }

        Assert.True(children < 100);

        // The update ran once, after the change: with the selected option gone, the next one is shown; setting text moves no option, so the text stays.
        Assert.Equal(how == "textContent" ? "z" : "c", d.SerializeChildren(content));
        content.SetInnerHtml(string.Empty);
        Assert.Equal(string.Empty, d.SerializeChildren(content));
    }

    [Fact]
    public void The_parser_fills_selectedcontent_with_the_selected_options_children()
    {
        MutableDocument d = Parsed("<select><button><selectedcontent></button><option>A<i>x</i><option>B</select>");
        Assert.Equal("A<i>x</i>", Content(d));
    }

    [Fact]
    public void A_selected_attribute_and_removing_the_selected_option_change_the_content()
    {
        MutableDocument d = Parsed("<select><button><selectedcontent></button><option>A<option>B<option>C</select>");
        MutableNode select = Find(d, "select");
        MutableNode b = select.FirstChild.NextSibling.NextSibling;
        Assert.Equal("B", b.TextContent);
        b.SetAttribute("selected", string.Empty);
        Assert.Equal("B", Content(d));
        b.RemoveAttribute("selected");
        Assert.Equal("A", Content(d));
        MutableNode a = select.FirstChild.NextSibling;
        a.Remove();
        Assert.Equal("B", Content(d));
        a.SetAttribute("disabled", string.Empty);
        select.PrependChild(a);
        Assert.Equal("B", Content(d));
        a.RemoveAttribute("disabled");
        Assert.Equal("A", Content(d));
    }

    [Fact]
    public void Scripts_and_frames_are_left_out_of_the_copy_and_an_empty_option_clears_it()
    {
        MutableDocument d = Parsed("<select><button><selectedcontent></button><option>t</option></select>");
        MutableNode option = Find(d, "option");
        option.AppendChild(d.CreateElement("script"));
        MutableNode b = d.CreateElement("b");
        b.AppendChild(d.CreateElement("iframe"));
        option.AppendChild(b);
        // The copy is made when the option is inserted or its selectedness changes, not when its children change: ask for an update.
        option.SetAttribute("selected", string.Empty);
        option.RemoveAttribute("selected");
        Assert.Equal("t<b></b>", Content(d));
        option.SetTextContent(string.Empty);
        option.SetAttribute("selected", string.Empty);
        Assert.Equal(string.Empty, Content(d));
    }

    [Fact]
    public void A_selectedcontent_inserted_later_is_filled_and_one_in_an_option_is_not()
    {
        MutableDocument d = Parsed("<select><option>A</option></select>");
        MutableNode select = Find(d, "select");
        MutableNode content = d.CreateElement("selectedcontent");
        select.PrependChild(content);
        Assert.Equal("A", content.TextContent);
        MutableNode inner = d.CreateElement("selectedcontent");
        Find(d, "option").AppendChild(inner);
        Assert.Equal(string.Empty, inner.TextContent);
    }

    [Fact]
    public void A_select_with_multiple_is_not_given_clones()
    {
        MutableDocument d = Parsed("<select multiple><button><selectedcontent></button><option selected>A</select>");
        Assert.Equal(string.Empty, Content(d));
    }

    [Fact]
    public void The_updates_fire_the_removal_steps_and_mutation_records_for_the_replaced_children()
    {
        MutableDocument d = Parsed("<select><button><selectedcontent></button><option>A<option>B</select>");
        MutableNode content = Find(d, "selectedcontent");
        var mo = new MutationObserver((_, _) => { });
        mo.Observe(content, new MutationObserverInit { ChildList = true });
        Find(d, "select").LastChild.SetAttribute("selected", string.Empty);
        var records = mo.TakeRecords();
        Assert.Contains(records, r => r.RemovedNodes.Count > 0);
        Assert.Contains(records, r => r.AddedNodes.Count > 0);
        Assert.Equal("B", Content(d));
    }

    [Fact]
    public void Removing_all_the_options_at_once_updates_once()
    {
        var sb = new StringBuilder("<select><button><selectedcontent></button>");
        for (int i = 0; i < 3000; i++)
        {
            sb.Append("<option>o").Append(i).Append("</option>");
        }

        MutableDocument d = Parsed(sb.Append("</select>").ToString());
        Assert.Equal("o0", Content(d));
        var sw = Stopwatch.StartNew();
        Find(d, "select").ReplaceChildren([d.CreateElement("button")]);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), sw.Elapsed.ToString());
    }

    [Fact]
    public void Appending_many_options_one_by_one_stays_linear()
    {
        var p = new IncrementalParser();
        p.Feed("<select><button><selectedcontent></button>".AsSpan());
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 40_000; i++)
        {
            p.Feed("<option>x".AsSpan());
        }

        p.End();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), sw.Elapsed.ToString());
        Assert.Equal("x", Content(p.Document));
        Assert.Equal(40_000, Find(p.Document, "select").Children.Count(c => c.LocalName == "option"));
    }
}
