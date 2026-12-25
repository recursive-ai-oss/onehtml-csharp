using System;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>
/// A script moves an element the parser is still filling into another document. The parser keeps the element, not its place (HTML
/// 13.2.6), so it goes on into it where it is now, and makes what goes into it in that document (13.2.6.1).
/// </summary>
public class AdoptedWhileParsingTests
{
    private readonly MutableDocument _doc = MutableDocument.Parse("<!doctype html><body>");
    private readonly MutableDocument _other = MutableDocument.Parse("<!doctype html><body>");
    private readonly DocumentInput _input;

    public AdoptedWhileParsingTests()
    {
        _input = new DocumentInput(_doc, new IncrementalParserOptions { ScriptingEnabled = true });
        _input.Open();
    }

    private ParserResult Write(string html) => _input.Write(html.AsSpan());

    private MutableNode Here(string selector) => _doc.Root.QuerySelector(selector);

    private static string Body(MutableDocument d) => d.Root.QuerySelector("body").GetHtml();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_script_still_being_read_is_finished_where_it_went(bool byInsertion)
    {
        Write("<body><script>a");
        MutableNode script = Here("script");
        MutableNode moved;
        if (byInsertion)
        {
            _other.Root.QuerySelector("body").AppendChild(script);
            moved = _other.Root.QuerySelector("script");
        }
        else
        {
            moved = _other.AdoptNode(script);
        }

        ParserResult r = Write("b</script><p id=after>after</p>");

        Assert.Equal(ParserStatus.ScriptReady, r.Status);
        Assert.Equal(moved, r.Script);
        Assert.Same(_other, moved.Document);
        Assert.Equal("ab", moved.TextContent);
        _input.ActiveParser!.Resume();
        Assert.Equal("<p id=\"after\">after</p>", Body(_doc));
    }

    [Fact]
    public void Several_open_elements_move_together_and_are_filled_where_they_are()
    {
        Write("<body><div id=d><ul><li>one");
        MutableNode moved = _other.AdoptNode(Here("#d"));
        _other.Root.QuerySelector("body").AppendChild(moved);

        Write(" more<span>s</span><!--c--><li>two</ul><template><i>t</i></template><p>in</div><p>out");

        Assert.Equal("<div id=\"d\"><ul><li>one more<span>s</span><!--c--></li><li>two</li></ul><template><i>t</i></template><p>in</p></div>", Body(_other));
        Assert.Equal("<p>out</p>", Body(_doc));
        Assert.Same(_other, _other.Root.QuerySelector("span").Document);
    }

    [Fact]
    public void A_moved_element_that_comes_back_is_filled_here_again()
    {
        Write("<body><div id=d><b>1");
        MutableNode away = _other.AdoptNode(Here("#d"));
        Write("2");
        Assert.Equal("12", away.TextContent);
        MutableNode back = _doc.AdoptNode(away);
        Here("body").AppendChild(back);
        Write("3</b><i>4</i></div>");

        Assert.Equal("<div id=\"d\"><b>123</b><i>4</i></div>", Body(_doc));
        Assert.Equal(string.Empty, Body(_other));
    }

    [Fact]
    public void It_can_move_on_to_a_third_document()
    {
        MutableDocument third = MutableDocument.Parse("<!doctype html><body>");
        Write("<body><div><em>a");
        MutableNode second = _other.AdoptNode(Here("div"));
        third.Root.QuerySelector("body").AppendChild(second);
        Write("b</em>c</div>");

        Assert.Equal("<div><em>ab</em>c</div>", Body(third));
    }

    [Fact]
    public void Misnested_formatting_and_tables_are_built_inside_a_moved_element()
    {
        Write("<body><div id=d><b>1<p>2");
        _other.Root.QuerySelector("body").AppendChild(Here("#d"));
        // The adoption agency moves children between elements of the moved subtree; the table's text is foster parented inside it.
        Write("</b>3</p><table>x<tr><td>y</td></tr></table></div>");

        Assert.Equal("<div id=\"d\"><b>1</b><p><b>2</b>3</p>x<table><tbody><tr><td>y</td></tr></tbody></table></div>", Body(_other));
    }

    [Fact]
    public void Nodes_that_belong_outside_the_moved_element_are_adopted_as_they_are_put_there()
    {
        Write("<body><table id=t><tr id=r><td>a");
        MutableNode row = _other.AdoptNode(Here("#r"));

        // Foster parented text goes before the table, which stayed, while the row's cells go on into the row, which left.
        Write("</td><td>b</td></tr></table>tail");

        Assert.Equal("ab", row.TextContent);
        Assert.Same(_other, row.LastChild.Document);
        Assert.Equal("<table id=\"t\"><tbody></tbody></table>tail", Body(_doc));
    }

    [Fact]
    public void The_body_itself_can_leave()
    {
        Write("<body><p>a");
        MutableNode body = _other.AdoptNode(Here("body"));
        Write("b</p><div>c</div></body></html><!--end-->");
        _input.Close();

        Assert.Equal("<p>ab</p><div>c</div>", body.GetHtml());
    }

    [Fact]
    public void An_insertion_location_a_script_put_inside_the_node_to_be_moved_there_is_not_used()
    {
        Write("<body><b><div>1");
        MutableNode body = Here("body");
        MutableNode div = Here("div");
        _doc.DocumentElement.AppendChild(div);
        div.AppendChild(body);

        // The adoption agency would move the div into the body, which is now inside it.
        Write("</b>2");

        // The div stays where the script put it; its children, the body among them, go into the new b as the algorithm says.
        Assert.Equal("b", body.Parent.LocalName);
        Assert.Equal(div, body.Parent.Parent);
        Assert.Equal(_doc.DocumentElement, div.Parent);
    }

    private static readonly string[] Pieces =
    [
        "<div>", "</div>", "<p>", "</p>", "<b>", "</b>", "<i>", "</i>", "<a href=x>", "</a>", "<table>", "</table>", "<tr>", "<td>", "</td>",
        "<caption>", "<ul>", "<li>", "</ul>", "<template>", "</template>", "<select>", "<option>o", "</select>", "<selectedcontent></selectedcontent>",
        "<svg>", "<foreignObject>", "</svg>", "<math>", "<mi>", "</math>", "<form>", "</form>", "<input>", "<h1>", "</h1>", "text ", "x",
        "<!--c-->", "<script>s", "</script>", "<style>s", "</style>", "<body class=b>", "<html lang=en>", "</body>", "<br>", "<nobr>",
        "<div><template shadowrootmode=open>", "<frameset>", "<new-thing data-a=1>",
    ];

    [Fact]
    public void Random_markup_parses_on_while_elements_move_between_documents()
    {
        for (int seed = 0; seed < 3000; seed++)
        {
            var random = new Random(seed);
            MutableDocument[] documents = [MutableDocument.Parse("<!doctype html><body>"), MutableDocument.Parse("<!doctype html><body><div></div>")];
            var input = new DocumentInput(documents[0], new IncrementalParserOptions { ScriptingEnabled = true });
            input.Open();
            try
            {
                for (int step = 0; step < 30; step++)
                {
                    string piece = string.Concat(Enumerable.Range(0, random.Next(1, 5)).Select(_ => Pieces[random.Next(Pieces.Length)]));
                    ParserResult r = input.Write(piece.AsSpan());
                    while (r.Status == ParserStatus.ScriptReady)
                    {
                        r = input.ActiveParser!.Resume();
                    }

                    Move(random, documents);
                }

                ParserResult end = input.Close();
                while (end.Status == ParserStatus.ScriptReady)
                {
                    end = input.ActiveParser!.Resume();
                }
            }
            catch (Exception e)
            {
                Assert.Fail("seed " + seed + ": " + e);
            }
        }
    }

    // A random element of one document goes under a random element of either, or is just adopted.
    private static void Move(Random random, MutableDocument[] documents)
    {
        if (random.Next(2) == 0)
        {
            return;
        }

        MutableDocument from = documents[random.Next(2)];
        MutableDocument to = documents[random.Next(2)];
        System.Collections.Generic.List<MutableNode> moving = from.Root.QuerySelectorAll("*");
        System.Collections.Generic.List<MutableNode> targets = to.Root.QuerySelectorAll("*");
        if (moving.Count == 0)
        {
            return;
        }

        MutableNode node = moving[random.Next(moving.Count)];
        try
        {
            MutableNode moved = to.AdoptNode(node);
            if (targets.Count > 0 && random.Next(4) != 0)
            {
                MutableNode target = targets[random.Next(targets.Count)];
                if (!target.IsStale)
                {
                    target.AppendChild(moved);
                }
            }
        }
        catch (DomException e) when (e.Kind == DomExceptionKind.HierarchyRequest)
        {
        }
    }
}
