using BenchmarkDotNet.Attributes;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Benchmarks;

/// <summary>
/// The setters a script runtime calls over and over on a small element, one call per operation: replacing the text of an element that already
/// has one text node (the replaced node is released, as a host does), setting a small fragment as inner HTML, and reading it back.
/// </summary>
[MemoryDiagnoser]
public class MarkupSetterBenchmarks
{
    private MutableDocument _doc = null!;
    private MutableNode _text;
    private MutableNode _box;
    private int _flip;
    private readonly MutableNode[] _kids = new MutableNode[16];

    [GlobalSetup]
    public void Setup()
    {
        _doc = MutableDocument.Parse("<!DOCTYPE html><html><body><p id=t>x</p><div id=b><b>x</b></div></body></html>");
        _text = _doc.DocumentElement.QuerySelector("#t");
        _box = _doc.DocumentElement.QuerySelector("#b");
    }

    /// <summary><c>SetTextContent</c> on an element with one text node, the release of the old node, and the commit.</summary>
    [Benchmark]
    public object ReplaceTextAndCommit()
    {
        MutableNode old = _text.FirstChild;
        _text.SetTextContent((++_flip & 1) == 0 ? "hello" : "world");
        _doc.Release(old);
        return _doc.Commit();
    }

    /// <summary><c>SetInnerHtml</c> of a 29-character fragment and the commit; the replaced children are released.</summary>
    [Benchmark]
    public object SetSmallInnerHtmlAndCommit()
    {
        int count = 0;
        for (MutableNode c = _box.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            _kids[count++] = c;
        }

        _box.SetInnerHtml((++_flip & 1) == 0 ? "<b>hello</b> and <i>there</i>" : "<b>world</b> and <i>here</i>");
        for (int i = 0; i < count; i++)
        {
            _doc.Release(_kids[i]);
        }

        return _doc.Commit();
    }

    /// <summary><c>SerializeChildren</c> of the small fragment.</summary>
    [Benchmark]
    public int SerializeSmall() => _doc.SerializeChildren(_box).Length;
}
