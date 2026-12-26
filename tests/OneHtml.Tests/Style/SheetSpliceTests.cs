using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A few sheets that come and go among many are the only ones flattened and indexed: the others are taken over, and the styles are
/// those a fresh gather gives.
/// </summary>
public class SheetSpliceTests
{
    private const int Sheets = 30;

    private static readonly string[] Properties = ["color", "width", "height", "margin-top", "outline-width", "text-indent", "animation-name", "--v"];

    // Every sheet has a selector the others have too, so a wrong order shows.
    private static string Css(int k) =>
        $"@layer base, app; .a{{width:{k}px}} .b .c{k}{{height:{k}px}} @layer app{{.a{{color:rgb({k},0,0)}} p{{text-indent:{k}px}}}} "
        + $"@layer base{{p{{margin-top:{k}px}}}} @media (min-width:100px){{.a:hover{{outline:{k}px solid}} a:focus ~ .b{{height:{k}px}}}} "
        + $"@keyframes k{k % 3}{{from{{width:0}}}} .b{{animation-name:k{k % 3};--v:{k}}} .d:has(> .a) p::before{{content:'{k}'}}";

    private static readonly StyleSourceOptions Source = new()
    {
        BaseUrl = "https://example.test/",
        Resolver = url => new StylesheetResource(Css(int.Parse(url["https://example.test/".Length..^4], System.Globalization.CultureInfo.InvariantCulture))),
    };

    private static MutableDocument Page()
    {
        var h = new StringBuilder("<!doctype html><head>");
        for (int k = 0; k < Sheets; k++)
        {
            h.Append("<link rel=stylesheet href=").Append(k).Append(".css>");
        }

        h.Append("</head><body><div class=d><p class=a><a href=#>x</a></p><p class='b c3'>y</p><span class='c7 b'>z</span></div>");
        return MutableDocument.Parse(h.ToString());
    }

    private static MutableNode Link(MutableDocument d, int k)
    {
        MutableNode link = d.CreateElement("link");
        link.SetAttribute("rel", "stylesheet");
        link.SetAttribute("href", k.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".css");
        return link;
    }

    private static MutableNode Child(MutableNode parent, int index)
    {
        MutableNode c = parent.FirstChild;
        for (; index > 0; index--)
        {
            c = c.NextSibling;
        }

        return c;
    }

    private static string State(DocumentStyles styles)
    {
        var sb = new StringBuilder();
        foreach (Node e in styles.Document.Root.DescendantElements)
        {
            ComputedStyle s = styles.GetStyle(e);
            sb.Append(e.LocalName).Append(':');
            foreach (string property in Properties)
            {
                DeclarationSource? source = s.GetSource(property);
                sb.Append(s.GetComputedValue(property)).Append('/').Append(source?.SheetUrl).Append(source?.SelectorText).Append(source?.LayerName).Append(';');
            }

            sb.Append(styles.GetPseudoStyle(e, PseudoElementKind.Before)?.GetComputedValue("content")).Append('\n');
        }

        foreach (StyleSheetInfo sheet in styles.Sheets)
        {
            sb.Append(sheet.Url).Append(sheet.Owner.IsNull ? string.Empty : sheet.Owner.LocalName + sheet.Owner.Index).Append(' ');
        }

        return sb.Append(styles.RuleCount).ToString();
    }

    private static void Same(MutableDocument d, WorkingSnapshot snapshot, DocumentStyles styles)
    {
        DocumentStyles fresh = DocumentStyles.Create(snapshot.Document, styles.Context, d.CreateStyleSourceOptions(snapshot, Source));
        Assert.Equal(State(fresh), State(styles));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(Sheets)]
    public void SheetsThatStayAreTakenOver(int at)
    {
        MutableDocument d = Page();
        WorkingSnapshot first = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, d.CreateStyleSourceOptions(first, Source));
        styles.ComputeAll();
        MutableNode head = d.DocumentElement.FirstChild;
        MutableNode target = d.DocumentElement.LastChild.FirstChild.FirstChild;
        var added = new List<MutableNode>();

        DocumentStyles Restyle()
        {
            DocumentCommit commit = d.Commit();
            DocumentStyles next = styles.Restyle(commit).Styles;
            Same(d, commit.Snapshot, next);
            return next;
        }

        void Step(int expectedTakenOver)
        {
            var before = styles.Database.Segments.ToHashSet();
            styles = Restyle();
            Assert.Equal(expectedTakenOver, styles.Database.Segments.Count(before.Contains));

            // A class that only the new sheets or only the old ones read is found again, and so is what a state reaches.
            target.SetAttribute("class", "a c41");
            styles = Restyle();
            target.SetAttribute("class", "a");
            styles = Restyle();
            Node hovered = styles.Document.Root.QuerySelector("a");
            DocumentStyles hover = styles.WithContext(styles.Context.WithHover(hovered).WithFocus(hovered));
            DocumentStyles fresh = DocumentStyles.Create(styles.Document, hover.Context, styles.SourceOptions);
            Assert.Equal(State(fresh), State(hover));
        }

        target.SetAttribute("class", "a c3");
        styles = Restyle();
        MutableNode anchor = at < Sheets ? Child(head, at) : default;
        for (int k = 40; k < 43; k++)
        {
            MutableNode link = Link(d, k);
            if (anchor.IsNull)
            {
                head.AppendChild(link);
            }
            else
            {
                head.InsertBefore(link, anchor);
            }

            added.Add(link);
        }

        Step(Sheets);
        added[1].SetAttribute("href", "50.css");
        Step(Sheets + 2);
        foreach (MutableNode link in added)
        {
            link.Remove();
        }

        Step(Sheets);
        Child(head, 4).Remove();
        Step(Sheets - 1);
    }

    [Fact]
    public void SheetsThatComeAndGoLeaveNothingBehind()
    {
        MutableDocument d = Page();
        var documents = new List<WeakReference>();
        DocumentStyles styles = Cycle(d, documents, 600);
        for (int k = 0; k < 4; k++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        // The rules keep the documents of their owner elements: a bounded number, not one for every change.
        Assert.InRange(documents.Count(r => r.IsAlive), 1, 40);
        Assert.InRange(styles.Database.NextRuleId, styles.RuleCount, (3 * styles.RuleCount) + 4096);
        Assert.InRange(styles.Database.NextSlot, 1, (5 * styles.Database.Segments.Count) + 1024);
        GC.KeepAlive(styles);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static DocumentStyles Cycle(MutableDocument d, List<WeakReference> documents, int times)
    {
        WorkingSnapshot snapshot = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, d.CreateStyleSourceOptions(snapshot, Source));
        styles.ComputeAll();
        MutableNode head = d.DocumentElement.FirstChild;
        var added = new Queue<MutableNode>();
        for (int i = 0; i < times; i++)
        {
            // Sheets of text never seen before, among the others; a few stay for a while.
            MutableNode link = Link(d, 1000 + i);
            head.InsertBefore(link, Child(head, 10));
            added.Enqueue(link);
            if (added.Count > 8)
            {
                added.Dequeue().Remove();
            }

            DocumentCommit commit = d.Commit();
            styles = styles.Restyle(commit).Styles;
            styles.ComputeAll();
            documents.Add(new WeakReference(commit.Snapshot.Document));
        }

        Same(d, d.Commit().Snapshot, styles);
        return styles;
    }
}
