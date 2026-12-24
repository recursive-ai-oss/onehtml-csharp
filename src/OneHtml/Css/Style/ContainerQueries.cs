using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>What a container query needs from its query container (CSS Conditional 5 §5.1, §6).</summary>
[Flags]
internal enum ContainerNeed : byte
{
    None = 0,

    /// <summary>The physical width axis (<c>width</c>).</summary>
    Width = 1,

    /// <summary>The physical height axis (<c>height</c>).</summary>
    Height = 2,

    /// <summary>The container's own inline axis (<c>inline-size</c>).</summary>
    Inline = 4,

    /// <summary>The container's own block axis (<c>block-size</c>).</summary>
    Block = 8,

    /// <summary>Both axes (<c>aspect-ratio</c>, <c>orientation</c>).</summary>
    Both = 16,

    /// <summary>Computed values (<c>style()</c>): every element is a style container.</summary>
    Style = 32,

    /// <summary>A feature this library does not know or cannot evaluate: no container is eligible, so the query is unknown.</summary>
    Unsupported = 64,

    /// <summary>A size feature written with a function, such as <c>var()</c>, which reads the container's custom properties.</summary>
    Function = 128,
}

/// <summary>What a container-query leaf keeps: its needs, text to resolve against each container, or a style feature.</summary>
internal sealed class ContainerLeaf
{
    public ContainerNeed Need;

    /// <summary>For a size feature that uses <c>var()</c> or a relative unit: the feature's text, resolved against each container.</summary>
    public string? Deferred;

    public string? StyleName;
    public string? StyleValue;
    public bool StyleBoolean;

    /// <summary>For a style range query: the text of each side and the comparison operators between them (<c>&lt;</c>, <c>&lt;=</c>, <c>&gt;</c>, <c>&gt;=</c>, <c>=</c>).</summary>
    public string[]? RangeSides;

    public string[]? RangeOps;
}

/// <summary>One <c>&lt;container-condition&gt;</c>: an optional container name and an optional query.</summary>
internal sealed class ContainerQuery
{
    public string? Name;
    public MqNode? Condition;
    public ContainerNeed Need;
}

/// <summary>
/// The container condition of an <c>@container</c> rule: a list of <see cref="ContainerQuery"/> (true when any is true), and the condition of the
/// <c>@container</c> rule around it, which must hold as well (nested rules apply when all their wrapping queries are true).
/// </summary>
internal sealed class ContainerCondition
{
    public int Id;
    public ContainerCondition? Outer;
    public ContainerQuery[] Queries = [];

    /// <summary>The prelude as written: what tells the conditions of two gathers apart.</summary>
    public string Text = string.Empty;

    public static bool SameAs(ContainerCondition? a, ContainerCondition? b)
    {
        for (; a is not null && b is not null; a = a.Outer, b = b.Outer)
        {
            if (!string.Equals(a.Text, b.Text, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return a is null && b is null;
    }
}

/// <summary>What a style computation needs to answer container queries: the caller's sizes and the styles of ancestors, which are computed before their descendants.</summary>
internal sealed class ContainerEnv
{
    public ContainerEnv(Document document, ContainerSizes sizes, Func<int, ComputedStyle?> styleOf)
    {
        Document = document;
        Sizes = sizes;
        StyleOf = styleOf;
    }

    public Document Document { get; }

    public ContainerSizes Sizes { get; }

    public Func<int, ComputedStyle?> StyleOf { get; }

    private ContainerAnswers? _answers;
    private int _version;

    /// <summary>Forgets the answers kept so far. Call before styles that <see cref="StyleOf"/> already returned are replaced.</summary>
    public void StylesChange() => _version++;

    // One cascade uses the answers at a time; another thread that asks meanwhile starts its own.
    public ContainerAnswers Rent()
    {
        ContainerAnswers a = Interlocked.Exchange(ref _answers, null) ?? new ContainerAnswers();
        if (a.Version != _version)
        {
            a.Clear();
            a.Version = _version;
        }

        return a;
    }

    public void Return(ContainerAnswers answers) => Volatile.Write(ref _answers, answers);

    /// <summary>The flat-tree parent element of an element (CSS Scoping 1 §2.2), or -1.</summary>
    public int ParentElement(int index)
    {
        Arena a = Document.Arena;
        int p = Document.Shadow.HasRoots ? Document.Shadow.FlatParent(a, index) : a.Parent[index];
        return p >= 0 && a.Kind[p] == (byte)NodeKind.Element ? p : -1;
    }
}

/// <summary>
/// What container queries already found. A query is answered by the elements from where its search starts upward, not by the element that asks, so every
/// element with the same start shares the answer. Kept small: when full it starts again, and elements in document order refill it.
/// </summary>
internal sealed class ContainerAnswers
{
    private const int Limit = 1 << 18;

    private readonly Dictionary<(ContainerQuery, int), (Tri Answer, int Looked)> _answers = [];

    // For an element, the nearest one from it upward that has a container-type or a container-name, or -1.
    private readonly Dictionary<int, int> _nearest = [];

    private readonly List<int> _path = [];

    public int Version;

    public List<int> Passed { get; } = [];

    public bool TryGet(ContainerQuery q, int start, out (Tri Answer, int Looked) answer) => _answers.TryGetValue((q, start), out answer);

    public void Add(ContainerQuery q, int start, (Tri Answer, int Looked) answer)
    {
        if (_answers.Count >= Limit)
        {
            _answers.Clear();
        }

        _answers[(q, start)] = answer;
    }

    public void Clear()
    {
        _answers.Clear();
        _nearest.Clear();
    }

    public int Nearest(int element, ContainerEnv env)
    {
        int found = -1;
        _path.Clear();
        for (int a = element; a >= 0 && _path.Count < (1 << 20); a = env.ParentElement(a))
        {
            if (_nearest.TryGetValue(a, out int known))
            {
                found = known;
                break;
            }

            if (env.StyleOf(a) is { } style && style.ContainerTraits != ContainerTraits.None)
            {
                found = a;
                _nearest[a] = a;
                break;
            }

            _path.Add(a);
        }

        foreach (int a in _path)
        {
            _nearest[a] = found;
        }

        return found;
    }
}

/// <summary>The container-relevant parts of a computed style: <c>container-type</c> and <c>container-name</c>.</summary>
internal sealed class ContainerTraits
{
    public const int Size = 1;
    public const int InlineSize = 2;
    public const int ScrollState = 4;

    public static readonly ContainerTraits None = new(0, []);

    public ContainerTraits(int type, string[] names)
    {
        Type = type;
        Names = names;
    }

    public int Type { get; }

    public string[] Names { get; }

    public bool HasName(string name) => Array.IndexOf(Names, name) >= 0;

    public static ContainerTraits Of(ComputedStyle s)
    {
        int type = 0;
        TokenRange t = TokenRange.Of(s.Get(TypeId).Tokens);
        for (int i = t.SkipWs(t.From); i < t.To; i = t.SkipWs(t.Next(i)))
        {
            if (t.Kind(i) != CssTokenKind.Ident)
            {
                continue;
            }

            if (t.IsIdent(i, "size"))
            {
                type |= Size;
            }
            else if (t.IsIdent(i, "inline-size"))
            {
                type |= InlineSize;
            }
            else if (t.IsIdent(i, "scroll-state"))
            {
                type |= ScrollState;
            }
        }

        string[] names = [];
        TokenRange n = TokenRange.Of(s.Get(NameId).Tokens);
        List<string>? list = null;
        for (int i = n.SkipWs(n.From); i < n.To; i = n.SkipWs(n.Next(i)))
        {
            if (n.Kind(i) == CssTokenKind.Ident && !n.IsIdent(i, "none"))
            {
                (list ??= []).Add(n.IdentString(i));
            }
        }

        if (list is not null)
        {
            names = [.. list];
        }

        return type == 0 && names.Length == 0 ? None : new ContainerTraits(type, names);
    }

    private static readonly int TypeId = PropertyIds.Get("container-type");
    private static readonly int NameId = PropertyIds.Get("container-name");
}

internal static class ContainerQueryParser
{
    private static readonly FrozenDictionary<string, MqDescriptor> Features = new Dictionary<string, MqDescriptor>(StringComparer.Ordinal)
    {
        ["width"] = new() { Kind = MqValueKind.Length, Range = true },
        ["height"] = new() { Kind = MqValueKind.Length, Range = true },
        ["inline-size"] = new() { Kind = MqValueKind.Length, Range = true },
        ["block-size"] = new() { Kind = MqValueKind.Length, Range = true },
        ["aspect-ratio"] = new() { Kind = MqValueKind.Ratio, Range = true },
        ["orientation"] = new() { Kind = MqValueKind.Keyword, Keywords = ["portrait", "landscape"] },
    }.ToFrozenDictionary(StringComparer.Ordinal);

    internal static FrozenDictionary<string, MqDescriptor> Table => Features;

    /// <summary>
    /// Parses the prelude of an <c>@container</c> rule: <c>&lt;container-condition&gt;#</c>. Returns null when the prelude is invalid, which drops the rule
    /// (CSS Conditional 5 §5.4). A feature the library does not know is <c>&lt;general-enclosed&gt;</c>, which is unknown and so never applies the rule.
    /// </summary>
    public static ContainerQuery[]? Parse(TokenRange prelude)
    {
        prelude = prelude.Trim();
        if (prelude.IsEmpty)
        {
            return null;
        }

        var result = new List<ContainerQuery>();
        int start = prelude.From;
        int i = prelude.From;
        while (true)
        {
            bool end = i >= prelude.To;
            if (end || prelude.Kind(i) == CssTokenKind.Comma)
            {
                ContainerQuery? q = ParseOne(prelude.Sub(start, i).Trim());
                if (q is null)
                {
                    return null;
                }

                result.Add(q);
                if (end)
                {
                    break;
                }

                start = i + 1;
                i = start;
                continue;
            }

            i = prelude.Next(i);
        }

        return [.. result];
    }

    private static ContainerQuery? ParseOne(TokenRange r)
    {
        if (r.IsEmpty)
        {
            return null;
        }

        var q = new ContainerQuery();
        int i = r.From;
        if (r.Kind(i) == CssTokenKind.Ident && !r.IsIdent(i, "not") && !r.IsIdent(i, "and") && !r.IsIdent(i, "or") && !r.IsIdent(i, "none"))
        {
            q.Name = r.IdentString(i);
            i = r.SkipWs(i + 1);
            r = r.Sub(i, r.To);
            if (r.IsEmpty)
            {
                return q;
            }
        }
        else if (r.Kind(i) == CssTokenKind.Ident && (r.IsIdent(i, "and") || r.IsIdent(i, "or") || r.IsIdent(i, "none")))
        {
            return null;
        }

        MqNode? cond = MediaQueryParser.ParseCondition(r, allowOr: true, SizeLeaf, StyleOrScrollFunction);
        if (cond is null)
        {
            return null;
        }

        q.Condition = cond;
        q.Need = NeedOf(cond);
        return q;
    }

    // The union of the needs of every leaf; an unknown block is a feature the container cannot be checked for.
    private static ContainerNeed NeedOf(MqNode root)
    {
        ContainerNeed need = ContainerNeed.None;
        var stack = new Stack<MqNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            MqNode n = stack.Pop();
            if (n.Kind == MqKind.General)
            {
                need |= ContainerNeed.Unsupported;
            }
            else if (n.Tag is ContainerLeaf leaf)
            {
                need |= leaf.Need;
                if (leaf.Deferred?.Contains('(', StringComparison.Ordinal) == true)
                {
                    need |= ContainerNeed.Function;
                }
            }

            foreach (MqNode c in n.Children)
            {
                stack.Push(c);
            }
        }

        return need;
    }

    private static MqNode SizeLeaf(TokenRange inner, string raw)
    {
        if (NeedsPerContainerValue(inner))
        {
            return new MqNode { Kind = MqKind.Feature, Text = raw, Tag = new ContainerLeaf { Need = NeedOfNames(inner), Deferred = inner.RawText() } };
        }

        MqNode n = MediaQueryParser.ParseFeature(inner, raw, Features, LengthContext.Default);
        if (n.Kind == MqKind.General)
        {
            return n;
        }

        n.Tag = new ContainerLeaf { Need = NeedOfName(n.Feature!.Name) };
        return n;
    }

    internal static ContainerNeed NeedOfName(string name) => name switch
    {
        "width" => ContainerNeed.Width,
        "height" => ContainerNeed.Height,
        "inline-size" => ContainerNeed.Inline,
        "block-size" => ContainerNeed.Block,
        _ => ContainerNeed.Both,
    };

    // The features named at the top level of a feature's text (a range can name it in the middle).
    private static ContainerNeed NeedOfNames(TokenRange inner)
    {
        ContainerNeed need = ContainerNeed.None;
        for (int i = inner.From; i < inner.To; i = inner.Next(i))
        {
            if (inner.Kind(i) != CssTokenKind.Ident)
            {
                continue;
            }

            string name = inner.IdentString(i).AsciiLower();
            if (name.StartsWith("min-", StringComparison.Ordinal) || name.StartsWith("max-", StringComparison.Ordinal))
            {
                name = name[4..];
            }

            if (Features.ContainsKey(name))
            {
                need |= NeedOfName(name);
            }
        }

        return need == ContainerNeed.None ? ContainerNeed.Unsupported : need;
    }

    // A value written with var() or a relative unit means something different for each container (CSS Conditional 5 §6.1: they use the computed values
    // of the query container), so it is resolved at evaluation time.
    private static bool NeedsPerContainerValue(TokenRange inner)
    {
        for (int i = inner.From; i < inner.To; i++)
        {
            CssTokenKind k = inner.Kind(i);
            if (k == CssTokenKind.Function && inner.IsFunction(i, "var"))
            {
                return true;
            }

            if (k == CssTokenKind.Dimension && inner.TryUnit(i, out CssUnit unit) && !CssUnits.IsAbsoluteLength(unit))
            {
                return true;
            }
        }

        return false;
    }

    // True when the tokens hold a comparison operator outside any block and no colon before it (a colon makes it a <style-feature> whose value happens to hold a delimiter).
    private static bool HasTopLevelComparison(TokenRange inner)
    {
        for (int i = inner.From; i < inner.To; i = inner.Next(i))
        {
            CssTokenKind k = inner.Kind(i);
            if (k == CssTokenKind.Colon)
            {
                return false;
            }

            if (k == CssTokenKind.Delim && (inner.IsDelim(i, '<') || inner.IsDelim(i, '>') || inner.IsDelim(i, '=')))
            {
                return true;
            }
        }

        return false;
    }

    // <style-range> = <style-range-value> <mf-comparison> <style-range-value> [<mf-comparison> <style-range-value>]. With two comparisons both point the same way and
    // neither is "=" (Media Queries 4 <mf-range>). A malformed range is a <general-enclosed>: unknown.
    private static MqNode StyleRange(TokenRange inner, string raw)
    {
        var sides = new List<string>();
        var ops = new List<string>();
        int start = inner.From;
        int pos = inner.From;
        while (pos < inner.To)
        {
            string? op = null;
            int next = inner.Next(pos);
            if (inner.IsDelim(pos, '<') || inner.IsDelim(pos, '>'))
            {
                op = inner.IsDelim(pos, '<') ? "<" : ">";
                if (next < inner.To && inner.IsDelim(next, '=') && inner.Tree.Tokens[pos].End == inner.Tree.Tokens[next].Start)
                {
                    op += "=";
                    next = inner.Next(next);
                }
            }
            else if (inner.IsDelim(pos, '='))
            {
                op = "=";
            }

            if (op is null)
            {
                pos = next;
                continue;
            }

            TokenRange side = inner.Sub(start, pos).Trim();
            if (side.IsEmpty || ops.Count >= 2)
            {
                return new MqNode { Kind = MqKind.General, Text = raw };
            }

            sides.Add(side.RawText());
            ops.Add(op);
            start = next;
            pos = next;
        }

        TokenRange last = inner.Sub(start, inner.To).Trim();
        if (last.IsEmpty || ops.Count == 0)
        {
            return new MqNode { Kind = MqKind.General, Text = raw };
        }

        sides.Add(last.RawText());
        if (ops.Count == 2 && (ops[0] == "=" || ops[1] == "=" || ops[0][0] != ops[1][0]))
        {
            return new MqNode { Kind = MqKind.General, Text = raw };
        }

        var leaf = new ContainerLeaf { Need = ContainerNeed.Style, RangeSides = [.. sides], RangeOps = [.. ops] };
        return new MqNode { Kind = MqKind.Feature, Text = "(" + string.Join(' ', Interleave(sides, ops)) + ")", Tag = leaf };
    }

    private static IEnumerable<string> Interleave(List<string> sides, List<string> ops)
    {
        for (int i = 0; i < sides.Count; i++)
        {
            yield return sides[i];
            if (i < ops.Count)
            {
                yield return ops[i];
            }
        }
    }

    private static MqNode? StyleOrScrollFunction(TokenRange r, int i, string raw)
    {
        if (r.IsFunction(i, "style"))
        {
            TokenRange inner = r.Inner(i).Trim();
            if (inner.IsEmpty)
            {
                return null;
            }

            int first = inner.From;
            MqNode? node;
            if (inner.Kind(first) == CssTokenKind.LeftParen || (inner.Kind(first) == CssTokenKind.Function && !HasTopLevelComparison(inner)) || inner.IsIdent(first, "not"))
            {
                node = MediaQueryParser.ParseCondition(inner, allowOr: true, StyleLeaf, null);
            }
            else
            {
                node = StyleLeaf(inner, raw);
            }

            if (node is null)
            {
                return null;
            }

            // The whole style() is one leaf of the outer query; what it holds is evaluated by the style evaluator.
            return new MqNode { Kind = MqKind.Feature, Text = raw, Tag = new ContainerLeaf { Need = ContainerNeed.Style }, Children = [node] };
        }

        return null;
    }

    // <style-feature>: a custom property name, alone or with ":" and a value, or a range (CSS Conditional 5 <style-range>). Standard properties are not evaluated.
    private static MqNode StyleLeaf(TokenRange inner, string raw)
    {
        inner = inner.Trim();
        if (HasTopLevelComparison(inner))
        {
            return StyleRange(inner, raw);
        }

        if (inner.IsEmpty || inner.Kind(inner.From) != CssTokenKind.Ident)
        {
            return new MqNode { Kind = MqKind.General, Text = raw };
        }

        string name = inner.IdentString(inner.From);
        if (!name.StartsWith("--", StringComparison.Ordinal))
        {
            return new MqNode { Kind = MqKind.General, Text = raw };
        }

        int after = inner.SkipWs(inner.From + 1);
        var leaf = new ContainerLeaf { Need = ContainerNeed.Style, StyleName = name };
        if (after >= inner.To)
        {
            leaf.StyleBoolean = true;
            return new MqNode { Kind = MqKind.Feature, Text = "(" + name + ")", Tag = leaf };
        }

        if (inner.Kind(after) != CssTokenKind.Colon)
        {
            return new MqNode { Kind = MqKind.General, Text = raw };
        }

        TokenRange value = inner.Sub(inner.SkipWs(after + 1), inner.To).Trim();
        // A comparison operator makes it a range query, which is not evaluated.
        for (int i = value.From; i < value.To; i = value.Next(i))
        {
            if (value.IsDelim(i, '<') || value.IsDelim(i, '>') || value.IsDelim(i, '='))
            {
                return new MqNode { Kind = MqKind.General, Text = raw };
            }
        }

        leaf.StyleValue = value.RawText();
        return new MqNode { Kind = MqKind.Feature, Text = "(" + name + ": " + leaf.StyleValue + ")", Tag = leaf };
    }
}

/// <summary>Evaluates container conditions for an element (CSS Conditional 5 §5.4, §6).</summary>
internal static class ContainerEvaluator
{
    /// <summary>True when every wrapping <c>@container</c> condition is true for the element.</summary>
    /// <param name="chain">The innermost condition of the rule.</param>
    /// <param name="element">The element (or the originating element of a pseudo-element).</param>
    /// <param name="inclusive">True for a pseudo-element, whose originating element can be its container.</param>
    /// <param name="env">Sizes and ancestor styles.</param>
    /// <param name="memo">Answers already found for this element.</param>
    /// <param name="meter">Counts the elements looked at, when the work is limited.</param>
    public static bool Holds(ContainerCondition chain, int element, bool inclusive, ContainerEnv env, Dictionary<ContainerCondition, bool> memo, MatchMeter? meter = null)
    {
        for (ContainerCondition? c = chain; c is not null; c = c.Outer)
        {
            if (!memo.TryGetValue(c, out bool ok))
            {
                ok = false;
                ContainerAnswers answers = env.Rent();
                foreach (ContainerQuery q in c.Queries)
                {
                    Tri answer = Evaluate(q, element, inclusive, env, answers, out int looked);
                    if (meter is { UserAgentOnly: false })
                    {
                        meter.Steps += 16L * Math.Max(1, looked);
                    }

                    if (answer == Tri.True)
                    {
                        ok = true;
                        break;
                    }
                }

                env.Return(answers);

                memo[c] = ok;
            }

            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    private static Tri Evaluate(ContainerQuery q, int element, bool inclusive, ContainerEnv env, ContainerAnswers answers, out int looked)
    {
        // The elements the search looks at, those behind a kept answer included.
        looked = 0;
        if ((q.Need & ContainerNeed.Unsupported) != 0)
        {
            return Tri.Unknown;
        }

        // A name or a size axis only an element with a container-type or a container-name can give, so the search visits those alone.
        bool containersOnly = q.Name is not null || (q.Need & ~(ContainerNeed.Style | ContainerNeed.Function)) != 0;
        int start = inclusive ? element : env.ParentElement(element);
        if (start >= 0 && containersOnly)
        {
            start = answers.Nearest(start, env);
        }

        List<int> passed = answers.Passed;
        passed.Clear();
        Tri result = Tri.Unknown;
        for (int a = start, guard = 0; a >= 0 && guard < (1 << 20); guard++)
        {
            if (answers.TryGet(q, a, out (Tri Answer, int Looked) known))
            {
                result = known.Answer;
                looked = known.Looked;
                break;
            }

            passed.Add(a);
            if (env.StyleOf(a) is { } style
                && (q.Name is null || style.ContainerTraits.HasName(q.Name))
                && Eligible(style.ContainerTraits, style.Mode, q.Need))
            {
                result = q.Condition is null ? Tri.True : EvaluateNode(q.Condition, a, style, env);
                break;
            }

            a = env.ParentElement(a);
            if (a >= 0 && containersOnly)
            {
                a = answers.Nearest(a, env);
            }
        }

        looked += passed.Count;
        for (int i = 0; i < passed.Count; i++)
        {
            answers.Add(q, passed[i], (result, looked - i));
        }

        return result;
    }

    /// <summary>Whether a container of this type is a valid query container for the needs of a query (§5.1).</summary>
    public static bool Eligible(ContainerTraits traits, int mode, ContainerNeed need)
    {
        bool vertical = (mode >> 1) != 0;
        bool size = (traits.Type & ContainerTraits.Size) != 0;
        bool inline = (traits.Type & ContainerTraits.InlineSize) != 0;
        if ((need & ContainerNeed.Width) != 0 && !(size || (inline && !vertical)))
        {
            return false;
        }

        if ((need & ContainerNeed.Height) != 0 && !(size || (inline && vertical)))
        {
            return false;
        }

        if ((need & ContainerNeed.Inline) != 0 && !(size || inline))
        {
            return false;
        }

        return (need & (ContainerNeed.Block | ContainerNeed.Both)) == 0 || size;
    }

    private static Tri EvaluateNode(MqNode root, int container, ComputedStyle style, ContainerEnv env)
    {
        var work = new Stack<(MqNode Node, int Next)>();
        var results = new Stack<Tri>();
        work.Push((root, 0));
        while (work.Count > 0)
        {
            (MqNode node, int next) = work.Pop();
            if (node.Kind == MqKind.Feature)
            {
                results.Push(EvaluateLeaf(node, container, style, env));
                continue;
            }

            if (node.Kind == MqKind.General)
            {
                results.Push(Tri.Unknown);
                continue;
            }

            if (next < node.Children.Count)
            {
                work.Push((node, next + 1));
                work.Push((node.Children[next], 0));
                continue;
            }

            int n = node.Children.Count;
            var vals = new Tri[n];
            for (int k = n - 1; k >= 0; k--)
            {
                vals[k] = results.Pop();
            }

            results.Push(node.Kind switch
            {
                MqKind.Not => vals[0] switch { Tri.True => Tri.False, Tri.False => Tri.True, _ => Tri.Unknown },
                MqKind.And => Array.IndexOf(vals, Tri.False) >= 0 ? Tri.False : Array.IndexOf(vals, Tri.Unknown) >= 0 ? Tri.Unknown : Tri.True,
                _ => Array.IndexOf(vals, Tri.True) >= 0 ? Tri.True : Array.IndexOf(vals, Tri.Unknown) >= 0 ? Tri.Unknown : Tri.False,
            });
        }

        return results.Pop();
    }

    private static Tri EvaluateLeaf(MqNode node, int container, ComputedStyle style, ContainerEnv env)
    {
        if (node.Tag is not ContainerLeaf leaf)
        {
            return Tri.Unknown;
        }

        if (leaf.RangeSides is not null)
        {
            return EvaluateStyleRange(leaf, container, style, env);
        }

        if (leaf.StyleName is not null)
        {
            return EvaluateStyleFeature(leaf, style);
        }

        if (node.Children.Count == 1)
        {
            // style( ... ): the condition inside.
            return EvaluateNode(node.Children[0], container, style, env);
        }

        MqFeature? feature = node.Feature;
        if (leaf.Deferred is not null)
        {
            feature = ResolveDeferred(leaf.Deferred, style);
        }

        if (feature is null)
        {
            return Tri.Unknown;
        }

        if (!env.Sizes.TryGet(container, out ContainerSize size))
        {
            return Tri.Unknown;
        }

        bool vertical = (style.Mode >> 1) != 0;
        switch (feature.Name)
        {
            case "width":
                return MediaQueryParser.EvalNumber(feature, size.Width);
            case "height":
                return MediaQueryParser.EvalNumber(feature, size.Height);
            case "inline-size":
                return MediaQueryParser.EvalNumber(feature, vertical ? size.Height : size.Width);
            case "block-size":
                return MediaQueryParser.EvalNumber(feature, vertical ? size.Width : size.Height);
            case "aspect-ratio":
                return MediaQueryParser.EvalNumber(feature, size.Height == 0 ? (size.Width == 0 ? double.NaN : double.PositiveInfinity) : size.Width / size.Height);
            case "orientation":
                return MediaQueryParser.EvalWord(feature, size.Height >= size.Width ? "portrait" : "landscape");
            default:
                return Tri.Unknown;
        }
    }

    // A size feature written with var() or relative units, read against one container: var() takes the container's computed custom properties and em, rem and the
    // like take its font sizes. A value that is not valid after substitution makes the feature unknown (CSS Conditional 5 §6.1).
    private static MqFeature? ResolveDeferred(string text, ComputedStyle style)
    {
        ComponentValueList list = CssTree.ParseComponentValueList(text).Values;
        if (VarSubstitution.ContainsVar(list))
        {
            SubstitutionResult sub = VarSubstitution.Substitute(list, style.Custom.Values);
            if (!sub.IsValid)
            {
                return null;
            }

            text = sub.Text;
        }

        TokenRange r = TokenRange.Parse(text);
        LengthContext lc = style.LengthContextFor(style.FontSizePx);
        MqNode n = MediaQueryParser.ParseFeature(r, "(" + text + ")", ContainerQueryParser.Table, in lc);
        return n.Kind == MqKind.Feature ? n.Feature : null;
    }

    private const QuantityKinds AnyQuantity = QuantityKinds.Number | QuantityKinds.Percentage | QuantityKinds.Length | QuantityKinds.Angle | QuantityKinds.Time
        | QuantityKinds.Frequency | QuantityKinds.Resolution | QuantityKinds.Flex;

    // A style range (CSS Conditional 5 <style-range>): each side is a custom property name, which stands for its computed value, or a value whose var(), env() and
    // attr() are substituted against the container. A side must come out as one number, percentage or dimension (a math function is evaluated against the
    // container's font); sides of different types do not compare, except that the number 0 stands for a zero length beside a length. Anything that does not
    // resolve makes the range false, not unknown, as a failed comparison does.
    private static Tri EvaluateStyleRange(ContainerLeaf leaf, int container, ComputedStyle style, ContainerEnv env)
    {
        string[] sides = leaf.RangeSides!;
        var values = new (CssDimension Dim, double Value, bool ZeroNumber)[sides.Length];
        for (int i = 0; i < sides.Length; i++)
        {
            if (!TryRangeSide(sides[i], container, style, env, out values[i]))
            {
                return Tri.False;
            }
        }

        for (int i = 0; i < leaf.RangeOps!.Length; i++)
        {
            (CssDimension ld, double lv, bool lz) = values[i];
            (CssDimension rd, double rv, bool rz) = values[i + 1];
            if (ld != rd)
            {
                bool zeroLength = (lz && rd == CssDimension.Length) || (rz && ld == CssDimension.Length);
                if (!zeroLength)
                {
                    return Tri.False;
                }
            }

            bool ok = leaf.RangeOps[i] switch
            {
                "<" => lv < rv,
                "<=" => lv <= rv,
                ">" => lv > rv,
                ">=" => lv >= rv,
                _ => lv == rv,
            };
            if (!ok)
            {
                return Tri.False;
            }
        }

        return Tri.True;
    }

    private static bool TryRangeSide(string text, int container, ComputedStyle style, ContainerEnv env, out (CssDimension Dim, double Value, bool ZeroNumber) side)
    {
        side = default;
        ComponentValueList list = CssTree.ParseComponentValueList(text).Values;
        TokenRange r = TokenRange.Of(list).Trim();
        if (r.IsEmpty)
        {
            return false;
        }

        string? resolved;
        if (r.Next(r.From) == r.To && r.Kind(r.From) == CssTokenKind.Ident && r.IdentString(r.From).StartsWith("--", StringComparison.Ordinal))
        {
            if (!style.TryGetCustomProperty(r.IdentString(r.From), out resolved))
            {
                return false;
            }
        }
        else if (r.Next(r.From) == r.To && r.IsFunction(r.From, "attr"))
        {
            resolved = ResolveAttr(r.Inner(r.From), container, env);
        }
        else
        {
            resolved = text;
        }

        if (resolved is null)
        {
            return false;
        }

        list = CssTree.ParseComponentValueList(resolved).Values;
        if (VarSubstitution.ContainsVar(list))
        {
            SubstitutionResult sub = VarSubstitution.Substitute(list, style.Custom.Values);
            if (!sub.IsValid)
            {
                return false;
            }

            list = CssTree.ParseComponentValueList(sub.Text).Values;
        }

        if (!CssQuantity.TryParse(list, AnyQuantity, out CssQuantity q))
        {
            return false;
        }

        LengthContext lc = style.LengthContextFor(style.FontSizePx);
        bool percent = q.Calc is null && q.Unit == CssUnit.Percent;
        if (q.Calc is not null && q.IsPercentage)
        {
            return false;
        }

        double value = q.Resolve(in lc, 1);
        if (percent)
        {
            value = q.Value;
        }

        if (double.IsNaN(value))
        {
            return false;
        }

        side = (percent ? CssDimension.Percent : q.Dimension, value, q.Calc is null && q.Unit == CssUnit.None && q.Value == 0);
        return true;
    }

    // attr() on the container (CSS Values 5 section 8.7), read the way a declaration reads it (AttrFunction): a typed value substitutes as the attribute
    // holds it, an untyped one is a string, which is no quantity, and a missing attribute takes the fallback, or is invalid when it has none.
    private static string? ResolveAttr(TokenRange args, int container, ContainerEnv env)
    {
        var node = new Node(env.Document, container);
        return AttrFunction.EvaluateFlat(args, node.GetAttribute);
    }

    private static Tri EvaluateStyleFeature(ContainerLeaf leaf, ComputedStyle style)
    {
        bool has = style.TryGetCustomProperty(leaf.StyleName!, out string actual);
        if (leaf.StyleBoolean)
        {
            return has ? Tri.True : Tri.False;
        }

        string query = leaf.StyleValue!;
        ComponentValueList list = CssTree.ParseComponentValueList(query).Values;
        if (VarSubstitution.ContainsVar(list))
        {
            SubstitutionResult sub = VarSubstitution.Substitute(list, style.Custom.Values);
            if (!sub.IsValid)
            {
                return Tri.Unknown;
            }

            query = sub.Text;
        }

        // A registered property compares computed values: the query's value is computed against the registration first (1em against a 10px font is 10px).
        if (style.Basis.Registry is { } registry && registry.TryGet(leaf.StyleName!, out RegisteredProperty? rp) && rp is not null && !rp.IsUniversal)
        {
            string? computed = rp.Compute(query, style.LengthContextFor(style.FontSizePx));
            if (computed is null)
            {
                return Tri.False;
            }

            query = computed;
        }

        if (!has)
        {
            return Tri.False;
        }

        return string.Equals(Normalize(actual), Normalize(query), StringComparison.Ordinal) ? Tri.True : Tri.False;
    }

    // Token streams compare equal when they differ only in the amount of white space between tokens.
    private static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool space = false;
        char quote = '\0';
        foreach (char c in s.Trim())
        {
            if (quote != '\0')
            {
                sb.Append(c);
                if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (c is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                space = true;
                continue;
            }

            if (space)
            {
                sb.Append(' ');
                space = false;
            }

            if (c is '"' or '\'')
            {
                quote = c;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }
}
