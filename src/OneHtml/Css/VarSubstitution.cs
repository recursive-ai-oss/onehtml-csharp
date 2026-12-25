using System;
using System.Collections.Generic;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The CSS-wide keywords every property accepts (CSS Cascade 5 §7.3 and §7.4, CSS Values 4 §3.1).</summary>
public enum CssWideKeyword : byte
{
    /// <summary>Not a CSS-wide keyword.</summary>
    None,

    /// <summary><c>initial</c>.</summary>
    Initial,

    /// <summary><c>inherit</c>.</summary>
    Inherit,

    /// <summary><c>unset</c>.</summary>
    Unset,

    /// <summary><c>revert</c>.</summary>
    Revert,

    /// <summary><c>revert-layer</c>.</summary>
    RevertLayer,

    /// <summary><c>revert-rule</c>.</summary>
    RevertRule,
}

/// <summary>Recognizes the CSS-wide keywords.</summary>
public static class CssWideKeywords
{
    /// <summary>
    /// Returns the keyword when <paramref name="value"/> is exactly one CSS-wide keyword (ASCII case-insensitive,
    /// surrounding whitespace ignored), otherwise <see cref="CssWideKeyword.None"/>.
    /// </summary>
    /// <param name="value">A declaration's value.</param>
    public static CssWideKeyword Detect(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value).Trim();
        if (r.IsEmpty || r.Next(r.From) != r.To || r.Kind(r.From) != CssTokenKind.Ident)
        {
            return CssWideKeyword.None;
        }

        return FromName(r.Name(r.From, out _));
    }

    /// <summary>Maps a keyword name to the enum; <see cref="CssWideKeyword.None"/> when it is not one.</summary>
    /// <param name="name">An identifier.</param>
    public static CssWideKeyword FromName(ReadOnlySpan<char> name)
    {
        if (name.Equals("initial", StringComparison.OrdinalIgnoreCase))
        {
            return CssWideKeyword.Initial;
        }

        if (name.Equals("inherit", StringComparison.OrdinalIgnoreCase))
        {
            return CssWideKeyword.Inherit;
        }

        if (name.Equals("unset", StringComparison.OrdinalIgnoreCase))
        {
            return CssWideKeyword.Unset;
        }

        if (name.Equals("revert", StringComparison.OrdinalIgnoreCase))
        {
            return CssWideKeyword.Revert;
        }

        if (name.Equals("revert-layer", StringComparison.OrdinalIgnoreCase))
        {
            return CssWideKeyword.RevertLayer;
        }

        return name.Equals("revert-rule", StringComparison.OrdinalIgnoreCase) ? CssWideKeyword.RevertRule : CssWideKeyword.None;
    }

    /// <summary>The keyword as CSS text.</summary>
    /// <param name="keyword">A keyword.</param>
    public static string ToCss(CssWideKeyword keyword) => keyword switch
    {
        CssWideKeyword.Initial => "initial",
        CssWideKeyword.Inherit => "inherit",
        CssWideKeyword.Unset => "unset",
        CssWideKeyword.Revert => "revert",
        CssWideKeyword.RevertLayer => "revert-layer",
        CssWideKeyword.RevertRule => "revert-rule",
        _ => string.Empty,
    };
}

/// <summary>Own values first; a name that is specified here but not valid is absent; any other name reads the parent's.</summary>
internal sealed class ScopedLookup(Dictionary<string, string> own, IReadOnlyDictionary<string, ComponentValueList> specified, IReadOnlyDictionary<string, string> inherited) : IReadOnlyDictionary<string, string>
{
    public string this[string key] => TryGetValue(key, out string? v) ? v : throw new KeyNotFoundException(key);

    public IEnumerable<string> Keys => own.Keys;

    public IEnumerable<string> Values => own.Values;

    public int Count => own.Count;

    public bool ContainsKey(string key) => TryGetValue(key, out _);

    public bool TryGetValue(string key, out string value)
    {
        if (own.TryGetValue(key, out string? v))
        {
            value = v;
            return true;
        }

        if (specified.ContainsKey(key))
        {
            value = string.Empty;
            return false;
        }

        return inherited.TryGetValue(key, out value!);
    }

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => own.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Bounds for <c>var()</c> substitution, checked before the work they guard.</summary>
public sealed class VarLimits
{
    /// <summary>The defaults: 1,048,576 characters per substituted value, 2,097,152 token visits per value, 16,777,216 characters per <see cref="VarSubstitution.ResolveCustomProperties(IReadOnlyDictionary{string, ComponentValueList}, VarLimits?)"/> call.</summary>
    public static VarLimits Default { get; } = new();

    /// <summary>The longest text one substituted value may have. CSS Variables 1 §3 lets implementations bound the expansion; exceeding it makes the value invalid at computed-value time.</summary>
    public int MaxOutputLength { get; init; } = 1 << 20;

    /// <summary>The most tokens one substitution may visit, counting every token of every expanded fallback. This bounds work even when the expansion is empty.</summary>
    public int MaxSteps { get; init; } = 1 << 21;

    /// <summary>The most characters all custom properties of one <see cref="VarSubstitution.ResolveCustomProperties(IReadOnlyDictionary{string, ComponentValueList}, VarLimits?)"/> call may produce together.</summary>
    public int MaxTotalLength { get; init; } = 1 << 24;
}

/// <summary>The element an <c>attr()</c> reads from while a value is substituted, and the bookkeeping that bounds the work (CSS Values 5 section 8.7).</summary>
internal sealed class AttrScope(Func<string, string?> get)
{
    /// <summary>The value of the attribute on the element (or originating element) the style applies to, or null when it has none.</summary>
    public Func<string, string?> Get { get; } = get;

    /// <summary>The attributes being substituted into one another right now.</summary>
    public HashSet<string> Active { get; } = new(StringComparer.Ordinal);

    /// <summary>How many attribute values deep the substitution is.</summary>
    public int Depth { get; set; }

    /// <summary>Tokens visited over the whole substitution, nested attribute values included.</summary>
    public long Steps;

    /// <summary>The custom properties whose values were substituted, nested attribute values included.</summary>
    public List<string> Used { get; } = [];
}

/// <summary>Why a substitution produced no value.</summary>
public enum SubstitutionStatus : byte
{
    /// <summary>The value was substituted; <see cref="SubstitutionResult.Text"/> holds it.</summary>
    Ok,

    /// <summary>A <c>var()</c> referred to a missing, cyclic or invalid custom property and had no fallback: the declaration is "invalid at computed-value time" (CSS Variables 1 §3.2).</summary>
    InvalidAtComputedValueTime,

    /// <summary>A <c>var()</c> function was malformed (no custom property name).</summary>
    Syntax,

    /// <summary>A limit of <see cref="VarLimits"/> was reached.</summary>
    LimitExceeded,
}

/// <summary>The outcome of substituting <c>var()</c> into a value.</summary>
public readonly struct SubstitutionResult
{
    internal SubstitutionResult(SubstitutionStatus status, string text, CssTree? tree, string? cycle = null, (int Start, int End)[]? tainted = null, List<string>? used = null)
    {
        Status = status;
        Text = text;
        Tree = tree;
        Cycle = cycle;
        Tainted = tainted;
        Used = used;
    }

    /// <summary>The custom properties whose values were substituted (not the ones a fallback stood in for), or null when none were.</summary>
    internal List<string>? Used { get; }

    /// <summary>The attribute whose value, substituted, led back to itself (CSS Values 5 section 8.7); the <c>attr()</c> reading that attribute takes its fallback.</summary>
    internal string? Cycle { get; }

    /// <summary>The character ranges of <see cref="Text"/> that came from an <c>attr()</c> (they are "attr()-tainted" and may not become URLs), or null when none did.</summary>
    internal (int Start, int End)[]? Tainted { get; }

    /// <summary>Whether and why substitution produced a value.</summary>
    public SubstitutionStatus Status { get; }

    /// <summary>True when <see cref="Status"/> is <see cref="SubstitutionStatus.Ok"/>.</summary>
    public bool IsValid => Status == SubstitutionStatus.Ok;

    /// <summary>The substituted value as CSS text; empty when not valid.</summary>
    public string Text { get; }

    internal CssTree? Tree { get; }

    /// <summary>The substituted value as component values (empty when not valid). Typed parsers read it like any other value.</summary>
    public ComponentValueList Value => Tree is null ? default : Tree.Values.Trimmed();
}

/// <summary>
/// <c>var()</c> substitution (CSS Variables Module Level 1 §3, Level 2): replaces each <c>var(--name, fallback)</c>
/// by the custom property's value or the fallback, detects reference cycles, and enforces <see cref="VarLimits"/>.
/// Iterative throughout; nothing recurses on input depth.
/// </summary>
public static class VarSubstitution
{
    // Longer results are parsed each time, which bounds what a cache of parses holds.
    internal const int MaxCachedTextLength = 1024;

    /// <summary>True when the value contains a <c>var()</c> or <c>env()</c> function at any depth: both stand for text that is known only at computed-value time (CSS Variables 1 section 3, CSS Environment Variables 1 section 3).</summary>
    /// <param name="value">A declaration's value.</param>
    public static bool ContainsVar(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);
        for (int i = r.From; i < r.To; i++)
        {
            if (r.IsFunction(i, "var") || r.IsFunction(i, "env"))
            {
                return true;
            }
        }

        return false;
    }

    // The tokens the syntax checks have read on this thread. Tests hold it to a multiple of the value's length.
    [ThreadStatic]
    internal static long SyntaxSteps;

    /// <summary>
    /// True when every <c>var()</c> in the value, at any depth, is well formed at parse time (CSS Variables 2 <c>var()</c>
    /// grammar). The first argument is a free-form production: one or more tokens, or a single <c>{}</c> block with
    /// content, and a <c>{}</c> block may not be mixed with other tokens there. Whether the argument names a custom
    /// property is only checked when it is substituted, so <c>var(--x ())</c> is valid here. What follows the first
    /// top-level comma is the fallback, which may be empty. <c>env()</c> is checked against its grammar,
    /// <c>env( &lt;custom-ident&gt; &lt;integer [0,∞]&gt;*, &lt;declaration-value&gt;? )</c> (CSS Environment Variables 1 section 3). A value without <c>var()</c> or <c>env()</c> is valid.
    /// </summary>
    /// <param name="value">A declaration's value.</param>
    public static bool IsValidSyntax(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);

        // Functions hold each other, so what a check needs from a whole argument is found once for the value, not per function.
        int[]? bad = null;
        int[]? references = null;
        SyntaxSteps += r.To - r.From;
        for (int i = r.From; i < r.To; i++)
        {
            if (r.IsFunction(i, "var") && !IsValidVarFunction(r.Inner(i), bad ??= BadTokens(r)))
            {
                return false;
            }

            if (r.IsFunction(i, "env") && !IsValidEnvFunction(r.Inner(i)))
            {
                return false;
            }

            if (r.IsFunction(i, "attr") && !AttrFunction.IsValidSyntax(r.Inner(i), references ??= References(r)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when the value has a <c>var()</c>, <c>env()</c> or <c>attr()</c>: text known only at computed-value time, so the declaration waits for substitution.</summary>
    internal static bool ContainsSubstitution(ComponentValueList value) => ContainsVar(value) || AttrFunction.ContainsAttr(value);

    // The indices of the bad strings and URLs of a range, in order.
    private static int[] BadTokens(TokenRange r)
    {
        List<int>? found = null;
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) is CssTokenKind.BadString or CssTokenKind.BadUrl)
            {
                (found ??= []).Add(i);
            }
        }

        return found is null ? [] : [.. found];
    }

    // The indices of the var() and env() functions of a range, in order.
    private static int[] References(TokenRange r)
    {
        List<int>? found = null;
        for (int i = r.From; i < r.To; i++)
        {
            if (r.IsFunction(i, "var") || r.IsFunction(i, "env"))
            {
                (found ??= []).Add(i);
            }
        }

        return found is null ? [] : [.. found];
    }

    // Whether the sorted indices have one in [from, to).
    internal static bool AnyIn(int[] sorted, int from, int to)
    {
        int at = Array.BinarySearch(sorted, from);
        at = at < 0 ? ~at : at;
        return at < sorted.Length && sorted[at] < to;
    }

    private static bool IsValidEnvFunction(TokenRange args) => TryEnvReference(args, out _, out _, out _, out _);

    // env( name index* [, fallback] ): the arguments between the parentheses. The fallback is a <declaration-value>, as for var().
    private static bool TryEnvReference(TokenRange args, out string? name, out int indices, out int fallbackFrom, out int fallbackTo)
    {
        name = null;
        indices = 0;
        fallbackFrom = -1;
        fallbackTo = -1;
        int j = args.SkipWs(args.From);
        if (j >= args.To || args.Kind(j) != CssTokenKind.Ident)
        {
            return false;
        }

        name = args.IdentString(j);
        j = args.SkipWs(args.Next(j));
        while (j < args.To && args.Kind(j) == CssTokenKind.Number)
        {
            if (!args.IsInteger(j) || args.Number(j) < 0)
            {
                return false;
            }

            indices++;
            j = args.SkipWs(args.Next(j));
        }

        if (j >= args.To)
        {
            return true;
        }

        if (args.Kind(j) != CssTokenKind.Comma)
        {
            return false;
        }

        fallbackFrom = Math.Min(args.SkipWs(args.Next(j)), args.To);
        fallbackTo = args.To;
        for (int k = fallbackFrom; k < fallbackTo; k = args.Next(k))
        {
            SyntaxSteps++;
            if (args.Kind(k) is CssTokenKind.BadString or CssTokenKind.BadUrl or CssTokenKind.Semicolon || args.IsDelim(k, '!'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidVarFunction(TokenRange args, int[] bad)
    {
        // Split the name argument from the fallback at the first top-level comma.
        int i = args.SkipWs(args.From);
        int nameStart = i;
        int tokens = 0;
        bool block = false;
        bool bareToken = false;
        while (i < args.To && args.Kind(i) != CssTokenKind.Comma)
        {
            SyntaxSteps++;
            CssTokenKind k = args.Kind(i);
            if (k is CssTokenKind.BadString or CssTokenKind.BadUrl or CssTokenKind.Semicolon)
            {
                return false;
            }

            if (k != CssTokenKind.Whitespace)
            {
                tokens++;
                if (k == CssTokenKind.LeftBrace)
                {
                    block = true;
                    if (i != nameStart || args.Close(i) <= i + 1 || args.SkipWs(i + 1) >= args.Close(i))
                    {
                        return false;
                    }
                }
                else
                {
                    bareToken = true;
                }
            }

            i = args.Next(i);
        }

        if (tokens == 0 || (block && bareToken))
        {
            return false;
        }

        // No bad string or URL after the name, at any depth.
        if (AnyIn(bad, i, args.To))
        {
            return false;
        }

        // The fallback is a <declaration-value>: no top-level "!" or ";" (CSS Syntax 3 §5.4.7).
        for (int j = i < args.To ? args.Next(i) : i; j < args.To; j = args.Next(j))
        {
            SyntaxSteps++;
            if (args.Kind(j) == CssTokenKind.Semicolon || args.IsDelim(j, '!'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Computes the computed values of custom properties from their specified values: <c>var()</c> inside them is
    /// substituted, and every property that takes part in a reference cycle, or depends on an invalid property
    /// without a fallback, is left out (it is "guaranteed-invalid", CSS Variables 1 §2.1 and §3.2).
    /// </summary>
    /// <param name="specified">Specified values by name (including the leading <c>--</c>; names are case-sensitive).</param>
    /// <param name="limits">Bounds; <see cref="VarLimits.Default"/> when null.</param>
    /// <returns>The valid computed values as text, by name.</returns>
    public static Dictionary<string, string> ResolveCustomProperties(IReadOnlyDictionary<string, ComponentValueList> specified, VarLimits? limits = null) =>
        ResolveCustomProperties(specified, null, limits);

    /// <summary>
    /// As <see cref="ResolveCustomProperties(IReadOnlyDictionary{string, ComponentValueList}, VarLimits?)"/>, for an element
    /// whose parent already has computed custom properties: a <c>var()</c> naming a property that is not in
    /// <paramref name="specified"/> reads <paramref name="inherited"/> (custom properties inherit, CSS Variables 1 §2).
    /// The result holds only the properties of <paramref name="specified"/>; one that is cyclic or invalid is absent and
    /// does not fall back to the inherited value.
    /// </summary>
    /// <param name="specified">Specified values by name (including the leading <c>--</c>; names are case-sensitive).</param>
    /// <param name="inherited">The parent's computed custom properties, or null.</param>
    /// <param name="limits">Bounds; <see cref="VarLimits.Default"/> when null.</param>
    public static Dictionary<string, string> ResolveCustomProperties(IReadOnlyDictionary<string, ComponentValueList> specified, IReadOnlyDictionary<string, string>? inherited, VarLimits? limits = null) =>
        ResolveCustomProperties(specified, inherited, limits, null);

    /// <summary>
    /// As the public overload. <paramref name="typer"/> turns a property's substituted text into its computed value (null: invalid at computed-value time, so the
    /// property is absent and a <c>var()</c> reading it without a fallback is invalid too). A registered property's computed value, not its
    /// substituted text, is what <c>var()</c> reads (CSS Properties and Values API 1 section 2.4).
    /// </summary>
    internal static Dictionary<string, string> ResolveCustomProperties(IReadOnlyDictionary<string, ComponentValueList> specified, IReadOnlyDictionary<string, string>? inherited, VarLimits? limits, Func<string, string, string?>? typer, Func<string, AttrScope?>? attrsOf = null, HashSet<string>? tainted = null)
    {
        ArgumentNullException.ThrowIfNull(specified);
        limits ??= VarLimits.Default;
        var names = new List<string>(specified.Keys);
        int n = names.Count;
        // The cascade hands the names over in order, which one pass tells.
        for (int i = 1; i < n; i++)
        {
            if (string.CompareOrdinal(names[i - 1], names[i]) > 0)
            {
                names.Sort(StringComparer.Ordinal);
                break;
            }
        }

        // References are found in the sorted names; only attr() dependencies make a table of them.
        Dictionary<string, int>? index = null;
        Dictionary<string, int> Index()
        {
            var made = new Dictionary<string, int>(n, StringComparer.Ordinal);
            for (int i = 0; i < n; i++)
            {
                made[names[i]] = i;
            }

            return made;
        }

        // Edges: custom properties referenced by var() anywhere in the value, fallbacks included.
        // A var() inside an attr() fallback is read only when the fallback is used, so it orders the work but does not make a cycle on its own: a
        // fallback that is taken and leads back is found when it is substituted (CSS Values 5 section 8.7.1: unused fallbacks are not substituted).
        var edges = new List<int>?[n];
        var hard = new List<int>?[n];
        bool anyHard = false;
        for (int i = 0; i < n; i++)
        {
            TokenRange r = TokenRange.Of(specified[names[i]]);
            // +1 where an attr() fallback starts and -1 where it ends; the sum up to a token says how many hold it.
            int[]? soft = null;
            int inFallbacks = 0;
            for (int k = r.From; k < r.To; k++)
            {
                inFallbacks += soft is null ? 0 : soft[k - r.From];
                if (r.IsFunction(k, "attr"))
                {
                    AttrFunction.Split(r.Inner(k), out _, out int fb, out int ft);
                    if (fb >= 0)
                    {
                        soft ??= new int[r.To - r.From + 1];
                        soft[fb - r.From]++;
                        soft[ft - r.From]--;
                    }
                }
                else if (r.IsFunction(k, "var") && TryReferenceName(r, k, out string? target, out _, out _) && names.BinarySearch(target!, StringComparer.Ordinal) is int t and >= 0)
                {
                    (edges[i] ??= []).Add(t);
                    if (inFallbacks == 0)
                    {
                        (hard[i] ??= []).Add(t);
                        anyHard = true;
                    }
                }
            }

            if (attrsOf?.Invoke(names[i]) is { } scope && AttrFunction.ContainsAttr(specified[names[i]]))
            {
                List<int> all = edges[i] ??= [], strong = hard[i] ??= [];
                AddAttributeDependencies(specified[names[i]], scope, index ??= Index(), all, strong, limits);
                anyHard |= strong.Count > 0;
            }
        }

        bool[]? inCycle = anyHard ? FindCycles(hard) : null;

        // Resolve in dependency order (post-order of an iterative DFS), skipping cyclic properties.
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        IReadOnlyDictionary<string, string> lookup = inherited is null ? resolved : new ScopedLookup(resolved, specified, inherited);
        int[] state = new int[n]; // 0 new, 1 on stack, 2 done
        var stack = new Stack<(int Node, int Next)>();
        int total = 0;
        for (int root = 0; root < n; root++)
        {
            if (state[root] != 0)
            {
                continue;
            }

            stack.Push((root, 0));
            state[root] = 1;
            while (stack.Count > 0)
            {
                (int node, int next) = stack.Pop();
                if (edges[node] is { } referred && next < referred.Count)
                {
                    stack.Push((node, next + 1));
                    int t = referred[next];
                    if (state[t] == 0)
                    {
                        state[t] = 1;
                        stack.Push((t, 0));
                    }

                    continue;
                }

                state[node] = 2;
                if ((inCycle is not null && inCycle[node]) || total > limits.MaxTotalLength)
                {
                    continue;
                }

                // A property that is declared again no longer holds what it inherited: it is tainted only if its own value is.
                tainted?.Remove(names[node]);
                SubstitutionResult res = Substitute(specified[names[node]], lookup, limits, attrsOf?.Invoke(names[node]), tainted, textOnly: true);
                if (res.IsValid)
                {
                    string? text = typer is null ? res.Text : typer(names[node], res.Text);
                    if (text is not null)
                    {
                        total += text.Length;
                        resolved[names[node]] = text;
                        if (res.Tainted is not null)
                        {
                            tainted?.Add(names[node]);
                        }
                    }
                }
            }
        }

        return resolved;
    }

    /// <summary>
    /// Substitutes every <c>var()</c> in <paramref name="value"/> using already-computed custom property values (see
    /// <see cref="ResolveCustomProperties(IReadOnlyDictionary{string, ComponentValueList}, VarLimits?)"/>). A <c>var()</c> whose property is missing uses its fallback, or makes
    /// the result <see cref="SubstitutionStatus.InvalidAtComputedValueTime"/>.
    /// </summary>
    /// <param name="value">A declaration's value (any property, or a custom property).</param>
    /// <param name="customProperties">Computed custom property values by name; absent means guaranteed-invalid.</param>
    /// <param name="limits">Bounds; <see cref="VarLimits.Default"/> when null.</param>
    public static SubstitutionResult Substitute(ComponentValueList value, IReadOnlyDictionary<string, string> customProperties, VarLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(customProperties);
        return Substitute(value, customProperties, limits, null);
    }

    /// <summary>
    /// As the public overload; with <paramref name="attrs"/> the value's <c>attr()</c> functions are substituted too, read from the element it names, in the same pass
    /// as <c>var()</c> (CSS Values 5 section 8.7: both are arbitrary substitution functions). Without it an <c>attr()</c> stays as written.
    /// </summary>
    /// <remarks>
    /// <paramref name="textOnly"/> leaves the result without component values, for callers that read only its text. <paramref name="trees"/> holds the parses of
    /// results by their text; a parse is immutable, so elements whose values come out the same share one.
    /// </remarks>
    internal static SubstitutionResult Substitute(ComponentValueList value, IReadOnlyDictionary<string, string> customProperties, VarLimits? limits, AttrScope? attrs, HashSet<string>? tainted = null, bool textOnly = false, BoundedCache<string, CssTree>? trees = null)
    {
        limits ??= VarLimits.Default;
        TokenRange top = TokenRange.Of(value);
        if (!ContainsVar(value) && !(attrs is not null && AttrFunction.ContainsAttr(value)))
        {
            string raw = top.RawText();
            return new SubstitutionResult(SubstitutionStatus.Ok, raw, null);
        }

        // Taken from the thread while it is used, so that an attr() substituted inside this one has its own.
        Emitter sb = t_emitter ?? new Emitter();
        t_emitter = null;
        sb.Start(limits);
        Stack<Frame> frames = sb.Frames;
        frames.Push(new Frame(top, top.From, top.To, top.IsEmpty ? 0 : top.Tree.Tokens[top.From].Start));
        List<string>? used = attrs?.Used;
        HashSet<int>? legacyUrlAttrs = null;
        long localSteps = 0;
        ref long steps = ref (attrs is null ? ref localSteps : ref attrs.Steps);
        while (frames.Count > 0)
        {
            Frame f = frames.Pop();
            TokenRange r = f.Range;
            int copyFrom = f.CopyFrom;
            int i = f.Pos;
            bool pushed = false;
            while (i < f.End)
            {
                if (++steps > limits.MaxSteps)
                {
                    return Fail(SubstitutionStatus.LimitExceeded);
                }

                // CSS Generated Content for Paged Media 3 sections 2-3: target-counter(), target-counters() and target-text() take the legacy attr(<name> url) as
                // their URL reference. It is not a CSS Values 5 attr() (url is no attr type, and attr() never gives a URL), so it stays as written for the renderer.
                if (attrs is not null && (r.IsFunction(i, "target-counter") || r.IsFunction(i, "target-counters") || r.IsFunction(i, "target-text")))
                {
                    MarkLegacyUrlAttr(r, i, ref legacyUrlAttrs);
                }

                bool isEnv = r.IsFunction(i, "env");
                bool isAttr = attrs is not null && r.IsFunction(i, "attr") && legacyUrlAttrs?.Contains(i) != true;
                if (!isEnv && !isAttr && !r.IsFunction(i, "var"))
                {
                    i++;
                    continue;
                }

                int close = r.Close(i);
                int segEnd = r.Tree.Tokens[i].Start;
                if (!sb.Text(r.Tree.Text, copyFrom, segEnd))
                {
                    return Fail(SubstitutionStatus.LimitExceeded);
                }

                string? name = null;
                int fbFrom;
                int fbTo;
                string? text;
                if (isAttr)
                {
                    if (!TryEvaluateAttr(r, i, customProperties, limits, attrs!, out text, out fbFrom, out fbTo, out SubstitutionResult attrFail))
                    {
                        return attrFail;
                    }
                }
                else if (isEnv)
                {
                    // CSS Environment Variables 1 section 3: a known name with the right number of indices gives its value, otherwise the fallback, otherwise the value is invalid at computed-value time.
                    if (!TryEnvReference(r.Inner(i), out name, out int indices, out fbFrom, out fbTo))
                    {
                        return Fail(SubstitutionStatus.Syntax);
                    }

                    text = EnvironmentVariables.Lookup(name!, indices, r.Inner(i));
                }
                else
                {
                    if (!TryReferenceName(r, i, out name, out fbFrom, out fbTo))
                    {
                        return Fail(SubstitutionStatus.Syntax);
                    }

                    // A name the lookup does not hold is guaranteed-invalid, whatever the lookup leaves in the out value.
                    if (!customProperties.TryGetValue(name!, out text))
                    {
                        text = null;
                    }
                    else
                    {
                        used?.Add(name!);
                    }
                }

                int after = close < f.End ? close + 1 : f.End;
                int afterText = close < f.End ? r.Tree.Tokens[close].End : (f.End > f.Range.From ? r.Tree.Tokens[f.End - 1].End : 0);
                if (text is not null)
                {
                    // The text of a custom property that holds attr()-tainted text is tainted too, however many properties it passed through.
                    if (!sb.Substituted(text, isAttr || (!isEnv && tainted is not null && tainted.Contains(name!))))
                    {
                        return Fail(SubstitutionStatus.LimitExceeded);
                    }

                    copyFrom = afterText;
                    i = after;
                    continue;
                }

                if (fbFrom < 0)
                {
                    return Fail(SubstitutionStatus.InvalidAtComputedValueTime);
                }

                // Continue after the var() once the fallback has been expanded.
                frames.Push(new Frame(r, after, f.End, afterText));
                int fbText = fbFrom < fbTo ? r.Tree.Tokens[fbFrom].Start : afterText;
                frames.Push(new Frame(r, fbFrom, fbTo, fbText));
                sb.Deepen();
                pushed = true;
                break;
            }

            if (pushed)
            {
                continue;
            }

            int endText = f.End > r.From && f.End <= r.Tree.TokenCount ? r.Tree.Tokens[f.End - 1].End : copyFrom;
            if (!sb.Text(r.Tree.Text, copyFrom, endText))
            {
                return Fail(SubstitutionStatus.LimitExceeded);
            }
        }

        string result = sb.ToString();
        // The emitter keeps the text within the output limit, which is also all that could make this parse fail.
        CssTree? tree = null;
        if (!textOnly && (trees is null || !trees.TryGet(result, out tree)))
        {
            try
            {
                tree = CssTree.ParseComponentValueList(result, new CssParseOptions { MaxInputLength = Math.Max(limits.MaxOutputLength, 1), MaxTokens = limits.MaxOutputLength + 1 });
            }
            catch (CssLimitExceededException)
            {
                return Fail(SubstitutionStatus.LimitExceeded);
            }

            if (result.Length <= MaxCachedTextLength)
            {
                trees?.Add(result, tree);
            }
        }

        string trimmedResult = result.Trim(' ', '\t', '\n', '\r', '\f');
        (int Start, int End)[]? ranges = sb.HasTaint ? sb.TaintedRanges(LeadingWhitespace(result), trimmedResult.Length) : null;
        if (sb.Small)
        {
            t_emitter = sb;
        }

        return new SubstitutionResult(SubstitutionStatus.Ok, trimmedResult, tree, null, ranges, used is { Count: > 0 } ? used : null);

        static SubstitutionResult Fail(SubstitutionStatus s) => new(s, string.Empty, null);
    }

    // Records the attr(<name> url) that is the first argument of the target function at fn. Only the first argument counts: the function's others are not URLs.
    private static void MarkLegacyUrlAttr(TokenRange r, int fn, ref HashSet<int>? marks)
    {
        TokenRange inner = r.Inner(fn);
        int j = inner.SkipWs(inner.From);
        if (j >= inner.To || !r.IsFunction(j, "attr"))
        {
            return;
        }

        AttrFunction.Split(r.Inner(j), out TokenRange first, out _, out _);
        if (AttrFunction.TryParseSpec(first, out AttrSpec spec) && spec.Type == AttrTypeKind.Unit && string.Equals(spec.Unit, "url", StringComparison.OrdinalIgnoreCase))
        {
            (marks ??= []).Add(j);
        }
    }

    // How many attribute values may be substituted inside one another. Each level reads a different attribute (a repeat is a cycle), so this only bounds the work.
    private const int MaxAttrDepth = 16;

    // Replaces one attr() (CSS Values 5 section 8.7.1). Returns false when the whole substitution fails (with the result in fail). Otherwise text is what replaces
    // the function; null text means "use the fallback" when there is one (fbFrom >= 0) and invalid when there is none.
    private static bool TryEvaluateAttr(TokenRange r, int fn, IReadOnlyDictionary<string, string> props, VarLimits limits, AttrScope attrs, out string? text, out int fbFrom, out int fbTo, out SubstitutionResult fail)
    {
        text = null;
        fail = default;
        AttrFunction.Split(r.Inner(fn), out TokenRange first, out fbFrom, out fbTo);
        if (attrs.Depth >= MaxAttrDepth)
        {
            fail = new SubstitutionResult(SubstitutionStatus.LimitExceeded, string.Empty, null);
            return false;
        }

        // A var() in the name or type argument is substituted before the arguments are read.
        TokenRange args = first;
        bool ok = true;
        for (int k = first.From; k < first.To && ok; k++)
        {
            if (first.IsFunction(k, "var") || first.IsFunction(k, "env"))
            {
                SubstitutionResult e = Substitute(first.ToList(), props, limits, null);
                if (e.IsValid)
                {
                    args = TokenRange.Of(e.Value);
                }
                else
                {
                    ok = false;
                }

                break;
            }
        }

        bool syntaxOmitted = true;
        bool parsed = false;
        string? result = null;
        if (ok && AttrFunction.TryParseSpec(args, out AttrSpec spec))
        {
            parsed = true;
            syntaxOmitted = spec.Type == AttrTypeKind.None;
            if (!spec.Namespaced && attrs.Get(spec.Name) is { } value)
            {
                // Reading an attribute that is being substituted, of any type, is a cycle: the attr() that started it takes its fallback.
                if (attrs.Active.Contains(spec.Name))
                {
                    fail = new SubstitutionResult(SubstitutionStatus.InvalidAtComputedValueTime, string.Empty, null, spec.Name);
                    return false;
                }

                if (spec.Type != AttrTypeKind.Syntax)
                {
                    result = AttrFunction.Literal(in spec, value);
                }
                else
                {
                    string substituted = value;
                    bool failed = false;
                    if (value.Contains("attr(", StringComparison.OrdinalIgnoreCase) || value.Contains("var(", StringComparison.OrdinalIgnoreCase) || value.Contains("env(", StringComparison.OrdinalIgnoreCase))
                    {
                        // The value is parsed with the arbitrary substitution functions in it substituted first.
                        attrs.Active.Add(spec.Name);
                        attrs.Depth++;
                        SubstitutionResult n;
                        try
                        {
                            n = Substitute(CssTree.ParseComponentValueList(value, new CssParseOptions { MaxInputLength = Math.Max(limits.MaxOutputLength, 1), MaxTokens = limits.MaxOutputLength + 1 }).Values, props, limits, attrs, textOnly: true);
                        }
                        catch (CssLimitExceededException)
                        {
                            n = new SubstitutionResult(SubstitutionStatus.LimitExceeded, string.Empty, null);
                        }
                        finally
                        {
                            attrs.Depth--;
                            attrs.Active.Remove(spec.Name);
                        }

                        if (n.IsValid)
                        {
                            substituted = n.Text;
                        }
                        else if (n.Cycle is not null && string.Equals(n.Cycle, spec.Name, StringComparison.Ordinal))
                        {
                            failed = true;
                        }
                        else if (n.Cycle is null && n.Status == SubstitutionStatus.Syntax)
                        {
                            // A value that is not even well formed (an unclosed var() or attr()) does not parse: the fallback.
                            failed = true;
                        }
                        else
                        {
                            fail = n;
                            return false;
                        }
                    }

                    if (!failed && RegisteredProperty.MatchesSyntax(spec.Syntax!, substituted))
                    {
                        result = AttrFunction.NormalizeUnits(substituted.Trim(' ', '\t', '\n', '\r', '\f'));
                    }
                }
            }
        }

        if (result is null && fbFrom < 0)
        {
            if (!parsed)
            {
                // The first argument is not <attr-name> <attr-type>? (it came out of a var(), or the function is cut short): nothing to fall back on.
                fail = new SubstitutionResult(SubstitutionStatus.Syntax, string.Empty, null);
                return false;
            }

            if (syntaxOmitted)
            {
                result = "\"\"";
            }
        }

        text = result;
        return true;
    }

    private static int LeadingWhitespace(string s)
    {
        int i = 0;
        while (i < s.Length && s[i] is ' ' or '\t' or '\n' or '\r' or '\f')
        {
            i++;
        }

        return i;
    }

    private readonly record struct Frame(TokenRange Range, int Pos, int End, int CopyFrom);

    [ThreadStatic]
    private static Emitter? t_emitter;

    // Collects the output, enforcing the length limit before each append.
    private sealed class Emitter
    {
        private readonly StringBuilder _sb = new();
        private VarLimits limits = VarLimits.Default;

        /// <summary>The parts of the value still to be read.</summary>
        public readonly Stack<Frame> Frames = new();

        /// <summary>Whether it is worth keeping: one that has held a very long value is let go.</summary>
        public bool Small => _sb.Capacity <= 8192 && _deepest <= 64;

        private int _deepest;

        public void Start(VarLimits now)
        {
            limits = now;
            _sb.Clear();
            _tainted = null;
            _afterSubstitution = false;
            _deepest = 0;
            Frames.Clear();
        }

        public void Deepen() => _deepest = Math.Max(_deepest, Frames.Count);
        private List<(int Start, int End)>? _tainted;

        public bool HasTaint => _tainted is not null;
        private bool _afterSubstitution;

        // The ranges of the output that an attr() produced, relative to the output with its leading white space cut off and clamped to its length.
        public (int Start, int End)[]? TaintedRanges(int leading, int length)
        {
            if (_tainted is null)
            {
                return null;
            }

            var list = new List<(int, int)>(_tainted.Count);
            foreach ((int a, int b) in _tainted)
            {
                int x = Math.Clamp(a - leading, 0, length);
                int y = Math.Clamp(b - leading, 0, length);
                if (y > x)
                {
                    list.Add((x, y));
                }
            }

            return list.Count == 0 ? null : [.. list];
        }

        public bool Text(string text, int from, int to)
        {
            if (to <= from)
            {
                return true;
            }

            if ((long)_sb.Length + (to - from) + 4 > limits.MaxOutputLength)
            {
                return false;
            }

            // Substitution happens between tokens (CSS Variables 1 §3.1): an empty comment keeps a substituted value from fusing with the text after it.
            if (_afterSubstitution && _sb.Length > 0 && IsNameChar(_sb[^1]) && IsNameChar(text[from]))
            {
                _sb.Append("/**/");
            }

            _afterSubstitution = false;
            _sb.Append(text, from, to - from);
            return true;
        }

        public bool Substituted(string text, bool fromAttr = false)
        {
            if ((long)_sb.Length + text.Length + 4 > limits.MaxOutputLength)
            {
                return false;
            }

            if (_sb.Length > 0 && text.Length > 0 && IsNameChar(_sb[^1]) && IsNameChar(text[0]))
            {
                _sb.Append("/**/");
            }

            int start = _sb.Length;
            _sb.Append(text);
            if (fromAttr && text.Length > 0)
            {
                (_tainted ??= []).Add((start, _sb.Length));
            }

            _afterSubstitution = text.Length > 0;
            return true;
        }

        public override string ToString() => _sb.ToString();
    }

    private static bool IsNameChar(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '.' or '%' or '#' or '\\' or >= '\u0080';

    // var( --name [, fallback] ): name token and the token range of the fallback (-1 when there is no comma).
    internal static bool TryReferenceName(TokenRange r, int fn, out string? name, out int fallbackFrom, out int fallbackTo)
    {
        name = null;
        fallbackFrom = -1;
        fallbackTo = -1;
        int close = r.Close(fn);
        int j = r.SkipWs(fn + 1);
        if (j >= close || r.Kind(j) != CssTokenKind.Ident)
        {
            return false;
        }

        string id = r.IdentString(j);
        if (!id.StartsWith("--", StringComparison.Ordinal) || id.Length < 3)
        {
            return false;
        }

        name = id;
        j = r.SkipWs(j + 1);
        if (j >= close)
        {
            return true;
        }

        if (r.Kind(j) != CssTokenKind.Comma)
        {
            return false;
        }

        fallbackFrom = Math.Min(r.SkipWs(j + 1), close);
        fallbackTo = close;
        return true;
    }

    // The custom properties a value reaches through the attributes its attr() functions read: an attribute value is substituted in place, so a var() written in it
    // is a reference of the property that reads it, for the order the properties are resolved in (the result must not depend on it) and for cycles.
    private static void AddAttributeDependencies(ComponentValueList tokens, AttrScope scope, Dictionary<string, int> index, List<int> edges, List<int> hard, VarLimits limits)
    {
        var names = new List<string>();
        if (!AttrFunction.TryStaticNames(tokens, names, syntaxOnly: true))
        {
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int q = 0; q < names.Count && q < 256; q++)
        {
            if (!seen.Add(names[q]) || scope.Get(names[q]) is not { } value || value.Length > limits.MaxOutputLength
                || (value.IndexOf("var(", StringComparison.OrdinalIgnoreCase) < 0 && value.IndexOf("attr(", StringComparison.OrdinalIgnoreCase) < 0))
            {
                continue;
            }

            CssTree tree;
            try
            {
                tree = CssTree.ParseComponentValueList(value);
            }
            catch (CssLimitExceededException)
            {
                continue;
            }

            TokenRange r = TokenRange.Of(tree.Values);
            for (int k = r.From; k < r.To; k++)
            {
                if (r.IsFunction(k, "var") && TryReferenceName(r, k, out string? target, out _, out _) && index.TryGetValue(target!, out int t))
                {
                    edges.Add(t);
                    hard.Add(t);
                }
            }

            AttrFunction.TryStaticNames(tree.Values, names, syntaxOnly: true);
        }
    }

    // Iterative Tarjan strongly connected components; a node is cyclic when its component has more than one node or it refers to itself.
    private static bool[] FindCycles(List<int>?[] edges)
    {
        int n = edges.Length;
        bool[] cyclic = new bool[n];
        int[] low = new int[n];
        int[] num = new int[n];
        bool[] onStack = new bool[n];
        int counter = 0;
        var tarjan = new Stack<int>();
        var work = new Stack<(int Node, int Edge)>();
        for (int s = 0; s < n; s++)
        {
            if (num[s] != 0)
            {
                continue;
            }

            work.Push((s, 0));
            while (work.Count > 0)
            {
                (int v, int e) = work.Pop();
                if (e == 0)
                {
                    num[v] = low[v] = ++counter;
                    tarjan.Push(v);
                    onStack[v] = true;
                }

                if (edges[v] is { } referred && e < referred.Count)
                {
                    work.Push((v, e + 1));
                    int w = referred[e];
                    if (w == v)
                    {
                        cyclic[v] = true;
                    }

                    if (num[w] == 0)
                    {
                        work.Push((w, 0));
                    }
                    else if (onStack[w])
                    {
                        low[v] = Math.Min(low[v], num[w]);
                    }

                    continue;
                }

                if (low[v] == num[v])
                {
                    // A component of one is no cycle (a property that names itself is marked above).
                    int w = tarjan.Pop();
                    onStack[w] = false;
                    if (w != v)
                    {
                        cyclic[v] = true;
                        do
                        {
                            cyclic[w] = true;
                            w = tarjan.Pop();
                            onStack[w] = false;
                        }
                        while (w != v);
                    }
                }

                if (work.Count > 0)
                {
                    (int parent, _) = work.Peek();
                    low[parent] = Math.Min(low[parent], low[v]);
                }
            }
        }

        return cyclic;
    }
}

/// <summary>
/// Where <c>env()</c> reads its values while a style is computed (CSS Environment Variables 1): the values of the <see cref="StyleContext"/> the computation is for,
/// held per thread for the duration of one build, and a count of the reads so a built style can tell that it depends on them.
/// </summary>
internal static class EnvironmentVariables
{
    [ThreadStatic]
    private static EnvironmentValues? t_current;

    [ThreadStatic]
    private static int t_reads;

    /// <summary>The number of <c>env()</c> evaluations on this thread so far; it moves whenever a substitution looks a name up, found or not.</summary>
    public static int Reads => t_reads;

    /// <summary>Makes <paramref name="values"/> the ones <c>env()</c> reads; returns what to hand to <see cref="Leave"/>.</summary>
    public static EnvironmentValues? Enter(EnvironmentValues? values)
    {
        EnvironmentValues? previous = t_current;
        t_current = values;
        return previous;
    }

    /// <summary>Restores what <see cref="Enter"/> returned.</summary>
    public static void Leave(EnvironmentValues? previous) => t_current = previous;

    /// <summary>The value's text, or null when the name is not defined for this many indices.</summary>
    public static string? Lookup(string name, int indices, TokenRange args)
    {
        t_reads++;
        return (t_current ?? EnvironmentValues.Default).Lookup(name, indices, args);
    }
}
