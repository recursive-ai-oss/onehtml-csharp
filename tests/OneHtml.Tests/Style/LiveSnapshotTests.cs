using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><see cref="LiveDocumentStyles.ToSnapshot"/> across a sequence of changes.</summary>
public sealed class LiveSnapshotTests
{
    [Fact]
    public void Each_snapshot_equals_a_fresh_cascade_and_never_changes()
    {
        var html = "<!DOCTYPE html><style>" + FormFixture.Css
            + "div:hover{color:blue}div:hover::before{content:'h'}p::before{content:'p'}input:focus~p{font-size:20px}</style><body>";
        for (int i = 0; i < 60; i++)
        {
            html += $"<div><input type=checkbox id=c{i}><label>l</label><p>t<span class=hint>h</span></p></div>";
        }

        Document doc = Document.Parse(html);
        DocumentStyles start = DocumentStyles.Create(doc);
        start.ComputeAll();
        LiveDocumentStyles live = LiveDocumentStyles.Create(start);
        DocumentStyles first = live.ToSnapshot();
        Assert.Same(first, live.ToSnapshot());
        Assert.Empty(first.ChangedElements);

        var taken = new List<(DocumentStyles Snapshot, List<string> Values)>();
        var random = new Random(1);
        for (int step = 0; step < 120; step++)
        {
            Node box = doc.GetElementById("c" + random.Next(60));
            switch (random.Next(4))
            {
                case 0:
                    live.ApplyFormState([FormStateChange.Checked(box, random.Next(2) == 0)]);
                    break;
                case 1:
                    live.ApplyFormState([FormStateChange.Disabled(box, random.Next(2) == 0 ? true : null)]);
                    break;
                case 2:
                    live.ApplyState(ElementStateChange.Hover(box.ParentElement));
                    break;
                default:
                    live.ApplyState(ElementStateChange.Focus(box));
                    break;
            }

            // Two changes may fall between two snapshots.
            if (step % 3 == 1)
            {
                continue;
            }

            DocumentStyles snapshot = live.ToSnapshot();
            Assert.Same(snapshot, live.ToSnapshot());
            Assert.Equal(live.GetContext().FormState, snapshot.Context.FormState);
            List<string> values = Values(snapshot);
            Assert.Equal(Values(DocumentStyles.Create(doc, live.GetContext())), values);
            Assert.Equal(Differing(start, snapshot), snapshot.ChangedElements);
            taken.Add((snapshot, values));
        }

        foreach ((DocumentStyles snapshot, List<string> values) in taken)
        {
            Assert.Equal(values, Values(snapshot));
        }
    }

    private static List<int> Differing(DocumentStyles start, DocumentStyles now) =>
        now.Document.DocumentElement.QuerySelectorAll("*").Where(e => !ReferenceEquals(start.GetStyle(e), now.GetStyle(e))).Select(e => e.Index).ToList();

    private static List<string> Values(DocumentStyles styles)
    {
        var values = new List<string>();
        foreach (Node e in styles.Document.DocumentElement.QuerySelectorAll("*"))
        {
            ComputedStyle s = styles.GetStyle(e);
            foreach (string name in new[] { "display", "color", "font-size", "outline-style", "opacity", "background-color", "cursor", "word-spacing" })
            {
                values.Add(s.GetPropertyValue(name));
            }

            values.Add(styles.GetPseudoStyle(e, PseudoElementKind.Before)?.GetPropertyValue("content") ?? "");
        }

        return values;
    }
}
