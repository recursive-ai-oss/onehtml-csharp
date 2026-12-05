using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Turns a counter value into text with a counter style: the predefined styles (<c>decimal</c>, <c>decimal-leading-zero</c>, <c>lower-roman</c>,
/// <c>upper-roman</c>, <c>lower-alpha</c>, <c>lower-latin</c>, <c>upper-alpha</c>, <c>upper-latin</c>, <c>disc</c>, <c>circle</c>, <c>square</c>)
/// and the custom styles that <c>@counter-style</c> rules define (CSS Counter Styles 3 sections 2.2, 3 and 3.1). It is what <c>counter()</c>,
/// <c>counters()</c> and list markers need, so a renderer and the accessibility tree format counters the same way.
/// </summary>
/// <remarks>
/// <para>
/// Every system is supported: cyclic, numeric, alphabetic, symbolic, additive, fixed and extends, with <c>negative</c>, <c>prefix</c>,
/// <c>suffix</c>, <c>range</c>, <c>pad</c> and <c>fallback</c>. A style that does not exist, an <c>extends</c> that names an unknown style or takes part in
/// a cycle, and a <c>fallback</c> that names an unknown style or loops all give <c>decimal</c> (sections 3.1.7 and 3.7). Names the specification
/// defines are matched in any ASCII case; custom names are case-sensitive and looked up in the tree of the scope node, then in the trees that
/// hold its hosts, as <see cref="DocumentStyles.FindCounterStyleRule"/> does. A custom rule may redefine a predefined name other than
/// <c>decimal</c>, <c>disc</c>, <c>circle</c> and <c>square</c>.
/// </para>
/// <para>
/// Descriptor values that are math functions (<c>calc()</c> and the rest) are evaluated once with the default length context, so a font-relative
/// length uses a 16 px font; a result that is not a number is ignored like an invalid descriptor. An image symbol has no text and contributes nothing.
/// A representation longer than <see cref="MaxRepresentationLength"/> characters is not produced; the fallback style makes it instead (section 2.2 allows this above 60 code points).
/// Counter values are 64-bit integers. Instances cache what they parse, are safe to use from one thread at a time, and do not follow later changes of
/// the style sheets: create a new one after the document's rules change.
/// </para>
/// </remarks>
public sealed class CounterStyleFormatter
{
    /// <summary>The longest representation, in UTF-16 code units, that a counter style produces before the fallback style takes over.</summary>
    public const int MaxRepresentationLength = 1024;

    private const int MaxChain = 64;
    private readonly Func<string, int, CounterStyleRule?> _find;
    private readonly Func<Node, int> _scopeOf;
    private readonly Dictionary<CounterStyleRule, Partial> _parsed = new(ReferenceEqualityComparer.Instance);

    private CounterStyleFormatter(Func<string, int, CounterStyleRule?> find, Func<Node, int> scopeOf)
    {
        _find = find;
        _scopeOf = scopeOf;
    }

    /// <summary>A formatter over the <c>@counter-style</c> rules of a document's styles.</summary>
    /// <param name="styles">The document's styles.</param>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is null.</exception>
    public static CounterStyleFormatter Create(DocumentStyles styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        return new CounterStyleFormatter((name, scope) => styles.Engine.Db.FindCounterStyle(scope, name), styles.CounterScope);
    }

    /// <summary>A formatter over the <c>@counter-style</c> rules of live styles, reading the rules as they are when each value is formatted.</summary>
    /// <param name="styles">The live styles.</param>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is null.</exception>
    public static CounterStyleFormatter Create(LiveDocumentStyles styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        return new CounterStyleFormatter((name, scope) => styles.Engine.Db.FindCounterStyle(scope, name), styles.CounterScope);
    }

    /// <summary>A formatter that knows only the predefined styles.</summary>
    public static CounterStyleFormatter Predefined { get; } = new((_, _) => null, _ => -1);

    /// <summary>
    /// The counter representation of <paramref name="value"/> in the style <paramref name="style"/>, as <c>counter()</c> and <c>counters()</c> give it
    /// (section 2.2: no prefix or suffix). <c>none</c> gives the empty string; an unknown style gives decimal.
    /// </summary>
    /// <param name="style">A counter style name.</param>
    /// <param name="value">The counter value.</param>
    /// <param name="scope">A node of the tree the name is written in; the null node is the document tree.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    public string Format(string style, long value, Node scope = default)
    {
        ArgumentNullException.ThrowIfNull(style);
        return Generate(style, value, _scopeOf(scope), out _);
    }

    /// <summary>
    /// The text of a list marker: the style's <c>prefix</c>, the representation and its <c>suffix</c> (sections 3.3 and 3.4). Both come from the style
    /// named, even when a fallback style makes the representation. <c>none</c> gives the empty string.
    /// </summary>
    /// <param name="style">A counter style name.</param>
    /// <param name="value">The counter value.</param>
    /// <param name="scope">A node of the tree the name is written in; the null node is the document tree.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    public string FormatMarker(string style, long value, Node scope = default)
    {
        ArgumentNullException.ThrowIfNull(style);
        string rep = Generate(style, value, _scopeOf(scope), out Effective? first);
        return first is null ? rep : first.Prefix + rep + first.Suffix;
    }

    // ---- section 2.2: generating a counter representation ----

    private string Generate(string name, long value, int scope, out Effective? first)
    {
        first = null;
        if (name.Length == 4 && string.Equals(name, "none", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        List<(string, int)>? visited = null;
        string cur = name;
        Effective? e = null;
        for (int step = 0; step <= MaxChain; step++)
        {
            e = Resolve(cur, scope);
            first ??= e;
            string? rep = Represent(e, value);
            if (rep is not null)
            {
                return rep;
            }

            // The fallback is decimal when it names no style, and when following fallbacks comes back to a style already tried (section 3.7).
            visited ??= [];
            visited.Add((e.Name, e.LeafScope));
            string next = e.Fallback ?? "decimal";
            int nextScope = e.FallbackScope;
            if (visited.Contains((Canonical(next), nextScope)) || step == MaxChain)
            {
                next = "decimal";
            }

            cur = next;
            scope = nextScope;
        }

        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Canonical(string name) => Builtins.ContainsKey(name.AsciiLower()) ? name.AsciiLower() : name;

    // The representation in one style, or null when the style cannot make one (out of range, or its algorithm has none).
    private static string? Represent(Effective e, long value)
    {
        Int128 v = value;
        if (!e.InRange(v))
        {
            return null;
        }

        bool negative = v < 0 && e.UsesNegative;
        Int128 n = negative ? -v : v;
        string? rep = e.Initial(n, v);
        if (rep is null)
        {
            return null;
        }

        if (e.PadLength > 0)
        {
            int have = Graphemes(rep);
            int diff = e.PadLength - have;
            if (negative && !e.PadIgnoresNegative)
            {
                diff -= Graphemes(e.Negative[0]) + (e.Negative.Length > 1 ? Graphemes(e.Negative[1]) : 0);
            }

            if (diff > 0)
            {
                if (e.PadSymbol.Length > 0 && (long)diff * e.PadSymbol.Length + rep.Length > MaxRepresentationLength)
                {
                    return null;
                }

                var sb = new StringBuilder(rep.Length + (diff * e.PadSymbol.Length));
                for (int i = 0; i < diff; i++)
                {
                    sb.Append(e.PadSymbol);
                }

                rep = sb.Append(rep).ToString();
            }
        }

        if (negative)
        {
            rep = e.Negative[0] + rep + (e.Negative.Length > 1 ? e.Negative[1] : string.Empty);
        }

        return rep.Length > MaxRepresentationLength ? null : rep;
    }

    private static int Graphemes(string s) => s.Length == 0 ? 0 : new StringInfo(s).LengthInTextElements;

    // ---- resolving a name to its effective descriptors ----

    private Effective Resolve(string name, int scope)
    {
        var chain = new List<Partial>(2);
        var seen = new List<(string, int)>(2);
        string key = Canonical(name);
        Partial? p = Lookup(key, scope);
        if (p is null)
        {
            return Build([Builtins["decimal"]], "decimal", -1);
        }

        string leaf = key;
        int leafScope = p.Scope;
        while (true)
        {
            chain.Add(p);
            seen.Add((key, p.Scope));
            if (p.System != SystemKind.Extends)
            {
                break;
            }

            // The extended name is written in the tree of the rule that names it.
            string next = Canonical(p.Extends!);
            int at = -1;
            Partial? np = chain.Count >= MaxChain ? null : Lookup(next, p.Scope);
            if (np is not null)
            {
                at = seen.IndexOf((next, np.Scope));
            }

            if (np is null || at >= 0)
            {
                // An unknown name extends decimal, and so do all the styles of a cycle (section 3.1.7); the ones leading into the cycle keep what they extend.
                if (at >= 0)
                {
                    chain.RemoveRange(at + 1, chain.Count - at - 1);
                }

                chain.Add(Builtins["decimal"]);
                break;
            }

            p = np;
            key = next;
        }

        return Build(chain, leaf, leafScope);
    }

    private Partial? Lookup(string key, int scope)
    {
        if (_find(key, scope) is { } rule)
        {
            if (!_parsed.TryGetValue(rule, out Partial? parsed))
            {
                _parsed[rule] = parsed = ParseRule(rule);
            }

            return parsed;
        }

        return Builtins.TryGetValue(key, out Partial? b) ? b : null;
    }

    private static Effective Build(List<Partial> chain, string name, int leafScope)
    {
        Partial bas = chain[^1];
        var e = new Effective { Name = name, LeafScope = leafScope, System = bas.System, FixedFirst = bas.FixedFirst, Symbols = bas.Symbols ?? [], Additive = bas.Additive ?? [] };
        string[]? negative = null;
        string? prefix = null, suffix = null, padSym = null, fallback = null;
        int? padLen = null;
        Range[]? ranges = null;
        bool rangeSet = false;
        foreach (Partial p in chain)
        {
            negative ??= p.Negative;
            prefix ??= p.Prefix;
            suffix ??= p.Suffix;
            if (fallback is null && p.Fallback is not null)
            {
                fallback = p.Fallback;
                e.FallbackScope = p.Scope;
            }
            if (padLen is null && p.PadLength is { } pl)
            {
                padLen = pl;
                padSym = p.PadSymbol;
                e.PadIgnoresNegative = p.PadIgnoresNegative;
            }

            if (!rangeSet && p.RangeSet)
            {
                rangeSet = true;
                ranges = p.Ranges;
            }
        }

        e.Negative = negative ?? ["-"];
        e.Prefix = prefix ?? string.Empty;
        e.Suffix = suffix ?? ". ";
        e.Fallback = fallback;
        e.PadLength = padLen ?? 0;
        e.PadSymbol = padSym ?? string.Empty;
        e.UsesNegative = bas.System is SystemKind.Symbolic or SystemKind.Alphabetic or SystemKind.Numeric or SystemKind.Additive;
        e.Ranges = rangeSet && ranges is not null ? ranges
            : bas.System is SystemKind.Alphabetic or SystemKind.Symbolic ? [new Range(1, Infinity)]
            : bas.System == SystemKind.Additive ? [new Range(0, Infinity)]
            : [new Range(-Infinity, Infinity)];
        return e;
    }

    private static readonly Int128 Infinity = Int128.MaxValue / 4;

    private readonly record struct Range(Int128 Low, Int128 High);

    private enum SystemKind { Cyclic, Numeric, Alphabetic, Symbolic, Additive, Fixed, Extends }

    // What one rule (or one predefined style) specifies; null where it is silent.
    private sealed class Partial
    {
        public SystemKind System;
        public long FixedFirst = 1;
        public string? Extends;
        public string[]? Symbols;
        public (long Weight, string Symbol)[]? Additive;
        public string[]? Negative;
        public string? Prefix, Suffix;
        public bool RangeSet;
        public Range[]? Ranges;
        public int? PadLength;
        public string? PadSymbol;
        public bool PadIgnoresNegative;
        public string? Fallback;
        public int Scope = -1;
    }

    private sealed class Effective
    {
        public string Name = string.Empty;
        public int LeafScope = -1;
        public int FallbackScope = -1;
        public SystemKind System;
        public long FixedFirst;
        public string[] Symbols = [];
        public (long Weight, string Symbol)[] Additive = [];
        public string[] Negative = ["-"];
        public string Prefix = string.Empty, Suffix = ". ";
        public Range[] Ranges = [];
        public int PadLength;
        public string PadSymbol = string.Empty;
        public bool PadIgnoresNegative;
        public string? Fallback;
        public bool UsesNegative;

        public bool InRange(Int128 v)
        {
            foreach (Range r in Ranges)
            {
                if (v >= r.Low && v <= r.High)
                {
                    return true;
                }
            }

            return false;
        }

        // Section 3.1: the counter algorithm of the system; n is the absolute value when the style uses a negative sign, else the value.
        public string? Initial(Int128 n, Int128 value)
        {
            int count = Symbols.Length;
            switch (System)
            {
                case SystemKind.Cyclic:
                {
                    if (count == 0)
                    {
                        return null;
                    }

                    Int128 i = (value - 1) % count;
                    return Symbols[(int)(i < 0 ? i + count : i)];
                }

                case SystemKind.Fixed:
                {
                    Int128 i = value - FixedFirst;
                    return i >= 0 && i < count ? Symbols[(int)i] : null;
                }

                case SystemKind.Symbolic:
                {
                    if (count == 0 || n < 1)
                    {
                        return null;
                    }

                    Int128 times = (n + count - 1) / count;
                    string sym = Symbols[(int)((n - 1) % count)];
                    if (sym.Length == 0)
                    {
                        return string.Empty;
                    }

                    if (times * sym.Length > MaxRepresentationLength)
                    {
                        return null;
                    }

                    return new StringBuilder().Insert(0, sym, (int)times).ToString();
                }

                case SystemKind.Alphabetic:
                {
                    if (count < 2 || n < 1)
                    {
                        return null;
                    }

                    var parts = new List<string>();
                    Int128 v = n;
                    int total = 0;
                    while (v != 0)
                    {
                        v--;
                        string s = Symbols[(int)(v % count)];
                        parts.Add(s);
                        total += s.Length;
                        v /= count;
                        if (total > MaxRepresentationLength)
                        {
                            return null;
                        }
                    }

                    parts.Reverse();
                    return string.Concat(parts);
                }

                case SystemKind.Numeric:
                {
                    if (count < 2)
                    {
                        return null;
                    }

                    if (n == 0)
                    {
                        return Symbols[0];
                    }

                    var parts = new List<string>();
                    Int128 v = n;
                    int total = 0;
                    while (v != 0)
                    {
                        string s = Symbols[(int)(v % count)];
                        parts.Add(s);
                        total += s.Length;
                        v /= count;
                        if (total > MaxRepresentationLength)
                        {
                            return null;
                        }
                    }

                    parts.Reverse();
                    return string.Concat(parts);
                }

                case SystemKind.Additive:
                {
                    if (n < 0)
                    {
                        return null;
                    }

                    if (n == 0)
                    {
                        foreach ((long w, string s) in Additive)
                        {
                            if (w == 0)
                            {
                                return s;
                            }
                        }

                        return null;
                    }

                    var sb = new StringBuilder();
                    Int128 v = n;
                    foreach ((long w, string s) in Additive)
                    {
                        if (w == 0 || w > v)
                        {
                            continue;
                        }

                        Int128 reps = v / w;
                        if (s.Length > 0 && sb.Length + (reps * s.Length) > MaxRepresentationLength)
                        {
                            return null;
                        }

                        for (Int128 k = 0; k < reps && s.Length > 0; k++)
                        {
                            sb.Append(s);
                        }

                        v -= reps * w;
                        if (v == 0)
                        {
                            return sb.ToString();
                        }
                    }

                    return null;
                }

                default:
                    return null;
            }
        }
    }

    // ---- reading a @counter-style rule ----

    private static Partial ParseRule(CounterStyleRule rule)
    {
        var p = new Partial { System = SystemKind.Symbolic, Scope = rule.Entry.ScopeRoot };
        foreach (CounterStyleDescriptor d in rule.Descriptors)
        {
            TokenRange r = TokenRange.Of(d.Components).Trim();
            switch (d.Name)
            {
                case "system":
                    ReadSystem(r, p);
                    break;
                case "negative":
                    p.Negative = Strings(r);
                    break;
                case "prefix":
                    p.Prefix = Strings(r) is { Length: > 0 } pre ? pre[0] : null;
                    break;
                case "suffix":
                    p.Suffix = Strings(r) is { Length: > 0 } suf ? suf[0] : null;
                    break;
                case "range":
                    ReadRange(r, p);
                    break;
                case "pad":
                    ReadPad(r, p);
                    break;
                case "fallback":
                    p.Fallback = r.IsEmpty ? null : r.IdentString(r.From);
                    break;
                case "symbols":
                    p.Symbols = Strings(r);
                    break;
                case "additive-symbols":
                    ReadAdditive(r, p);
                    break;
            }
        }

        if (p.Negative is { Length: 0 })
        {
            p.Negative = null;
        }

        return p;
    }

    private static void ReadSystem(TokenRange r, Partial p)
    {
        int i = r.SkipWs(r.From);
        if (i >= r.To || r.Kind(i) != CssTokenKind.Ident)
        {
            return;
        }

        string kw = r.IdentString(i).AsciiLower();
        int j = r.SkipWs(r.Next(i));
        switch (kw)
        {
            case "cyclic":
                p.System = SystemKind.Cyclic;
                break;
            case "numeric":
                p.System = SystemKind.Numeric;
                break;
            case "alphabetic":
                p.System = SystemKind.Alphabetic;
                break;
            case "symbolic":
                p.System = SystemKind.Symbolic;
                break;
            case "additive":
                p.System = SystemKind.Additive;
                break;
            case "fixed":
                p.System = SystemKind.Fixed;
                if (j < r.To && TryInteger(r, j, out long first))
                {
                    p.FixedFirst = first;
                }

                break;
            case "extends":
                if (j < r.To && r.Kind(j) == CssTokenKind.Ident)
                {
                    p.System = SystemKind.Extends;
                    p.Extends = r.IdentString(j);
                }

                break;
        }
    }

    // The symbols of a descriptor value: strings and identifiers by their text, an image by nothing.
    private static string[] Strings(TokenRange r)
    {
        var list = new List<string>();
        for (int i = r.SkipWs(r.From); i < r.To; i = r.SkipWs(r.Next(i)))
        {
            list.Add(SymbolText(r, i));
        }

        return [.. list];
    }

    private static string SymbolText(TokenRange r, int i) => r.Kind(i) switch
    {
        CssTokenKind.QuotedString => r.StringValue(i),
        CssTokenKind.Ident => r.IdentString(i),
        _ => string.Empty,
    };

    // <integer>: a literal, or a math function with its value rounded (CSS Values 4: calc() resolves to the nearest integer).
    private static bool TryInteger(TokenRange r, int i, out long value)
    {
        value = 0;
        if (r.Kind(i) == CssTokenKind.Number && r.IsInteger(i))
        {
            value = Clamp(r.Number(i));
            return true;
        }

        if (r.Kind(i) == CssTokenKind.Function && r.Close(i) < r.To && CalcParser.TryParse(r, i, null, out CalcParser.Result res))
        {
            double d;
            if (res.IsConstant)
            {
                if (res.Unit != CssUnit.None)
                {
                    return false;
                }

                d = res.Value;
            }
            else if (res.Expression is { } ex && ex.Dimension == CssDimension.Number)
            {
                d = ex.Resolve(LengthContext.Default);
            }
            else
            {
                return false;
            }

            if (double.IsNaN(d))
            {
                return false;
            }

            value = Clamp(Math.Round(d, MidpointRounding.AwayFromZero));
            return true;
        }

        return false;
    }

    private static long Clamp(double d) => d >= 9e18 ? long.MaxValue / 2 : d <= -9e18 ? long.MinValue / 2 : (long)d;

    private static void ReadRange(TokenRange r, Partial p)
    {
        int i = r.SkipWs(r.From);
        if (i >= r.To)
        {
            return;
        }

        if (r.Kind(i) == CssTokenKind.Ident && r.IsIdent(i, "auto"))
        {
            p.RangeSet = true;
            p.Ranges = null;
            return;
        }

        var ranges = new List<Range>();
        var bounds = new List<Int128>();
        for (; i < r.To; i = r.SkipWs(r.Next(i)))
        {
            if (r.Kind(i) == CssTokenKind.Comma)
            {
                continue;
            }

            if (r.Kind(i) == CssTokenKind.Ident && r.IsIdent(i, "infinite"))
            {
                bounds.Add(bounds.Count % 2 == 0 ? -Infinity : Infinity);
            }
            else if (TryInteger(r, i, out long b))
            {
                bounds.Add(b);
            }
            else
            {
                return;
            }
        }

        for (int k = 0; k + 1 < bounds.Count; k += 2)
        {
            if (bounds[k] > bounds[k + 1])
            {
                // A lower bound above the upper bound makes the descriptor invalid (section 3.5), here after a math function was evaluated.
                return;
            }

            ranges.Add(new Range(bounds[k], bounds[k + 1]));
        }

        p.RangeSet = true;
        p.Ranges = [.. ranges];
    }

    private static void ReadPad(TokenRange r, Partial p)
    {
        int a = r.SkipWs(r.From);
        if (a >= r.To)
        {
            return;
        }

        int b = r.SkipWs(r.Next(a));
        if (b >= r.To)
        {
            return;
        }

        int num = TryInteger(r, a, out long n) ? a : TryInteger(r, b, out n) ? b : -1;
        if (num < 0 || n < 0)
        {
            return;
        }

        p.PadLength = (int)Math.Min(n, int.MaxValue);
        p.PadSymbol = SymbolText(r, num == a ? b : a);
    }

    private static void ReadAdditive(TokenRange r, Partial p)
    {
        var list = new List<(long, string)>();
        int i = r.SkipWs(r.From);
        while (i < r.To)
        {
            int j = r.SkipWs(r.Next(i));
            if (j >= r.To)
            {
                return;
            }

            long w;
            string s;
            if (TryInteger(r, i, out w))
            {
                s = SymbolText(r, j);
            }
            else if (TryInteger(r, j, out w))
            {
                s = SymbolText(r, i);
            }
            else
            {
                return;
            }

            list.Add((w, s));
            i = r.SkipWs(r.Next(j));
            if (i < r.To && r.Kind(i) == CssTokenKind.Comma)
            {
                i = r.SkipWs(r.Next(i));
            }
        }

        p.Additive = [.. list];
    }

    // ---- predefined styles (CSS Counter Styles 3 sections 6 and 7 for the ones the library formats) ----

    private static readonly (long, string)[] RomanUpper = [(1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")];

    private static readonly Dictionary<string, Partial> Builtins = BuildPredefined();

    private static Dictionary<string, Partial> BuildPredefined()
    {
        var d = new Dictionary<string, Partial>(StringComparer.Ordinal)
        {
            ["decimal"] = new Partial { System = SystemKind.Numeric, Symbols = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"], Negative = ["-"], Prefix = string.Empty, Suffix = ". " },
            // Section 6.1.1: pad 2 "0". The pad counts the digits, not the sign, as the marker of a negative item reads "-05".
            ["decimal-leading-zero"] = new Partial { System = SystemKind.Extends, Extends = "decimal", PadLength = 2, PadSymbol = "0", PadIgnoresNegative = true },
            ["disc"] = Symbolic("\u2022"),
            ["circle"] = Symbolic("\u25E6"),
            ["square"] = Symbolic("\u25AA"),
        };
        d["upper-roman"] = new Partial { System = SystemKind.Additive, Additive = RomanUpper, RangeSet = true, Ranges = [new Range(1, 3999)] };
        var lowerRoman = new (long, string)[RomanUpper.Length];
        for (int i = 0; i < lowerRoman.Length; i++)
        {
            lowerRoman[i] = (RomanUpper[i].Item1, RomanUpper[i].Item2.AsciiLower());
        }

        d["lower-roman"] = new Partial { System = SystemKind.Additive, Additive = lowerRoman, RangeSet = true, Ranges = [new Range(1, 3999)] };
        string[] lower = new string[26], upper = new string[26];
        for (int i = 0; i < 26; i++)
        {
            lower[i] = ((char)('a' + i)).ToString();
            upper[i] = ((char)('A' + i)).ToString();
        }

        d["lower-alpha"] = d["lower-latin"] = new Partial { System = SystemKind.Alphabetic, Symbols = lower };
        d["upper-alpha"] = d["upper-latin"] = new Partial { System = SystemKind.Alphabetic, Symbols = upper };
        return d;
    }

    private static Partial Symbolic(string symbol) => new() { System = SystemKind.Cyclic, Symbols = [symbol], Suffix = " " };
}
