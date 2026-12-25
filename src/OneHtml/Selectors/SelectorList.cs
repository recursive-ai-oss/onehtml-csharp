using System;
using System.Collections.Generic;
using System.Numerics;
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
    ScrollbarState,
    ScrollbarEnabled,

    /// <summary><c>:fullscreen</c> and <c>:-webkit-full-screen</c>: a fullscreen element, or a shadow host above one.</summary>
    Fullscreen,

    /// <summary><c>:fullscreen</c> in the user-agent sheet: the element whose flag is set.</summary>
    FullscreenElement,
}

/// <summary>One simple selector. A single class with a kind keeps the matcher a flat switch.</summary>
internal sealed class Simple
{
    public SimpleKind Kind;
    public PseudoKind Pseudo;

    /// <summary>The state a <see cref="PseudoKind.ScrollbarState"/> pseudo-class asks for.</summary>
    public Css.ScrollbarState ScrollbarFlag;
    public NthKind Nth;
    public LogicalKind Logical;
    public AttrOp Op;

    /// <summary>0 none, 1 = i, 2 = s.</summary>
    public byte Flag;

    public NsKind Ns;

    // What few simple selectors have is kept apart: a page's sheets hold tens of thousands of class and type selectors.
    private Rare? _rare;

    private sealed class Rare
    {
        public string? NsUri, NsPrefix, ArgText;
        public int A, B;
        public string[]? Strings;
        public int[]? Pairs;
    }

    public string? NsUri
    {
        get => _rare?.NsUri;
        set { if (value is not null || _rare is not null) { (_rare ??= new()).NsUri = value; } }
    }

    public string? NsPrefix
    {
        get => _rare?.NsPrefix;
        set { if (value is not null || _rare is not null) { (_rare ??= new()).NsPrefix = value; } }
    }

    /// <summary>Type name, id, class name, attribute name, or the canonical lower-case pseudo name.</summary>
    public string Name = string.Empty;

    /// <summary>ASCII lower-case of <see cref="Name"/>, for types, ids, classes and attributes.</summary>
    public string LowerName = string.Empty;

    public string Value = string.Empty;
    public int A
    {
        get => _rare?.A ?? 0;
        set { if (value != 0 || _rare is not null) { (_rare ??= new()).A = value; } }
    }

    public int B
    {
        get => _rare?.B ?? 0;
        set { if (value != 0 || _rare is not null) { (_rare ??= new()).B = value; } }
    }

    /// <summary>Arguments of :is/:where/:not/:has, the "of S" of nth-child, :host(), ::slotted().</summary>
    public SelectorList? Sub;

    /// <summary>:lang() ranges; heading level pairs in <see cref="Pairs"/>.</summary>
    public string[]? Strings
    {
        get => _rare?.Strings;
        set { if (value is not null || _rare is not null) { (_rare ??= new()).Strings = value; } }
    }

    public int[]? Pairs
    {
        get => _rare?.Pairs;
        set { if (value is not null || _rare is not null) { (_rare ??= new()).Pairs = value; } }
    }

    /// <summary>True for a type selector written as <c>*</c>.</summary>
    public bool IsUniversal;

    /// <summary>For ::part(), the written arguments; for other functional pseudo-elements, the serialized argument.</summary>
    public string? ArgText
    {
        get => _rare?.ArgText;
        set { if (value is not null || _rare is not null) { (_rare ??= new()).ArgText = value; } }
    }

    public Specificity Specificity;
    public SelectorDependencies Deps;

    /// <summary>Which shadow-scoping selector this is (CSS Scoping 1 §3.2, §3.3; CSS Shadow Parts 1 §4), or <see cref="ScopeKind.None"/>.</summary>
    public ScopeKind Scope;

    /// <summary>True for a host form, and for an :is(), :where() or :not() with a host form somewhere in its arguments: the simple selectors a featureless shadow host can match.</summary>
    public bool MentionsHost;

    /// <summary>For a logical pseudo-class, whether its arguments are cheap enough not to remember: 0 not yet worked out, 1 yes, 2 no. Set by the matcher.</summary>
    public byte CheapArguments;

    // For an id, class or attribute selector: the bit its name has among an element's own names, plus one; 0 until first asked.
    private byte _ownBit;

    public ulong OwnBit => 1UL << ((_ownBit != 0 ? _ownBit : NameBit()) - 1);

    private byte NameBit() => _ownBit = (byte)(BitOperations.TrailingZeroCount(AncestorFilter.BitOf(Name, Kind)) + 1);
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

    private uint[]? _ancestors;

    /// <summary>See <see cref="AncestorFilter.RequiredOf"/>; found on first use of the parsed selector and kept.</summary>
    public uint[] AncestorNames => _ancestors ??= AncestorFilter.RequiredOf(this);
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

    private SubjectIndex? _subjects;

    /// <summary>The items by subject, built on first use; only for a list longer than <see cref="SubjectIndex.Above"/>.</summary>
    internal SubjectIndex Subjects => _subjects ?? System.Threading.Interlocked.CompareExchange(ref _subjects, new SubjectIndex(Items), null) ?? _subjects!;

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
    public override string ToString() => _text ??= SelectorSerializer.Serialize(this);

    // The canonical text, written the first time it is asked for: a style sheet asks for few of its selectors' texts.
    private string? _text;

    internal bool HasText => _text is not null;

    private int _shapeHash;

    // A hash of what the list says, read from its parsed form: lists written alike give the same, so two that differ are told apart
    // without writing either out.
    internal int ShapeHash
    {
        get
        {
            if (_shapeHash == 0)
            {
                var hash = new HashCode();
                AddShape(ref hash, this);
                _shapeHash = hash.ToHashCode() | 1;
            }

            return _shapeHash;
        }
    }

    // A universal selector is left out, since the written form may leave it out too. The parser bounds the nesting.
    private static void AddShape(ref HashCode hash, SelectorList list)
    {
        hash.Add(list.Items.Length);
        foreach (ComplexSelector s in list.Items)
        {
            hash.Add(s.Leading);
            foreach (Combinator c in s.Combs)
            {
                hash.Add(c);
            }

            foreach (Compound k in s.Compounds)
            {
                hash.Add(0);
                foreach (Simple part in k.Parts)
                {
                    if (part.IsUniversal)
                    {
                        continue;
                    }

                    hash.Add(part.Kind);
                    hash.Add(part.LowerName.Length > 0 ? part.LowerName : part.Name, StringComparer.Ordinal);
                    hash.Add(part.Value, StringComparer.Ordinal);
                    hash.Add(part.A);
                    hash.Add(part.B);
                    hash.Add(part.ArgText, StringComparer.Ordinal);
                    foreach (string range in part.Strings ?? [])
                    {
                        hash.Add(range, StringComparer.Ordinal);
                    }

                    foreach (int level in part.Pairs ?? [])
                    {
                        hash.Add(level);
                    }

                    if (part.Sub is { } sub)
                    {
                        AddShape(ref hash, sub);
                    }
                }
            }
        }
    }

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
