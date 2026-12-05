using System;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Fuzz;

/// <summary>
/// Feeds the incremental parser in pieces, with a host that acts on each script it stops at (writes, adds an element to the script's parent,
/// or removes the parent, chosen by the script's text), and checks that the tree does not depend on how the input was cut and, where no
/// script ran, equals the batch parser's. The first byte holds the options (bit 0 scripting, bits 1-2 the chunking), the second the chunk
/// size seed, the rest is markup.
/// </summary>
internal static class IncrementalTarget
{
    private static readonly ParseLimits s_limits = new() { MaxInputLength = 1 << 20, MaxAttributesPerTag = 64, MaxNodes = 1 << 16, MaxOpenElements = 256, MaxActiveFormattingElements = 64 };

    public static void Run(ReadOnlySpan<byte> input)
    {
        if (input.Length < 3)
        {
            return;
        }

        int flags = input[0];
        int seed = input[1];
        string html = Encoding.UTF8.GetString(input[2..]);
        bool scripting = (flags & 1) != 0;
        string whole = Parse(html, scripting, 0, 0, out int scriptsA);
        string cut = Parse(html, scripting, (flags >> 1) & 3 | 4, seed, out int scriptsB);
        if (whole.StartsWith("limit", StringComparison.Ordinal) || cut.StartsWith("limit", StringComparison.Ordinal))
        {
            return;
        }

        Check(scriptsA == scriptsB, "the number of scripts depends on the chunking");
        Check(whole == cut, "the tree depends on the chunking: whole " + Esc(whole) + " cut(" + (((flags >> 1) & 3) | 4) + "," + seed + ") " + Esc(cut));
        if (scriptsA == 0 && !html.Contains("selectedcontent", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                Document batch = Document.Parse(html, new ParseOptions { ScriptingEnabled = scripting, Limits = s_limits });
                if (RecursiveAI.OneHtml.Tests.DocumentInvariants.Check(batch) is not null)
                {
                    // A batch tree that breaks its own structural invariants is not a reference to compare with.
                    return;
                }

                string expected = batch.SerializeChildren(batch.Root, scripting);
                Check(expected == whole, "the incremental tree differs from the batch tree: batch " + Esc(expected) + " incremental " + Esc(whole));
            }
            catch (HtmlLimitExceededException)
            {
            }
        }
    }

    private static string Parse(string html, bool scripting, int chunking, int seed, out int scripts)
    {
        int count = 0;
        try
        {
            var p = new IncrementalParser(new IncrementalParserOptions
            {
                ScriptingEnabled = scripting,
                Limits = s_limits,
                MaxWrittenCharacters = 50_000,
                MaxScriptNesting = 8,
                DocumentOptions = new MutableDocumentOptions { MaxNodes = 1 << 16, MaxValueLength = 1 << 20, FragmentLimits = s_limits },
            });
            var rng = new Random(seed);
            ParserResult Handle(ParserResult r)
            {
                while (r.Status is ParserStatus.ScriptReady or ParserStatus.Yielded)
                {
                    if (r.Status == ParserStatus.ScriptReady)
                    {
                        count++;
                        string text = r.Script.TextContent;
                        int action = text.Length % 4;
                        if (action == 1)
                        {
                            ParserResult w = p.Write(("<b>" + (text.Length > 8 ? text[..8] : text) + "</b>").AsSpan());
                            w = Handle(w);
                        }
                        else if (action == 2)
                        {
                            r.Script.Parent.AppendChild(p.Document.CreateElement("hr"));
                        }
                        else if (action == 3 && !r.Script.Parent.IsNull && r.Script.Parent.Kind == NodeKind.Element)
                        {
                            r.Script.Parent.Remove();
                        }
                    }

                    r = p.Resume();
                }

                return r;
            }

            int pos = 0;
            while (pos < html.Length)
            {
                int n = chunking == 0 ? html.Length : Math.Min(html.Length - pos, 1 + rng.Next(chunking == 4 ? 2 : chunking == 5 ? 7 : 40));
                Handle(p.Feed(html.AsSpan(pos, n)));
                pos += n;
            }

            Handle(p.End());
            scripts = count;
            return p.Document.SerializeChildren(p.Document.Root, scripting);
        }
        catch (Exception e) when (e is HtmlLimitExceededException or DomException)
        {
            scripts = count;
            return "limit";
        }
    }

    private static string Esc(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s)
        {
            sb.Append(c is < ' ' or > '~' ? "\\u" + ((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture) : c.ToString());
        }

        return sb.ToString();
    }

    private static void Check(bool ok, string what)
    {
        if (!ok)
        {
            throw new InvalidOperationException("incremental parser invariant failed: " + what);
        }
    }
}
