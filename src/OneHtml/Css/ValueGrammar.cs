using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Matches a list of component values against a value definition syntax (CSS Values 4 section 2): keywords, <c>&lt;type&gt;</c>
/// references, juxtaposition, <c>|</c>, <c>||</c>, <c>&amp;&amp;</c>, brackets, the multipliers <c>? * + # {A,B} !</c>, functions and
/// <c>&lt;'property'&gt;</c> references. The matcher never backtracks over input: it carries the set of positions reachable after each
/// part of the grammar, so its cost is bounded by grammar size times input size and nothing recurses on input depth (functions are
/// entered only as deep as the grammar nests them). A type it has no definition for matches exactly one component value and the answer
/// is then <see cref="Outcome.Unknown"/> unless the value matches anyway, so a gap here never rejects a valid declaration.
/// </summary>
internal static partial class ValueGrammar
{
    public enum Outcome : byte
    {
        Match,
        NoMatch,
        Unknown,
    }

    private const int MaxComponents = 2048;
    private const int MaxSteps = 400_000;
    private const int MaxGrammarLength = 1024;
    private const int MaxAndOrKids = 7;
    private const int MaxNesting = 6;
    private const int MaxRefDepth = 16;

    private enum GKind : byte
    {
        Seq,
        Alt,
        Or,
        And,
        Repeat,
        Keyword,
        Type,
        Func,
        Comma,
        Slash,
        PropRef,
        Block,
    }

    private sealed class GNode
    {
        public GKind Kind;
        public GNode[] Kids = [];
        public string Text = string.Empty;
        public int Min;
        public int Max;
        public bool CommaSeparated;
        public bool NonNegative;
        public double RangeMin = double.NegativeInfinity;
        public double RangeMax = double.PositiveInfinity;
    }

    private static readonly ConcurrentDictionary<string, GNode?> Cache = new(StringComparer.Ordinal);

    // Types defined here in terms of the grammar itself; the property table refers to them without defining them.
    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["line-width"] = "<length [0,\u221E]> | thin | medium | thick",
        ["line-style"] = "none | hidden | dotted | dashed | solid | double | groove | ridge | inset | outset",
        ["box-size"] = "min-content | max-content | fit-content | fit-content(<length-percentage [0,\u221E]>) | stretch | contain | -webkit-fill-available | -moz-available | <length-percentage [0,\u221E]>",
        ["transform-function"] = "matrix(<number>#{6}) | matrix3d(<number>#{16}) | translate(<length-percentage>#{1,2}) | translatex(<length-percentage>) | translatey(<length-percentage>) | translatez(<length>) | translate3d(<length-percentage> , <length-percentage> , <length>) | scale(<number-or-percentage>#{1,2}) | scalex(<number-or-percentage>) | scaley(<number-or-percentage>) | scalez(<number-or-percentage>) | scale3d(<number-or-percentage>#{3}) | rotate(<angle>|<zero>) | rotatex(<angle>|<zero>) | rotatey(<angle>|<zero>) | rotatez(<angle>|<zero>) | rotate3d(<number> , <number> , <number> , [ <angle> | <zero> ]) | skew(<angle-or-zero>#{1,2}) | skewx(<angle-or-zero>) | skewy(<angle-or-zero>) | perspective([ <length [0,∞]> | none ])",
        ["number-or-percentage"] = "<number> | <percentage>",
        // CSS Borders 4 section 4.1 (corner-shape).
        ["corner-shape-value"] = "round | scoop | bevel | notch | square | squircle | superellipse(<number> | infinity | -infinity)",
        ["angle-or-zero"] = "<angle> | <zero>",
    };

    /// <summary>Matches <paramref name="r"/> (whole range) against the value definition <paramref name="syntax"/>.</summary>
    public static Outcome Validate(string syntax, TokenRange r, int nesting)
    {
        if (syntax.Length > MaxGrammarLength || nesting > MaxNesting)
        {
            return Outcome.Unknown;
        }

        GNode? g = Cache.GetOrAdd(syntax, static s => Parse(s));
        if (g is null || HasArbitrarySubstitution(r))
        {
            return Outcome.Unknown;
        }

        var m = new Matcher { Nesting = nesting };
        return m.Run(g, r.Trim());
    }

    // Functions whose result replaces part of the value before it is checked against the grammar (CSS Values 5, arbitrary substitution
    // functions, and the ones that choose among values). What stands in their place is unknown here, so a value that contains one anywhere
    // cannot be decided.
    private static readonly string[] SubstitutionFunctions = ["attr", "env", "if", "first-valid", "inherit", "toggle", "random", "random-item", "sibling-index", "sibling-count", "var"];

    internal static bool HasArbitrarySubstitution(TokenRange r)
    {
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) != CssTokenKind.Function)
            {
                continue;
            }

            ReadOnlySpan<char> name = r.Name(i, out _);
            foreach (string f in SubstitutionFunctions)
            {
                if (name.Equals(f, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Functions the type checks do not model: where a type rejects one of these, the answer is "unknown", not "no".
    private static bool IsOpaqueFunction(TokenRange r, int i)
    {
        if (r.Kind(i) != CssTokenKind.Function)
        {
            return false;
        }

        ReadOnlySpan<char> name = r.Name(i, out _);
        return name.Equals("calc-size", StringComparison.OrdinalIgnoreCase) || name.Equals("anchor", StringComparison.OrdinalIgnoreCase)
            || name.Equals("anchor-size", StringComparison.OrdinalIgnoreCase) || name.Equals("mix", StringComparison.OrdinalIgnoreCase)
            || name.Equals("progress", StringComparison.OrdinalIgnoreCase) || name.Equals("light-dark", StringComparison.OrdinalIgnoreCase)
            || name.Equals("contrast-color", StringComparison.OrdinalIgnoreCase) || name.StartsWith("-", StringComparison.Ordinal);
    }

    /// <summary>True when <paramref name="r"/> matches the type this class defines under <paramref name="name"/> (for example <c>transform-function</c>).</summary>
    public static bool ValidateNamed(string name, TokenRange r) => Named.TryGetValue(name, out string? def) && Validate(def, r, 1) == Outcome.Match;

    // ---- matching ----

    private sealed class Seq
    {
        public TokenRange Range;
        public int[] Comps = [];
        public int Count;
    }

    private sealed class Matcher
    {
        public int Nesting;
        private int _steps;
        private bool _imprecise;
        private bool _overrun;
        private int _refDepth;

        private static bool TryPropertyGrammar(string name, out GNode? grammar)
        {
            grammar = null;
            if (PropertyTable.TryGet(name, out PropertyInfo? info) && PropertyTable.ResolveAlias(info).Syntax is { Length: <= MaxGrammarLength } syntax)
            {
                grammar = Cache.GetOrAdd(syntax, static t => Parse(t));
            }

            return grammar is not null;
        }

        public Outcome Run(GNode g, TokenRange r)
        {
            Seq? s = Split(r);
            if (s is null)
            {
                return Outcome.Unknown;
            }

            bool[] start = new bool[s.Count + 1];
            start[0] = true;
            bool[] end = Eval(g, s, start);
            if (_overrun)
            {
                return Outcome.Unknown;
            }

            if (end[s.Count])
            {
                return Outcome.Match;
            }

            return _imprecise ? Outcome.Unknown : Outcome.NoMatch;
        }

        private static Seq? Split(TokenRange r)
        {
            var list = new List<int>();
            int i = r.SkipWs(r.From);
            while (i < r.To)
            {
                if (list.Count >= MaxComponents)
                {
                    return null;
                }

                list.Add(i);
                i = r.SkipWs(r.Next(i));
            }

            return new Seq { Range = r, Comps = [.. list], Count = list.Count };
        }

        private bool[] Eval(GNode n, Seq s, bool[] start)
        {
            if (++_steps > MaxSteps)
            {
                _overrun = true;
                return new bool[start.Length];
            }

            int len = s.Count + 1;
            switch (n.Kind)
            {
                case GKind.Seq:
                {
                    bool[] cur = start;
                    foreach (GNode k in n.Kids)
                    {
                        cur = Eval(k, s, cur);
                        if (!Any(cur))
                        {
                            break;
                        }
                    }

                    return cur;
                }

                case GKind.Alt:
                {
                    var res = new bool[len];
                    foreach (GNode k in n.Kids)
                    {
                        Or(res, Eval(k, s, start));
                    }

                    return res;
                }

                case GKind.Or:
                case GKind.And:
                    return EvalAndOr(n, s, start);
                case GKind.Repeat:
                    return EvalRepeat(n, s, start);
                case GKind.PropRef when _refDepth < MaxRefDepth && TryPropertyGrammar(n.Text, out GNode? sub):
                {
                    // <'property'> stands for the property's whole value definition, which may span several component values.
                    _refDepth++;
                    bool[] res = Eval(sub!, s, start);
                    _refDepth--;
                    return res;
                }

                case GKind.Type when _refDepth < MaxRefDepth && NamedGrammar(n.Text) is { } named:
                {
                    // A type defined here in terms of the grammar stands for its definition, which may span several component values.
                    _refDepth++;
                    bool[] res = Eval(named, s, start);
                    _refDepth--;
                    return res;
                }

                case GKind.Block:
                    return EvalBlock(n, s, start);
                default:
                    return EvalLeaf(n, s, start);
            }
        }

        private bool[] EvalBlock(GNode n, Seq s, bool[] start)
        {
            var res = new bool[start.Length];
            for (int p = 0; p < s.Count; p++)
            {
                if (!start[p] || s.Range.Kind(s.Comps[p]) != CssTokenKind.LeftBracket)
                {
                    continue;
                }

                int i = s.Comps[p];
                if (s.Range.Close(i) >= s.Range.To)
                {
                    continue; // unclosed
                }

                Seq? inner = Split(s.Range.Inner(i));
                if (inner is null)
                {
                    _imprecise = true;
                    res[p + 1] = true;
                    continue;
                }

                bool[] st = new bool[inner.Count + 1];
                st[0] = true;
                if (Eval(n.Kids[0], inner, st)[inner.Count])
                {
                    res[p + 1] = true;
                }
            }

            return res;
        }

        private bool[] EvalAndOr(GNode n, Seq s, bool[] start)
        {
            int k = n.Kids.Length;
            if (k > MaxAndOrKids)
            {
                // Too many parts to order: accept any amount of input from here.
                _imprecise = true;
                return AnyFrom(start);
            }

            int masks = 1 << k;
            var sets = new bool[masks][];
            sets[0] = start;
            var result = new bool[start.Length];
            int full = masks - 1;
            for (int mask = 0; mask < masks; mask++)
            {
                bool[]? here = sets[mask];
                if (here is null || !Any(here))
                {
                    continue;
                }

                if (mask != 0 && (n.Kind == GKind.Or || mask == full))
                {
                    Or(result, here);
                }

                for (int j = 0; j < k; j++)
                {
                    if ((mask & (1 << j)) != 0)
                    {
                        continue;
                    }

                    bool[] next = Eval(n.Kids[j], s, here);
                    int nm = mask | (1 << j);
                    if (sets[nm] is null)
                    {
                        sets[nm] = new bool[start.Length];
                    }

                    Or(sets[nm]!, next);
                }
            }

            return result;
        }

        private bool[] EvalRepeat(GNode n, Seq s, bool[] start)
        {
            GNode kid = n.Kids[0];
            int len = start.Length;
            var result = new bool[len];
            if (n.Min == 0)
            {
                Or(result, start);
            }

            bool[] cur = start;
            int max = n.Max < 0 ? len + 1 : n.Max;
            for (int k = 1; k <= max; k++)
            {
                bool[] from = cur;
                if (n.CommaSeparated && k > 1)
                {
                    from = AfterComma(s, cur);
                }

                bool[] next = Eval(kid, s, from);
                if (!Any(next) || _overrun)
                {
                    break;
                }

                if (k >= n.Min)
                {
                    bool grew = Or(result, next);
                    if (!grew && n.Max < 0)
                    {
                        break;
                    }
                }

                cur = next;
            }

            return result;
        }

        private static bool[] AfterComma(Seq s, bool[] at)
        {
            var res = new bool[at.Length];
            for (int p = 0; p < s.Count; p++)
            {
                if (at[p] && s.Range.Kind(s.Comps[p]) == CssTokenKind.Comma)
                {
                    res[p + 1] = true;
                }
            }

            return res;
        }

        private bool[] EvalLeaf(GNode n, Seq s, bool[] start)
        {
            var res = new bool[start.Length];
            for (int p = 0; p < s.Count; p++)
            {
                if (!start[p])
                {
                    continue;
                }

                int i = s.Comps[p];
                TokenRange r = s.Range;
                switch (n.Kind)
                {
                    case GKind.Keyword:
                        if (r.Kind(i) == CssTokenKind.Ident && r.Name(i, out _).Equals(n.Text, StringComparison.OrdinalIgnoreCase))
                        {
                            res[p + 1] = true;
                        }

                        break;
                    case GKind.Comma:
                        res[p + 1] = r.Kind(i) == CssTokenKind.Comma;
                        break;
                    case GKind.Slash:
                        res[p + 1] = r.IsDelim(i, '/');
                        break;
                    case GKind.Func:
                        if (r.Kind(i) == CssTokenKind.Function && r.Name(i, out _).Equals(n.Text, StringComparison.OrdinalIgnoreCase) && FunctionBody(n, r, i))
                        {
                            res[p + 1] = true;
                        }

                        break;
                    case GKind.Type:
                        if (TypeMatches(n, r, i))
                        {
                            res[p + 1] = true;
                        }

                        break;
                    case GKind.PropRef:
                        if (PropRefMatches(n, r, i))
                        {
                            res[p + 1] = true;
                        }

                        break;
                }
            }

            return res;
        }

        private bool FunctionBody(GNode n, TokenRange r, int i)
        {
            if (n.Kids.Length == 0)
            {
                return true; // name(): any arguments
            }

            if (r.Close(i) >= r.To)
            {
                return false; // unclosed
            }

            TokenRange inner = r.Inner(i);
            Seq? s = Split(inner);
            if (s is null)
            {
                _imprecise = true;
                return true;
            }

            bool[] start = new bool[s.Count + 1];
            start[0] = true;
            bool[] end = Eval(n.Kids[0], s, start);
            return end[s.Count];
        }

        private bool TypeMatches(GNode n, TokenRange r, int i)
        {
            string name = n.Text;
            if (name is "custom-ident" or "dashed-ident" or "ident")
            {
                // CSS Values 4 sections 4.2 and 4.3: an identifier that is not a CSS-wide keyword (nor "default") for <custom-ident>; one that starts
                // with two hyphens for <dashed-ident>. Keywords that the grammar itself lists beside the type are matched by their own alternatives.
                if (r.Kind(i) != CssTokenKind.Ident)
                {
                    return false;
                }

                ReadOnlySpan<char> word = r.Name(i, out _);
                if (name == "dashed-ident")
                {
                    return word.StartsWith("--", StringComparison.Ordinal);
                }

                return name == "ident" || (CssWideKeywords.FromName(word) == CssWideKeyword.None && !word.Equals("default", StringComparison.OrdinalIgnoreCase));
            }

            if (name == "image")
            {
                // Reached only when the nesting of defined types is exhausted (a defined <image> is expanded in place): accept an image-shaped
                // component without looking inside it, so the check never recurses with the input's depth.
                _imprecise = true;
                return ValueKinds.ImageShape(r, i);
            }

            bool special = SpecialType(name, r, i, out bool handled);
            if (handled)
            {
                return special;
            }

            if (SimpleSyntax.Supported(name))
            {
                if (!SimpleSyntax.Matches(name, n.NonNegative, r, i))
                {
                    // A url or a string is never the result of a function that picks among values, so light-dark() is not opaque to them.
                    if (IsOpaqueFunction(r, i) && name is not ("url" or "string"))
                    {
                        _imprecise = true;
                        return true;
                    }

                    return false;
                }

                // A literal number or percentage outside the written range is invalid (CSS Values 4 section 6.2.1, "Range Restrictions"); math functions are clamped instead.
                if (r.Kind(i) is CssTokenKind.Number or CssTokenKind.Percentage)
                {
                    double v = r.Number(i);
                    return (n.RangeMin <= 0 || v >= n.RangeMin) && v <= n.RangeMax;
                }

                return true;
            }

            // A type with no definition here (<position>, <inset-value>, ...): it matches one component value.
            _imprecise = true;
            return true;
        }

        private bool PropRefMatches(GNode n, TokenRange r, int i)
        {
            if (PropertyTable.TryGet(n.Text, out PropertyInfo? info) && PropertyTable.ResolveAlias(info).Syntax is { } syntax && Nesting + 1 <= MaxNesting)
            {
                Outcome o = Validate(syntax, r.Sub(i, r.Next(i)), Nesting + 1);
                if (o != Outcome.Unknown)
                {
                    return o == Outcome.Match;
                }
            }

            _imprecise = true;
            return true;
        }

        private static bool Any(bool[] a)
        {
            foreach (bool b in a)
            {
                if (b)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Or(bool[] into, bool[] from)
        {
            bool grew = false;
            for (int i = 0; i < into.Length; i++)
            {
                if (from[i] && !into[i])
                {
                    into[i] = true;
                    grew = true;
                }
            }

            return grew;
        }

        private static bool[] AnyFrom(bool[] start)
        {
            var res = new bool[start.Length];
            int first = Array.IndexOf(start, true);
            if (first >= 0)
            {
                for (int i = first; i < res.Length; i++)
                {
                    res[i] = true;
                }
            }

            return res;
        }
    }

    // ---- grammar parser ----

    private static GNode? Parse(string text)
    {
        var p = new GParser(text);
        try
        {
            GNode g = p.ParseAlt(0);
            p.SkipWs();
            return p.AtEnd ? g : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private sealed class GParser(string t)
    {
        private int _i;

        public bool AtEnd => _i >= t.Length;

        public void SkipWs()
        {
            while (_i < t.Length && t[_i] is ' ' or '\t' or '\n' or '\r')
            {
                _i++;
            }
        }

        private bool Peek(string s) => string.CompareOrdinal(t, _i, s, 0, s.Length) == 0;

        public GNode ParseAlt(int depth)
        {
            if (depth > 16)
            {
                throw new FormatException();
            }

            var kids = new List<GNode> { ParseOr(depth) };
            while (true)
            {
                SkipWs();
                if (Peek("|") && !Peek("||"))
                {
                    _i++;
                    kids.Add(ParseOr(depth));
                    continue;
                }

                break;
            }

            return kids.Count == 1 ? kids[0] : new GNode { Kind = GKind.Alt, Kids = [.. kids] };
        }

        private GNode ParseOr(int depth)
        {
            var kids = new List<GNode> { ParseAnd(depth) };
            while (true)
            {
                SkipWs();
                if (Peek("||"))
                {
                    _i += 2;
                    kids.Add(ParseAnd(depth));
                    continue;
                }

                break;
            }

            return kids.Count == 1 ? kids[0] : new GNode { Kind = GKind.Or, Kids = [.. kids] };
        }

        private GNode ParseAnd(int depth)
        {
            var kids = new List<GNode> { ParseSeq(depth) };
            while (true)
            {
                SkipWs();
                if (Peek("&&"))
                {
                    _i += 2;
                    kids.Add(ParseSeq(depth));
                    continue;
                }

                break;
            }

            return kids.Count == 1 ? kids[0] : new GNode { Kind = GKind.And, Kids = [.. kids] };
        }

        private GNode ParseSeq(int depth)
        {
            var kids = new List<GNode>();
            while (true)
            {
                SkipWs();
                if (AtEnd || t[_i] is ']' or ')' || Peek("|") || Peek("&&") || Peek("']'"))
                {
                    break;
                }

                kids.Add(ParseTerm(depth));
            }

            if (kids.Count == 0)
            {
                throw new FormatException();
            }

            return kids.Count == 1 ? kids[0] : new GNode { Kind = GKind.Seq, Kids = [.. kids] };
        }

        private GNode ParseTerm(int depth)
        {
            GNode n = ParsePrimary(depth);
            while (_i < t.Length)
            {
                char c = t[_i];
                if (c == '?')
                {
                    _i++;
                    n = Rep(n, 0, 1, false);
                }
                else if (c == '*')
                {
                    _i++;
                    n = Rep(n, 0, -1, false);
                }
                else if (c == '+')
                {
                    _i++;
                    n = Rep(n, 1, -1, false);
                }
                else if (c == '#')
                {
                    _i++;
                    if (_i < t.Length && t[_i] == '{')
                    {
                        (int a, int b) = Range();
                        n = Rep(n, a, b, true);
                    }
                    else
                    {
                        n = Rep(n, 1, -1, true);
                    }
                }
                else if (c == '{')
                {
                    (int a, int b) = Range();
                    n = Rep(n, a, b, false);
                }
                else if (c == '!')
                {
                    _i++;
                }
                else
                {
                    break;
                }
            }

            return n;
        }

        private (int Min, int Max) Range()
        {
            int close = t.IndexOf('}', _i);
            if (close < 0)
            {
                throw new FormatException();
            }

            string body = t[(_i + 1)..close];
            _i = close + 1;
            string[] parts = body.Split(',');
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int a))
            {
                throw new FormatException();
            }

            if (parts.Length == 1)
            {
                return (a, a);
            }

            if (parts[1].Length == 0)
            {
                return (a, -1);
            }

            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int b))
            {
                throw new FormatException();
            }

            return (a, b);
        }

        private static GNode Rep(GNode kid, int min, int max, bool comma) => new() { Kind = GKind.Repeat, Kids = [kid], Min = min, Max = max, CommaSeparated = comma };

        private GNode ParsePrimary(int depth)
        {
            char c = t[_i];
            if (c == '\'')
            {
                // A literal square-bracket block, written '[' ... ']' as in the specifications' grammars.
                if (!Peek("'['"))
                {
                    throw new FormatException();
                }

                _i += 3;
                GNode body = ParseAlt(depth + 1);
                SkipWs();
                if (!Peek("']'"))
                {
                    throw new FormatException();
                }

                _i += 3;
                return new GNode { Kind = GKind.Block, Kids = [body] };
            }

            if (c == '[')
            {
                _i++;
                GNode inner = ParseAlt(depth + 1);
                SkipWs();
                if (_i >= t.Length || t[_i] != ']')
                {
                    throw new FormatException();
                }

                _i++;
                return inner;
            }

            if (c == '<')
            {
                int close = t.IndexOf('>', _i);
                if (close < 0)
                {
                    throw new FormatException();
                }

                string body = t[(_i + 1)..close].Trim();
                _i = close + 1;
                if (body.StartsWith('\'') && body.EndsWith('\'') && body.Length > 2)
                {
                    return new GNode { Kind = GKind.PropRef, Text = body[1..^1] };
                }

                if (body.EndsWith("()", StringComparison.Ordinal))
                {
                    return new GNode { Kind = GKind.Func, Text = body[..^2] };
                }

                var node = new GNode { Kind = GKind.Type };
                int sp = body.IndexOf('[', StringComparison.Ordinal);
                if (sp >= 0)
                {
                    node.Text = body[..sp].Trim();
                    string range = body[(sp + 1)..].TrimEnd(']');
                    string[] ends = range.Split(',', 2);
                    string lo = ends[0].Trim();
                    if (lo.Length > 0 && lo[0] != '-' && double.TryParse(lo.TrimEnd('s', 'S'), NumberStyles.Float, CultureInfo.InvariantCulture, out double lov))
                    {
                        node.RangeMin = lov;
                        node.NonNegative = lov >= 0;
                    }

                    if (ends.Length > 1 && double.TryParse(ends[1].Trim().TrimEnd('s', 'S'), NumberStyles.Float, CultureInfo.InvariantCulture, out double hiv))
                    {
                        node.RangeMax = hiv;
                    }
                }
                else
                {
                    node.Text = body;
                }

                return node;
            }

            if (c == ',')
            {
                _i++;
                return new GNode { Kind = GKind.Comma };
            }

            if (c == '/')
            {
                _i++;
                return new GNode { Kind = GKind.Slash };
            }

            if (char.IsAsciiLetter(c) || c == '-' || c == '_')
            {
                int s = _i;
                while (_i < t.Length && (char.IsAsciiLetterOrDigit(t[_i]) || t[_i] is '-' or '_'))
                {
                    _i++;
                }

                string word = t[s.._i];
                if (_i < t.Length && t[_i] == '(')
                {
                    _i++;
                    SkipWs();
                    GNode? body = null;
                    if (_i < t.Length && t[_i] != ')')
                    {
                        body = ParseAlt(depth + 1);
                        SkipWs();
                    }

                    if (_i >= t.Length || t[_i] != ')')
                    {
                        throw new FormatException();
                    }

                    _i++;
                    return new GNode { Kind = GKind.Func, Text = word, Kids = body is null ? [] : [body] };
                }

                return new GNode { Kind = GKind.Keyword, Text = word };
            }

            // Anything else (a literal delimiter the table uses) is not modelled.
            throw new FormatException();
        }
    }
}
