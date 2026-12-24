using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>
/// A <c>::scroll-button()</c> that only the user-agent sheet styles is answered without matching, also in a document whose shadow trees have
/// scoped rules of other kinds.
/// </summary>
public class ScrollButtonSkipTests
{
    private static readonly string[] Outer = ["p::before{content:'o'}", "div::scroll-button(up){content:'u'}", "#h::part(x)::scroll-button(down){content:'d'}", "#h::part(x){color:red}", "div{overflow:scroll}", "#h::part(x)::scroll-button(*){content:'s'}"];

    private static readonly string[] Inner = [":host{color:red}", ":host::scroll-button(left){content:'l'}", "::slotted(p){color:red}", "p::scroll-button(right){content:'r'}", "div::scroll-button(*){content:'a'}", ":host::before{content:'h'}", "::slotted(p)::scroll-button(*){content:'t'}"];

    private static readonly PseudoElementKind[] Buttons = Array.FindAll(Enum.GetValues<PseudoElementKind>(), k => k is >= PseudoElementKind.ScrollButtonUp and <= PseudoElementKind.ScrollButtonNext);

    [Fact]
    public void The_short_answer_equals_matching_the_rules()
    {
        var random = new Random(13);
        int styled = 0, unstyled = 0;
        for (int round = 0; round < 80; round++)
        {
            string html = "<!doctype html><style>" + Some(random, Outer) + "</style><div id=h><template shadowrootmode=open><style>" + Some(random, Inner)
                + "</style><div part=x><slot></slot></div><p part=x>s</p></template><p>l</p></div><p>t</p>";
            Document document = Document.Parse(html);
            DocumentStyles styles = DocumentStyles.Create(document);

            // The rules name their shadow trees by number, which the match options turn into the roots of this document.
            var options = new SelectorMatchOptions { TreeMap = styles.Engine.FrameOf(document) is { } frame ? new ScopeMap(frame, styles.Engine.Db) : null };
            var nodes = new Stack<Node>();
            nodes.Push(document.DocumentElement);
            while (nodes.Count > 0)
            {
                Node e = nodes.Pop();
                foreach (Node child in e.Children)
                {
                    nodes.Push(child);
                }

                if (!e.ShadowRoot.IsNull)
                {
                    foreach (Node child in e.ShadowRoot.Children)
                    {
                        nodes.Push(child);
                    }
                }

                foreach (PseudoElementKind kind in Buttons)
                {
                    ComputedStyle? matched = styles.Engine.ComputePseudo(e, PseudoNames.Of(kind), styles.GetStyle(e), options);
                    ComputedStyle? answered = styles.GetPseudoStyle(e, kind);
                    Assert.Equal(matched is null, answered is null);
                    Assert.Equal(matched?.GetPropertyValue("content"), answered?.GetPropertyValue("content"));
                    _ = matched is null ? unstyled++ : styled++;
                }
            }
        }

        Assert.True(styled > 50 && unstyled > 50, styled + " " + unstyled);
    }

    private static string Some(Random random, string[] rules)
    {
        var css = new StringBuilder();
        foreach (string rule in rules)
        {
            if (random.Next(3) == 0)
            {
                css.Append(rule);
            }
        }

        return css.ToString();
    }
}
