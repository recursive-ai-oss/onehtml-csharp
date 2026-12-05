using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>A page parsed in pieces gives its elements the same custom element registries as the same page parsed in one go (HTML 13.2.6.1, 13.2.6.4.4).</summary>
public class IncrementalRegistryTests
{
    private const string Page =
        "<!doctype html><html><body><a-b id=one></a-b>" +
        "<div id=h1><template shadowrootmode=open shadowrootcustomelementregistry><p id=n1></p><x-y></x-y></template></div>" +
        "<div id=h2><template shadowrootmode=open shadowrootreferencetarget=t><p id=g1></p></template></div>" +
        "<section customelementregistry><span id=s1><i id=s2></i></span></section>" +
        "<template id=t1><b id=tb><template shadowrootmode=closed><u id=tu></u></template></b></template>" +
        "<my-host id=h3><template shadowrootmode=open><em id=e1></em></template></my-host></body></html>";

    // Every node in tree order, shadow roots and template contents included, with whether its registry is null, the global one or another, and
    // for a root whether it is available to its host's element internals.
    private static string Describe(MutableDocument d)
    {
        var sb = new StringBuilder();
        var stack = new Stack<MutableNode>();
        stack.Push(d.DocumentElement);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            CustomElementRegistry? r = n.CustomElementRegistry;
            sb.Append(n.LocalName).Append(n.Kind == NodeKind.Element && n.GetAttribute("id") is { } id ? "#" + id : string.Empty).Append(n.IsShadowRoot ? "#root" : string.Empty).Append('=')
                .Append(r is null ? "null" : ReferenceEquals(r, d.CustomElements) ? "global" : "other");
            if (n.IsShadowRoot)
            {
                sb.Append(" ref=").Append(n.ReferenceTarget ?? "-");
            }

            sb.Append('\n');
            var kids = new List<MutableNode>();
            for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Element)
                {
                    kids.Add(c);
                }
            }

            if (n.Kind == NodeKind.Element && !n.ShadowRoot.IsNull)
            {
                kids.Insert(0, n.ShadowRoot);
            }

            if (n.Kind == NodeKind.Element && !n.TemplateContent.IsNull)
            {
                kids.Insert(0, n.TemplateContent);
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return sb.ToString();
    }

    [Theory]
    [InlineData(false, "whole")]
    [InlineData(true, "whole")]
    [InlineData(true, "three")]
    [InlineData(true, "one")]
    [InlineData(false, "one")]
    public void Streaming_and_batch_parses_agree_on_registries(bool registryFirst, string chunking)
    {
        MutableDocument batch = MutableDocument.Parse(Page);
        _ = batch.CustomElements;
        var parser = new IncrementalParser(new IncrementalParserOptions());
        if (registryFirst)
        {
            _ = parser.Document.CustomElements;
        }

        int pos = 0;
        foreach (int n in Chunking.Sizes(chunking, Page.Length, 1))
        {
            ParserDriver.Handle(parser, parser.Feed(Page.AsSpan(pos, n)), null);
            pos += n;
        }

        ParserDriver.Handle(parser, parser.End(), null);
        MutableDocument live = parser.Document;
        _ = live.CustomElements;
        string expected = Describe(batch);
        Assert.Contains("p#n1=null", expected);
        Assert.Contains("p#g1=global", expected);
        Assert.Equal(expected, Describe(live));
    }
}
