using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Benchmarks;

/// <summary>
/// The costs a script host pays for DOM scripting: building and dispatching events, the per-node bookkeeping of a mutation
/// transaction (create, set text, append, commit), and <c>innerHTML</c> in both directions. Each row is per operation (per
/// event, per node) so the numbers read the same at any batch size.
/// </summary>
[MemoryDiagnoser]
public class EventBenchmarks
{
    private MutableDocument _doc = null!;
    private MutableNode _leaf;
    private MutableNode _listened;
    private DomEvent _reused = null!;
    private int _hits;

    [GlobalSetup]
    public void Setup()
    {
        _doc = MutableDocument.Parse("<!DOCTYPE html><html><body><div id=a><section><ul><li><a id=leaf href=x>x</a></li></ul></section></div><div id=b><p id=leaf2>y</p></div></body></html>");
        _leaf = _doc.DocumentElement.QuerySelector("#leaf");
        _listened = _doc.DocumentElement.QuerySelector("#leaf2");
        MutableNode a = _doc.DocumentElement.QuerySelector("#a");
        a.AddEventListener("click", _ => _hits++);
        _listened.AddEventListener("click", _ => _hits++);
        _reused = new DomEvent("ping", bubbles: true);
    }

    /// <summary>Constructing an event that is never dispatched.</summary>
    [Benchmark]
    public DomEvent ConstructOnly() => _hits < 0 ? _reused : new("click", bubbles: true, cancelable: true);

    /// <summary>Construct and dispatch on a four-deep target; no listener on the path wants "ping".</summary>
    [Benchmark]
    public bool ConstructDispatchNoListeners() => _leaf.DispatchEvent(new DomEvent("ping", bubbles: true));

    /// <summary>Construct and dispatch; a listener on the target's ancestor and one on a sibling branch (click bubbles).</summary>
    [Benchmark]
    public bool ConstructDispatchListeners() => _leaf.DispatchEvent(new DomEvent("click", bubbles: true, cancelable: true));

    /// <summary>Construct and dispatch on a target with its own listener.</summary>
    [Benchmark]
    public bool ConstructDispatchOwnListener() => _listened.DispatchEvent(new DomEvent("click", bubbles: true, cancelable: true));

    /// <summary>A caller-owned event reset and dispatched again: the reusable-event path.</summary>
    [Benchmark]
    public bool ReusedDispatchNoListeners()
    {
        _reused.Reset("ping", bubbles: true);
        return _leaf.DispatchEvent(_reused);
    }
}

/// <summary>
/// Building nodes in a <see cref="MutableDocument"/>: <see cref="Count"/> list items, each created, given text, appended and the
/// whole batch committed. Rows are per node (the batch divided by <see cref="Count"/>).
/// </summary>
[MemoryDiagnoser]
public class BuildBenchmarks
{
    private MutableDocument _doc = null!;
    private MutableNode _list;
    private MutableNode[] _items = null!;

    /// <summary>Nodes per batch.</summary>
    [Params(10_000)]
    public int Count { get; set; }

    [IterationSetup]
    public void Fresh()
    {
        _doc = MutableDocument.Parse("<!DOCTYPE html><html><body><ul id=l></ul></body></html>");
        _list = _doc.DocumentElement.QuerySelector("#l");
        _items = new MutableNode[Count];
        for (int i = 0; i < Count; i++)
        {
            _items[i] = _doc.CreateElement("li");
        }

        _doc.Commit();
    }

    /// <summary>CreateElement alone (the setup already did one batch; this makes a second).</summary>
    [Benchmark(OperationsPerInvoke = 10_000)]
    public int CreateElement()
    {
        int n = 0;
        for (int i = 0; i < Count; i++)
        {
            n += _doc.CreateElement("li").IsNull ? 0 : 1;
        }

        return n;
    }

    /// <summary>SetTextContent on elements that have no children.</summary>
    [Benchmark(OperationsPerInvoke = 10_000)]
    public void SetTextContent()
    {
        for (int i = 0; i < Count; i++)
        {
            _items[i].SetTextContent("Entry");
        }
    }

    /// <summary>AppendChild of detached elements to one list.</summary>
    [Benchmark(OperationsPerInvoke = 10_000)]
    public void AppendChild()
    {
        for (int i = 0; i < Count; i++)
        {
            _list.AppendChild(_items[i]);
        }
    }

    /// <summary>Create, SetTextContent, AppendChild for each node, then one Commit.</summary>
    [Benchmark(OperationsPerInvoke = 10_000)]
    public object CreateTextAppendCommit()
    {
        for (int i = 0; i < Count; i++)
        {
            MutableNode li = _doc.CreateElement("li");
            li.SetTextContent("Entry");
            _list.AppendChild(li);
        }

        return _doc.Commit();
    }

    /// <summary>Appends the pre-made elements (with text) and commits: the commit's share per node.</summary>
    [Benchmark(OperationsPerInvoke = 10_000)]
    public object AppendAndCommit()
    {
        for (int i = 0; i < Count; i++)
        {
            _list.AppendChild(_items[i]);
        }

        return _doc.Commit();
    }
}

/// <summary><c>innerHTML</c> set and get on a mid-size fragment (about 3 KB, 60 elements), against AngleSharp.</summary>
[MemoryDiagnoser]
public class InnerHtmlBenchmarks
{
    private string _html = null!;
    private MutableDocument _doc = null!;
    private MutableNode _host;
    private IElement _angleHost = null!;
    private readonly MutableNode[] _old = new MutableNode[64];

    [GlobalSetup]
    public void Setup()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 12; i++)
        {
            sb.Append("<div class=\"card c").Append(i).Append("\" data-id=\"").Append(i).Append("\"><h3>Title ").Append(i)
                .Append("</h3><p>Some <b>bold</b> and <a href=\"/p/").Append(i).Append("\">linked</a> text &amp; more.</p><ul><li>One</li><li>Two</li></ul></div>");
        }

        _html = sb.ToString();
        _doc = MutableDocument.Parse("<!DOCTYPE html><html><body><div id=h></div></body></html>");
        _host = _doc.DocumentElement.QuerySelector("#h");
        _host.SetInnerHtml(_html);
        _doc.Commit();

        var ad = new HtmlParser().ParseDocument("<!DOCTYPE html><html><body><div id=h></div></body></html>");
        _angleHost = ad.GetElementById("h")!;
        _angleHost.InnerHtml = _html;
    }

    /// <summary>
    /// Fragment parse and replace of the children, then the commit and the release of the replaced children, which is what a host
    /// does to give their slots back (without it the arena fills up). The handles are collected into a reused array first.
    /// </summary>
    [Benchmark]
    public object OneHtmlSetInnerHtml()
    {
        int n = 0;
        for (MutableNode c = _host.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            _old[n++] = c;
        }

        _host.SetInnerHtml(_html);
        for (int i = 0; i < n; i++)
        {
            _doc.Release(_old[i]);
        }

        return _doc.Commit();
    }

    /// <summary>Fragment parse and replace of the children.</summary>
    [Benchmark]
    public void AngleSharpSetInnerHtml() => _angleHost.InnerHtml = _html;

    /// <summary>The fragment serialization of the children.</summary>
    [Benchmark]
    public string OneHtmlSerializeChildren() => _doc.SerializeChildren(_host);

    /// <summary>The fragment serialization of the children.</summary>
    [Benchmark]
    public string AngleSharpInnerHtml() => _angleHost.InnerHtml;
}
