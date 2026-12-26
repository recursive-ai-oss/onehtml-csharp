using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>What about an element a selector reads, so that a change of it can change what the selector matches.</summary>
internal enum FeatureKind : byte
{
    Class,
    Id,
    Attribute,

    /// <summary><c>:empty</c>.</summary>
    Empty,

    /// <summary>A pseudo-class that reads form state, language, direction or a custom state.</summary>
    State,

    /// <summary>Any <c>:has()</c>: what a change of the tree shape is followed through.</summary>
    Has,

    /// <summary><c>+</c>, <c>~</c>, <c>:empty</c> and the positional pseudo-classes: what an element added, removed or moved beside another can change there.</summary>
    Position,
}

/// <summary>
/// The elements whose match of a selector can change, seen from the element whose feature changed (selectors are matched from
/// right to left, so this follows the combinators to the right of the compound that reads the feature). Taken in this order:
/// <see cref="Up"/> (for a feature read inside <c>:has()</c>: the element and its ancestors, and with 2 also the earlier
/// siblings of each), then <see cref="Side"/> (1 the next sibling, 2 the later ones, 3 all of them), then <see cref="Down"/>
/// (1 the children, 2 the whole subtree). All zero is the element itself.
/// A feature read inside <c>:has()</c> may say more about the anchor, the element that holds the <c>:has()</c>: <see cref="Depth"/> is how
/// many levels above the element it is when only child combinators lie between (0 when any), and <see cref="Anchor"/> is an id (<c>#x</c>),
/// a class (<c>.x</c>) or a type name that the anchor's compound requires, or null.
/// <see cref="Cross"/> (a selector with a host form,
/// <c>::slotted()</c> or <c>::part()</c>) takes, after <see cref="Side"/>, everything inside each element reached, its shadow trees
/// and what is slotted there included.
/// </summary>
internal readonly record struct Reach(byte Up, byte Side, byte Down, byte Depth = 0, string? Anchor = null, bool Cross = false)
{
    /// <summary>
    /// For the <see cref="FeatureKind.Position"/> sets: the selector reads the position of another element than its subject, so a sibling
    /// that moves can change what it matches inside that sibling.
    /// For the <see cref="FeatureKind.Has"/> sets: the argument reads something that need not be below or after the anchor (an ancestor
    /// named in a list inside it, state inherited or shared with other elements, a shadow tree), so a change outside the anchor can turn it.
    /// </summary>
    public bool Outside { get; init; }

    /// <summary>Any element of the document.</summary>
    public static readonly Reach Everything = new(3, 0, 0);

    /// <summary>A selector with a host form, <c>::slotted()</c> or <c>::part()</c>: any element, and none at all in a document with no shadow roots when it needs a host.</summary>
    public static readonly Reach Host = new(4, 0, 0);

    public bool IsSelf => Up == 0 && Side == 0 && Down == 0;

    /// <summary>This reach followed by one combinator. The result covers at least every element the two together reach.</summary>
    public Reach Then(ReachStep step)
    {
        if (Up >= 3)
        {
            return this;
        }

        switch (step)
        {
            case ReachStep.Child:
                return this with { Down = Down == 0 ? (byte)1 : (byte)2 };
            case ReachStep.Descendant:
                return this with { Down = 2 };
            default:
                // Siblings of children are children, and siblings of descendants are descendants.
                if (Down != 0)
                {
                    return this;
                }

                byte side = step == ReachStep.AllSiblings || Side == 3 ? (byte)3 : step == ReachStep.Next && Side == 0 ? (byte)1 : (byte)2;
                return this with { Side = side };
        }
    }
}

internal enum ReachStep : byte
{
    Child,
    Descendant,
    Next,
    Later,

    /// <summary>Every sibling: the position an <c>:nth-child(… of S)</c> counts.</summary>
    AllSiblings,
}

/// <summary>The selectors that read one feature and have one <see cref="Reach"/> from it.</summary>
internal sealed class Invalidation(Reach reach, bool quirks)
{
    public readonly Reach Reach = reach;
    // Most features (a class name read by one rule) have one selector.
    public readonly List<RuleSel> Selectors = new(1);
    private RuleIndex? _index;

    // Parts of this set asked for by name, with the index each has made. A page changes in the same few ways again and again.
    private const int MaxParts = 32;
    private List<Invalidation>? _parts;
    private PivotNames? _pivots;
    private bool _pivotsFound;

    /// <summary>For position selectors that read another element than their subject: see <see cref="ElementNames.Pivots"/>.</summary>
    public PivotNames? Pivots
    {
        get
        {
            lock (Selectors)
            {
                if (!_pivotsFound)
                {
                    (_pivots, _pivotsFound) = (ElementNames.Pivots(Selectors), true);
                }

                return _pivots;
            }
        }
    }

    private TurnProbes?[]? _probes;

    /// <summary>See <see cref="TurnProbes"/>; made on first use.</summary>
    public TurnProbes Probes(TurnCause cause)
    {
        lock (Selectors)
        {
            _probes ??= new TurnProbes?[3];
            return _probes[(int)cause] ??= new TurnProbes(this, cause, quirks);
        }
    }

    /// <summary>The set of these selectors, which are some of this one's in this one's order: the same object for the same selectors.</summary>
    public Invalidation Part(ReadOnlySpan<RuleSel> wanted)
    {
        lock (Selectors)
        {
            _parts ??= [];
            foreach (Invalidation part in _parts)
            {
                if (wanted.SequenceEqual(CollectionsMarshal.AsSpan(part.Selectors)))
                {
                    return part;
                }
            }

            if (_parts.Count == MaxParts)
            {
                _parts.Clear();
            }

            var made = new Invalidation(Reach, quirks);
            made.Selectors.Capacity = wanted.Length;
            made.Selectors.AddRange(wanted);
            _parts.Add(made);
            return made;
        }
    }

    /// <summary>The selectors keyed by their subject compound, so that only elements that could match one are compared. Built on first use.</summary>
    public RuleIndex Index
    {
        get
        {
            if (_index is { } built)
            {
                return built;
            }

            var index = new RuleIndex(quirks);
            foreach (RuleSel rs in Selectors)
            {
                index.AddSelector(rs, rs.Rule.Selectors!.GetKey(rs.Sel));
            }

            return _index = index;
        }
    }
}

/// <summary>
/// The invalidation sets of a rule database: for every class, id, attribute name and pseudo-class that selectors read, which
/// selectors read it and how far from the changed element their subjects can be. Elements and pseudo-element selectors are
/// kept apart. The sets are made and kept by the sheet (<see cref="InvalidationPart"/>), so a gather that brings a sheet reads that
/// sheet's rules alone; the database only puts together, for each feature asked about, what its sheets list for it.
/// </summary>
internal sealed class InvalidationMap
{
    // Names come from documents, so what is remembered about them is held to a size.
    private const int MaxRemembered = 8192;

    private readonly RuleDatabase _db;
    private readonly Dictionary<FeatureKey, IReadOnlyList<Invalidation>> _found;

    public InvalidationMap(RuleDatabase db)
        : this(db, [])
    {
    }

    private InvalidationMap(RuleDatabase db, Dictionary<FeatureKey, IReadOnlyList<Invalidation>> found)
    {
        _db = db;
        _found = found;
    }

    /// <summary>The map of a database that holds the same rules as this one's: the same lists, which neither changes.</summary>
    public InvalidationMap For(RuleDatabase db) => new(db, _found);

    public IReadOnlyList<Invalidation> Get(FeatureKind kind, string name, bool pseudo)
    {
        var key = new FeatureKey(kind, name, pseudo);
        lock (_found)
        {
            if (!_found.TryGetValue(key, out IReadOnlyList<Invalidation>? sets))
            {
                if (_found.Count >= MaxRemembered)
                {
                    _found.Clear();
                }

                _found[key] = sets = Gather(key);
            }

            return sets;
        }
    }

    // One set for each reach, as the sheets together list it. A set that one sheet alone has is that sheet's, with the index made for it.
    private IReadOnlyList<Invalidation> Gather(FeatureKey key)
    {
        IReadOnlyList<Invalidation>? only = null;
        List<Invalidation>? all = null;
        Dictionary<Reach, int>? places = null;
        HashSet<Invalidation>? own = null;

        void Take(InvalidationPart part)
        {
            if (part.Get(key, _db) is not { } sets)
            {
                return;
            }

            if (only is null)
            {
                only = sets;
                return;
            }

            if (all is null)
            {
                all = [.. only];
                places = [];
                for (int i = 0; i < all.Count; i++)
                {
                    places[all[i].Reach] = i;
                }

                own = [];
            }

            foreach (Invalidation set in sets)
            {
                if (!places!.TryGetValue(set.Reach, out int at))
                {
                    places[set.Reach] = all.Count;
                    all.Add(set);
                    continue;
                }

                if (!own!.Contains(all[at]))
                {
                    var merged = new Invalidation(set.Reach, _db.Quirks);
                    merged.Selectors.AddRange(all[at].Selectors);
                    own.Add(all[at] = merged);
                }

                all[at].Selectors.AddRange(set.Selectors);
            }
        }

        if (_db.Shared is { } shared)
        {
            Take(shared.OwnInvalidation);
        }
        else if (_db.Segments.Count == 0)
        {
            Take(_db.OwnInvalidation);
        }

        foreach (GatherSegment s in _db.Segments)
        {
            Take(s.Invalidation(_db.Quirks));
        }

        return all ?? only ?? [];
    }

    /// <summary>The name of the <see cref="FeatureKind.State"/> entry for <c>:state()</c> and <c>:defined</c>; the other state pseudo-classes, <c>:lang()</c> and <c>:dir()</c> have the empty name.</summary>
    public const string CustomStates = "custom";

    /// <summary>The <see cref="FeatureKind.State"/> entry that lists again the selectors reading validity, the one state of a form or fieldset that its content changes.</summary>
    public const string Validity = "validity";

    /// <summary>The <see cref="FeatureKind.State"/> entry that lists again the selectors reading <c>:default</c>.</summary>
    public const string Default = "default";
}

/// <summary>A feature that selectors read, of elements or of pseudo-elements.</summary>
internal readonly record struct FeatureKey(FeatureKind Kind, string Name, bool Pseudo);

/// <summary>
/// What the rules of one sheet list in an <see cref="InvalidationMap"/>. It comes in two halves, each made the first time it is
/// asked for: that of classes, ids and attribute names, which takes every selector, and that of <c>:empty</c>, state
/// pseudo-classes, <c>:has()</c> and positions among siblings, which only the selectors using one take and which a change of the
/// tree alone asks for. A half is not written after it is made.
/// </summary>
internal sealed class InvalidationPart
{
    private const SelectorDependencies TreeDeps =
        SelectorDependencies.Has | SelectorDependencies.Empty | SelectorDependencies.FormState | SelectorDependencies.HostState | SelectorDependencies.LangOrDir | SelectorDependencies.CustomState | PositionDeps;

    // State that a change elsewhere in the tree can alter: a disabled fieldset, a radio group, a default button, an inherited language.
    private const SelectorDependencies OutsideDeps =
        SelectorDependencies.FormState | SelectorDependencies.HostState | SelectorDependencies.LangOrDir | SelectorDependencies.CustomState;

    private const SelectorDependencies PositionDeps = SelectorDependencies.Structural | SelectorDependencies.SiblingCombinator | SelectorDependencies.Empty;

    private readonly bool _quirks;
    private readonly IReadOnlyList<StyleRule> _rules;
    private Half? _names;
    private Half? _tree;

    // The features of the selector being added, so that each (feature, reach) lists it once.
    private readonly HashSet<(FeatureKind Kind, string Name, Reach Reach)> _found = [];

    public InvalidationPart(IReadOnlyList<StyleRule> rules, bool quirks)
    {
        _rules = rules;
        _quirks = quirks;
    }

    // A selector listed for a feature. The listings of one feature are chained, the last added first. Selector.Rule is null once the
    // rule is gone.
    private struct Listing
    {
        public RuleSel Selector;
        public int Reach;
        public int Next;
    }

    // Most features (a class name read by one rule) have one selector, so nothing is made for a feature until it is asked about.
    private sealed class Half
    {
        public required Dictionary<FeatureKey, int> Last;
        public required List<Listing> Listings;
        public required List<Reach> Reaches;
        public required Dictionary<Reach, int> ReachIds;
        public int Gone;

        // The sets made so far, kept for their indexes.
        public readonly Dictionary<FeatureKey, List<Invalidation>> Made = [];

        public void Add(FeatureKey key, Reach reach, RuleSel selector)
        {
            if (!ReachIds.TryGetValue(reach, out int id))
            {
                ReachIds[reach] = id = Reaches.Count;
                Reaches.Add(reach);
            }

            ref int last = ref CollectionsMarshal.GetValueRefOrAddDefault(Last, key, out bool exists);
            Listings.Add(new Listing { Selector = selector, Reach = id, Next = exists ? last : -1 });
            last = Listings.Count - 1;
        }
    }

    /// <summary>The sets listed for a feature, or null. <paramref name="asking"/> counts the rules read to answer.</summary>
    public List<Invalidation>? Get(FeatureKey key, RuleDatabase asking)
    {
        lock (_found)
        {
            Half half = key.Kind is FeatureKind.Class or FeatureKind.Id or FeatureKind.Attribute
                ? _names ??= Build(names: true, asking)
                : _tree ??= Build(names: false, asking);
            if (half.Made.TryGetValue(key, out List<Invalidation>? made))
            {
                return made;
            }

            if (!half.Last.TryGetValue(key, out int at))
            {
                return null;
            }

            // The chain runs from the last added to the first; the sets list theirs in the order of the rules.
            int count = 0;
            for (int i = at; i >= 0; i = half.Listings[i].Next)
            {
                count++;
            }

            var chain = new int[count];
            for (int i = count - 1; i >= 0; i--, at = half.Listings[at].Next)
            {
                chain[i] = at;
            }

            var sets = new List<Invalidation>(1);
            var byReach = new Dictionary<int, Invalidation>();
            foreach (int next in chain)
            {
                Listing listing = half.Listings[next];
                if (listing.Selector.Rule is null)
                {
                    continue;
                }

                if (!byReach.TryGetValue(listing.Reach, out Invalidation? set))
                {
                    byReach[listing.Reach] = set = new Invalidation(half.Reaches[listing.Reach], _quirks);
                    sets.Add(set);

                    // Nearly always a feature has one reach.
                    if (sets.Count == 1)
                    {
                        set.Selectors.Capacity = count;
                    }
                }

                set.Selectors.Add(listing.Selector);
            }

            // An entry no selector is left in would still say that its feature is read.
            if (sets.Count == 0)
            {
                return null;
            }

            return half.Made[key] = sets;
        }
    }

    private Half Build(bool names, RuleDatabase asking)
    {
        var half = new Half { Last = [], Listings = [], Reaches = [], ReachIds = [] };
        Add(half, _rules, names, asking);
        return half;
    }

    private void Add(Half half, IEnumerable<StyleRule> rules, bool names, RuleDatabase asking)
    {
        var steps = new List<ReachStep>();
        var features = new List<Feature>();
        foreach (StyleRule rule in rules)
        {
            foreach ((RuleSel rs, bool pseudo, FeatureKind kind, string name, Reach reach) in Features(rule, names, steps, features, asking))
            {
                half.Add(new FeatureKey(kind, name, pseudo), reach, rs);
            }
        }
    }

    private readonly record struct Feature(RuleSel Selector, bool Pseudo, FeatureKind Kind, string Name, Reach Reach);

    // The features one half of the map lists the selectors of a rule under.
    // The list is the caller's, filled again for every rule: a map is made from tens of thousands of them.
    private List<Feature> Features(StyleRule rule, bool names, List<ReachStep> steps, List<Feature> into, RuleDatabase asking)
    {
        into.Clear();
        asking.RulesMapped++;
        SelectorList list = rule.Selectors!;
        if (!names && (list.Dependencies & TreeDeps) == 0)
        {
            return into;
        }

        for (int i = 0; i < list.Count; i++)
        {
            _found.Clear();
            steps.Clear();
            Walk(list.Items[i], steps, false, null, null);
            if (!names && (list.Items[i].Deps & PositionDeps) != 0)
            {
                _found.Add((FeatureKind.Position, string.Empty, Reach.Everything with { Outside = ElementNames.ReadsPositionsElsewhere(list.Items[i]) }));
            }

            if (_found.Count == 0)
            {
                continue;
            }

            var rs = new RuleSel(rule, i, list.GetSpecificity(i));
            bool pseudo = list.HasPseudoElement(i);
            foreach ((FeatureKind kind, string name, Reach reach) in _found)
            {
                if (names == kind is FeatureKind.Class or FeatureKind.Id or FeatureKind.Attribute)
                {
                    into.Add(new Feature(rs, pseudo, kind, name, reach));
                }
            }
        }

        return into;
    }

    /// <summary>
    /// The part of a sheet that differs from this one's by the leaving and coming rules: the halves made here are copied and
    /// changed where those rules are listed, so that an edit of a rule does not read every rule of the sheet again. Null when
    /// nothing was made here, or most of it would be of no use.
    /// </summary>
    public InvalidationPart? Derive(IReadOnlyList<StyleRule> rules, IReadOnlySet<StyleRule> leaving, StyleRule[] coming, Dictionary<StyleRule, StyleRule> replaced, RuleDatabase asking)
    {
        lock (_found)
        {
            var derived = new InvalidationPart(rules, _quirks);
            derived._names = derived.Changed(_names, true, leaving, coming, replaced, asking);
            derived._tree = derived.Changed(_tree, false, leaving, coming, replaced, asking);
            return derived._names is null && derived._tree is null ? null : derived;
        }
    }

    private Half? Changed(Half? from, bool names, IReadOnlySet<StyleRule> leaving, StyleRule[] coming, Dictionary<StyleRule, StyleRule> replaced, RuleDatabase asking)
    {
        if (from is null || 2 * from.Gone > from.Listings.Count)
        {
            return null;
        }

        var listings = new List<Listing>(from.Listings.Count + coming.Length);
        listings.AddRange(from.Listings);
        var half = new Half { Last = new(from.Last), Listings = listings, Reaches = [.. from.Reaches], ReachIds = new(from.ReachIds), Gone = from.Gone };
        Span<Listing> all = CollectionsMarshal.AsSpan(listings);
        foreach (ref Listing listing in all)
        {
            if (listing.Selector.Rule is not { } rule)
            {
                continue;
            }

            if (leaving.Contains(rule))
            {
                listing.Selector = default;
                half.Gone++;
            }
            else if (replaced.TryGetValue(rule, out StyleRule? now))
            {
                listing.Selector = listing.Selector with { Rule = now };
            }
        }

        Add(half, coming, names, asking);
        return half;
    }

    // Records the features of a complex selector. "after" holds the combinators between this selector's subject and the subject of
    // the rule's selector (for a list nested in :is() and the like). The recursion follows selector nesting, which the parser bounds.
    private void Walk(ComplexSelector s, List<ReachStep> after, bool scoped, Reach? wide, string? subject)
    {
        scoped |= s.HasHostForm;
        bool anywhere = false;
        foreach (Compound k in s.Compounds)
        {
            scoped |= k.Slotted is not null || k.Part is not null;
        }

        foreach (Combinator c in s.Combs)
        {
            anywhere |= c == Combinator.Column;
        }

        bool cross = scoped && !anywhere && wide is null;
        Reach? fixedReach = cross ? null : scoped ? Reach.Host : anywhere ? Reach.Everything : wide;
        for (int i = 0; i < s.Compounds.Length; i++)
        {
            Reach followed = default;
            for (int j = i; j < s.Combs.Length; j++)
            {
                followed = followed.Then(StepOf(s.Combs[j]));
            }

            Reach reach = fixedReach ?? Follow(followed, after) with { Cross = cross };

            // The path as a list is only needed by a selector with arguments of its own.
            List<ReachStep>? steps = null;
            foreach (Simple part in s.Compounds[i].Parts)
            {
                Add(part, reach);
                if (part.Sub is null)
                {
                    continue;
                }

                if (steps is null)
                {
                    steps = [];
                    for (int j = i; j < s.Combs.Length; j++)
                    {
                        steps.Add(StepOf(s.Combs[j]));
                    }

                    steps.AddRange(after);
                }

                if (part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has)
                {
                    WalkHas(part.Sub, steps, cross ? Reach.Host : fixedReach, AnchorAt(s, i, subject));
                    continue;
                }

                List<ReachStep> nested = part.Kind == SimpleKind.Nth ? [ReachStep.AllSiblings, .. steps] : steps;
                // Any other argument (:has-slotted() and its like) is matched against elements that are not on the combinator path.
                Reach? below = part.Kind is SimpleKind.Logical or SimpleKind.Nth || part.Scope != ScopeKind.None ? fixedReach : Reach.Everything;
                foreach (ComplexSelector item in part.Sub.Items)
                {
                    // An argument of :is(), :where() or :not() is matched against the element of this compound, so what the compound
                    // requires holds for the argument's subject too.
                    Walk(item, nested, scoped, below, part.Kind == SimpleKind.Logical ? AnchorAt(s, i, subject) : null);
                }
            }
        }
    }

    // A feature read inside :has() belongs to an element below (or beside) the anchor, so the anchor is looked for upward first.
    private void WalkHas(SelectorList relative, List<ReachStep> after, Reach? fixedReach, string? anchor)
    {
        // Only a leading + or ~ puts the anchor beside what the argument reads. A sibling combinator further on relates two elements
        // below (or beside) the same anchor, so it does not move the anchor off the ancestors of either.
        bool sideways = false;
        foreach (ComplexSelector rel in relative.Items)
        {
            sideways |= rel.Leading is Combinator.NextSibling or Combinator.SubsequentSibling;
        }

        Reach reach = fixedReach ?? Follow(new Reach(sideways ? (byte)2 : (byte)1, 0, 0, 0, anchor), after);
        bool outside = fixedReach is not null;

        // A nested list with combinators of its own reads elements that need not be inside what the anchor reaches.
        var pending = new Stack<(SelectorList List, bool Anywhere)>();
        pending.Push((relative, false));
        while (pending.Count > 0)
        {
            (SelectorList list, bool anywhere) = pending.Pop();
            foreach (ComplexSelector c in list.Items)
            {
                bool wide = anywhere || (!ReferenceEquals(list, relative) && c.Compounds.Length > 1);
                // An argument after the anchor counts siblings that come before the anchor too (:nth-child, :only-of-type), and one
                // of those can come or go without being below or after it (Selectors 4 section 14).
                outside |= wide || (c.Deps & OutsideDeps) != 0 || (sideways && (c.Deps & SelectorDependencies.Structural) != 0);
                // With only child combinators between, the anchor of a feature is a known number of levels up.
                bool counted = fixedReach is null && !sideways && ReferenceEquals(list, relative) && c.Leading is Combinator.Child;
                for (int i = 0; i < c.Compounds.Length; i++)
                {
                    Compound k = c.Compounds[i];
                    counted &= i == 0 || (c.Combs[i - 1] == Combinator.Child && i < 255);
                    Reach at = counted ? Follow(new Reach(1, 0, 0, (byte)(i + 1), anchor), after) : reach;
                    foreach (Simple part in k.Parts)
                    {
                        Add(part, wide ? Reach.Everything : at);
                        if (part.Sub is not null)
                        {
                            // Positions counted "of S" shift for the siblings of what changed, which may lie outside the anchor's reach.
                            pending.Push((part.Sub, wide || part.Kind == SimpleKind.Nth));
                        }
                    }
                }
            }
        }

        _found.Add((FeatureKind.Has, string.Empty, reach with { Outside = outside }));
    }

    // What compound i of a selector requires of its element, the subject's compound of an argument also what the compound around it does.
    private static string? AnchorAt(ComplexSelector s, int i, string? subject) =>
        i == s.Compounds.Length - 1 ? Stronger(AnchorOf(s.Compounds[i]), subject) : AnchorOf(s.Compounds[i]);

    // An id says more than a class, and a class more than a type.
    private static string? Stronger(string? a, string? b)
    {
        static int Rank(string? x) => x is null ? 0 : x[0] == '#' ? 3 : x[0] == '.' ? 2 : 1;
        return Rank(b) > Rank(a) ? b : a;
    }

    // What the element that holds a :has() must be for its compound to match: its id, else a class, else its type. An :is() or
    // :where() of one selector requires what that selector's subject does.
    private static string? AnchorOf(Compound k)
    {
        string? found = null;
        foreach (Simple s in k.Parts)
        {
            if (s.Kind == SimpleKind.Id)
            {
                return "#" + s.Name;
            }

            if (s.Kind == SimpleKind.Class)
            {
                found = "." + s.Name;
            }
            else if (s.Kind == SimpleKind.Type && s.Name != "*")
            {
                found ??= s.Name;
            }
            else if (s.Kind == SimpleKind.Logical && s.Logical is LogicalKind.Is or LogicalKind.Where && s.Sub is { Items: [{ Invalid: false, Compounds.Length: > 0 } only] })
            {
                found = Stronger(found, AnchorOf(only.Compounds[^1]));
            }
        }

        return found;
    }

    private void Add(Simple s, Reach reach)
    {
        switch (s.Kind)
        {
            case SimpleKind.Class:
                _found.Add((FeatureKind.Class, s.LowerName, reach));
                break;
            case SimpleKind.Id:
                _found.Add((FeatureKind.Id, s.LowerName, reach));
                break;
            case SimpleKind.Attribute:
                _found.Add((FeatureKind.Attribute, s.LowerName, reach));
                break;
            case SimpleKind.PseudoClass when s.Pseudo is PseudoKind.Link or PseudoKind.AnyLink or PseudoKind.Visited:
                _found.Add((FeatureKind.Attribute, "href", reach));
                break;
            case SimpleKind.PseudoClass when s.Pseudo == PseudoKind.Empty:
                _found.Add((FeatureKind.Empty, string.Empty, reach));
                break;
            case SimpleKind.PseudoClass or SimpleKind.Lang or SimpleKind.Dir
                when (s.Deps & (SelectorDependencies.FormState | SelectorDependencies.HostState | SelectorDependencies.LangOrDir | SelectorDependencies.CustomState)) != 0:
                // Custom states are listed apart: a change of one is a change of its element alone.
                if ((s.Deps & (SelectorDependencies.FormState | SelectorDependencies.HostState | SelectorDependencies.LangOrDir)) != 0)
                {
                    _found.Add((FeatureKind.State, string.Empty, reach));
                    if (s.Kind == SimpleKind.PseudoClass && s.Pseudo is PseudoKind.Valid or PseudoKind.Invalid or PseudoKind.UserValid or PseudoKind.UserInvalid)
                    {
                        _found.Add((FeatureKind.State, InvalidationMap.Validity, reach));
                    }
                    else if (s.Kind == SimpleKind.PseudoClass && s.Pseudo == PseudoKind.Default)
                    {
                        _found.Add((FeatureKind.State, InvalidationMap.Default, reach));
                    }
                }

                if ((s.Deps & SelectorDependencies.CustomState) != 0)
                {
                    _found.Add((FeatureKind.State, InvalidationMap.CustomStates, reach));
                }

                break;
        }
    }

    private static Reach Follow(Reach reach, List<ReachStep> steps)
    {
        foreach (ReachStep s in steps)
        {
            reach = reach.Then(s);
        }

        return reach;
    }

    private static ReachStep StepOf(Combinator c) => c switch
    {
        Combinator.Child => ReachStep.Child,
        Combinator.NextSibling => ReachStep.Next,
        Combinator.SubsequentSibling => ReachStep.Later,
        _ => ReachStep.Descendant,
    };
}

/// <summary>See <see cref="InvalidationPlan.Resolve"/>.</summary>
internal delegate IEnumerable<(List<int> Pivots, List<Invalidation> Sets)> Narrowing(Reach reach, List<int> pivots, List<Invalidation> sets);

/// <summary>
/// What one restyle has to compare: for each <see cref="Reach"/>, the changed elements it is followed from and the invalidation
/// sets to match where it leads. Sets that share a reach share one walk of the tree.
/// </summary>
internal sealed class InvalidationPlan
{
    private readonly Dictionary<Reach, (List<int> Origins, List<Invalidation> Sets)> _groups = [];

    public bool IsEmpty => _groups.Count == 0;

    /// <summary>Follows the sets from one element (an index of the new document).</summary>
    public void Add(IReadOnlyList<Invalidation> sets, int origin)
    {
        foreach (Invalidation set in sets)
        {
            List<int> origins = Group(set.Reach, set);
            if (origins.Count == 0 || origins[^1] != origin)
            {
                origins.Add(origin);
            }
        }
    }

    /// <summary>
    /// Follows the sets from many elements, once each for its reach: the same as <see cref="Add"/> for each element, without looking up
    /// each set's group again for every one. The sets have different reaches.
    /// </summary>
    public void AddFromAll(IReadOnlyList<Invalidation> sets, List<int> origins)
    {
        foreach (Invalidation set in sets)
        {
            AddFromAll(set, origins);
        }
    }

    /// <summary>Follows one set from many elements.</summary>
    public void AddFromAll(Invalidation set, List<int> origins) => Group(set.Reach, set).AddRange(origins);

    /// <summary>Compares the sets for every element of the document.</summary>
    public void AddEverywhere(IReadOnlyList<Invalidation> sets)
    {
        foreach (Invalidation set in sets)
        {
            Group(set.Reach == Reach.Host || set.Reach.Cross ? Reach.Host : Reach.Everything, set);
        }
    }

    private List<int> Group(Reach reach, Invalidation set)
    {
        if (!_groups.TryGetValue(reach, out (List<int> Origins, List<Invalidation> Sets) g))
        {
            _groups[reach] = g = ([], []);
        }

        if (!g.Sets.Contains(set))
        {
            g.Sets.Add(set);
        }

        return g.Origins;
    }

    /// <summary>
    /// The elements each group of sets has to be compared for. A change to an element itself is left out: the caller restyles the
    /// changed elements anyway (but the elements a state change was traced to are compared). Combinators stay inside a node tree, so
    /// the walks hold with shadow roots too; the selectors that cross into another tree have <see cref="Reach.Host"/>.
    /// </summary>
    /// <param name="doc">The new document.</param>
    /// <param name="shadow">Whether either document has shadow roots.</param>
    /// <param name="turned">
    /// Narrows the sets and the elements they are followed from to what the change can have turned, for a reach that leads away from those.
    /// </param>
    /// <param name="ct">Stops the walk.</param>
    public IEnumerable<(IEnumerable<Node> Elements, List<Invalidation> Sets)> Resolve(Document doc, bool shadow, Narrowing? turned, CancellationToken ct)
    {
        // Many groups start from the same elements and differ only in their anchor, so the walk up is made once for them.
        var climbed = new Dictionary<(bool Sideways, byte Depth, bool Outside), Climb>();
        AnchorNames? anchorNames = null;
        // The walks mark what they took here, so that none of them makes a set of its own for every group.
        var marks = (First: new NodeMarks(doc.NodeCount), Second: new NodeMarks(doc.NodeCount));
        foreach ((Reach reach, (List<int> origins, List<Invalidation> sets)) in _groups)
        {
            ct.ThrowIfCancellationRequested();
            if ((reach == Reach.Host || reach.Cross) && !shadow)
            {
                continue;
            }

            if (reach.Up >= 3)
            {
                yield return (DocumentStyles.AllElements(doc), sets);
            }
            else
            {
                if (reach.Up != 0 && reach.Anchor is not null)
                {
                    anchorNames ??= new AnchorNames(_groups.Keys);
                }

                List<int> from = Pivots(doc, reach, origins, climbed, anchorNames, marks);
                if (turned is not null && !reach.Cross && (reach.Side != 0 || reach.Down != 0))
                {
                    foreach ((List<int> pivots, List<Invalidation> narrowed) in turned(reach, from, sets))
                    {
                        yield return (Nodes(doc, Spread(doc, reach, pivots, marks)), narrowed);
                    }
                }
                else
                {
                    yield return (Nodes(doc, Spread(doc, reach, from, marks)), sets);
                }
            }
        }
    }

    // The elements the reach's feature can have been read on: the origins, or the elements above them that hold a :has().
    private static List<int> Pivots(Document doc, Reach reach, List<int> origins, Dictionary<(bool Sideways, byte Depth, bool Outside), Climb> climbed, AnchorNames? anchorNames, (NodeMarks First, NodeMarks Second) marks)
    {
        Arena a = doc.Arena;
        List<int> from;
        if (reach.Up == 0)
        {
            from = Elements(doc, origins, marks.First);
        }
        else
        {
            (bool, byte, bool) up = (reach.Up == 2, reach.Depth, reach.Outside);
            if (!climbed.TryGetValue(up, out Climb? climb) || !SameOrigins(climb.Origins, origins))
            {
                climbed[up] = climb = new Climb(origins, Anchors(a, Elements(doc, origins, marks.First), reach.Up == 2, reach.Depth, marks));
            }

            from = reach.Anchor is { } anchor ? (climb.Named ??= anchorNames!.Split(doc, climb.Anchors))[anchor] : climb.Anchors;
        }

        return from;
    }

    // Where the reach leads from those.
    private static List<int> Spread(Document doc, Reach reach, List<int> from, (NodeMarks First, NodeMarks Second) marks)
    {
        Arena a = doc.Arena;
        if (reach.Side != 0)
        {
            from = Siblings(a, from, reach.Side, marks);
        }

        if (reach.Cross)
        {
            from = Inside(doc, from);
        }
        else if (reach.Down != 0)
        {
            from = Below(a, from, reach.Down == 2, marks.First);
        }

        return from;
    }

    private static IEnumerable<Node> Nodes(Document doc, List<int> indices)
    {
        foreach (int i in indices)
        {
            yield return new Node(doc, i);
        }
    }

    // The elements among the origins, each once.
    private static List<int> Elements(Document doc, List<int> origins, NodeMarks seen)
    {
        var from = new List<int>(origins.Count);
        seen.Clear();
        foreach (int o in origins)
        {
            if (o >= 0 && o < doc.NodeCount && doc.Arena.Kind[o] == (byte)NodeKind.Element && seen.Add(o))
            {
                from.Add(o);
            }
        }

        return from;
    }

    private static bool SameOrigins(List<int> a, List<int> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    // Each element with all inside it: its children, its shadow tree and, for a slot, what is assigned to it.
    private static List<int> Inside(Document doc, List<int> from)
    {
        Arena a = doc.Arena;
        var result = new List<int>();
        var found = new HashSet<int>();
        var stack = new Stack<int>(from);
        while (stack.TryPop(out int n))
        {
            if (!found.Add(n))
            {
                continue;
            }

            if (a.Kind[n] == (byte)NodeKind.Element)
            {
                result.Add(n);
                int root = a.Aux[n];
                if (root >= 0 && a.Kind[root] == (byte)NodeKind.ShadowRoot)
                {
                    stack.Push(root);
                }

                for (int c = doc.Shadow.FlatFirstChild(a, n); c >= 0; c = doc.Shadow.FlatNextSibling(a, c))
                {
                    stack.Push(c);
                }
            }

            for (int c = a.First[n]; c >= 0; c = a.Next[c])
            {
                stack.Push(c);
            }
        }

        return result;
    }

    // The elements one walk up found, told apart by anchor name once for all the groups that start from them.
    private sealed class Climb(List<int> origins, List<int> anchors)
    {
        public readonly List<int> Origins = origins;
        public readonly List<int> Anchors = anchors;
        public Dictionary<string, List<int>>? Named;
    }

    // The names the groups ask their anchors to have: "#id", ".class" or an element name, matched without ASCII case (quirks mode), which
    // only ever takes an anchor too many.
    private sealed class AnchorNames
    {
        private readonly Dictionary<string, string> _ids = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _classes = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _elements = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _all = new(StringComparer.Ordinal);

        public AnchorNames(IEnumerable<Reach> reaches)
        {
            foreach (Reach reach in reaches)
            {
                if (reach.Anchor is { } anchor && _all.Add(anchor))
                {
                    Dictionary<string, string> kind = anchor[0] switch { '#' => _ids, '.' => _classes, _ => _elements };
                    kind.TryAdd(anchor[0] is '#' or '.' ? anchor[1..] : anchor, anchor);
                }
            }

            // From every class anchor, not from the keys above: those also take for one names that differ in the case of letters outside
            // ASCII, which the hash keeps apart.
            foreach (string anchor in _all)
            {
                if (anchor[0] != '.')
                {
                    continue;
                }

                uint hash = 0;
                foreach (char c in anchor.AsSpan(1))
                {
                    hash = Mix(hash, c);
                }

                _classFilter[(int)(hash >> 24)] = true;
            }
        }

        // Most elements asked have none of the class names, and telling so by reading the attribute apart and looking up each token is
        // most of the work. A token whose hash no name has is no name. Folding by one bit keeps names alike that differ in ASCII case.
        private readonly bool[] _classFilter = new bool[256];

        private static uint Mix(uint hash, char c) => (hash + (uint)(c | 0x20)) * 0x9E3779B1;

        private bool MayHaveAClass(ReadOnlySpan<char> value)
        {
            uint hash = 0;
            bool inToken = false;
            foreach (char c in value)
            {
                if (c <= ' ' && c is ' ' or '\t' or '\n' or '\f' or '\r')
                {
                    if (inToken && _classFilter[(int)(hash >> 24)])
                    {
                        return true;
                    }

                    hash = 0;
                    inToken = false;
                }
                else
                {
                    hash = Mix(hash, c);
                    inToken = true;
                }
            }

            return inToken && _classFilter[(int)(hash >> 24)];
        }

        // Element names already looked up, by name atom and namespace: a few slots serve the names a run of elements has.
        private const int NameSlots = 64;
        private long[]? _slotKeys;
        private string?[]? _slotNames;

        private string? Named(Node e) => _elements.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(e.LocalName, out string? anchor) ? anchor : null;

        private string? ElementAnchor(Document doc, Node e)
        {
            Arena a = doc.Arena;
            string? anchor;
            if (a.NodePrefix is not null)
            {
                return Named(e);
            }

            // One more than the atom and namespace, so that an empty slot matches none.
            long key = (((long)a.Name[e.Index] << 8) | a.Ns[e.Index]) + 1;
            int slot = (a.Name[e.Index] + a.Ns[e.Index]) & (NameSlots - 1);
            _slotKeys ??= new long[NameSlots];
            _slotNames ??= new string?[NameSlots];
            if (_slotKeys[slot] == key)
            {
                return _slotNames[slot];
            }

            anchor = Named(e);
            _slotKeys[slot] = key;
            _slotNames[slot] = anchor;
            return anchor;
        }

        // For each anchor name, those of the elements that have it, in the order given.
        public Dictionary<string, List<int>> Split(Document doc, List<int> elements)
        {
            var named = new Dictionary<string, List<int>>(_all.Count, StringComparer.Ordinal);
            foreach (string anchor in _all)
            {
                // Names that differ in case alone share one list.
                Dictionary<string, string> kind = anchor[0] switch { '#' => _ids, '.' => _classes, _ => _elements };
                string first = kind[anchor[0] is '#' or '.' ? anchor[1..] : anchor];
                if (!named.TryGetValue(first, out List<int>? list))
                {
                    named[first] = list = [];
                }

                named[anchor] = list;
            }

            var ids = _ids.GetAlternateLookup<ReadOnlySpan<char>>();
            var classes = _classes.GetAlternateLookup<ReadOnlySpan<char>>();
            // The slots are of one document's atoms.
            _slotKeys?.AsSpan().Clear();
            foreach (int i in elements)
            {
                RestyleWork.AnchorsAsked++;
                var e = new Node(doc, i);
                if (_ids.Count > 0 && e.FindAttr(N.Id) is int id && id >= 0 && ids.TryGetValue(e.AttrValue(id), out string? byId))
                {
                    named[byId].Add(i);
                }

                if (_elements.Count > 0 && ElementAnchor(doc, e) is { } byName)
                {
                    named[byName].Add(i);
                }

                if (_classes.Count > 0 && e.FindAttr(N.Class) is int at && at >= 0)
                {
                    ReadOnlySpan<char> value = e.AttrValue(at);
                    if (!MayHaveAClass(value))
                    {
                        continue;
                    }

                    RestyleWork.AnchorClassesRead++;
                    foreach (ReadOnlySpan<char> own in new ClassList(value))
                    {
                        if (classes.TryGetValue(own, out string? byClass) && named[byClass] is var list && (list.Count == 0 || list[^1] != i))
                        {
                            list.Add(i);
                        }
                    }
                }
            }

            return named;
        }
    }

    // Each element and its ancestors, with their earlier siblings when asked; with a depth, the one ancestor that many levels up.
    private static List<int> Anchors(Arena a, List<int> from, bool sideways, int depth, (NodeMarks Found, NodeMarks Walked) marks)
    {
        var result = new List<int>();
        (NodeMarks found, NodeMarks walked) = marks;
        found.Clear();
        walked.Clear();
        void Take(int i)
        {
            if (a.Kind[i] == (byte)NodeKind.Element && found.Add(i))
            {
                result.Add(i);
            }
        }

        foreach (int o in from)
        {
            if (depth > 0)
            {
                int up = o;
                for (int i = 0; i < depth && up >= 0; i++)
                {
                    up = a.Parent[up];
                }

                if (up >= 0)
                {
                    Take(up);
                }

                continue;
            }

            for (int cur = o; cur >= 0; cur = a.Parent[cur])
            {
                Take(cur);
                if (!walked.Add(cur))
                {
                    break;
                }

                if (sideways)
                {
                    for (int s = a.Prev[cur]; s >= 0; s = a.Prev[s])
                    {
                        RestyleWork.Climbed++;
                        if (a.Kind[s] != (byte)NodeKind.Element)
                        {
                            continue;
                        }

                        // An element already taken had its earlier siblings taken with it. Going on would walk a long list once
                        // from every one of its elements that changed.
                        if (!found.Add(s))
                        {
                            break;
                        }

                        result.Add(s);
                    }
                }
            }
        }

        return result;
    }

    private static List<int> Siblings(Arena a, List<int> from, byte side, (NodeMarks Found, NodeMarks Parents) marks)
    {
        var result = new List<int>();
        (NodeMarks found, NodeMarks parents) = marks;
        found.Clear();
        parents.Clear();
        foreach (int o in from)
        {
            if (side == 3)
            {
                int p = a.Parent[o];
                if (p >= 0 && parents.Add(p))
                {
                    for (int c = a.First[p]; c >= 0; c = a.Next[c])
                    {
                        if (a.Kind[c] == (byte)NodeKind.Element)
                        {
                            result.Add(c);
                        }
                    }
                }

                continue;
            }

            for (int s = a.Next[o]; s >= 0; s = a.Next[s])
            {
                if (a.Kind[s] != (byte)NodeKind.Element)
                {
                    continue;
                }

                bool added = found.Add(s);
                if (added)
                {
                    result.Add(s);
                }

                // An element already taken was taken by a walk that went on to the end.
                if (side == 1 || !added)
                {
                    break;
                }
            }
        }

        return result;
    }

    private static List<int> Below(Arena a, List<int> from, bool subtree, NodeMarks found)
    {
        var result = new List<int>();
        found.Clear();
        var stack = new Stack<int>();
        foreach (int o in from)
        {
            stack.Push(o);
            while (stack.Count > 0)
            {
                for (int c = a.First[stack.Pop()]; c >= 0; c = a.Next[c])
                {
                    if (a.Kind[c] == (byte)NodeKind.Element && found.Add(c))
                    {
                        result.Add(c);
                        if (subtree)
                        {
                            stack.Push(c);
                        }
                    }
                }
            }
        }

        return result;
    }
}

// A set of node indices of one document, a bit for each node: far smaller than a hash set where a walk takes much of the page, and
// used again by the next walk.
internal readonly struct NodeMarks(int nodes)
{
    private readonly ulong[] _bits = new ulong[(nodes + 63) >> 6];

    public bool Add(int node)
    {
        ref ulong word = ref _bits[node >> 6];
        ulong bit = 1UL << node;
        if ((word & bit) != 0)
        {
            return false;
        }

        word |= bit;
        return true;
    }

    public void Clear() => Array.Clear(_bits);
}
