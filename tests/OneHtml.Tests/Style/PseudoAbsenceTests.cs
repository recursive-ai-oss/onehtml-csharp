using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// "No style for this pseudo-element" is the commonest answer and is held compactly. It must still change when what decides it changes:
/// the interaction state, the element's own style (a host environment value) and the document's size past the first block of bits.
/// </summary>
public class PseudoAbsenceTests
{
    private const int Rows = 300;

    private static string Page()
    {
        var sb = new StringBuilder("<style>li:hover::after{content:'h'} li.k::before{content:'k'} li{padding-top:env(safe-area-inset-top,0px)} li::marker{color:red}</style><ul>");
        for (int i = 0; i < Rows; i++)
        {
            sb.Append(i % 10 == 0 ? "<li class=k id=r" : "<li id=r").Append(i).Append(">x</li>");
        }

        return sb.Append("</ul>").ToString();
    }

    private static readonly PseudoElementKind[] Kinds = System.Enum.GetValues<PseudoElementKind>();

    [Fact]
    public void An_absent_style_appears_with_state_and_goes_again_for_every_row()
    {
        Document doc = Document.Parse(Page());
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        for (int pass = 0; pass < 2; pass++)
        {
            // Ask every kind of every row first so each absence is recorded.
            for (int i = 0; i < Rows; i++)
            {
                Node li = doc.GetElementById("r" + i);
                foreach (PseudoElementKind kind in Kinds)
                {
                    live.GetPseudoStyle(li, kind);
                }
            }

            for (int i = 0; i < Rows; i += 37)
            {
                Node li = doc.GetElementById("r" + i);
                Assert.Null(live.GetPseudoStyle(li, PseudoElementKind.After));
                live.ApplyState(ElementStateChange.Hover(li));
                Assert.Equal("'h'", live.GetPseudoStyle(li, PseudoElementKind.After)!.GetPropertyValue("content"));
                Node other = doc.GetElementById("r" + (i + 1));
                Assert.Null(live.GetPseudoStyle(other, PseudoElementKind.After));
                live.ApplyState(ElementStateChange.Hover(default));
                Assert.Null(live.GetPseudoStyle(li, PseudoElementKind.After));
            }
        }
    }

    [Fact]
    public void Rows_with_a_style_keep_it_and_rows_without_stay_without_after_the_element_style_changes()
    {
        Document doc = Document.Parse(Page());
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        Node k = doc.GetElementById("r0");
        Node plain = doc.GetElementById("r1");
        Assert.NotNull(live.GetPseudoStyle(k, PseudoElementKind.Before));
        Assert.Null(live.GetPseudoStyle(plain, PseudoElementKind.Before));
        Assert.Null(live.GetPseudoStyle(plain, PseudoElementKind.After));
        live.ApplyEnvironment(EnvironmentValues.Default.With("safe-area-inset-top", "20px"));
        Assert.Equal("20px", live.GetStyle(plain).GetComputedValue("padding-top"));
        Assert.Equal("'k'", live.GetPseudoStyle(k, PseudoElementKind.Before)!.GetPropertyValue("content"));
        Assert.Null(live.GetPseudoStyle(plain, PseudoElementKind.Before));
        live.ApplyState(ElementStateChange.Hover(plain));
        Assert.NotNull(live.GetPseudoStyle(plain, PseudoElementKind.After));
        Assert.Null(live.GetPseudoStyle(plain, PseudoElementKind.Before));
    }

    [Fact]
    public void A_static_view_answers_the_same_from_several_threads()
    {
        Document doc = Document.Parse(Page());
        DocumentStyles styles = DocumentStyles.Create(doc);
        int bad = 0;
        System.Threading.Tasks.Parallel.For(0, 8, _ =>
        {
            for (int i = 0; i < Rows; i++)
            {
                Node li = doc.GetElementById("r" + i);
                foreach (PseudoElementKind kind in Kinds)
                {
                    bool has = styles.GetPseudoStyle(li, kind) is not null;
                    bool want = kind == PseudoElementKind.Marker || (kind == PseudoElementKind.Before && i % 10 == 0);
                    if (kind is PseudoElementKind.Marker or PseudoElementKind.Before or PseudoElementKind.After && has != want)
                    {
                        System.Threading.Interlocked.Increment(ref bad);
                    }
                }
            }
        });
        Assert.Equal(0, bad);
    }
}
