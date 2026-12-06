using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Benchmarks;

/// <summary>
/// One animation tick of three registered custom properties (a number, a length and a colour, all inheriting) on an element with eight descendants,
/// each reading them through <c>var()</c>: set the new values, then read the resulting <c>opacity</c>, <c>margin-left</c> and <c>color</c> of the element and
/// every descendant. "Text" is <c>Set</c> with formatted text and <c>GetStyle</c> per element; "Typed" is <c>SetTyped</c> and one <c>ResolveInto</c>.
/// </summary>
[MemoryDiagnoser]
public class OverrideTickBenchmarks
{
    private Document _doc = null!;
    private DocumentStyles _styles = null!;
    private Node _top;
    private Node[] _elements = null!;
    private CustomPropertyOverrides _text = null!;
    private CustomPropertyOverrides _typed = null!;
    private StyleScratch _scratch = null!;
    private readonly double[] _numbers = new double[64];
    private readonly double[] _lengths = new double[64];
    private readonly TypedCustomValue[] _colors = new TypedCustomValue[64];
    private int _tick;

    [GlobalSetup]
    public void Setup()
    {
        const string Sheet = "@property --n{syntax:'<number>';inherits:true;initial-value:0}@property --w{syntax:'<length>';inherits:true;initial-value:1px}"
            + "@property --c{syntax:'<color>';inherits:true;initial-value:black}div,p,span{opacity:var(--n);margin-left:var(--w);color:var(--c)}";
        var html = new StringBuilder("<!doctype html><style>").Append(Sheet).Append("</style><div id=top>");
        for (int i = 0; i < 4; i++)
        {
            html.Append("<p><span></span></p>");
        }

        html.Append("</div>");
        _doc = Document.Parse(html.ToString());
        _styles = DocumentStyles.Create(_doc);
        _top = _doc.GetElementById("top");
        var all = new List<Node>();
        foreach (Node e in _top.DescendantElements)
        {
            all.Add(e);
        }

        all.Insert(0, _top);
        _elements = [.. all];
        _text = new CustomPropertyOverrides();
        _typed = new CustomPropertyOverrides();
        _scratch = new StyleScratch();
        for (int i = 0; i < 64; i++)
        {
            _numbers[i] = i / 64.0;
            _lengths[i] = i * 0.5;
            _colors[i] = TypedCustomValue.FromColor(CssColor.FromRgb(i * 4, 255 - i * 4, i));
        }
    }

    /// <summary>Set three values as text, then read three properties of nine elements through <c>GetStyle</c>.</summary>
    [Benchmark(Baseline = true)]
    public int TextSetAndGetStyle()
    {
        int k = ++_tick & 63;
        _text.Set(_top, "--n", _numbers[k].ToString(CultureInfo.InvariantCulture));
        _text.Set(_top, "--w", _lengths[k].ToString(CultureInfo.InvariantCulture) + "px");
        _text.Set(_top, "--c", _colors[k].Color.ToCss());
        int total = 0;
        foreach (Node e in _elements)
        {
            ComputedStyle s = _styles.GetStyle(e, _text);
            total += s.GetPropertyValue("opacity").Length + s.GetPropertyValue("margin-left").Length + s.GetPropertyValue("color").Length;
        }

        return total;
    }

    /// <summary>Set three typed values, then one <c>ResolveInto</c> that covers the element and its descendants.</summary>
    [Benchmark]
    public int TypedSetAndResolveInto()
    {
        int k = ++_tick & 63;
        _typed.SetTyped(_top, "--n", TypedCustomValue.FromNumber(_numbers[k]));
        _typed.SetTyped(_top, "--w", TypedCustomValue.FromLength(_lengths[k], CssUnit.Px));
        _typed.SetTyped(_top, "--c", in _colors[k]);
        _styles.ResolveInto(_top, _typed, _scratch);
        int total = 0;
        foreach (ResolvedValue v in _scratch.Values)
        {
            total += v.Property.Length + (int)v.Typed.Kind;
        }

        return total;
    }
}
