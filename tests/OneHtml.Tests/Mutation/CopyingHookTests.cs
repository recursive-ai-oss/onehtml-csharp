using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

public sealed class CopyingHookTests
{
    private sealed class Copies : MutationHooks
    {
        public List<string> Seen { get; } = [];
        public System.Action<MutableNode>? OnCopy { get; set; }

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value)
        {
            bool copying = element.Document!.IsCopying;
            Seen.Add($"{localName}={value}:{copying}");
            if (copying && localName == "id")
            {
                OnCopy?.Invoke(element);
            }
        }

        public override void CloningSteps(MutableNode copy, MutableNode source, bool subtree) => Seen.Add("clone:" + copy.Document!.IsCopying);
    }

    private static (MutableDocument, Copies, MutableNode) Make(string markup)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>" + markup);
        var hooks = new Copies();
        d.AddMutationHooks(hooks);
        return (d, hooks, d.Root.QuerySelector("body"));
    }

    [Fact]
    public void CloneAndImportAreCopies()
    {
        (MutableDocument d, Copies hooks, MutableNode body) = Make("<p style='a:b'></p>");
        d.CloneNode(body.FirstChild);
        d.ImportNode(body.FirstChild);
        MutableDocument other = MutableDocument.Parse("<!doctype html><body><p style='c:d'></p>");
        d.ImportNode(other.Root.QuerySelector("p"), true);
        d.Import(Document.Parse("<p style='e:f'></p>").Root.QuerySelector("p"));
        Assert.Equal(["style=a:b:True", "clone:True", "style=a:b:True", "clone:True", "style=c:d:True", "clone:True", "style=e:f:True"], hooks.Seen);
        Assert.False(d.IsCopying);
    }

    [Fact]
    public void ParsedMarkupAndOtherChangesAreNotCopies()
    {
        (MutableDocument d, Copies hooks, MutableNode body) = Make(string.Empty);
        body.SetInnerHtml("<p title=t></p>");
        body.FirstChild.SetAttribute("title", "u");
        body.SetHtmlUnsafe("<div><template shadowrootmode=open><p title=s></p></template></div>");
        Assert.Equal(["title=t:False", "title=u:False", "title=s:False"], hooks.Seen);
    }

    [Fact]
    public void TheCopyIntoSelectedContentIsACopy()
    {
        (_, Copies hooks, MutableNode body) = Make(string.Empty);
        body.SetInnerHtml("<select><button><selectedcontent></selectedcontent></button><option><span style='a:b'></span></option></select>");
        // In tree order the parser's own copy and then the parsed span it copied, and last the copy made again when the select is inserted.
        Assert.Equal(["style=a:b:True", "style=a:b:False", "style=a:b:True", "clone:True"], hooks.Seen);
    }

    [Fact]
    public void WhatAStepChangesDuringACopyIsNotPartOfIt()
    {
        (MutableDocument d, Copies hooks, MutableNode body) = Make("<p id=a title=t></p>");
        MutableNode aside = d.CreateElement("div");
        hooks.OnCopy = copy =>
        {
            aside.SetAttribute("lang", "en");
            aside.SetInnerHtml("<b dir=rtl></b>");
        };
        d.CloneNode(body.FirstChild);
        Assert.Equal(["id=a:True", "lang=en:False", "dir=rtl:False", "title=t:True", "clone:True"], hooks.Seen);
    }
}
