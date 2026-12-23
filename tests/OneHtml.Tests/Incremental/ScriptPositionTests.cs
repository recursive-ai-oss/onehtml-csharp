using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary><see cref="MutableNode.ScriptTextPosition"/>: where the parser-inserted scripts of a page start their text.</summary>
public class ScriptPositionTests
{
    // Every script element in the order the parser stops at it, with its position when it stopped. `write` gives what a script writes.
    private static List<(MutableNode Script, SourcePosition? Position)> Run(IncrementalParser p, Func<ParserResult> feed, Func<string, string?>? write = null)
    {
        var scripts = new List<(MutableNode, SourcePosition?)>();
        void Drive(ParserResult r)
        {
            while (r.Status is ParserStatus.ScriptReady or ParserStatus.Yielded)
            {
                if (r.Status == ParserStatus.ScriptReady)
                {
                    scripts.Add((r.Script, r.Script.ScriptTextPosition));
                    if (write?.Invoke(r.Script.TextContent) is { } text)
                    {
                        Drive(p.Write(text));
                    }
                }

                r = p.Resume();
            }
        }

        Drive(feed());
        Drive(p.End());
        return scripts;
    }

    private static List<SourcePosition?> Chars(string page, int chunk = int.MaxValue / 2, Func<string, string?>? write = null)
    {
        var p = new IncrementalParser();
        return Run(p, () => Feed(p, page.Length, chunk, (at, n) => p.Feed(page.AsSpan(at, n))), write).ConvertAll(s => s.Position);
    }

    // Feeds all chunks, running the scripts met on the way; returns the last result.
    private static ParserResult Feed(IncrementalParser p, int length, int chunk, Func<int, int, ParserResult> feed)
    {
        ParserResult r = default;
        for (int at = 0; at < length; at += chunk)
        {
            r = feed(at, Math.Min(chunk, length - at));
            if (r.Status is ParserStatus.ScriptReady && at + chunk < length)
            {
                throw new InvalidOperationException("Chunked feeding in these tests stops only at the last chunk.");
            }
        }

        return r;
    }

    // The positions of every script of a page without document.write, fed whole, read after the parse.
    private static List<SourcePosition?> Positions(IncrementalParser p, ParserResult r)
    {
        while (r.Status is ParserStatus.ScriptReady or ParserStatus.Yielded)
        {
            r = p.Resume();
        }

        r = p.End();
        while (r.Status is ParserStatus.ScriptReady or ParserStatus.Yielded)
        {
            r = p.Resume();
        }

        var positions = new List<SourcePosition?>();
        var stack = new Stack<MutableNode>();
        stack.Push(p.Document.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.LocalName == "script")
            {
                positions.Add(n.ScriptTextPosition);
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }

            if (n.Kind == NodeKind.Element && !n.TemplateContent.IsNull)
            {
                stack.Push(n.TemplateContent);
            }
        }

        return positions;
    }

    private static SourcePosition At(int line, int column) => new(line, column);

    private const string Page =
        "<!doctype html>\r\n<head><script>a\r\nb</script>\r<script\r\n  defer>c</script>\n</head>\n" +
        "<body>\u00e9\U0001F600<script></script>\r\n\r\n\t<svg><script>d</script></svg><table><script>e</script></table><template><script>f</script></template>";

    private static readonly SourcePosition?[] Expected = [At(2, 15), At(5, 9), At(7, 18), At(9, 15), At(9, 46), At(9, 82)];

    [Theory]
    [InlineData(int.MaxValue / 2)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(17)]
    public void Positions_do_not_depend_on_how_the_text_is_split(int chunk)
    {
        var p = new IncrementalParser();
        ParserResult r = default;
        for (int at = 0; at < Page.Length; at += chunk)
        {
            r = p.Feed(Page.AsSpan(at, Math.Min(chunk, Page.Length - at)));
            while (r.Status == ParserStatus.ScriptReady)
            {
                r = p.Resume();
            }
        }

        Assert.Equal(Expected, Positions(p, r));
    }

    public static TheoryData<string, bool> Encodings()
    {
        var data = new TheoryData<string, bool>();
        foreach (string name in new[] { "UTF-8", "UTF-16LE", "UTF-16BE", "windows-1252", "Shift_JIS", "GBK", "Big5", "EUC-KR", "EUC-JP", "ISO-2022-JP", "gb18030" })
        {
            data.Add(name, false);
        }

        data.Add("UTF-8", true);
        data.Add("UTF-16LE", true);
        data.Add("UTF-16BE", true);
        return data;
    }

    [Theory]
    [MemberData(nameof(Encodings))]
    public void Positions_count_the_decoded_text_in_every_encoding(string name, bool bom)
    {
        // Only characters every encoding here can spell, after the line breaks in all three forms.
        const string page = "<body>\r\n\r<script>a\r\n</script>\n <script>b</script>";
        WhatwgEncoding encoding = WhatwgEncoding.ForLabel(name)!;
        byte[] bytes = name switch
        {
            "UTF-16LE" => Encoding.Unicode.GetBytes(page),
            "UTF-16BE" => Encoding.BigEndianUnicode.GetBytes(page),
            _ => Encoding.ASCII.GetBytes(page),
        };
        if (bom)
        {
            byte[] mark = name switch { "UTF-16LE" => [0xFF, 0xFE], "UTF-16BE" => [0xFE, 0xFF], _ => [0xEF, 0xBB, 0xBF] };
            bytes = [.. mark, .. bytes];
        }

        foreach (int chunk in new[] { 1, 5, bytes.Length })
        {
            var p = new IncrementalParser(new IncrementalParserOptions { OverrideEncoding = bom ? null : encoding });
            ParserResult r = default;
            for (int at = 0; at < bytes.Length; at += chunk)
            {
                r = p.Feed(bytes.AsSpan(at, Math.Min(chunk, bytes.Length - at)));
                while (r.Status == ParserStatus.ScriptReady)
                {
                    r = p.Resume();
                }
            }

            Assert.Equal([At(3, 9), At(5, 10)], Positions(p, r));
        }
    }

    [Fact]
    public void A_late_meta_charset_gives_the_positions_of_the_final_decoding()
    {
        // Two bytes that are one character in UTF-8 and two in windows-1252, before the declaration and the script.
        byte[] bytes = Encoding.UTF8.GetBytes("<!--\u00e9-->" + new string(' ', 2000) + "<meta charset=utf-8><!--\u00e9--><script>x</script>");
        var p = new IncrementalParser();
        ParserResult r = p.Feed(bytes);
        if (r.Status != ParserStatus.EncodingChange)
        {
            r = p.End();
        }

        Assert.Equal(ParserStatus.EncodingChange, r.Status);
        var again = new IncrementalParser(new IncrementalParserOptions { OverrideEncoding = r.Encoding });
        Assert.Equal([At(1, 2045)], Positions(again, again.Feed(bytes)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(int.MaxValue / 2)]
    public void Written_scripts_have_none_and_written_text_moves_nothing(int writeSize)
    {
        // The first script writes lines and another script, which writes again; the page goes on around them.
        const string page = "<body>\n<script>1</script> <script>4</script>\n<script>5</script>";
        var p = new IncrementalParser();
        var scripts = new List<SourcePosition?>();
        void Drive(ParserResult r)
        {
            while (r.Status == ParserStatus.ScriptReady)
            {
                scripts.Add(r.Script.ScriptTextPosition);
                string? text = r.Script.TextContent switch
                {
                    "1" => "\r\n\r\n<p>\n</p><script>2</script>\n\n",
                    "2" => "\n<i>\n</i><script>3</script>\n",
                    "4" => "\n\n",
                    _ => null,
                };
                if (text is not null)
                {
                    for (int at = 0; at < text.Length; at += Math.Min(writeSize, text.Length))
                    {
                        Drive(p.Write(text.AsSpan(at, Math.Min(writeSize, text.Length - at))));
                    }
                }

                r = p.Resume();
            }
        }

        Drive(p.Feed(page.AsSpan()));
        Drive(p.End());

        Assert.Equal([At(2, 9), null, null, At(2, 28), At(3, 9)], scripts);
    }

    [Fact]
    public void A_start_tag_begun_by_a_write_has_none()
    {
        List<SourcePosition?> positions = Chars("<script>w</script>pt>x</script>\n<script>y</script>", write: t => t == "w" ? "<scri" : null);

        Assert.Equal([At(1, 9), null, At(2, 9)], positions);
    }

    [Fact]
    public void Writes_longer_than_what_was_read_keep_the_count()
    {
        string lines = new StringBuilder().Insert(0, "<br>\n", 500).ToString();
        List<SourcePosition?> positions = Chars("<script>w</script>\n\n<script>y</script>", write: t => t == "w" ? lines : null);

        Assert.Equal([At(1, 9), At(3, 9)], positions);
    }

    [Fact]
    public void The_count_outlives_the_input_buffer()
    {
        var p = new IncrementalParser();
        var found = new List<SourcePosition?>();
        for (int i = 0; i < 300; i++)
        {
            ParserResult r = p.Feed((new string('x', i % 90) + "\r\n<script>s</script>").AsSpan());
            Assert.Equal(ParserStatus.ScriptReady, r.Status);
            found.Add(r.Script.ScriptTextPosition);
            Assert.Equal(ParserStatus.NeedMoreInput, p.Resume().Status);
        }

        Assert.Equal(Enumerable.Range(0, 300).Select(i => (SourcePosition?)At(i + 2, 9)), found);
    }

    // Random pages fed in random pieces while their scripts write random amounts, so that the input buffer is moved and
    // reused in every way; each page script must report the place its text has in the page.
    [Fact]
    public void Random_splits_and_writes_leave_page_positions_exact()
    {
        var random = new Random(147);
        string[] writes = ["\n", "\r\n<p>w</p>", "<script>w</script>\n", "<br>", new string('\n', 40), new string('y', 700) + "\n"];
        for (int round = 0; round < 300; round++)
        {
            var page = new StringBuilder();
            var expected = new List<SourcePosition?>();
            int line = 1;
            int column = 1;
            for (int i = random.Next(2, 30); i > 0; i--)
            {
                string filler = new('x', random.Next(random.Next(10) == 0 ? 600 : 12));
                string newline = random.Next(4) switch { 0 => "\n", 1 => "\r", 2 => "\r\n", _ => string.Empty };
                page.Append(filler).Append(newline).Append("<script>s</script>");
                column += filler.Length;
                if (newline.Length > 0)
                {
                    line++;
                    column = 1;
                }

                expected.Add(At(line, column + "<script>".Length));
                column += "<script>s</script>".Length;
            }

            string text = page.ToString();
            var p = new IncrementalParser();
            var found = new List<SourcePosition?>();
            int depth = 0;
            void Drive(ParserResult r)
            {
                while (r.Status == ParserStatus.ScriptReady)
                {
                    if (r.Script.TextContent == "s")
                    {
                        found.Add(r.Script.ScriptTextPosition);
                    }
                    else
                    {
                        Assert.Null(r.Script.ScriptTextPosition);
                    }

                    if (depth < 3)
                    {
                        depth++;
                        for (int n = random.Next(3); n > 0; n--)
                        {
                            Drive(p.Write(writes[random.Next(writes.Length)]));
                        }

                        depth--;
                    }

                    r = p.Resume();
                }
            }

            for (int at = 0; at < text.Length;)
            {
                int n = Math.Min(random.Next(1, random.Next(2) == 0 ? 8 : 900), text.Length - at);
                Drive(p.Feed(text.AsSpan(at, n)));
                at += n;
            }

            Drive(p.End());
            Assert.Equal(expected, found);
        }
    }

    [Fact]
    public void Scripts_made_by_script_and_copies_have_none()
    {
        var p = new IncrementalParser();
        MutableNode script = Run(p, () => p.Feed("<div><script>s</script></div>".AsSpan()))[0].Script;
        MutableDocument d = p.Document;

        Assert.Null(d.CreateElement("script").ScriptTextPosition);
        Assert.Null(script.Parent.ScriptTextPosition);
        Assert.Null(d.ImportNode(script, deep: true).ScriptTextPosition);
        MutableNode div = script.Parent;
        div.SetInnerHtml("<script>t</script>");
        Assert.Null(div.FirstChild.ScriptTextPosition);
        Assert.Null(MutableDocument.Parse("<script>s</script>").Root.QuerySelector("script").ScriptTextPosition);
    }

    [Fact]
    public void The_position_stays_when_the_element_changes_moves_or_is_adopted_and_goes_when_it_is_released()
    {
        var p = new IncrementalParser();
        MutableNode script = Run(p, () => p.Feed("<div><script>s</script></div>".AsSpan()))[0].Script;
        MutableDocument d = p.Document;
        script.SetTextContent("other\ntext");
        d.DocumentElement.AppendChild(script);
        Assert.Equal(At(1, 14), script.ScriptTextPosition);

        MutableDocument other = MutableDocument.Parse("<p></p>");
        MutableNode adopted = other.AdoptNode(script);
        Assert.Equal(At(1, 14), adopted.ScriptTextPosition);

        other.Release(adopted);
        other.Commit();
        for (int i = 0; i < 50; i++)
        {
            Assert.Null(other.CreateElement("script").ScriptTextPosition);
        }
    }

    [Fact]
    public void A_document_opened_by_script_has_none()
    {
        var p = new IncrementalParser();
        Run(p, () => p.Feed("<p>".AsSpan()));
        var input = new DocumentInput(p);
        input.Open();
        ParserResult r = input.Write("\n<script>s</script>");

        Assert.Equal(ParserStatus.ScriptReady, r.Status);
        Assert.Null(r.Script.ScriptTextPosition);
    }
}
