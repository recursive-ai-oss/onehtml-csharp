using System;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>A complex selector of a rule, as stored in the rule index.</summary>
internal readonly record struct RuleSel(StyleRule Rule, int Sel, Specificity Spec);

/// <summary>
/// A compound of a selector that reads keyboard focus, and whether what follows it in the selector reaches below or beside the element it matches.
/// <paramref name="MaxDepth"/> bounds how many levels below the element (or below its later siblings) the rest of the selector can reach:
/// the number of child combinators when no descendant combinator follows, otherwise unbounded.
/// </summary>
internal readonly record struct FocusAnchor(ComplexSelector Selector, Compound Compound, bool ReachesBelow, bool ReachesBeside, bool Within, bool ViaHas = false, bool HasSideways = false, int MaxDepth = int.MaxValue, int ScopeRoot = -1);

/// <summary>Rules bucketed by the id, class or type of their rightmost compound (the usual right-to-left cascade index).</summary>
internal sealed class RuleIndex
{
    private readonly Dictionary<string, List<RuleSel>> _byId;
    private readonly Dictionary<string, List<RuleSel>> _byClass;
    private readonly Dictionary<string, List<RuleSel>> _byTag;
    private readonly Dictionary<string, List<RuleSel>> _byAttribute;
    private readonly List<RuleSel> _generic = [];
    private readonly List<RuleSel> _documentElement = [];
    private readonly bool _quirks;

    // Rules shared by every document (the user-agent sheet's), consulted first so candidates stay in rule order.
    private readonly RuleIndex? _base;

    // "like" is the index this one replaces, if any: its sizes are the ones to start with.
    public RuleIndex(bool quirks, RuleIndex? shared = null, RuleIndex? like = null)
    {
        _quirks = quirks;
        _base = shared;
        _byId = new(like?._byId.Count ?? 0, StringComparer.Ordinal);
        _byClass = new(like?._byClass.Count ?? 0, StringComparer.Ordinal);
        _byTag = new(like?._byTag.Count ?? 0, StringComparer.Ordinal);
        _byAttribute = new(like?._byAttribute.Count ?? 0, StringComparer.Ordinal);
    }

    public int Count => OwnCount + (_base?.Count ?? 0);

    private int OwnCount { get; set; }

    /// <summary>True when this index holds selectors of its own, apart from the shared user-agent ones it builds on.</summary>
    public bool HasOwnSelectors => OwnCount > 0;

    public void Add(RuleSel rs, SelectorKey key)
    {
        OwnCount++;
        switch (key.Kind)
        {
            case SelectorKeyKind.Id:
                Bucket(_byId, _quirks ? Lower(key.Name) : key.Name).Add(rs);
                break;
            case SelectorKeyKind.Class:
                Bucket(_byClass, _quirks ? Lower(key.Name) : key.Name).Add(rs);
                break;
            case SelectorKeyKind.Tag:
                Bucket(_byTag, key.Name).Add(rs);
                break;
            default:
                _generic.Add(rs);
                break;
        }
    }

    /// <summary>
    /// Adds a style rule's selector. It is filed under its id, class or type; or, when an attribute selector in the same compound is
    /// likely to rule more elements out than the type does, under that attribute; or under a key from <see cref="AddByOtherKey"/> when
    /// it has none of those. A selector that can never match (a pseudo-class that needs script, history or a top layer) is not filed.
    /// For a selector that ends in a pseudo-element, the simple selectors before it say which element it can be asked of.
    /// </summary>
    public void AddSelector(RuleSel rs, SelectorKey key)
    {
        ComplexSelector selector = rs.Rule.Selectors!.Items[rs.Sel];
        Compound subject = selector.Compounds[^1];
        ReadOnlySpan<Simple> parts = subject.Parts;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Kind == SimpleKind.PseudoElement)
            {
                // What follows reads the state of the box, not of the element.
                parts = parts[..i];
                break;
            }
        }

        // The pseudo-elements of a host are kept: their rules are asked about through this index too.
        if (!selector.HasPseudoElement || !subject.HasHostForm)
        {
            foreach (Simple p in parts)
            {
                if (p.Kind == SimpleKind.PseudoClass && p.Pseudo == PseudoKind.Never)
                {
                    OwnCount++;
                    return;
                }
            }
        }

        if (key.Kind == SelectorKeyKind.Tag)
        {
            // Most elements of a type have none of a given attribute: p[align=left] is a candidate only for the p elements that have an align.
            foreach (Simple p in parts)
            {
                if (p.Kind == SimpleKind.Attribute)
                {
                    OwnCount++;
                    Bucket(_byAttribute, p.LowerName).Add(rs);
                    return;
                }
            }
        }
        else if (key.Kind == SelectorKeyKind.None)
        {
            OwnCount++;
            if (AddByOtherKey(rs, parts))
            {
                return;
            }

            OwnCount--;
        }

        Add(rs, key);
    }

    private static string Lower(string s) => s.AsciiLower();

    // The most buckets one selector is put in, and how far :is() inside :is() is read. Beyond either it is filed as matching anything.
    private const int MaxKeys = 64;
    private const int MaxKeyDepth = 8;

    private enum FileUnder
    {
        Id,
        Class,
        Tag,
        Attribute,
        DocumentElement,
    }

    /// <summary>
    /// Files a selector that has no id, class or type key under something else its rightmost compound requires, so that elements
    /// without it never see the selector as a candidate. An element that can match has at least one of the keys, so the candidates are
    /// a superset of the matches and the cascade's result does not change. Returns false when the compound requires no such key.
    /// An element with two of the keys is offered the selector twice, as one with a repeated class name is.
    /// </summary>
    private bool AddByOtherKey(RuleSel rs, ReadOnlySpan<Simple> parts)
    {
        var keys = new List<(FileUnder Under, string Name)>();
        if (!KeysOf(parts, keys, 0))
        {
            return false;
        }

        foreach ((FileUnder under, string name) in keys)
        {
            List<RuleSel> bucket = under switch
            {
                FileUnder.Id => Bucket(_byId, _quirks ? Lower(name) : name),
                FileUnder.Class => Bucket(_byClass, _quirks ? Lower(name) : name),
                FileUnder.Tag => Bucket(_byTag, name),
                FileUnder.Attribute => Bucket(_byAttribute, name),
                _ => _documentElement,
            };
            bucket.Add(rs);
        }

        return true;
    }

    // Adds keys of which an element matching these simple selectors has at least one; false, adding nothing, when there are none.
    private static bool KeysOf(ReadOnlySpan<Simple> parts, List<(FileUnder Under, string Name)> into, int depth)
    {
        // An id, class or type here says most (the caller has already looked for one in the compound a selector is filed by).
        SelectorKey own = default;
        foreach (Simple p in parts)
        {
            if (p.Kind == SimpleKind.Id)
            {
                own = new SelectorKey(SelectorKeyKind.Id, p.Name);
                break;
            }

            if (p.Kind == SimpleKind.Class && own.Kind != SelectorKeyKind.Class)
            {
                own = new SelectorKey(SelectorKeyKind.Class, p.Name);
            }
            else if (p.Kind == SimpleKind.Type && !p.IsUniversal && own.Kind == SelectorKeyKind.None)
            {
                own = new SelectorKey(SelectorKeyKind.Tag, p.LowerName);
            }
        }

        if (own.Kind != SelectorKeyKind.None)
        {
            return AddKey(into, own.Kind == SelectorKeyKind.Id ? FileUnder.Id : own.Kind == SelectorKeyKind.Class ? FileUnder.Class : FileUnder.Tag, own.Name);
        }

        foreach (Simple p in parts)
        {
            switch (p.Kind)
            {
                case SimpleKind.Attribute:
                    // Selectors 4 section 6: an attribute selector matches only an element that has the attribute. HTML elements compare
                    // the name in lower case, others as written; the bucket is the lower-cased name and lookups fold the element's names.
                    return AddKey(into, FileUnder.Attribute, p.LowerName);
                case SimpleKind.PseudoClass when p.Pseudo is PseudoKind.Link or PseudoKind.AnyLink or PseudoKind.Visited:
                    // HTML section 4.16.3: :link and :any-link match a and area elements that have an href attribute.
                    return AddKey(into, FileUnder.Attribute, "href");
                case SimpleKind.PseudoClass when p.Pseudo == PseudoKind.Root:
                    return AddKey(into, FileUnder.DocumentElement, string.Empty);
                case SimpleKind.Heading:
                case SimpleKind.PseudoClass when p.Pseudo == PseudoKind.HeadingAny:
                    // Selectors 5 :heading matches h1 to h6.
                    int mark = into.Count;
                    for (int level = 1; level <= 6; level++)
                    {
                        if (!AddKey(into, FileUnder.Tag, "h" + level.ToString(CultureInfo.InvariantCulture)))
                        {
                            into.RemoveRange(mark, into.Count - mark);
                            return false;
                        }
                    }

                    return true;
                case SimpleKind.Logical when p.Logical is LogicalKind.Is or LogicalKind.Where && depth < MaxKeyDepth && p.Sub is { Count: > 0 } list:
                    // Selectors 4 section 4.2: the element matches one of the arguments, so it has what that argument's last compound requires.
                    if (KeysOfAny(list, into, depth + 1))
                    {
                        return true;
                    }

                    break;
            }
        }

        return false;
    }

    private static bool KeysOfAny(SelectorList list, List<(FileUnder Under, string Name)> into, int depth)
    {
        int mark = into.Count;
        foreach (ComplexSelector argument in list.Items)
        {
            // An argument the forgiving list dropped matches nothing and requires no key.
            if (argument.Invalid)
            {
                continue;
            }

            if (argument.Compounds.Length == 0 || !KeysOf(argument.Compounds[^1].Parts, into, depth))
            {
                into.RemoveRange(mark, into.Count - mark);
                return false;
            }
        }

        return into.Count > mark;
    }

    // Lists hold at most MaxKeys entries, so looking for the key among them is cheap.
    private static bool AddKey(List<(FileUnder Under, string Name)> into, FileUnder under, string name)
    {
        if (into.Contains((under, name)))
        {
            return true;
        }

        if (into.Count == MaxKeys)
        {
            return false;
        }

        into.Add((under, name));
        return true;
    }

    private static List<RuleSel> Bucket(Dictionary<string, List<RuleSel>> d, string k)
    {
        if (!d.TryGetValue(k, out List<RuleSel>? l))
        {
            // Most keys (the class names of a utility or component sheet) hold one selector.
            d[k] = l = new List<RuleSel>(1);
        }

        return l;
    }

    /// <summary>Adds the candidate selectors for an element: those whose key it could satisfy. The caller still matches each. Allocation-free.</summary>
    public void Collect(Node element, List<RuleSel> into)
    {
        var sink = new Copy(into);
        Visit(element, ref sink);
    }

    /// <summary>As <see cref="Collect(Node, List{RuleSel})"/>, but adds the buckets that hold the candidates, in the same order, and copies no selector.</summary>
    public void Collect(Node element, List<List<RuleSel>> into)
    {
        var sink = new Refer(into);
        Visit(element, ref sink);
    }

    private interface ISink
    {
        void Take(List<RuleSel> bucket);
    }

    private readonly struct Copy(List<RuleSel> into) : ISink
    {
        public void Take(List<RuleSel> bucket) => into.AddRange(bucket);
    }

    private readonly struct Refer(List<List<RuleSel>> into) : ISink
    {
        public void Take(List<RuleSel> bucket)
        {
            if (bucket.Count > 0)
            {
                into.Add(bucket);
            }
        }
    }

    private void Visit<TSink>(Node element, ref TSink into)
        where TSink : struct, ISink
    {
        _base?.Visit(element, ref into);
        if (_byId.Count > 0 && element.TryGetAttributeValue("id", out ReadOnlySpan<char> id) && id.Length > 0 && TryBucket(_byId, id, out List<RuleSel>? l))
        {
            into.Take(l);
        }

        if (_byClass.Count > 0 && element.TryGetAttributeValue("class", out ReadOnlySpan<char> cls))
        {
            // A class written twice must not offer its rules twice: each time costs as much as the first. A short value is
            // looked back through, a long one remembers the buckets it has given.
            HashSet<List<RuleSel>>? given = cls.Length > MaxClassLookBack ? [] : null;
            int i = 0;
            while (i < cls.Length)
            {
                while (i < cls.Length && IsSpace(cls[i]))
                {
                    i++;
                }

                int s = i;
                while (i < cls.Length && !IsSpace(cls[i]))
                {
                    i++;
                }

                if (i > s && TryBucket(_byClass, cls.Slice(s, i - s), out List<RuleSel>? l2)
                    && (given?.Add(l2) ?? !Repeats(cls[..s], cls.Slice(s, i - s))))
                {
                    into.Take(l2);
                }
            }
        }

        if (_byTag.Count > 0 && TryBucket(_byTag, element.LocalName, out List<RuleSel>? l3, true))
        {
            into.Take(l3);
        }

        if (_byAttribute.Count > 0)
        {
            CollectByAttribute(element, ref into);
        }

        if (_documentElement.Count > 0 && IsDocumentElement(element))
        {
            into.Take(_documentElement);
        }

        into.Take(_generic);
    }

    private const int MaxClassLookBack = 256;

    // Whether the class is among those before it, compared as the buckets are: ASCII case aside in quirks mode.
    private bool Repeats(ReadOnlySpan<char> before, ReadOnlySpan<char> name)
    {
        int i = 0;
        while (i < before.Length)
        {
            while (i < before.Length && IsSpace(before[i]))
            {
                i++;
            }

            int s = i;
            while (i < before.Length && !IsSpace(before[i]))
            {
                i++;
            }

            ReadOnlySpan<char> other = before[s..i];
            if (other.SequenceEqual(name) || (_quirks && System.Text.Ascii.EqualsIgnoreCase(other, name)))
            {
                return true;
            }
        }

        return false;
    }

    // As :root matches (Selectors 4 section 14.1).
    private static bool IsDocumentElement(Node element)
    {
        Arena a = element.Document!.Arena;
        int parent = a.Parent[element.Index];
        return parent >= 0 && a.Kind[parent] == (byte)NodeKind.Document;
    }

    private void CollectByAttribute<TSink>(Node element, ref TSink into)
        where TSink : struct, ISink
    {
        Document doc = element.Document!;
        Arena a = doc.Arena;
        int start = a.AttrStart[element.Index];
        int end = start + a.AttrCount[element.Index];
        for (int i = start; i < end; i++)
        {
            if (TryBucket(_byAttribute, doc.Names.NameOf(a.AName[i]), out List<RuleSel>? l, true))
            {
                into.Take(l);
            }
        }
    }

    // The bucket for a name; quirks mode (and tag names always) compare ASCII case-insensitively, by folding into a stack buffer.
    private bool TryBucket(Dictionary<string, List<RuleSel>> map, ReadOnlySpan<char> key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out List<RuleSel>? list, bool fold = false)
    {
        var lookup = map.GetAlternateLookup<ReadOnlySpan<char>>();
        if (!(_quirks || fold) || !HasUpper(key))
        {
            return lookup.TryGetValue(key, out list);
        }

        if (key.Length <= 128)
        {
            Span<char> buf = stackalloc char[key.Length];
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                buf[i] = c is >= 'A' and <= 'Z' ? (char)(c + 0x20) : c;
            }

            return lookup.TryGetValue(buf, out list);
        }

        return map.TryGetValue(key.ToString().AsciiLower(), out list);
    }

    private static bool HasUpper(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
        {
            if (c is >= 'A' and <= 'Z')
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';
}

/// <summary>
/// The style rules of a document under one <see cref="StyleContext"/> media state: the user-agent, user and author sheets
/// (with imports, media, supports, layers and nesting resolved) flattened in cascade order and indexed for matching.
/// </summary>
internal sealed class RuleDatabase
{
    /// <summary>
    /// The user-agent rules, flattened and indexed once and shared by every document in the same compatibility mode; they come first in
    /// <see cref="Rules"/> and the indexes below fall back to the shared ones. Null when the document does not use the shared set.
    /// </summary>
    public RuleDatabase? Shared;

    /// <summary>On a shared database: what <see cref="StyleEngine.Summarize"/> found in its rules.</summary>
    public StyleEngine.RuleSummary? Summary;

    /// <summary>On a shared database: how many rules, sheets and keyframe rules came before any author source.</summary>
    public int OrderCount;

    public readonly List<StyleRule> Rules = [];

    /// <summary>
    /// A number for each shadow tree, by its root's arena index, that a restyle carries to the same tree in the next document, where the
    /// root usually has another index. Styles and layer names refer to a tree by this number, so they survive the renumbering.
    /// </summary>
    public readonly Dictionary<int, int> TreeIds = [];

    /// <summary>The root index of each tree number (the reverse of <see cref="TreeIds"/>).</summary>
    public readonly Dictionary<int, int> TreeRoots = [];

    public int NextTreeId = 1;

    /// <summary>The parsed text of each <c>style</c> element, so equal texts are parsed once, also by the gather after this one.</summary>
    public readonly Dictionary<string, Stylesheet> ParsedSheets = new(StringComparer.Ordinal);

    /// <summary>The parsed sheets this gather got as resources (linked, imported and host-supplied ones), kept for the gather after it.</summary>
    public readonly Dictionary<SheetResourceKey, (SheetResourceKey Key, Stylesheet Sheet)> ParsedResources = [];

    /// <summary>
    /// The selectors of this gather's style rules that no entry of <see cref="Rules"/> records: those of dropped rules and of rules without
    /// declarations of their own. The gather after this one takes the others from <see cref="Rules"/>.
    /// </summary>
    public readonly Dictionary<CssNode, ParsedPrelude> UnlistedPreludes = [];

    /// <summary>The parse limits the sheets were parsed under; a gather with other limits reuses none of them.</summary>
    public (int Input, int Tokens, int Depth) ParseLimits;

    /// <summary>The layer names of each tree (0 is the document and the sheets outside every tree), for telling whether a tree's layer order changed.</summary>
    public readonly Dictionary<int, string> LayerSignatures = [];

    /// <summary>The rank of each shadow tree in shadow-including tree order (see <see cref="StyleRule.ContextRank"/>), by the root's arena index. The document is 0 and is not listed.</summary>
    public readonly Dictionary<int, int> ContextRanks = [];

    /// <summary>
    /// Selectors of shadow-tree style sheets that need more than the rightmost-key index, by the arena index of the root the sheet belongs to (-1 for the document,
    /// for <c>::part()</c>): those whose subject mentions <c>:host</c>, those ending in <c>::slotted()</c>, and those ending in <c>::part()</c>.
    /// </summary>
    public readonly Dictionary<int, List<RuleSel>> HostRules = [];

    public readonly Dictionary<int, List<RuleSel>> SlottedRules = [];
    public readonly Dictionary<int, List<RuleSel>> PartRules = [];

    /// <summary>As <see cref="SlottedRules"/> and <see cref="PartRules"/> for a selector that goes on to a pseudo-element, by root and the pseudo-element's canonical name.</summary>
    public readonly Dictionary<(int Root, string Pseudo), List<RuleSel>> ScopedPseudoRules = [];

    public bool HasScopedRules;

    /// <summary>True when an <c>@container</c> rule holds style rules, so every element's rules are checked against its query containers.</summary>
    public bool HasContainerRules;

    /// <summary>True when an <c>@container</c> condition reads custom properties of the container: a <c>style()</c> query, or a size compared with a function.</summary>
    public bool HasContainerCustomReaders;

    private int _containerConditions;

    /// <summary>The next id for a container condition (they key per-element memos).</summary>
    public int NextConditionId() => _containerConditions++;

    /// <summary>True when a scoped rule reads interaction state, so a state change can restyle across trees.</summary>
    public bool HasDynamicScoped;

    public readonly List<StyleSheetInfo> Sheets = [];
    public readonly List<StyleDiagnostic> Diagnostics = [];
    public readonly LayerTree Layers = new();

    /// <summary>Every <c>@keyframes</c> rule that applies, in document order.</summary>
    public readonly List<KeyframeEntry> KeyframeEntries = [];

    /// <summary>Each media query list the gather asked, once, with its answer.</summary>
    public readonly Dictionary<MediaQueryList, bool> MediaAnswers = [];

    /// <summary>What chose the user-agent rules.</summary>
    public (bool Scripting, bool ForcedColors) UserAgentMedia;

    private MediaDependencies? _mediaDependencies;

    /// <summary>What the styles read of the media features besides the queries. Found on the first change of media.</summary>
    public MediaDependencies MediaDependencies => _mediaDependencies ??= MediaDependencies.Of(this);

    /// <summary>True when a gather under these features would take the same rules: every query it asked answers as it did.</summary>
    public bool AnswersAlike(MediaFeatures media)
    {
        if (UserAgentMedia != (media.Scripting != "none", media.ForcedColors))
        {
            return false;
        }

        foreach ((MediaQueryList query, bool answer) in MediaAnswers)
        {
            if (query.Matches(media) != answer)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The registrations of valid <c>@property</c> rules by name; of several rules for one name, the last.</summary>
    public readonly Dictionary<string, RegisteredProperty> PropertyRules = new(StringComparer.Ordinal);

    /// <summary>The winning rule for each name (see <see cref="KeyframesRule"/>).</summary>
    public readonly Dictionary<string, KeyframesRule> KeyframeWinners = new(StringComparer.Ordinal);

    /// <summary>Resolved keyframes by computed style, so reading them again for an element costs nothing.</summary>
    public readonly System.Runtime.CompilerServices.ConditionalWeakTable<ComputedStyle, ResolvedKeyframes?[]> KeyframeCache = new();

    private System.Runtime.CompilerServices.ConditionalWeakTable<ComputedStyle, ResolvedKeyframes?[]>.CreateValueCallback? _keyframeCreate;

    private KeyframesRule[]? _sortedKeyframes;

    public IReadOnlyList<KeyframesRule> SortedKeyframes()
    {
        KeyframesRule[]? s = Volatile.Read(ref _sortedKeyframes);
        if (s is null)
        {
            s = [.. KeyframeWinners.Values.OrderBy(r => r.Name, StringComparer.Ordinal)];
            _sortedKeyframes = s;
        }

        return s;
    }

    public ResolvedKeyframes?[] KeyframesOf(ComputedStyle style) =>
        KeyframeCache.TryGetValue(style, out ResolvedKeyframes?[]? cached) ? cached : KeyframeCache.GetValue(style, _keyframeCreate ??= s => KeyframeResolver.ForStyle(this, s));

    // The winner is the unprefixed rule over a prefixed one (as in Chrome), then the later origin, the later layer of the origin, the later rule.
    public void BuildKeyframeWinners()
    {
        var best = new Dictionary<string, KeyframeEntry>(StringComparer.Ordinal);
        var scoped = new Dictionary<(int, string), KeyframeEntry>();
        foreach (KeyframeEntry e in KeyframeEntries)
        {
            if (e.ScopeRoot >= 0)
            {
                if (!scoped.TryGetValue((e.ScopeRoot, e.Name), out KeyframeEntry? sc) || Beats(e, sc))
                {
                    scoped[(e.ScopeRoot, e.Name)] = e;
                }

                continue;
            }

            if (!best.TryGetValue(e.Name, out KeyframeEntry? cur) || Beats(e, cur))
            {
                best[e.Name] = e;
            }
        }

        foreach (KeyValuePair<string, KeyframeEntry> kv in best)
        {
            KeyframeWinners[kv.Key] = new KeyframesRule(this, kv.Value);
        }

        foreach (KeyValuePair<(int, string), KeyframeEntry> kv in scoped)
        {
            ScopedKeyframeWinners[kv.Key] = new KeyframesRule(this, kv.Value);
        }

        HasScopedKeyframes = scoped.Count > 0;
    }

    /// <summary>Every <c>@counter-style</c> rule that defines a counter style, in document order.</summary>
    public readonly List<CounterStyleEntry> CounterStyleEntries = [];

    private readonly Dictionary<string, CounterStyleRule> _counterWinners = new(StringComparer.Ordinal);

    private readonly Dictionary<(int Root, string Name), CounterStyleRule> _scopedCounterWinners = [];

    private readonly Dictionary<int, IReadOnlyList<CounterStyleRule>> _counterLists = [];

    // Of several rules with one name in one tree, the later origin wins, then the later layer, then the later rule (CSS Counter Styles 3 section 3).
    public void BuildCounterStyleWinners()
    {
        var best = new Dictionary<(int, string), CounterStyleEntry>();
        foreach (CounterStyleEntry e in CounterStyleEntries)
        {
            if (!best.TryGetValue((e.ScopeRoot, e.Name), out CounterStyleEntry? cur) || CounterBeats(e, cur))
            {
                best[(e.ScopeRoot, e.Name)] = e;
            }
        }

        foreach (KeyValuePair<(int, string), CounterStyleEntry> kv in best)
        {
            var rule = new CounterStyleRule(this, kv.Value);
            if (kv.Key.Item1 < 0)
            {
                _counterWinners[kv.Key.Item2] = rule;
            }
            else
            {
                _scopedCounterWinners[kv.Key] = rule;
            }
        }
    }

    private bool CounterBeats(CounterStyleEntry a, CounterStyleEntry b)
    {
        if (a.Origin != b.Origin)
        {
            return a.Origin > b.Origin;
        }

        int ra = Layers.RankOf(a.Layer), rb = Layers.RankOf(b.Layer);
        return ra != rb ? ra > rb : a.Order > b.Order;
    }

    /// <summary>The rule a counter-style name from the tree of <paramref name="scope"/> refers to: that tree's, else its host's tree's, out to the document (a tree-scoped name).</summary>
    public CounterStyleRule? FindCounterStyle(int scope, string name)
    {
        for (int s = scope, guard = 0; s >= 0 && guard < 4096; s = OuterScope(s), guard++)
        {
            if (_scopedCounterWinners.TryGetValue((s, name), out CounterStyleRule? r))
            {
                return r;
            }
        }

        return _counterWinners.TryGetValue(name, out CounterStyleRule? d) ? d : null;
    }

    private int TreeDepth(int root)
    {
        int depth = 0;
        for (int s = root, guard = 0; s >= 0 && guard < 4096; s = OuterScope(s), guard++)
        {
            depth++;
        }

        return depth;
    }

    /// <summary>The effective rules of a tree: its own, then those of the trees around it that it does not shadow, in cascade order (origin, layer, source order).</summary>
    public IReadOnlyList<CounterStyleRule> CounterStylesIn(int scope)
    {
        lock (_counterLists)
        {
            if (_counterLists.TryGetValue(scope, out IReadOnlyList<CounterStyleRule>? cached))
            {
                return cached;
            }

            var byName = new Dictionary<string, CounterStyleRule>(_counterWinners, StringComparer.Ordinal);
            var chain = new List<int>();
            for (int s = scope, guard = 0; s >= 0 && guard < 4096; s = OuterScope(s), guard++)
            {
                chain.Add(s);
            }

            for (int k = chain.Count - 1; k >= 0; k--)
            {
                foreach (KeyValuePair<(int Root, string Name), CounterStyleRule> kv in _scopedCounterWinners)
                {
                    if (kv.Key.Root == chain[k])
                    {
                        byName[kv.Key.Name] = kv.Value;
                    }
                }
            }

            // Cascade order: origin, then the outer trees before the inner ones (an inner tree's rule beats an outer one's), then layer, then source order.
            var list = new List<CounterStyleRule>(byName.Values);
            list.Sort((x, y) =>
            {
                CounterStyleEntry ex = x.Entry, ey = y.Entry;
                int c = ex.Origin.CompareTo(ey.Origin);
                c = c != 0 ? c : TreeDepth(ex.ScopeRoot).CompareTo(TreeDepth(ey.ScopeRoot));
                c = c != 0 ? c : Layers.RankOf(ex.Layer).CompareTo(Layers.RankOf(ey.Layer));
                return c != 0 ? c : ex.Order.CompareTo(ey.Order);
            });
            return _counterLists[scope] = list;
        }
    }

    /// <summary>The <c>@keyframes</c> rules of shadow trees, by the root's arena index and the name. A root's names are visible in its own tree and, for rules from it, nowhere else.</summary>
    public readonly Dictionary<(int Root, string Name), KeyframesRule> ScopedKeyframeWinners = [];

    public bool HasScopedKeyframes;

    /// <summary>
    /// The rule an <c>animation-name</c> from the tree of <paramref name="scope"/> names (CSS Scoping 1 §3.5 tree-scoped names): the rule of that
    /// tree, else of the tree that holds its host, and so on out to the document, which also holds the user-agent and user sheets' rules.
    /// </summary>
    public bool FindKeyframes(int scope, string name, out KeyframesRule? rule)
    {
        for (int s = TreeRoots.TryGetValue(scope, out int root) ? root : -1, guard = 0; s >= 0 && guard < 4096; s = OuterScope(s), guard++)
        {
            if (ScopedKeyframeWinners.TryGetValue((s, name), out rule))
            {
                return true;
            }
        }

        return KeyframeWinners.TryGetValue(name, out rule);
    }

    /// <summary>For a root, the root of the tree that holds its host, or -1 for the document.</summary>
    public readonly Dictionary<int, int> OuterScopes = [];

    private int OuterScope(int root) => OuterScopes.TryGetValue(root, out int o) ? o : -1;

    private bool Beats(KeyframeEntry a, KeyframeEntry b)
    {
        if (a.Prefixed != b.Prefixed)
        {
            return !a.Prefixed;
        }

        if (a.Origin != b.Origin)
        {
            return a.Origin > b.Origin;
        }

        int ra = Layers.RankOf(a.Layer), rb = Layers.RankOf(b.Layer);
        return ra != rb ? ra > rb : a.Order > b.Order;
    }

    public RuleIndex Index = null!;
    public RuleIndex DynamicIndex = null!;

    /// <summary>
    /// The compounds of dynamic selectors that read an interaction state (<c>:hover</c>, <c>:active</c>, <c>:focus</c>, <c>:focus-visible</c>, <c>:focus-within</c>, <c>:target</c>), with how far
    /// a change at one of them reaches along the selector's combinators. A compound that reads focus inside <c>:has()</c> is marked: it can change
    /// only at the focused element's ancestors, and at the earlier siblings of those when the <c>:has()</c> argument uses a sibling combinator.
    /// </summary>
    public List<FocusAnchor>? FocusAnchors;

    /// <summary>
    /// The focus anchors bucketed by the id, class or type their compound requires, so that testing an element touches only the anchors it
    /// could satisfy. Each entry's <c>Sel</c> is the position in <see cref="FocusAnchors"/>; the rule is unused.
    /// </summary>
    public RuleIndex? FocusAnchorIndex;

    /// <summary>True when some focus anchor reads focus inside a <c>:has()</c> that uses a sibling combinator.</summary>
    public bool HasSidewaysFocus;

    /// <summary>True when a dynamic selector reads an interaction state inside a logical argument that has a combinator, which the anchors cannot reach; a state change then tests every element.</summary>
    public bool StateNestedReach;

    /// <summary>Just the selectors behind <see cref="StateNestedReach"/>, so a state change tests every element against those alone, not against every dynamic rule.</summary>
    public RuleIndex NestedReachIndex = null!;

    /// <summary>True when a rule styling <c>::before</c>, <c>::after</c> or <c>::marker</c> reads an interaction state (<c>:hover</c>, <c>:focus</c>, …).</summary>
    public bool PseudoElementDynamic;

    /// <summary>True when a rule styling any pseudo-element, the user-agent sheet's included, reads state; a cached pseudo-element style is valid only for the state version it was made under.</summary>
    public bool PseudoAnyDynamic;

    /// <summary>Rules whose selector ends in <c>::before</c>, <c>::after</c> or <c>::marker</c>, by pseudo-element name; the index keys come from the originating element's compound.</summary>
    public readonly Dictionary<string, RuleIndex> PseudoIndex = new(StringComparer.Ordinal);
    public bool Quirks;

    private InvalidationMap? _invalidation;

    /// <summary>What a change of a class, id, attribute or state can make match differently. Built on the first restyle that asks.</summary>
    public InvalidationMap Invalidation
    {
        get
        {
            lock (this)
            {
                return _invalidation ??= new InvalidationMap(this);
            }
        }
    }

    private Invalidation? _hasSlotted;

    /// <summary>
    /// The element selectors that name <c>:has-slotted</c>, which a change of slot assignment can make match differently anywhere. Found on
    /// the first restyle that asks, so later ones do not read every rule's selector again.
    /// </summary>
    public Invalidation HasSlotted
    {
        get
        {
            lock (this)
            {
                if (_hasSlotted is null)
                {
                    var found = new Invalidation(Reach.Everything, Quirks);
                    foreach (StyleRule r in Rules)
                    {
                        if (r.Selectors is null || !r.SelectorText.Contains("has-slotted", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        for (int i = 0; i < r.Selectors.Count; i++)
                        {
                            if (!r.Selectors.HasPseudoElement(i))
                            {
                                found.Selectors.Add(new RuleSel(r, i, r.Selectors.GetSpecificity(i)));
                            }
                        }
                    }

                    _hasSlotted = found;
                }

                return _hasSlotted;
            }
        }
    }
}

/// <summary>Gathers and flattens the style sources of a document (CSS Cascade 5 §2, §6; CSS Nesting 1; HTML 4.2.6 and 4.6.7).</summary>
internal sealed class RuleGatherer
{
    private const int MaxDiagnostics = 256;

    private readonly Document _doc;
    private readonly StyleContext _ctx;
    private readonly StyleSourceOptions _opts;
    private readonly CancellationToken _ct;
    private readonly RuleDatabase _db = new();
    private readonly CssParseOptions _parse;
    private readonly Dictionary<string, Stylesheet> _fetched = new(StringComparer.Ordinal);
    private readonly Stack<List<CssNode>> _spareRuns = new();
    private readonly SupportsOptions _supports;
    private string? _baseUrl;
    private int _sheetCount;
    private long _importedLength;
    private bool _importsExhausted;

    // A rule costs a hundred times the memory of its text, so what imports apply is held to a quarter of what one sheet may hold.
    private int ImportedLengthLimit => _parse.MaxInputLength / 4;
    private int _order;
    private int _ruleCount;
    private bool _limitReported;
    private bool _nestedLimitReported;
    private const int CssPerNested = 4;
    private long _nestedLength;
    private long _cssLength;

    // The tree whose sheets are being gathered: the shadow root's arena index (-1 for the document), its rank in shadow-including tree order,
    // and the layer node that holds its layers, so each tree has its own layer names (CSS Cascade 5 §6.1: layers are per tree context).
    private int _scopeRoot = -1;
    private int _scopeRank;
    private int _scopeLayer = -1;
    private bool _constructed;
    private readonly Dictionary<int, int> _scopeLayers = [];

    public RuleGatherer(Document doc, StyleContext ctx, StyleSourceOptions opts, CancellationToken ct)
    {
        _doc = doc;
        _ctx = ctx;
        _opts = opts;
        _ct = ct;
        _parse = opts.ParseOptions ?? CssParseOptions.Default;
        _supports = new SupportsOptions { SelectorSupported = SelectorSupported };
    }

    // selector() in @supports (CSS Conditional 4 §2.3; CSS Nesting 1 §3): "&" is valid; a leading combinator is not.
    private bool SelectorSupported(string text)
    {
        var sb = new StringBuilder();
        AppendReplacingAmpersand(sb, text, ":scope", MaxNestedText);
        string t = sb.ToString();
        return SelectorList.IsValidComplexSelector(t);
    }

    private sealed class SheetCtx
    {
        public StyleOrigin Origin;
        public Stylesheet Sheet = null!;
        public Node Owner;
        public string? Url;
        public int Depth;
        public SheetCtx? Parent;
        public SelectorParseOptions? Selectors;

        /// <summary>A constructed sheet: it cannot import other sheets.</summary>
        public bool Constructed;
    }

    private enum FrameKind : byte
    {
        Sheet,
        Group,
        Body,
    }

    private sealed class Frame
    {
        public FrameKind Kind;
        public CssNodeList.Enumerator Children;
        public SheetCtx Sheet = null!;
        public int Layer;

        /// <summary>The enclosing style rule's selector (canonical text) while inside a style rule, else null.</summary>
        public string? ParentText;
        public SelectorList? ParentList;
        public CssNode ParentRule;
        public List<CssNode>? Run;
        public bool SawNonImport;

        /// <summary>A style rule's body before its first declarations: that run is the rule itself and names no selector anew.</summary>
        public bool OwnRun;

        /// <summary>The condition of the innermost enclosing <c>@container</c> rule.</summary>
        public ContainerCondition? Container;

        // A gather opens a frame for every style rule, so a finished one is used again.
        public void Clear()
        {
            Kind = default;
            Children = default;
            Sheet = null!;
            Layer = 0;
            ParentText = null;
            ParentList = null;
            ParentRule = default;
            Run = null;
            SawNonImport = false;
            OwnRun = false;
            Container = null;
        }
    }

    private readonly Stack<Frame> _spareFrames = new();

    private Frame TakeFrame() => _spareFrames.TryPop(out Frame? spare) ? spare : new Frame();

    private readonly Dictionary<int, int> _carriedIds = [];
    private RuleDatabase? _before;
    private EarlierRules? _earlierRules;

    /// <summary>
    /// Makes this gather follow an earlier one of the same document: a shadow tree that is still there keeps its number, and a
    /// sheet with the same content as then is not parsed again, nor are its selectors. <paramref name="oldToNew"/> maps the earlier document's node indices; null when they are the same.
    /// </summary>
    public RuleGatherer Follow(RuleDatabase earlier, int[]? oldToNew)
    {
        if (earlier.ParseLimits == ParseLimits)
        {
            _before = earlier;
        }

        _db.NextTreeId = earlier.NextTreeId;
        foreach ((int root, int id) in earlier.TreeIds)
        {
            int now = oldToNew is null ? root : root < oldToNew.Length ? oldToNew[root] : -1;
            if (now >= 0)
            {
                _carriedIds[now] = id;
            }
        }

        return this;
    }

    private (int, int, int) ParseLimits => (_parse.MaxInputLength, _parse.MaxTokens, _parse.MaxNestingDepth);

    public RuleDatabase Build()
    {
        _db.Quirks = _doc.Mode == QuirksMode.Quirks;
        _db.ParseLimits = ParseLimits;
        _db.UserAgentMedia = (_ctx.Media.Scripting != "none", _ctx.Media.ForcedColors);
        _earlierRules = _before is not null && _before.Quirks == _db.Quirks ? new EarlierRules(_before) : null;
        _baseUrl = ResolveBase();
        _db.Rules.EnsureCapacity(_before?.Rules.Count ?? 0);
        var frames = new Stack<Frame>();

        if (_opts.IncludeUserAgentSheet)
        {
            // The user-agent sheets have two media-dependent rules. The shared rules are kept for each answer to (scripting); they were
            // gathered without forced colors (which changes links), so a context with forced colors on gathers its own.
            if (!_ctx.Media.ForcedColors && SharedUserAgentRules.For(_db.Quirks, _ctx.Media.Scripting != "none") is { } shared && shared.Rules.Count <= _opts.MaxRules && shared.Sheets.Count <= _opts.MaxSheets && shared.KeyframeEntries.Count <= _opts.MaxRules)
            {
                UseShared(shared);
            }
            else
            {
                RunUserAgent(frames);
            }
        }

        if (_opts.UserSheets is { } user)
        {
            foreach (Stylesheet s in user)
            {
                Run(frames, s, StyleOrigin.User, default, s.Location, null);
            }
        }

        if (!_doc.DocumentElement.IsNull)
        {
            GatherAuthor(frames);
        }

        _db.Layers.Rank();
        _db.BuildKeyframeWinners();
        _db.BuildCounterStyleWinners();
        BuildIndexes();
        return _db;
    }

    private void RunUserAgent(Stack<Frame> frames)
    {
        Run(frames, UserAgentSheets.Standard, StyleOrigin.UserAgent, default, null, null);
        if (_db.Quirks)
        {
            Run(frames, UserAgentSheets.Quirks, StyleOrigin.UserAgent, default, null, null);
        }
    }

    // The user-agent rules are the same for every document of a compatibility mode and answer to (scripting), so they are flattened and
    // indexed once for each and each document starts from that.
    private void UseShared(RuleDatabase shared)
    {
        _db.Shared = shared;
        _db.Rules.AddRange(shared.Rules);
        _db.Sheets.AddRange(shared.Sheets);
        _db.Diagnostics.AddRange(shared.Diagnostics);
        _db.KeyframeEntries.AddRange(shared.KeyframeEntries);
        _sheetCount = shared.Sheets.Count;
        _order = shared.OrderCount;
    }

    /// <summary>Flattens and indexes just the user-agent sheets (see <see cref="SharedUserAgentRules"/>).</summary>
    internal RuleDatabase BuildUserAgentOnly()
    {
        _db.Quirks = _doc.Mode == QuirksMode.Quirks;
        RunUserAgent(new Stack<Frame>());
        _db.Layers.Rank();
        _db.BuildKeyframeWinners();
        BuildIndexes();
        _db.OrderCount = _order;
        _db.Summary = StyleEngine.Summarize(_db.Rules, 0, new StyleEngine.RuleSummary());
        return _db;
    }

    private string? ResolveBase()
    {
        string? documentUrl = _opts.BaseUrl;
        foreach (Node e in _doc.Root.DescendantElements)
        {
            if (e.Namespace == ElementNamespace.Html && e.LocalName == "base" && e.GetAttribute("href") is { } href)
            {
                return ResolveUrl(documentUrl, href) ?? documentUrl;
            }
        }

        return documentUrl;
    }

    private bool Applies(MediaQueryList query)
    {
        if (!_db.MediaAnswers.TryGetValue(query, out bool answer))
        {
            _db.MediaAnswers[query] = answer = query.Matches(_ctx.Media);
        }

        return answer;
    }

    private static string? ResolveUrl(string? baseUrl, string href)
    {
        href = href.Trim();
        if (href.Length == 0)
        {
            return null;
        }

        try
        {
            Uri? result;
            if (baseUrl is not null && Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? b))
            {
                if (!Uri.TryCreate(b, href, out result))
                {
                    return null;
                }
            }
            else if (!Uri.TryCreate(href, UriKind.Absolute, out result))
            {
                return null;
            }

            return result.GetComponents(UriComponents.AbsoluteUri & ~UriComponents.Fragment, UriFormat.UriEscaped);
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    private void Report(StyleDiagnosticKind kind, string message, string? url = null)
    {
        // A limit that was reached is kept past the cap too: it says that part of the input was left out, and it happens once.
        if (_db.Diagnostics.Count < MaxDiagnostics || kind == StyleDiagnosticKind.LimitExceeded)
        {
            _db.Diagnostics.Add(new StyleDiagnostic(kind, message, url));
        }
    }

    private bool CheckSheetLimit()
    {
        if (_sheetCount >= _opts.MaxSheets)
        {
            if (!_limitReported)
            {
                _limitReported = true;
                Report(StyleDiagnosticKind.LimitExceeded, "The number of style sheets exceeds the limit; the rest are ignored.");
            }

            return false;
        }

        return true;
    }

    // ---- author sources: style and link elements in tree order ----

    private void GatherAuthor(Stack<Frame> frames)
    {
        if (!_doc.Shadow.HasRoots)
        {
            foreach (Node e in _doc.Root.DescendantElements)
            {
                _ct.ThrowIfCancellationRequested();
                GatherSource(frames, e);
            }

            GatherAdopted(frames);
            return;
        }

        // Style sources in shadow-including tree order (DOM 4.2.2.x, CSS Scoping 1 §3): a host's shadow tree comes before the host's children. Each tree's
        // sheets get their own rank, layer namespace and scope; adopted sheets follow the tree's own sheets (CSSOM: adoptedStyleSheets come last).
        Arena a = _doc.Arena;
        var work = new Stack<(int Root, int Cur)>();
        int docRoot = _doc.Root.Index;
        work.Push((docRoot, docRoot));
        int nextRank = 0;
        int steps = 0;
        while (work.Count > 0)
        {
            (int root, int cur) = work.Pop();
            int i = Node.NextPreorder(a, cur, root);
            if (i < 0)
            {
                EnterTree(root, docRoot);
                GatherAdopted(frames);
                continue;
            }

            work.Push((root, i));
            if ((++steps & 1023) == 0)
            {
                _ct.ThrowIfCancellationRequested();
            }

            if (a.Kind[i] != (byte)NodeKind.Element)
            {
                continue;
            }

            EnterTree(root, docRoot);
            GatherSource(frames, new Node(_doc, i));
            int shadow = a.Aux[i];
            if (shadow >= 0 && a.Kind[shadow] == (byte)NodeKind.ShadowRoot)
            {
                _db.ContextRanks[shadow] = ++nextRank;
                int id = _carriedIds.TryGetValue(shadow, out int kept) ? kept : _db.NextTreeId++;
                _db.TreeIds[shadow] = id;
                _db.TreeRoots[id] = shadow;
                _db.HasScopedRules = true;
                work.Push((shadow, shadow));
            }
        }

        EnterTree(docRoot, docRoot);
    }

    private void EnterTree(int root, int docRoot)
    {
        if (root == docRoot)
        {
            (_scopeRoot, _scopeRank, _scopeLayer) = (-1, 0, -1);
            return;
        }

        _scopeRoot = root;
        _scopeRank = _db.ContextRanks[root];
        int hostTree = Node.RootIndex(_doc.Arena, _doc.Arena.Aux[root]);
        _db.OuterScopes[root] = _doc.Arena.Kind[hostTree] == (byte)NodeKind.ShadowRoot ? hostTree : -1;
        if (!_scopeLayers.TryGetValue(root, out int layer))
        {
            layer = _db.Layers.CreateTree(LayerTree.RootOf(StyleOrigin.Author), _db.TreeIds[root], _opts.MaxLayers);
            _scopeLayers[root] = layer;
        }

        _scopeLayer = layer;
    }

    private void GatherSource(Stack<Frame> frames, Node e)
    {
        if (e.Namespace == ElementNamespace.Html || e.Namespace == ElementNamespace.Svg)
        {
            string name = e.LocalName;
            if (name == "style")
            {
                GatherStyleElement(frames, e);
            }
            else if (name == "link" && e.Namespace == ElementNamespace.Html)
            {
                GatherLinkElement(frames, e);
            }
        }
    }

    // Constructed style sheets adopted by the tree being gathered (CSSOM "adoptedStyleSheets"): after the tree's own sheets, in the order given.
    private void GatherAdopted(Stack<Frame> frames)
    {
        IReadOnlyList<ConstructedStyleSheet>? sheets = null;
        if (_scopeRoot < 0)
        {
            sheets = _opts.DocumentAdoptedStyleSheets;
        }
        else if (_opts.ShadowAdoptedStyleSheets is { } map)
        {
            map.TryGetValue(new Node(_doc, _scopeRoot), out sheets);
        }

        if (sheets is null)
        {
            return;
        }

        foreach (ConstructedStyleSheet cs in sheets)
        {
            if (cs is null || cs.Disabled || !CheckSheetLimit())
            {
                continue;
            }

            if (cs.Media is { Length: > 0 } media && !Applies(MediaQueryList.Parse(media)))
            {
                continue;
            }

            Stylesheet sheet;
            try
            {
                sheet = cs.Parsed(_parse, _ct);
            }
            catch (CssLimitExceededException ex)
            {
                Report(StyleDiagnosticKind.LimitExceeded, "An adopted style sheet exceeds a CSS parse limit: " + ex.Message);
                continue;
            }

            _constructed = true;
            Run(frames, sheet, StyleOrigin.Author, default, null, null);
            _constructed = false;
        }
    }

    private bool ElementApplies(Node e, bool isLink)
    {
        if (e.HasAttribute("disabled"))
        {
            return false;
        }

        if (e.GetAttribute("type") is { } type && type.Length > 0 && !string.Equals(type.Trim(), "text/css", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (e.GetAttribute("media") is { } media && !Applies(MediaQueryList.Parse(media)))
        {
            return false;
        }

        _ = isLink;
        return true;
    }

    private void GatherStyleElement(Stack<Frame> frames, Node e)
    {
        ElementSheet? set = null;
        _opts.ElementSheets?.TryGetValue(e, out set);
        if (set is { Disabled: true } || !ElementApplies(e, false) || !CheckSheetLimit())
        {
            return;
        }

        string text = e.TextContent ?? string.Empty;
        Stylesheet sheet;
        try
        {
            // A sheet the host set directly (CSSOM) stands in for the element's own text.
            sheet = set?.Resource is { } res
                ? ParseResource(res, null, null)
                : ParseText(text);
        }
        catch (CssLimitExceededException ex)
        {
            Report(StyleDiagnosticKind.LimitExceeded, "A style element exceeds a CSS parse limit: " + ex.Message);
            return;
        }

        Run(frames, sheet, StyleOrigin.Author, e, null, null);
    }

    private void GatherLinkElement(Stack<Frame> frames, Node e)
    {
        string? rel = e.GetAttribute("rel");
        if (rel is null || !IsStyleSheetRel(rel) || !ElementApplies(e, true))
        {
            return;
        }

        string? href = e.GetAttribute("href");
        if (href is null || href.Trim().Length == 0)
        {
            return;
        }

        ElementSheet? set = null;
        _opts.ElementSheets?.TryGetValue(e, out set);
        if (set is { Disabled: true })
        {
            return;
        }

        if (set?.Resource is { } arrived)
        {
            // The host has the sheet for this link (it arrived, or was set through CSSOM): no resolver call, and a URL that cannot be
            // resolved only means relative references inside it have no base.
            if (!CheckSheetLimit())
            {
                return;
            }

            string? ownUrl = ResolveUrl(_baseUrl, href);
            try
            {
                Run(frames, ParseResource(arrived, ownUrl, e.GetAttribute("charset")), StyleOrigin.Author, e, ownUrl, null);
            }
            catch (CssLimitExceededException ex)
            {
                Report(StyleDiagnosticKind.LimitExceeded, "A style sheet exceeds a CSS parse limit: " + ex.Message, ownUrl);
            }

            return;
        }

        string? url = ResolveUrl(_baseUrl, href);
        if (url is null)
        {
            Report(StyleDiagnosticKind.MissingStylesheet, "The href \"" + href + "\" cannot be resolved to an absolute URL.");
            return;
        }

        if (!CheckSheetLimit())
        {
            return;
        }

        Stylesheet? sheet = Fetch(url, e.GetAttribute("charset"));
        if (sheet is null)
        {
            return;
        }

        Run(frames, sheet, StyleOrigin.Author, e, url, null);
    }

    // The rel values under which a link's style sheet is gathered. Change classification asks the same question, so that a link which
    // could never supply a sheet does not count as a style sheet change.
    internal static bool IsStyleSheetRel(ReadOnlySpan<char> rel) => HasToken(rel, "stylesheet") && !HasToken(rel, "alternate");

    private static bool HasToken(ReadOnlySpan<char> list, string token)
    {
        int i = 0;
        while (i < list.Length)
        {
            while (i < list.Length && list[i] is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                i++;
            }

            int s = i;
            while (i < list.Length && !(list[i] is ' ' or '\t' or '\n' or '\r' or '\f'))
            {
                i++;
            }

            if (i - s == token.Length && list[s..i].Equals(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private Stylesheet ParseText(string text)
    {
        if (_db.ParsedSheets.TryGetValue(text, out Stylesheet? sheet) || (_before?.ParsedSheets.TryGetValue(text, out sheet) ?? false))
        {
            return _db.ParsedSheets[text] = sheet!;
        }

        return _db.ParsedSheets[text] = Stylesheet.Parse(text, null, _parse, _ct);
    }

    private Stylesheet ParseResource(StylesheetResource res, string? url, string? charsetHint)
    {
        var key = new SheetResourceKey(res, url, charsetHint);
        if (_db.ParsedResources.TryGetValue(key, out (SheetResourceKey Key, Stylesheet Sheet) parsed) || (_before?.ParsedResources.TryGetValue(key, out parsed) ?? false))
        {
            _db.ParsedResources[parsed.Key] = parsed;
            return parsed.Sheet;
        }

        // Parsed from the copy that is kept, so a write to the caller's array cannot separate the key from the sheet.
        SheetResourceKey owned = key.Owned();
        Stylesheet sheet = owned.Text is not null
            ? Stylesheet.Parse(owned.Text, url, _parse, _ct)
            : Stylesheet.Parse(owned.Bytes!, WhatwgCssEncodingProvider.Instance, owned.Label, owned.Hint, url, _parse, _ct);
        _db.ParsedResources[owned] = (owned, sheet);
        return sheet;
    }

    private Stylesheet? Fetch(string url, string? charsetHint)
    {
        if (_fetched.TryGetValue(url, out Stylesheet? cached))
        {
            return cached;
        }

        StylesheetResource? res = _opts.Resolver?.Invoke(url);
        if (res is null)
        {
            Report(StyleDiagnosticKind.MissingStylesheet, "No style sheet was supplied for " + url + ".", url);
            return null;
        }

        try
        {
            Stylesheet sheet = ParseResource(res, url, charsetHint);
            _fetched[url] = sheet;
            return sheet;
        }
        catch (CssLimitExceededException ex)
        {
            Report(StyleDiagnosticKind.LimitExceeded, "A style sheet exceeds a CSS parse limit: " + ex.Message, url);
            return null;
        }
    }

    // ---- flattening ----

    private void Run(Stack<Frame> frames, Stylesheet sheet, StyleOrigin origin, Node owner, string? url, SheetCtx? parent)
    {
        int layer = origin == StyleOrigin.Author && _scopeLayer >= 0 ? _scopeLayer : LayerTree.RootOf(origin);
        PushSheet(frames, sheet, origin, owner, url, parent, layer);
        Drain(frames);
    }

    private void PushSheet(Stack<Frame> frames, Stylesheet sheet, StyleOrigin origin, Node owner, string? url, SheetCtx? parent, int layer)
    {
        _sheetCount++;
        _db.Sheets.Add(new StyleSheetInfo(sheet, origin, owner, url, parent is not null));
        if (origin != StyleOrigin.UserAgent)
        {
            _cssLength += sheet.Text.Length;
        }

        var sc = new SheetCtx { Origin = origin, Sheet = sheet, Owner = owner, Url = url, Parent = parent, Depth = parent is null ? 0 : parent.Depth + 1, Constructed = _constructed || (parent?.Constructed ?? false) };
        Dictionary<string, string>? ns = null;
        foreach (CssNode n in sheet.Rules)
        {
            if (n.Kind == CssNodeKind.AtRule && n.AtRuleKind == AtRuleKind.Namespace && n.AsNamespace() is { } nr && nr.Uri is not null)
            {
                (ns ??= new Dictionary<string, string>(StringComparer.Ordinal))[nr.Prefix ?? string.Empty] = nr.Uri;
            }
        }

        if (ns is not null || origin == StyleOrigin.UserAgent)
        {
            sc.Selectors = new SelectorParseOptions { Namespaces = ns, UserAgent = origin == StyleOrigin.UserAgent };
        }

        Frame frame = TakeFrame();
        frame.Kind = FrameKind.Sheet;
        frame.Children = sheet.Rules.GetEnumerator();
        frame.Sheet = sc;
        frame.Layer = layer;
        frames.Push(frame);
    }

    private void Drain(Stack<Frame> frames)
    {
        while (frames.Count > 0)
        {
            Frame f = frames.Peek();
            if (!f.Children.MoveNext())
            {
                Flush(f);
                frames.Pop().Clear();
                _spareFrames.Push(f);
                continue;
            }

            if ((++_ruleCount & 1023) == 0)
            {
                _ct.ThrowIfCancellationRequested();
            }

            CssNode n = f.Children.Current;
            switch (n.Kind)
            {
                case CssNodeKind.Declaration:
                    if (f.ParentText is not null)
                    {
                        (f.Run ??= _spareRuns.Count > 0 ? _spareRuns.Pop() : []).Add(n);
                    }

                    break;
                case CssNodeKind.QualifiedRule:
                    Flush(f);
                    // A rule dropped for its selector is not part of the sheet, so an @import after it is still in the prelude (CSS Cascade 4 §2).
                    if (StyleRuleNode(frames, f, n))
                    {
                        f.SawNonImport = true;
                    }

                    break;
                case CssNodeKind.AtRule:
                    AtRule(frames, f, n);
                    break;
            }
        }
    }

    private void Flush(Frame f)
    {
        if (f.Run is { Count: > 0 } run && f.ParentList is not null)
        {
            // Declarations after a nested rule, or inside a nested group, are a rule of their own that matches the whole parent list again.
            bool own = f.OwnRun;
            f.OwnRun = false;
            List<CssNode>? earlier = _earlierRules?.SameDeclarations(f.ParentRule, run);
            if (own || ChargeNested(f.Sheet, f.ParentText!.Length))
            {
                AddRule(f.Sheet, f.ParentRule, f.ParentList, f.ParentText!, f.Layer, earlier ?? run, f.Container);
            }
            if (earlier is not null)
            {
                run.Clear();
                _spareRuns.Push(run);
            }
        }

        f.Run = null;
    }

    private void AddRule(SheetCtx sc, CssNode ruleNode, SelectorList list, string text, int layer, List<CssNode> decls, ContainerCondition? container)
    {
        if (_db.Rules.Count >= _opts.MaxRules)
        {
            if (!_limitReported)
            {
                _limitReported = true;
                Report(StyleDiagnosticKind.LimitExceeded, "The number of style rules exceeds the limit; the rest are ignored.");
            }

            return;
        }

        var rule = new StyleRule
        {
            Id = _db.Rules.Count,
            Kind = DeclarationKind.Sheet,
            Origin = sc.Origin,
            Sheet = sc.Sheet,
            Owner = sc.Owner,
            Url = sc.Url,
            RuleNode = ruleNode,
            DeclNodes = decls,
            Selectors = list,
            SelectorText = text,
            Layer = layer,
            Order = _order++,
            Layers = _db.Layers,
            Dynamic = IsDynamic(list),
            Container = container,
            Validator = _opts.DeclarationValidator,
            ScopeRoot = sc.Origin == StyleOrigin.Author ? _scopeRoot : StyleRule.EveryTree,
            ContextRank = sc.Origin == StyleOrigin.Author ? _scopeRank : 0,
        };
        _db.Rules.Add(rule);
    }

    private static bool IsDynamic(SelectorList list) =>
        (list.Dependencies & StateDeps) != 0;

    private bool StyleRuleNode(Stack<Frame> frames, Frame f, CssNode n)
    {
        if (f.ParentText is { } parent && !ChargeNested(f.Sheet, n, parent))
        {
            return false;
        }

        ParsedPrelude parsed = default;
        if (_earlierRules is null || !_earlierRules.TryGetPrelude(n, out parsed))
        {
            parsed = ParsePrelude(f, n);
        }

        SelectorList? list = parsed.List;
        if (list is null)
        {
            _db.UnlistedPreludes[n] = parsed;
            Report(StyleDiagnosticKind.InvalidSelector, parsed.Error!);
            return false;
        }

        string text = parsed.Text!;
        if (!HasDeclaration(n))
        {
            _db.UnlistedPreludes[n] = parsed;
        }

        Frame body = TakeFrame();
        body.Kind = FrameKind.Body;
        body.OwnRun = true;
        body.Children = n.Children.GetEnumerator();
        body.Sheet = f.Sheet;
        body.Layer = f.Layer;
        body.ParentText = text;
        body.ParentList = list;
        body.ParentRule = n;
        body.Container = f.Container;
        frames.Push(body);
        return true;
    }

    // Counts a nested rule towards MaxNestedSelectorLength from its prelude and its parent's text alone, before anything is built, so the
    // answer is the same whether the prelude is parsed or taken over from an earlier gather.
    private bool ChargeNested(SheetCtx sc, CssNode n, string parent)
    {
        ReadOnlySpan<char> prelude = n.Prelude.Trimmed().Raw;
        return ChargeNested(sc, Math.Min(prelude.Length + ((long)parent.Length * Math.Max(1, prelude.Count('&'))), MaxNestedText));
    }

    // Honest sheets repeat short parents and grow with the CSS they are written in; a sheet that names its parent's long list over and over
    // does not, so the limit is a floor and the CSS gathered so far raises it.
    private long NestedBudget => Math.Max(_opts.MaxNestedSelectorLength, CssPerNested * _cssLength);

    private bool ChargeNested(SheetCtx sc, long length)
    {
        if (sc.Origin == StyleOrigin.UserAgent)
        {
            return true;
        }

        _nestedLength += length;
        // Once a rule has been left out, so are the later ones, whatever CSS follows.
        if (!_nestedLimitReported && _nestedLength <= NestedBudget)
        {
            return true;
        }

        if (!_nestedLimitReported)
        {
            _nestedLimitReported = true;
            Report(StyleDiagnosticKind.LimitExceeded, "The selectors of nested style rules exceed MaxNestedSelectorLength; the rest of the nested rules are ignored.");
        }

        return false;
    }

    private static bool HasDeclaration(CssNode rule)
    {
        foreach (CssNode child in rule.Children)
        {
            if (child.Kind == CssNodeKind.Declaration)
            {
                return true;
            }
        }

        return false;
    }

    private static ParsedPrelude ParsePrelude(Frame f, CssNode n)
    {
        ComponentValueList prelude = n.Prelude.Trimmed();
        try
        {
            if (f.ParentText is null && prelude.Raw.IndexOf('&') < 0)
            {
                return Parsed(SelectorList.Parse(prelude, f.Sheet.Selectors));
            }

            // Every item of a nested selector list must hold a selector; `{ color: red }` inside a rule has an empty prelude and is invalid
            // (CSS Nesting 1 §3), not a rule for the parent itself.
            foreach (string item in SplitTopLevelCommas(prelude.Raw.ToString()))
            {
                if (item.AsSpan().Trim().IsEmpty)
                {
                    return new ParsedPrelude(null, null, "A nested rule has an empty selector, so the rule is dropped.");
                }
            }

            string? text = NestSelectors(prelude, f.ParentText);
            if (text is null)
            {
                return new ParsedPrelude(null, null, "A nested selector is too long.");
            }

            return Parsed(SelectorList.Parse(text, f.Sheet.Selectors));
        }
        catch (SelectorSyntaxException)
        {
            return new ParsedPrelude(null, null, "The rule's selector \"" + Truncate(prelude.Raw.ToString()) + "\" is invalid, so the rule is dropped.");
        }

        static ParsedPrelude Parsed(SelectorList list) => new(list, list.ToString(), null);
    }

    private static string Truncate(string s) => s.Length <= 80 ? s : s[..80] + "...";

    /// <summary>
    /// Resolves a nested selector list against its parent (CSS Nesting 1 §3): every <c>&amp;</c> becomes <c>:is(parent)</c>
    /// (<c>:scope</c> at the top level), and an item without <c>&amp;</c> is relative to the parent, a descendant unless it
    /// starts with a combinator. Specificity follows because <c>:is()</c> takes its most specific argument.
    /// </summary>
    private const int MaxNestedText = 1 << 16;

    private static string? NestSelectors(ComponentValueList prelude, string? parent)
    {
        string text = prelude.Raw.ToString();
        string amp = parent is null ? ":scope" : ":is(" + parent + ")";
        var sb = new StringBuilder();
        foreach (string item in SplitTopLevelCommas(text))
        {
            string t = item.Trim();
            if (sb.Length > 0)
            {
                sb.Append(", ");
            }

            bool hasAmp = ContainsAmpersand(t);
            if (parent is not null && !hasAmp)
            {
                if (t.Length > 0 && t[0] is '>' or '+' or '~')
                {
                    sb.Append(amp).Append(' ');
                }
                else
                {
                    sb.Append(amp).Append(' ');
                }

                sb.Append(t);
            }
            else
            {
                AppendReplacingAmpersand(sb, t, amp, MaxNestedText);
            }

            if (sb.Length > MaxNestedText)
            {
                return null;
            }
        }

        return sb.ToString();
    }

    private static bool ContainsAmpersand(string t)
    {
        char quote = '\0';
        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (c == '\\')
            {
                i++;
            }
            else if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '&')
            {
                return true;
            }
        }

        return false;
    }

    // Stops once the text is past the limit: what is left could repeat the parent without end.
    private static void AppendReplacingAmpersand(StringBuilder sb, string t, string amp, int limit)
    {
        char quote = '\0';
        for (int i = 0; i < t.Length && sb.Length <= limit; i++)
        {
            char c = t[i];
            if (c == '\\' && i + 1 < t.Length)
            {
                sb.Append(c).Append(t[++i]);
            }
            else if (quote != '\0')
            {
                sb.Append(c);
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
                sb.Append(c);
            }
            else if (c == '&')
            {
                sb.Append(amp);
            }
            else
            {
                sb.Append(c);
            }
        }
    }

    private static IEnumerable<string> SplitTopLevelCommas(string text)
    {
        int depth = 0;
        char quote = '\0';
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\')
            {
                i++;
            }
            else if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}')
            {
                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                yield return text[start..i];
                start = i + 1;
            }
        }

        yield return text[start..];
    }

    private void AtRule(Stack<Frame> frames, Frame f, CssNode n)
    {
        switch (n.AtRuleKind)
        {
            case AtRuleKind.Charset:
            case AtRuleKind.Namespace:
                break;
            case AtRuleKind.Import:
                if (f.Kind == FrameKind.Sheet && !f.SawNonImport)
                {
                    Import(frames, f, n);
                }

                break;
            case AtRuleKind.Layer:
                LayerRule(frames, f, n);
                break;
            case AtRuleKind.Media:
                // A rule without its block is invalid and dropped, which leaves the @import prelude open; the same for every at-rule below.
                f.SawNonImport |= n.HasBlock;
                if (n.HasBlock && Applies(f.Sheet.Sheet.MediaOf(n)))
                {
                    PushGroup(frames, f, n, f.Layer);
                }

                break;
            case AtRuleKind.Supports:
                f.SawNonImport |= n.HasBlock;
                if (n.HasBlock && SupportsCondition.Parse(n.Prelude.Trimmed(), _supports).Evaluate())
                {
                    PushGroup(frames, f, n, f.Layer);
                }

                break;
            case AtRuleKind.Keyframes:
                f.SawNonImport |= n.HasBlock;
                if (f.ParentText is null && n.HasBlock)
                {
                    AddKeyframes(f, n);
                }

                break;
            case AtRuleKind.Container:
                ContainerRule(frames, f, n);
                break;
            default:
                // An unknown at-rule is dropped at parse time and so does not end the prelude (CSS Syntax 3 §5.5.2; the CSS2 tests at-rule-008
                // and at-import-009 expect the import to apply). A known block rule ends it once it has its block.
                f.SawNonImport |= n.HasBlock && (n.AtRuleKind != AtRuleKind.Unknown || KnownBlockAtRule(n.Name));
                if (string.Equals(n.Name, "property", StringComparison.OrdinalIgnoreCase))
                {
                    AddPropertyRule(f, n);
                }
                else if (string.Equals(n.Name, "counter-style", StringComparison.OrdinalIgnoreCase))
                {
                    AddCounterStyle(f, n);
                }
                else if (string.Equals(n.Name, "scope", StringComparison.OrdinalIgnoreCase))
                {
                    Report(StyleDiagnosticKind.UnsupportedRule, "@scope rules are not evaluated and are skipped.");
                }

                break;
        }
    }

    // CSS Properties and Values API 1 section 3: `@property --name { syntax; inherits; initial-value }`. The rule is dropped unless the name is a
    // custom property name, `syntax` is a string that parses, `inherits` is true or false, and the initial value is valid (required unless
    // the syntax is `*`). Of several rules for one name the last wins. A rule inside another rule is not a top-level rule and is ignored.
    private void AddPropertyRule(Frame f, CssNode n)
    {
        if (f.ParentText is not null || !n.HasBlock)
        {
            return;
        }

        TokenRange p = TokenRange.Of(n.Prelude).Trim();
        if (p.IsEmpty || p.Next(p.From) != p.To || p.Kind(p.From) != CssTokenKind.Ident)
        {
            return;
        }

        string name = p.IdentString(p.From);
        if (!name.StartsWith("--", StringComparison.Ordinal) || name.Length < 3)
        {
            return;
        }

        string? syntax = null;
        bool? inherits = null;
        string? initial = null;
        foreach (CssNode d in n.Declarations)
        {
            TokenRange v = TokenRange.Of(d.Value).Trim();
            if (d.NameEqualsIgnoreCase("syntax"))
            {
                syntax = !v.IsEmpty && v.Next(v.From) == v.To && v.Kind(v.From) == CssTokenKind.QuotedString ? v.StringValue(v.From) : null;
            }
            else if (d.NameEqualsIgnoreCase("inherits"))
            {
                inherits = !v.IsEmpty && v.Next(v.From) == v.To && v.Kind(v.From) == CssTokenKind.Ident
                    ? v.IsIdent(v.From, "true") ? true : v.IsIdent(v.From, "false") ? false : null
                    : null;
            }
            else if (d.NameEqualsIgnoreCase("initial-value"))
            {
                initial = v.IsEmpty ? string.Empty : v.RawText();
            }
        }

        if (syntax is null || inherits is null)
        {
            return;
        }

        if (RegisteredProperty.TryCreate(name, syntax, inherits.Value, initial, out RegisteredProperty? rp, out _) && rp is not null)
        {
            _db.PropertyRules[name] = rp;
        }
    }

    // CSS Counter Styles 3 section 3: `@counter-style <counter-style-name> { <declaration-list> }`. A rule inside another rule is not a top-level
    // rule; one with an invalid name is ignored; one whose descriptors do not give a counter style is valid but does not take part.
    private void AddCounterStyle(Frame f, CssNode n)
    {
        if (f.ParentText is not null || !n.HasBlock || _db.CounterStyleEntries.Count >= _opts.MaxRules)
        {
            return;
        }

        if (CounterStyleParser.ParseName(TokenRange.Of(n.Prelude)) is not { } name || CounterStyleParser.ParseDescriptors(n) is not { } descriptors)
        {
            return;
        }

        _db.CounterStyleEntries.Add(new CounterStyleEntry
        {
            Name = name,
            Origin = f.Sheet.Origin,
            Layer = f.Layer,
            Order = _db.CounterStyleEntries.Count,
            Node = n,
            Owner = f.Sheet.Owner,
            Url = f.Sheet.Url,
            ScopeRoot = f.Sheet.Origin == StyleOrigin.Author ? _scopeRoot : -1,
            Descriptors = descriptors,
        });
    }

    // CSS Animations 1 section 3: `@keyframes <keyframes-name> { ... }`, where the name is a custom identifier other than `none` (which also
    // excludes the CSS-wide keywords and `default`) or a non-empty string.
    private void AddKeyframes(Frame f, CssNode n)
    {
        TokenRange p = TokenRange.Of(n.Prelude).Trim();
        if (p.IsEmpty || p.Next(p.From) != p.To || _db.KeyframeEntries.Count >= _opts.MaxRules)
        {
            return;
        }

        string name;
        if (p.Kind(p.From) == CssTokenKind.QuotedString)
        {
            name = p.StringValue(p.From);
            if (name.Length == 0)
            {
                return;
            }
        }
        else if (p.Kind(p.From) == CssTokenKind.Ident && AnimationGrammar.IsCustomIdent(p, p.From) && !p.IsIdent(p.From, "none"))
        {
            name = p.IdentString(p.From);
        }
        else
        {
            return;
        }

        _db.KeyframeEntries.Add(new KeyframeEntry
        {
            Name = name,
            Prefixed = n.Name.StartsWith('-'),
            Origin = f.Sheet.Origin,
            Layer = f.Layer,
            Order = _db.KeyframeEntries.Count,
            Node = n,
            Owner = f.Sheet.Owner,
            Url = f.Sheet.Url,
            Sheet = f.Sheet.Sheet,
            Validator = f.Sheet.Origin != StyleOrigin.UserAgent ? _opts.DeclarationValidator : null,
            ScopeRoot = f.Sheet.Origin == StyleOrigin.Author ? _scopeRoot : -1,
        });
    }

    private void PushGroup(Stack<Frame> frames, Frame f, CssNode n, int layer, ContainerCondition? container = null)
    {
        Flush(f);
        Frame group = TakeFrame();
        group.Kind = FrameKind.Group;
        group.Children = n.Children.GetEnumerator();
        group.Sheet = f.Sheet;
        group.Layer = layer;
        group.ParentText = f.ParentText;
        group.ParentList = f.ParentList;
        group.ParentRule = f.ParentRule;
        group.Container = container ?? f.Container;
        frames.Push(group);
    }

    // CSS Conditional 5 §5.4: `@container <container-condition>#`. A rule with an invalid condition is dropped. The rules inside apply to the elements
    // whose query container satisfies the condition, which only the cascade of an element can say, so the condition is kept on each rule.
    private void ContainerRule(Stack<Frame> frames, Frame f, CssNode n)
    {
        if (!n.HasBlock)
        {
            return;
        }

        ContainerQuery[]? queries = ContainerQueryParser.Parse(TokenRange.Of(n.Prelude));
        if (queries is null)
        {
            return;
        }

        f.SawNonImport = true;
        var cond = new ContainerCondition { Id = _db.NextConditionId(), Outer = f.Container, Queries = queries, Text = n.Prelude.Trimmed().Raw.ToString() };
        _db.HasContainerRules = true;
        foreach (ContainerQuery q in queries)
        {
            _db.HasContainerCustomReaders |= (q.Need & (ContainerNeed.Style | ContainerNeed.Function)) != 0;
        }

        PushGroup(frames, f, n, f.Layer, cond);
    }

    private static bool KnownBlockAtRule(string name) =>
        name.Equals("property", StringComparison.OrdinalIgnoreCase) || name.Equals("counter-style", StringComparison.OrdinalIgnoreCase)
        || name.Equals("starting-style", StringComparison.OrdinalIgnoreCase) || name.Equals("font-feature-values", StringComparison.OrdinalIgnoreCase)
        || name.Equals("font-palette-values", StringComparison.OrdinalIgnoreCase) || name.Equals("position-try", StringComparison.OrdinalIgnoreCase)
        || name.Equals("view-transition", StringComparison.OrdinalIgnoreCase);

    private void LayerRule(Stack<Frame> frames, Frame f, CssNode n)
    {
        LayerRule lr = n.AsLayer()!.Value;
        IReadOnlyList<string> names = lr.Names;
        if (lr.IsStatement)
        {
            // A layer statement is not a valid nested rule (CSS Nesting 1 §3.2: only rules that contain style rules nest).
            if (names.Count == 0 || f.ParentText is not null)
            {
                return;
            }

            // Statements may precede @import; any other position ends the import prologue.
            foreach (string name in names)
            {
                if (_db.Layers.Resolve(f.Layer, name, _opts.MaxLayers) < 0)
                {
                    Report(StyleDiagnosticKind.LimitExceeded, "A layer name is invalid or the layer limit was reached.");
                }
            }

            return;
        }

        f.SawNonImport = true;
        if (!n.HasBlock || names.Count > 1)
        {
            return;
        }

        int layer = names.Count == 0
            ? _db.Layers.CreateAnonymous(f.Layer, _opts.MaxLayers)
            : _db.Layers.Resolve(f.Layer, names[0], _opts.MaxLayers);
        if (layer < 0)
        {
            Report(StyleDiagnosticKind.LimitExceeded, "A layer name is invalid or the layer limit was reached.");
            return;
        }

        PushGroup(frames, f, n, layer);
    }

    private void Import(Stack<Frame> frames, Frame f, CssNode n)
    {
        // CSSOM replaceSync(): @import rules in a constructed sheet are ignored.
        if (f.Sheet.Constructed)
        {
            return;
        }

        ImportRule ir = n.AsImport()!.Value;
        if (ir.Url is null)
        {
            return;
        }

        if (!ir.SupportsRange.IsEmpty)
        {
            string cond = n.Tree.Text.Substring(ir.SupportsRange.Start, ir.SupportsRange.Length).Trim();
            bool functionLike = cond.StartsWith('(') || cond.StartsWith("not", StringComparison.OrdinalIgnoreCase) || cond.StartsWith("selector(", StringComparison.OrdinalIgnoreCase);
            if (!SupportsCondition.Parse(functionLike ? cond : "(" + cond + ")", _supports).Evaluate())
            {
                return;
            }
        }

        if (!ir.MediaRange.IsEmpty && !Applies(MediaQueryList.Parse(ir.MediaText)))
        {
            return;
        }

        if (_importsExhausted)
        {
            return;
        }

        string? baseUrl = f.Sheet.Url ?? _baseUrl;
        string? url = ResolveUrl(baseUrl, ir.Url);
        if (url is null)
        {
            Report(StyleDiagnosticKind.MissingStylesheet, "The @import URL \"" + Truncate(ir.Url) + "\" cannot be resolved to an absolute URL.");
            return;
        }

        if (f.Sheet.Depth + 1 > _opts.MaxImportDepth)
        {
            Report(StyleDiagnosticKind.ImportDepthExceeded, "An @import chain is deeper than " + _opts.MaxImportDepth.ToString(CultureInfo.InvariantCulture) + ".", url);
            return;
        }

        for (SheetCtx? s = f.Sheet; s is not null; s = s.Parent)
        {
            if (string.Equals(s.Url, url, StringComparison.Ordinal))
            {
                // Not worded once no more is kept: a sheet may hold very many of them.
                if (_db.Diagnostics.Count < MaxDiagnostics)
                {
                    Report(StyleDiagnosticKind.ImportCycle, "@import of " + url + " would import a sheet that is already being imported.", url);
                }

                return;
            }
        }

        if (!CheckSheetLimit())
        {
            return;
        }

        int layer = f.Layer;
        if (ir.HasLayer)
        {
            layer = ir.LayerName is null
                ? _db.Layers.CreateAnonymous(f.Layer, _opts.MaxLayers)
                : _db.Layers.Resolve(f.Layer, ir.LayerName.Trim(), _opts.MaxLayers);
            if (layer < 0)
            {
                Report(StyleDiagnosticKind.LimitExceeded, "A layer name is invalid or the layer limit was reached.");
                return;
            }
        }

        // A layered import establishes its layer even when the sheet cannot be fetched (CSS Cascade 5 §6.4.1).
        Stylesheet? sheet = Fetch(url, null);
        if (sheet is null)
        {
            return;
        }

        // A sheet that imports itself under other names, or one long sheet imported again and again, multiplies a small input.
        if (_importedLength + sheet.Text.Length > ImportedLengthLimit)
        {
            _importsExhausted = true;
            Report(StyleDiagnosticKind.LimitExceeded, "The imported style sheets exceed the length limit; the rest are ignored.", url);
            return;
        }

        _importedLength += sheet.Text.Length;
        PushSheet(frames, sheet, f.Sheet.Origin, f.Sheet.Owner, url, f.Sheet, layer);
    }

    // ---- index ----

    private void BuildIndexes()
    {
        RuleDatabase? sh = _db.Shared;
        int first = sh?.Rules.Count ?? 0;
        var all = new RuleIndex(_db.Quirks, sh?.Index, _before?.Index);
        var dynamic = new RuleIndex(_db.Quirks, sh?.DynamicIndex, _before?.DynamicIndex);
        var nested = new RuleIndex(_db.Quirks, sh?.NestedReachIndex);
        List<FocusAnchor>? focusAnchors = sh is null ? [] : [.. sh.FocusAnchors!];
        if (sh is not null)
        {
            _db.StateNestedReach = sh.StateNestedReach;
            _db.PseudoElementDynamic = sh.PseudoElementDynamic;
            _db.PseudoAnyDynamic = sh.PseudoAnyDynamic;
            foreach (KeyValuePair<string, RuleIndex> kv in sh.PseudoIndex)
            {
                _db.PseudoIndex[kv.Key] = new RuleIndex(_db.Quirks, kv.Value);
            }
        }

        for (int ri = first; ri < _db.Rules.Count; ri++)
        {
            StyleRule r = _db.Rules[ri];
            SelectorList list = r.Selectors!;
            for (int i = 0; i < list.Count; i++)
            {
                ComplexSelector scoped = list.Items[i];
                if (r.ScopeRoot != StyleRule.EveryTree && !scoped.Invalid)
                {
                    AddScoped(r, i, list, scoped);
                }

                if (list.HasPseudoElement(i))
                {
                    // Only a plain ::before, ::after, ::marker, ::selection, ::placeholder or range slider part (or a browser's name for it)
                    // as the last simple selector gets a style here.
                    Simple[] parts = list.Items[i].Compounds[^1].Parts;

                    // ::scroll-marker takes pseudo-classes after it (::scroll-marker:target-current, CSS Overflow 5 section 3.3.1); they are matched against the
                    // originating element, so the rule is filed under the pseudo-element before them.
                    int end = parts.Length;
                    while (end > 1 && parts[end - 1].Kind is SimpleKind.PseudoClass or SimpleKind.Logical)
                    {
                        end--;
                    }

                    // The scrollbar pseudo-classes read the state given with the box, and the rule is filed under the pseudo-element too.
                    bool dynamicRule = r.Dynamic;
                    if (end < parts.Length && parts[end - 1] is { Kind: SimpleKind.PseudoElement } trailed
                        && (trailed.Name is "scroll-marker" or "scroll-button" || PseudoNames.IsScrollbarName(trailed.Name)))
                    {
                        // The :enabled and :disabled after ::scroll-button() read the host's disabled set, which the live path keeps per button. They
                        // need no restyle pass, so a rule that reads nothing else (the user-agent rule for a disabled button) is not interaction-dependent.
                        dynamicRule = r.Dynamic && (trailed.Name != "scroll-button" || ReadsOtherState(list.Items[i], end));
                        parts = parts[..end];
                    }

                    if (parts.Length > 0 && parts[^1].Kind == SimpleKind.PseudoElement)
                    {
                        foreach (string pn in PseudoNames.Canonicals(parts))
                        {
                            if (!_db.PseudoIndex.TryGetValue(pn, out RuleIndex? pi))
                            {
                                _db.PseudoIndex[pn] = pi = new RuleIndex(_db.Quirks);
                            }

                            pi.AddSelector(new RuleSel(r, i, list.GetSpecificity(i)), list.GetKey(i));
                            _db.PseudoAnyDynamic |= dynamicRule;
                            _db.PseudoElementDynamic |= dynamicRule;
                        }
                    }

                    continue;
                }

                var rs = new RuleSel(r, i, list.GetSpecificity(i));
                SelectorKey key = list.GetKey(i);
                all.AddSelector(rs, key);
                if (r.Dynamic)
                {
                    dynamic.AddSelector(rs, key);
                    foreach (ComplexSelector cs in new[] { list.Items[i] })
                    {
                        if ((cs.Deps & StateDeps) == 0)
                        {
                            continue;
                        }

                        if (NestedStateReach(cs))
                        {
                            _db.StateNestedReach = true;
                            nested.AddSelector(rs, key);
                        }

                        for (int j = 0; j < cs.Compounds.Length; j++)
                        {
                            bool reads = false, within = false, viaHas = false, sideways = false;
                            foreach (Simple part in cs.Compounds[j].Parts)
                            {
                                if ((part.Deps & StateDeps) != 0)
                                {
                                    reads = true;

                                    // :focus-within, :hover, :active and :target-within match an element and all its ancestors, so the
                                    // compound can change at the ancestors of the element the state moved to or from.
                                    within |= (part.Deps & (SelectorDependencies.FocusWithin | SelectorDependencies.Hover | SelectorDependencies.Active | SelectorDependencies.Target)) != 0;
                                    // Focus inside a :has() is read from the ancestors (and, for a sibling combinator inside the
                                    // :has(), from the earlier siblings of the ancestors) of the focused element.
                                    if ((part.Deps & SelectorDependencies.Has) != 0)
                                    {
                                        viaHas = true;
                                        sideways |= (part.Deps & SelectorDependencies.SiblingCombinator) != 0;
                                    }
                                }
                            }

                            if (reads)
                            {
                                bool below = false, beside = false, deep = false;
                                int children = 0;
                                for (int k = j; k < cs.Combs.Length; k++)
                                {
                                    below |= cs.Combs[k] is Combinator.Descendant or Combinator.Child;
                                    beside |= cs.Combs[k] is Combinator.NextSibling or Combinator.SubsequentSibling;
                                    deep |= cs.Combs[k] is not (Combinator.Child or Combinator.NextSibling or Combinator.SubsequentSibling);
                                    children += cs.Combs[k] == Combinator.Child ? 1 : 0;
                                }

                                focusAnchors!.Add(new FocusAnchor(cs, cs.Compounds[j], below, beside, within, viaHas, sideways, deep ? int.MaxValue : children, r.ScopeRoot >= 0 ? r.ScopeRoot : -1));
                            }
                        }
                    }
                }
            }

        }

        _db.Index = all;
        _db.DynamicIndex = dynamic;
        _db.NestedReachIndex = nested;
        _db.FocusAnchors = focusAnchors;
        var anchorIndex = new RuleIndex(_db.Quirks, sh?.FocusAnchorIndex);
        for (int i = sh?.FocusAnchors!.Count ?? 0; i < focusAnchors.Count; i++)
        {
            anchorIndex.Add(new RuleSel(null!, i, default), CompoundKey(focusAnchors[i].Compound));
        }

        _db.FocusAnchorIndex = anchorIndex;
        _db.HasSidewaysFocus = (sh?.HasSidewaysFocus ?? false) || focusAnchors.Exists(a => a.HasSideways);
        _db.Layers.Signatures(_db.LayerSignatures);
    }

    // Files a selector of a style sheet in the scoped lists: those the rightmost-key index cannot serve because the element they
    // style is not the one their rightmost compound matches (::slotted() and ::part()), or because the element is the featureless host.
    private void AddScoped(StyleRule r, int i, SelectorList list, ComplexSelector cs)
    {
        if (r.Dynamic && (cs.SubjectMentionsHost || cs.Compounds[^1].Slotted is not null || cs.Compounds[^1].Part is not null))
        {
            _db.HasDynamicScoped = true;
        }

        Compound last = cs.Compounds[^1];
        var rs = new RuleSel(r, i, list.GetSpecificity(i));
        Simple? target = last.Slotted ?? last.Part;
        if (target is null)
        {
            if (cs.SubjectMentionsHost && !cs.HasPseudoElement)
            {
                AddTo(_db.HostRules, r.ScopeRoot, rs);
            }

            return;
        }

        Simple[] tailParts = WithoutScrollbarState(last.Parts);
        Simple tail = tailParts[^1];
        bool pseudoAfter = tail.Kind == SimpleKind.PseudoElement && !ReferenceEquals(tail, target);
        IReadOnlyList<string> tailNames = pseudoAfter ? PseudoNames.Canonicals(tailParts) : [];
        if (!pseudoAfter)
        {
            AddTo(target.Scope == ScopeKind.Slotted ? _db.SlottedRules : _db.PartRules, r.ScopeRoot, rs);
        }
        else
        {
            foreach (string pn in tailNames)
            {
                var key = (target.Scope == ScopeKind.Slotted ? r.ScopeRoot : -1000 - r.ScopeRoot, pn);
                if (!_db.ScopedPseudoRules.TryGetValue(key, out List<RuleSel>? l))
                {
                    _db.ScopedPseudoRules[key] = l = [];
                }

                l.Add(rs);
            }
        }

        _db.HasScopedRules = true;
    }

    // The parts up to a scrollbar pseudo-element, without the pseudo-classes written after it; any other compound as it is.
    private static Simple[] WithoutScrollbarState(Simple[] parts)
    {
        int end = parts.Length;
        while (end > 1 && parts[end - 1].Kind is SimpleKind.PseudoClass or SimpleKind.Logical)
        {
            end--;
        }

        return end < parts.Length && parts[end - 1] is { Kind: SimpleKind.PseudoElement } p && PseudoNames.IsScrollbarName(p.Name) ? parts[..end] : parts;
    }

    private static void AddTo(Dictionary<int, List<RuleSel>> map, int root, RuleSel rs)
    {
        if (!map.TryGetValue(root, out List<RuleSel>? l))
        {
            map[root] = l = [];
        }

        l.Add(rs);
    }

    // True when a selector ending in ::scroll-button() followed by pseudo-classes reads state beyond a trailing :enabled or :disabled.
    private static bool ReadsOtherState(ComplexSelector cs, int end)
    {
        for (int c = 0; c < cs.Compounds.Length; c++)
        {
            Simple[] parts = cs.Compounds[c].Parts;
            bool last = c == cs.Compounds.Length - 1;
            for (int k = 0; k < parts.Length; k++)
            {
                if (last && k >= end && parts[k] is { Kind: SimpleKind.PseudoClass, Pseudo: PseudoKind.Enabled or PseudoKind.Disabled })
                {
                    continue;
                }

                if ((parts[k].Deps & StateDeps) != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The state a rule can read that is not in the document's attributes: interaction state, and form state scripts and users change.
    private const SelectorDependencies StateDeps =
        SelectorDependencies.Hover | SelectorDependencies.Active | SelectorDependencies.Focus | SelectorDependencies.FocusWithin | SelectorDependencies.Target | SelectorDependencies.ScriptFormState | SelectorDependencies.HostState;

    // True when a state pseudo-class sits inside the argument of :is(), :where(), :not() or :nth-*(of) in a selector with a combinator
    // ("a:not(.x:hover b)"). The element that matches is then not on the chain the state moved along, so the anchors cannot find it and
    // a state change has to test every element. Arguments of :has() are covered by the anchors (they are read from the ancestors).
    private static bool NestedStateReach(ComplexSelector cs)
    {
        foreach (Compound c in cs.Compounds)
        {
            foreach (Simple part in c.Parts)
            {
                if (part.Sub is null)
                {
                    continue;
                }

                bool isHas = part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has;
                foreach (ComplexSelector item in part.Sub.Items)
                {
                    if ((item.Deps & StateDeps) == 0)
                    {
                        continue;
                    }

                    if ((!isHas && item.Compounds.Length > 1) || NestedStateReach(item))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // The bucket key of a compound, chosen as the parser chooses the key of a selector's rightmost compound: id, else class, else type.
    private static SelectorKey CompoundKey(Compound compound)
    {
        SelectorKey key = default;
        foreach (Simple p in compound.Parts)
        {
            if (p.Kind == SimpleKind.Id)
            {
                return new SelectorKey(SelectorKeyKind.Id, p.Name);
            }

            if (p.Kind == SimpleKind.Class && key.Kind != SelectorKeyKind.Class)
            {
                key = new SelectorKey(SelectorKeyKind.Class, p.Name);
            }
            else if (p.Kind == SimpleKind.Type && !p.IsUniversal && key.Kind == SelectorKeyKind.None)
            {
                key = new SelectorKey(SelectorKeyKind.Tag, p.LowerName);
            }
        }

        return key;
    }
}

/// <summary>The flattened, indexed user-agent rules of each compatibility mode and scripting answer, built on first use and immutable afterwards, so any number of documents and threads share them.</summary>
internal static class SharedUserAgentRules
{
    private static readonly Lazy<RuleDatabase> Standard = Make(false, false);
    private static readonly Lazy<RuleDatabase> Quirks = Make(true, false);
    private static readonly Lazy<RuleDatabase> StandardScripting = Make(false, true);
    private static readonly Lazy<RuleDatabase> QuirksScripting = Make(true, true);

    /// <param name="quirks">Whether the document is in quirks mode.</param>
    /// <param name="scripting">Whether <c>@media (scripting)</c> matches.</param>
    public static RuleDatabase For(bool quirks, bool scripting) =>
        (scripting ? (quirks ? QuirksScripting : StandardScripting) : (quirks ? Quirks : Standard)).Value;

    private static Lazy<RuleDatabase> Make(bool quirks, bool scripting) => new(() => Build(quirks, scripting), LazyThreadSafetyMode.ExecutionAndPublication);

    private static RuleDatabase Build(bool quirks, bool scripting)
    {
        StyleContext context = scripting ? StyleContext.Default.WithMedia(MediaFeatures.Default with { Scripting = "enabled" }) : StyleContext.Default;
        RuleDatabase db = new RuleGatherer(Document.Parse(quirks ? string.Empty : "<!doctype html>"), context, new StyleSourceOptions(), default).BuildUserAgentOnly();

        // The only state a user-agent pseudo-element rule reads is whether a placeholder is shown (a value the host changes), which no consumer of
        // HasInteractivePseudoElementRules (generated content in the accessibility tree) reads. A cached pseudo-element style still follows it (PseudoAnyDynamic).
        db.PseudoElementDynamic = false;
        return db;
    }
}
