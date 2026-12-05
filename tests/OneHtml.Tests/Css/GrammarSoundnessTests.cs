using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;
using Xunit.Sdk;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>
/// <c>DeclarationSupport.IsSupported</c> (CSS.supports, <c>@supports</c>) may accept a value it cannot decide, but must never reject a declaration
/// that the cascade keeps and that is valid. This walks every style sheet, <c>&lt;style&gt;</c> element and <c>style</c> attribute under
/// <c>testdata</c> (and under the directory in <c>ONEHTML_SOUNDNESS_DIR</c> when set), and requires <c>IsSupported</c> to hold for every
/// declaration the cascade's parse-time check accepts, except those listed in <see cref="Invalid"/> with the spec rule that makes them invalid.
/// </summary>
public class GrammarSoundnessTests
{
    // Declarations the cascade keeps only because its check is looser, and that the specification makes invalid.
    // Key: "property: value" exactly as written (after trimming). Reason: the spec text.
    private static readonly Dictionary<string, string> Invalid = new(StringComparer.Ordinal)
    {
        // margin-trim is none | block | inline | [block-start || block-end || inline-start || inline-end] (CSS Box 4); block() is not a keyword.
        // The page is a web-platform-test that expects the declaration to be dropped.
        ["margin-trim: block-start block()"] = "CSS Box 4, margin-trim: block() is not part of the grammar (css-syntax/invalid-margin-trim-block-balancing)",
        // CSS Shapes 2, shape(): every command is one of move, line, hline, vline, curve, smooth, arc or close; foo() is none of them.
        // The page is a web-platform-test that expects the declaration to be dropped.
        ["clip-path: shape(from 0 0, foo())"] = "CSS Shapes 2, shape(): foo() is not a shape command (css-syntax/invalid-shape-block-balancing)",
        // CSS Transforms 2, rotateZ() takes exactly one <angle>; four arguments is the rotate3d() form.
        ["transform: rotateZ(0, 0, 1, 270deg)"] = "CSS Transforms 2, rotateZ() takes one angle (an accessibility test page where the declaration is ignored)",
    };

    [Theory]
    [InlineData("min-block-size", "calc-size(auto, max(size, 24px, 1lh))")]
    [InlineData("min-inline-size", "calc-size(auto, max(size, 24px))")]
    [InlineData("block-size", "calc(max(24px, 1lh) * attr(size type(<integer>), 4))")]
    [InlineData("width", "calc(attr(data-w px, 10px) + 1px)")]
    [InlineData("margin", "attr(data-m px) 1px")]
    [InlineData("border-image", "linear-gradient(to right, orange, blue) 1 1")]
    [InlineData("border-image", "url(a.png) 30 / 10px round")]
    [InlineData("container-name", "foo bar")]
    [InlineData("container", "my-container / inline-size")]
    [InlineData("scroll-timeline", "--foo inline")]
    [InlineData("view-timeline", "--foo inline 10px")]
    [InlineData("timeline-scope", "--a, --b")]
    public void Valid_declarations_are_supported(string property, string value) =>
        Assert.True(DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values), property + ": " + value);

    [Theory]
    [InlineData("margin-trim", "block-start block()")]
    [InlineData("width", "x")]
    [InlineData("border-image", "1 1 1 1 1 1")]
    [InlineData("container-name", "foo, bar")]
    [InlineData("container-name", "foo and")]
    [InlineData("container-name", "not")]
    [InlineData("container-name", "a or b")]
    [InlineData("timeline-scope", "foo")]
    public void Plainly_invalid_declarations_are_still_rejected(string property, string value) =>
        Assert.False(DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values), property + ": " + value);

    [Fact]
    public void IsSupported_accepts_every_declaration_the_cascade_keeps()
    {
        var roots = new List<string> { TestPaths.TestData };
        if (Environment.GetEnvironmentVariable("ONEHTML_SOUNDNESS_DIR") is { Length: > 0 } extra)
        {
            roots.Add(extra);
        }

        var rejected = new SortedDictionary<string, int>(StringComparer.Ordinal);
        s_looser.Clear();
        s_looserTotal = 0;
        long files = 0, declarations = 0, kept = 0;
        foreach (string root in roots)
        {
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                bool css = file.EndsWith(".css", StringComparison.Ordinal);
                if (!css && !file.EndsWith(".html", StringComparison.Ordinal) && !file.EndsWith(".htm", StringComparison.Ordinal))
                {
                    continue;
                }

                // The page's declarations are the @page `size` descriptor (CSS Page 3), which shares its name with the CSS Sizing 4 `size`
                // shorthand the property table lists; descriptors are not property declarations.
                if (file.EndsWith("css-page/parsing/size-valid.html", StringComparison.Ordinal))
                {
                    continue;
                }

                var info = new FileInfo(file);
                if (info.Length > 4_000_000)
                {
                    continue;
                }

                files++;
                string text = Encoding.UTF8.GetString(File.ReadAllBytes(file));
                var sheets = new List<string>();
                var styles = new List<string>();
                if (css)
                {
                    sheets.Add(text);
                }
                else
                {
                    Document doc;
                    try
                    {
                        doc = Document.Parse(text);
                    }
                    catch (HtmlLimitExceededException)
                    {
                        continue;
                    }

                    foreach (Node e in doc.Root.DescendantElements)
                    {
                        if (e.LocalName == "style")
                        {
                            sheets.Add(e.TextContent ?? string.Empty);
                        }
                        else if (e.GetAttribute("style") is { Length: > 0 } s)
                        {
                            styles.Add(s);
                        }
                    }
                }

                foreach (string sheet in sheets)
                {
                    Walk(sheet, false, ref declarations, ref kept, rejected);
                }

                foreach (string s in styles)
                {
                    Walk(s, true, ref declarations, ref kept, rejected);
                }
            }
        }

        string summary = $"{files} files, {declarations} declarations, {kept} kept by the cascade check, {rejected.Count} distinct rejected by IsSupported";

        // The other direction: what the grammar accepts and the cascade's parse-time check drops. A grammar that replaced the check would keep these.
        string looser = $"{s_looserTotal} declarations ({s_looser.Count} distinct) are dropped by the cascade check and accepted by IsSupported" + Environment.NewLine +
            string.Join(Environment.NewLine, s_looser.OrderByDescending(kv => kv.Value).Take(40).Select(kv => $"{kv.Value}x {kv.Key}"));
        if (Environment.GetEnvironmentVariable("ONEHTML_SOUNDNESS_SUMMARY") is { Length: > 0 } outFile)
        {
            File.WriteAllText(outFile, summary + Environment.NewLine + looser + Environment.NewLine + "rejected by IsSupported, kept by the cascade check:" + Environment.NewLine + string.Join(Environment.NewLine, rejected.Select(kv => $"{kv.Value}x {kv.Key}")) + Environment.NewLine);
        }

        var unexplained = rejected.Where(kv => !Invalid.ContainsKey(kv.Key)).ToList();
        if (unexplained.Count > 0)
        {
            throw new XunitException(summary + Environment.NewLine + string.Join(Environment.NewLine, unexplained.Take(60).Select(kv => $"{kv.Value}x {kv.Key}")));
        }

        Assert.True(kept > 1000, summary);
    }

    private static readonly SortedDictionary<string, int> s_looser = new(StringComparer.Ordinal);
    private static long s_looserTotal;

    private static void Walk(string text, bool declarationList, ref long declarations, ref long kept, SortedDictionary<string, int> rejected)
    {
        CssTree root;
        try
        {
            root = declarationList ? CssTree.ParseDeclarationList(text) : CssTree.ParseStylesheet(text);
        }
        catch (CssLimitExceededException)
        {
            return;
        }

        var stack = new Stack<CssTree>();
        stack.Push(root);
        int guard = 0;
        while (stack.Count > 0 && guard++ < 100_000)
        {
            CssTree tree = stack.Pop();
            foreach (CssNode n in tree.Root.Children)
            {
                Visit(n, stack, ref declarations, ref kept, rejected);
            }
        }
    }

    private static void Visit(CssNode n, Stack<CssTree> stack, ref long declarations, ref long kept, SortedDictionary<string, int> rejected)
    {
        switch (n.Kind)
        {
            case CssNodeKind.Declaration:
            {
                if (n.IsCustomProperty)
                {
                    return;
                }

                declarations++;
                string name = n.Name;
                if (!PropertyTable.TryGet(name, out _))
                {
                    return;
                }

                ComponentValueList value = n.Value;
                if (!DeclarationSupport.IsSupportedForCascade(name, value))
                {
                    if (DeclarationSupport.IsSupported(name, value))
                    {
                        string lk = name + ": " + value.Raw.ToString().Trim();
                        if (lk.Length > 120)
                        {
                            lk = lk[..120];
                        }

                        s_looserTotal++;
                        if (s_looser.Count < 5000 || s_looser.ContainsKey(lk))
                        {
                            s_looser[lk] = s_looser.GetValueOrDefault(lk) + 1;
                        }
                    }

                    return;
                }

                kept++;
                if (!DeclarationSupport.IsSupported(name, value))
                {
                    string key = name + ": " + value.Raw.ToString().Trim();
                    rejected[key] = rejected.GetValueOrDefault(key) + 1;
                }

                return;
            }

            case CssNodeKind.QualifiedRule or CssNodeKind.AtRule when n.HasBlock:
            {
                CssRange c = n.ContentRange;
                if (c.Length > 0 && c.Length < 4_000_000)
                {
                    string inner = n.Tree.Text.Substring(c.Start, c.Length);
                    try
                    {
                        stack.Push(CssTree.ParseBlockContents(inner));
                    }
                    catch (CssLimitExceededException)
                    {
                    }
                }

                return;
            }
        }
    }
}
