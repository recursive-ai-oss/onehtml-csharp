using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Selectors;

internal enum SimpleKind : byte
{
    Type,
    Id,
    Class,
    Attribute,
    PseudoClass,
    Nth,
    Logical,
    Lang,
    Dir,
    Heading,
    PseudoElement,
}

internal enum LogicalKind : byte
{
    Is,
    Where,
    Not,
    Has,
}

internal enum NsKind : byte
{
    /// <summary>No prefix written: any namespace for types, no namespace for attributes (and the default namespace when one is declared).</summary>
    Unspecified,
    Any,
    None,
    Specific,
}

internal enum AttrOp : byte
{
    Exists,
    Equals,
    Includes,
    DashMatch,
    Prefix,
    Suffix,
    Substring,
}

internal enum NthKind : byte
{
    Child,
    LastChild,
    OfType,
    LastOfType,
}

internal enum PseudoKind : byte
{
    Never,
    HasSlotted,
    Root,
    Empty,
    FirstChild,
    LastChild,
    OnlyChild,
    FirstOfType,
    LastOfType,
    OnlyOfType,
    Scope,
    Defined,
    State,
    Link,
    AnyLink,
    Hover,
    Active,
    Focus,
    FocusVisible,
    FocusWithin,
    Target,
    TargetWithin,
    TargetCurrent,
    Checked,
    Disabled,
    Enabled,
    Required,
    Optional,
    ReadOnly,
    ReadWrite,
    PlaceholderShown,
    Default,
    Indeterminate,
    Valid,
    Invalid,
    UserValid,
    UserInvalid,
    PopoverOpen,
    Modal,
    InRange,
    OutOfRange,
    Open,
    HeadingAny,
    MeterOptimum,
    MeterSuboptimum,
    MeterEvenLessGood,
    Playing,
    Paused,
    Seeking,
    Buffering,
    Stalled,
    Muted,
    VolumeLocked,
    Visited,
}

/// <summary>One simple selector. A single class with a kind keeps the matcher a flat switch.</summary>
internal sealed class Simple
{
    public SimpleKind Kind;
    public PseudoKind Pseudo;
    public NthKind Nth;
    public LogicalKind Logical;
    public AttrOp Op;

    /// <summary>0 none, 1 = i, 2 = s.</summary>
    public byte Flag;

    public NsKind Ns;
    public string? NsUri;
    public string? NsPrefix;

    /// <summary>Type name, id, class name, attribute name, or the canonical lower-case pseudo name.</summary>
    public string Name = string.Empty;

    /// <summary>ASCII lower-case of <see cref="Name"/>, for types and attributes.</summary>
    public string LowerName = string.Empty;

    public string Value = string.Empty;
    public int A;
    public int B;

    /// <summary>Arguments of :is/:where/:not/:has, the "of S" of nth-child, :host(), ::slotted().</summary>
    public SelectorList? Sub;

    /// <summary>:lang() ranges; heading level pairs in <see cref="Pairs"/>.</summary>
    public string[]? Strings;

    public int[]? Pairs;

    /// <summary>True for a type selector written as <c>*</c>.</summary>
    public bool IsUniversal;

    /// <summary>For ::part(), the written arguments; for other functional pseudo-elements, the serialized argument.</summary>
    public string? ArgText;

    public Specificity Specificity;
    public SelectorDependencies Deps;

    /// <summary>Which shadow-scoping selector this is (CSS Scoping 1 §3.2, §3.3; CSS Shadow Parts 1 §4), or <see cref="ScopeKind.None"/>.</summary>
    public ScopeKind Scope;

    /// <summary>True for a host form, and for an :is(), :where() or :not() with a host form somewhere in its arguments: the simple selectors a featureless shadow host can match.</summary>
    public bool MentionsHost;

    /// <summary>For a logical pseudo-class, whether its arguments are cheap enough not to remember: 0 not yet worked out, 1 yes, 2 no. Set by the matcher.</summary>
    public byte CheapArguments;
}

/// <summary>The shadow-scoping selectors. The parser accepts them; matching them across shadow boundaries is the cascade's job.</summary>
internal enum ScopeKind : byte
{
    None = 0,

    /// <summary><c>:host</c>: a pseudo-class with no argument.</summary>
    Host,

    /// <summary><c>:host(&lt;compound-selector&gt;)</c>: <see cref="Simple.Sub"/> holds the one compound.</summary>
    HostFunction,

    /// <summary><c>:host-context(&lt;compound-selector&gt;)</c>: <see cref="Simple.Sub"/> holds the one compound.</summary>
    HostContext,

    /// <summary><c>::slotted(&lt;compound-selector&gt;)</c>: <see cref="Simple.Sub"/> holds the one compound.</summary>
    Slotted,

    /// <summary><c>::part(&lt;ident&gt;+)</c>: <see cref="Simple.Strings"/> holds the part names in written order.</summary>
    Part,
}

internal sealed class Compound
{
    public Simple[] Parts = [];

    /// <summary>True when the compound has a <c>:host</c>, <c>:host()</c> or <c>:host-context()</c> directly among its parts.</summary>
    public bool HasHostForm;

    /// <summary>
    /// True when the compound has a host form and nothing else but host forms. The shadow host is featureless (CSS Scoping 1 §3.2.2): any other
    /// type, class, id, attribute or pseudo-class in the compound keeps it from matching the host. An <c>:is(:host)</c> part is not counted here;
    /// the cascade follows such nesting through the <see cref="Simple.Sub"/> lists.
    /// </summary>
    public bool IsFeaturelessHost;

    /// <summary>The <c>::slotted()</c> part of the compound, or null.</summary>
    public Simple? Slotted;

    /// <summary>The <c>::part()</c> part of the compound, or null.</summary>
    public Simple? Part;

    /// <summary>True when the compound holds a pseudo-element: nothing in an element tree matches it.</summary>
    public bool HasPseudoElement;
}

internal sealed class ComplexSelector
{
    public Compound[] Compounds = [];

    /// <summary>Combinators between compounds: <c>Combs[i]</c> sits between <c>Compounds[i]</c> and <c>Compounds[i + 1]</c>.</summary>
    public Combinator[] Combs = [];

    /// <summary>For a relative selector (inside <c>:has()</c>), the leading combinator; otherwise <see cref="Combinator.Descendant"/>.</summary>
    public Combinator Leading;

    public bool IsRelative;
    public bool HasPseudoElement;

    /// <summary>True when any compound of the selector has a host form (see <see cref="Compound.HasHostForm"/>).</summary>
    public bool HasHostForm;

    /// <summary>True when any simple selector of the last compound mentions a host form (<see cref="Simple.MentionsHost"/>): the selector can match a shadow host from inside its shadow tree.</summary>
    public bool SubjectMentionsHost;

    /// <summary>An item of a forgiving list (<c>:is()</c>, <c>:where()</c>) that did not parse: kept as text, never matches.</summary>
    public bool Invalid;

    public string? Raw;
    public Specificity Specificity;
    public SelectorDependencies Deps;

    /// <summary>A number unique within the owning parse, for memo keys.</summary>
    public int Id;

    public SelectorKey Key;
}

/// <summary>
/// A parsed, compiled selector list (Selectors 4). Immutable and safe to share between threads; compile once and reuse
/// for repeated queries.
/// </summary>
public sealed class SelectorList
{
    internal SelectorList(ComplexSelector[] items, bool relative)
    {
        Items = items;
        IsRelative = relative;
        Specificity max = default;
        SelectorDependencies deps = SelectorDependencies.None;
        foreach (ComplexSelector s in items)
        {
            if (s.Specificity > max)
            {
                max = s.Specificity;
            }

            deps |= s.Deps;
        }

        MaxSpecificity = max;
        Dependencies = deps;
    }

    internal ComplexSelector[] Items { get; }

    private sbyte _subjectOnly;

    /// <summary>
    /// True when whether an element matches depends on nothing but that element's own tag, attributes, classes and id: every selector is a single compound
    /// with no nested selector list and no dependency on state, structure or other elements. A change to some other element cannot change the result.
    /// </summary>
    internal bool ReadsOnlyTheSubject
    {
        get
        {
            if (_subjectOnly == 0)
            {
                _subjectOnly = Compute() ? (sbyte)1 : (sbyte)-1;
            }

            return _subjectOnly > 0;
        }
    }

    /// <summary>
    /// True when an element can match differently only because of its own attributes, or those of an ancestor or an earlier sibling (and what the
    /// earlier sibling's ancestors are): the selectors have no <c>:has()</c>, <c>:scope</c> or position "of S", and their nested lists read only their element.
    /// <paramref name="sideways"/> is true when a sibling combinator is among them.
    /// </summary>
    internal bool ReachesDownOnly(out bool sideways)
    {
        sideways = false;
        if (IsRelative || Items.Length == 0)
        {
            return false;
        }

        foreach (ComplexSelector c in Items)
        {
            if (c.IsRelative || c.Invalid || c.HasHostForm || (c.Deps & (SelectorDependencies.Has | SelectorDependencies.Scope)) != 0)
            {
                return false;
            }

            foreach (Combinator cb in c.Combs)
            {
                if (cb == Combinator.Column)
                {
                    return false;
                }

                if (cb is Combinator.NextSibling or Combinator.SubsequentSibling)
                {
                    sideways = true;
                }
            }

            foreach (Compound k in c.Compounds)
            {
                if (k.HasHostForm || k.Slotted is not null || k.Part is not null)
                {
                    return false;
                }

                foreach (Simple part in k.Parts)
                {
                    if (part.Sub is not null && (part.Kind == SimpleKind.Nth || !part.Sub.ReadsOnlyTheSubject))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    // The dependencies a restyle follows through the state-reading rules (form state, :lang(), :dir(), custom and host state), which it compares for
    // the elements the edit can reach, so they do not widen what a rule that names an attribute has to be compared for.
    private const SelectorDependencies StateDependencies = SelectorDependencies.FormState | SelectorDependencies.ScriptFormState | SelectorDependencies.LangOrDir
        | SelectorDependencies.CustomState | SelectorDependencies.HostState;

    /// <summary>True when every selector of the list is a host form (<c>:host</c>, <c>:host()</c>, <c>:host-context()</c>), which matches nothing outside a shadow tree.</summary>
    internal bool OnlyHostForms
    {
        get
        {
            if (IsRelative || Items.Length == 0)
            {
                return false;
            }

            foreach (ComplexSelector c in Items)
            {
                if (!c.HasHostForm)
                {
                    return false;
                }
            }

            return true;
        }
    }

    private bool Compute()
    {
        if (IsRelative || Items.Length == 0)
        {
            return false;
        }

        foreach (ComplexSelector c in Items)
        {
            if (c.Compounds.Length != 1 || (c.Deps & ~StateDependencies) != SelectorDependencies.None || c.IsRelative || c.HasHostForm || c.Invalid)
            {
                return false;
            }

            Compound k = c.Compounds[0];
            if (k.HasHostForm || k.Slotted is not null || k.Part is not null)
            {
                return false;
            }

            foreach (Simple part in k.Parts)
            {
                if (part.Sub is not null && (part.Kind != SimpleKind.Logical || part.Logical == LogicalKind.Has || !part.Sub.ReadsOnlyTheSubject))
                {
                    return false;
                }
            }
        }

        return true;
    }

    internal bool IsRelative { get; }

    /// <summary>The number of complex selectors in the list.</summary>
    public int Count => Items.Length;

    /// <summary>The highest specificity of the list's selectors (what <c>:is()</c> takes).</summary>
    public Specificity MaxSpecificity { get; }

    /// <summary>What a match result depends on beyond the element's own attributes and its ancestors; combined over the list.</summary>
    public SelectorDependencies Dependencies { get; }

    /// <summary>The specificity of one complex selector of the list.</summary>
    /// <param name="index">From 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public Specificity GetSpecificity(int index)
    {
        if ((uint)index >= (uint)Items.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return Items[index].Specificity;
    }

    /// <summary>
    /// The lookup key of one complex selector's rightmost compound: an id, else a class, else a type. A rule engine buckets
    /// rules by it and verifies candidates with <see cref="Node.Matches(SelectorList, SelectorMatchOptions?)"/>.
    /// </summary>
    /// <param name="index">From 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public SelectorKey GetKey(int index)
    {
        if ((uint)index >= (uint)Items.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return Items[index].Key;
    }

    /// <summary>
    /// What one complex selector says about shadow scoping (CSS Scoping 1 §3.2, §3.3; CSS Shadow Parts 1 §4), for a cascade that
    /// matches across shadow boundaries. The selector parses and serializes in every context, but this library's matching never
    /// matches <c>:host</c> forms outside a shadow tree and never matches <c>::slotted()</c> or <c>::part()</c> at all.
    /// </summary>
    /// <param name="index">From 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public SelectorScope GetScope(int index)
    {
        if ((uint)index >= (uint)Items.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        ComplexSelector c = Items[index];
        if (c.Invalid)
        {
            return default;
        }

        bool featureless = false;
        Simple? slotted = null;
        Simple? part = null;
        for (int i = 0; i < c.Compounds.Length; i++)
        {
            Compound k = c.Compounds[i];
            featureless |= k.IsFeaturelessHost;
            slotted ??= k.Slotted;
            part ??= k.Part;
        }

        return new SelectorScope(c.HasHostForm, featureless, slotted is not null, part?.Strings is { } names ? names : []);
    }

    /// <summary>True when the complex selector ends in a pseudo-element, which never matches an element (the cascade styles the pseudo-element instead).</summary>
    /// <param name="index">From 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public bool HasPseudoElement(int index)
    {
        if ((uint)index >= (uint)Items.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return Items[index].HasPseudoElement;
    }

    /// <summary>The selectors' attribute names, class names and ids, for invalidation: a change to one of them can change a match.</summary>
    /// <param name="attributeNames">Receives lower-cased attribute names.</param>
    /// <param name="classNames">Receives class names.</param>
    /// <param name="ids">Receives ids.</param>
    public void CollectDependencies(ISet<string> attributeNames, ISet<string> classNames, ISet<string> ids)
    {
        ArgumentNullException.ThrowIfNull(attributeNames);
        ArgumentNullException.ThrowIfNull(classNames);
        ArgumentNullException.ThrowIfNull(ids);
        Collect(this, attributeNames, classNames, ids);
    }

    private static void Collect(SelectorList list, ISet<string> attrs, ISet<string> classes, ISet<string> ids)
    {
        var stack = new Stack<SelectorList>();
        stack.Push(list);
        while (stack.Count > 0)
        {
            SelectorList l = stack.Pop();
            foreach (ComplexSelector c in l.Items)
            {
                foreach (Compound k in c.Compounds)
                {
                    foreach (Simple s in k.Parts)
                    {
                        switch (s.Kind)
                        {
                            case SimpleKind.Attribute:
                                attrs.Add(s.LowerName);
                                break;
                            case SimpleKind.Class:
                                classes.Add(s.Name);
                                break;
                            case SimpleKind.Id:
                                ids.Add(s.Name);
                                break;
                            case SimpleKind.PseudoClass or SimpleKind.Nth or SimpleKind.Heading:
                                break;
                        }

                        if (s.Kind == SimpleKind.Lang)
                        {
                            attrs.Add("lang");
                            attrs.Add("xml:lang");
                        }
                        else if (s.Kind == SimpleKind.Dir)
                        {
                            attrs.Add("dir");
                        }

                        if (s.Sub is not null)
                        {
                            stack.Push(s.Sub);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Parses a selector list (Selectors 4 §3): a comma-separated list of complex selectors. Any invalid part makes the whole
    /// list invalid (the "unforgiving" parse a style rule's prelude and <c>querySelector</c> use).
    /// </summary>
    /// <param name="text">The selector text.</param>
    /// <param name="options">Namespaces and limits; null for none and the defaults.</param>
    /// <exception cref="SelectorSyntaxException">The text is not a valid selector list, or exceeds a limit (<see cref="SelectorLimitExceededException"/>).</exception>
    public static SelectorList Parse(string text, SelectorParseOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return SelectorParser.ParseText(text, options, SelectorParser.Mode.List);
    }

    /// <summary>Parses a selector list given as the component values of a rule prelude or a function argument.</summary>
    /// <param name="values">The component values, whitespace included.</param>
    /// <param name="options">Namespaces and limits; null for none and the defaults.</param>
    /// <exception cref="SelectorSyntaxException">The values are not a valid selector list, or exceed a limit.</exception>
    public static SelectorList Parse(ComponentValueList values, SelectorParseOptions? options = null) =>
        SelectorParser.ParseValues(values, options, SelectorParser.Mode.List);

    /// <summary>Parses a selector list without throwing.</summary>
    /// <param name="text">The selector text.</param>
    /// <param name="list">The result, or null.</param>
    /// <param name="options">Namespaces and limits; null for none and the defaults.</param>
    /// <returns>True when the text is a valid selector list within the limits.</returns>
    public static bool TryParse(string text, out SelectorList? list, SelectorParseOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return SelectorParser.TryParseText(text, options, SelectorParser.Mode.List, out list);
    }

    /// <summary>Parses a selector list given as component values, without throwing.</summary>
    /// <param name="values">The component values.</param>
    /// <param name="list">The result, or null.</param>
    /// <param name="options">Namespaces and limits; null for none and the defaults.</param>
    /// <returns>True when valid.</returns>
    public static bool TryParse(ComponentValueList values, out SelectorList? list, SelectorParseOptions? options = null) =>
        SelectorParser.TryParseValues(values, options, SelectorParser.Mode.List, out list);

    /// <summary>
    /// Whether the text is a valid selector list: the check <c>@supports selector()</c> needs is
    /// <see cref="IsValidComplexSelector(string, SelectorParseOptions?)"/>.
    /// </summary>
    /// <param name="text">The selector text.</param>
    /// <param name="options">Namespaces and limits.</param>
    public static bool IsValid(string text, SelectorParseOptions? options = null) => TryParse(text, out _, options);

    /// <summary>
    /// Whether the text is one valid complex selector (no comma list, no leading combinator), which is what
    /// <c>@supports selector(…)</c> takes (CSS Conditional 4 §2.3). Pseudo-elements and unknown pseudo-classes are not valid.
    /// </summary>
    /// <param name="text">The selector text.</param>
    /// <param name="options">Namespaces and limits.</param>
    public static bool IsValidComplexSelector(string text, SelectorParseOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return SelectorParser.TryParseText(text, options, SelectorParser.Mode.Single, out _);
    }

    /// <summary><see cref="IsValidComplexSelector(string, SelectorParseOptions?)"/> for component values.</summary>
    /// <param name="values">The component values (the function's arguments).</param>
    /// <param name="options">Namespaces and limits.</param>
    public static bool IsValidComplexSelector(ComponentValueList values, SelectorParseOptions? options = null) =>
        SelectorParser.TryParseValues(values, options, SelectorParser.Mode.Single, out _);

    /// <summary>The CSSOM serialization of the list (Selectors 4 / CSSOM "serialize a group of selectors").</summary>
    public override string ToString() => SelectorSerializer.Serialize(this);

    /// <summary>
    /// <see cref="ToString"/> as a browser reports <c>selectorText</c> in an HTML document: type selectors and attribute names are written in ASCII
    /// lower case (<c>A.B&gt;C</c> gives <c>a.B &gt; c</c>), while class names, ids and attribute values keep their case. Pseudo-class and
    /// pseudo-element names are always written in lower case.
    /// </summary>
    public string ToHtmlString() => SelectorSerializer.Serialize(this, htmlDocument: true);
}

/// <summary>The shadow-scoping facts of one complex selector; see <see cref="SelectorList.GetScope(int)"/>.</summary>
public readonly struct SelectorScope
{
    internal SelectorScope(bool hasHostForm, bool isFeaturelessHost, bool hasSlotted, string[] partNames)
    {
        HasHostForm = hasHostForm;
        IsFeaturelessHost = isFeaturelessHost;
        HasSlotted = hasSlotted;
        _partNames = partNames;
    }

    private readonly string[]? _partNames;

    /// <summary>True when a compound of the selector has <c>:host</c>, <c>:host()</c> or <c>:host-context()</c> among its simple selectors.</summary>
    public bool HasHostForm { get; }

    /// <summary>
    /// True when a compound of the selector holds host forms and nothing else. The shadow host is featureless, so a compound that
    /// adds a type, class, id, attribute or other pseudo-class to <c>:host</c> can never match it.
    /// </summary>
    public bool IsFeaturelessHost { get; }

    /// <summary>True when the selector has a <c>::slotted()</c> pseudo-element.</summary>
    public bool HasSlotted { get; }

    /// <summary>The names of the selector's <c>::part()</c>, in written order, or empty when it has none.</summary>
    public System.Collections.Generic.IReadOnlyList<string> PartNames => _partNames ?? [];
}
