using System;
using System.Collections.Generic;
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
/// kept apart. A database is gathered again after every style sheet change, so the sets come in two halves, each built the first
/// time it is asked for: those of classes, ids and attribute names, which take every selector, and those of <c>:empty</c>, state
/// pseudo-classes, <c>:has()</c> and positions among siblings, which only the selectors using one take and which a change of the tree alone asks for.
/// </summary>
internal sealed class InvalidationMap
{
    private const SelectorDependencies TreeDeps =
        SelectorDependencies.Has | SelectorDependencies.Empty | SelectorDependencies.FormState | SelectorDependencies.HostState | SelectorDependencies.LangOrDir | SelectorDependencies.CustomState | PositionDeps;

    private const SelectorDependencies PositionDeps = SelectorDependencies.Structural | SelectorDependencies.SiblingCombinator | SelectorDependencies.Empty;

    private readonly bool _quirks;
    private readonly RuleDatabase _db;
    private Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>>? _names;
    private Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>>? _tree;

    // The features of the selector being added, so that each (feature, reach) lists it once.
    private readonly HashSet<(FeatureKind Kind, string Name, Reach Reach)> _found = [];

    public InvalidationMap(RuleDatabase db)
    {
        _db = db;
        _quirks = db.Quirks;
    }

    private Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>> Build(bool names)
    {
        var map = new Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>>();
        var steps = new List<ReachStep>();
        var features = new List<Feature>();
        foreach (StyleRule rule in _db.Rules)
        {
            foreach ((RuleSel rs, bool pseudo, FeatureKind kind, string name, Reach reach) in Features(rule, names, steps, features))
            {
                Entry(map, kind, name, pseudo, reach).Selectors.Add(rs);
            }
        }

        return map;
    }

    private readonly record struct Feature(RuleSel Selector, bool Pseudo, FeatureKind Kind, string Name, Reach Reach);

    // The features one half of the map lists the selectors of a rule under.
    // The list is the caller's, filled again for every rule: a map is made from tens of thousands of them.
    private List<Feature> Features(StyleRule rule, bool names, List<ReachStep> steps, List<Feature> into)
    {
        into.Clear();
        _db.RulesMapped++;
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
                _found.Add((FeatureKind.Position, string.Empty, Reach.Everything));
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

    /// <summary>The map of a database that holds the same rules as this one's: the same lists, which neither changes.</summary>
    public InvalidationMap For(RuleDatabase db)
    {
        lock (_found)
        {
            return new InvalidationMap(db) { _names = _names ??= Build(names: true), _tree = _tree ??= Build(names: false) };
        }
    }

    /// <summary>
    /// The map of a database that differs from this one's by the leaving and coming rules: the halves built here are copied and
    /// changed where those rules are listed, so that the next change of a class does not read every rule again.
    /// </summary>
    public InvalidationMap Derive(RuleDatabase db, IReadOnlySet<StyleRule> leaving, IEnumerable<StyleRule> coming, Dictionary<StyleRule, StyleRule> replaced)
    {
        var derived = new InvalidationMap(db);
        lock (_found)
        {
            // A restyle reads the earlier map after this one is made, so a half that is missing here would be built from every rule again
            // after each change of the sheets. It is built now, once, and handed on from here.
            _names ??= Build(names: true);
            _tree ??= Build(names: false);
            derived._names = derived.Changed(_names, true, leaving, coming, replaced);
            derived._tree = derived.Changed(_tree, false, leaving, coming, replaced);
        }

        return derived;
    }

    // The earlier map stays as it is: a list of entries, and an entry, is copied before it changes.
    private Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>> Changed(
        Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>> from, bool names, IReadOnlySet<StyleRule> leaving, IEnumerable<StyleRule> coming,
        Dictionary<StyleRule, StyleRule> replaced)
    {
        var map = new Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>>(from);
        var lists = new HashSet<List<Invalidation>>();
        var entries = new HashSet<Invalidation>();
        var emptied = new HashSet<(FeatureKind Kind, string Name, bool Pseudo)>();
        var steps = new List<ReachStep>();
        var features = new List<Feature>();

        Invalidation Own((FeatureKind Kind, string Name, bool Pseudo) key, Reach reach)
        {
            if (!map.TryGetValue(key, out List<Invalidation>? l) || !lists.Contains(l))
            {
                map[key] = l = l is null ? new List<Invalidation>(1) : [.. l];
                lists.Add(l);
            }

            int at = l.Count - 1;
            while (at >= 0 && l[at].Reach != reach)
            {
                at--;
            }

            if (at >= 0 && entries.Contains(l[at]))
            {
                return l[at];
            }

            var copy = new Invalidation(reach, _quirks);
            if (at >= 0)
            {
                copy.Selectors.Capacity = l[at].Selectors.Count + (l[at].Selectors.Count >> 4) + 2;
                copy.Selectors.AddRange(l[at].Selectors);
                l[at] = copy;
            }
            else
            {
                l.Add(copy);
            }

            entries.Add(copy);
            return copy;
        }

        var purged = new HashSet<Invalidation>();
        foreach (StyleRule rule in leaving)
        {
            foreach ((_, bool pseudo, FeatureKind kind, string name, Reach reach) in Features(rule, names, steps, features))
            {
                Invalidation e = Own((kind, name, pseudo), reach);
                if (purged.Add(e))
                {
                    e.Selectors.RemoveAll(x => leaving.Contains(x.Rule));
                    if (e.Selectors.Count == 0)
                    {
                        emptied.Add((kind, name, pseudo));
                    }
                }
            }
        }

        if (replaced.Count > 0)
        {
            var holding = new List<((FeatureKind Kind, string Name, bool Pseudo) Key, Reach Reach)>();
            foreach (((FeatureKind Kind, string Name, bool Pseudo) key, List<Invalidation> l) in map)
            {
                foreach (Invalidation e in l)
                {
                    if (e.Selectors.Exists(x => replaced.ContainsKey(x.Rule)))
                    {
                        holding.Add((key, e.Reach));
                    }
                }
            }

            foreach (((FeatureKind Kind, string Name, bool Pseudo) key, Reach reach) in holding)
            {
                List<RuleSel> selectors = Own(key, reach).Selectors;
                for (int i = 0; i < selectors.Count; i++)
                {
                    if (replaced.TryGetValue(selectors[i].Rule, out StyleRule? now))
                    {
                        selectors[i] = selectors[i] with { Rule = now };
                    }
                }
            }
        }

        foreach (StyleRule rule in coming)
        {
            foreach ((RuleSel rs, bool pseudo, FeatureKind kind, string name, Reach reach) in Features(rule, names, steps, features))
            {
                Own((kind, name, pseudo), reach).Selectors.Add(rs);
            }
        }

        // An entry no selector is left in would still say that its feature is read.
        foreach ((FeatureKind Kind, string Name, bool Pseudo) key in emptied)
        {
            List<Invalidation> l = map[key];
            l.RemoveAll(e => e.Selectors.Count == 0);
            if (l.Count == 0)
            {
                map.Remove(key);
            }
        }

        return map;
    }

    /// <summary>The name of the <see cref="FeatureKind.State"/> entry for <c>:state()</c> and <c>:defined</c>; the other state pseudo-classes, <c>:lang()</c> and <c>:dir()</c> have the empty name.</summary>
    public const string CustomStates = "custom";

    /// <summary>The <see cref="FeatureKind.State"/> entry that lists again the selectors reading validity, the one state of a form or fieldset that its content changes.</summary>
    public const string Validity = "validity";

    /// <summary>The <see cref="FeatureKind.State"/> entry that lists again the selectors reading <c>:default</c>.</summary>
    public const string Default = "default";

    public IReadOnlyList<Invalidation> Get(FeatureKind kind, string name, bool pseudo)
    {
        Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>> map;
        lock (_found)
        {
            map = kind is FeatureKind.Class or FeatureKind.Id or FeatureKind.Attribute ? _names ??= Build(names: true) : _tree ??= Build(names: false);
        }

        return map.TryGetValue((kind, name, pseudo), out List<Invalidation>? l) ? l : [];
    }

    private Invalidation Entry(Dictionary<(FeatureKind Kind, string Name, bool Pseudo), List<Invalidation>> map, FeatureKind kind, string name, bool pseudo, Reach reach)
    {
        if (!map.TryGetValue((kind, name, pseudo), out List<Invalidation>? l))
        {
            map[(kind, name, pseudo)] = l = new List<Invalidation>(1);
        }

        foreach (Invalidation e in l)
        {
            if (e.Reach == reach)
            {
                return e;
            }
        }

        var added = new Invalidation(reach, _quirks);
        l.Add(added);
        return added;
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
        bool sideways = false;
        foreach (ComplexSelector rel in relative.Items)
        {
            sideways |= rel.Leading is Combinator.NextSibling or Combinator.SubsequentSibling;
            foreach (Combinator c in rel.Combs)
            {
                sideways |= c is Combinator.NextSibling or Combinator.SubsequentSibling;
            }
        }

        Reach reach = fixedReach ?? Follow(new Reach(sideways ? (byte)2 : (byte)1, 0, 0, 0, anchor), after);
        _found.Add((FeatureKind.Has, string.Empty, reach));

        // A nested list with combinators of its own reads elements that need not be inside what the anchor reaches.
        var pending = new Stack<(SelectorList List, bool Anywhere)>();
        pending.Push((relative, false));
        while (pending.Count > 0)
        {
            (SelectorList list, bool anywhere) = pending.Pop();
            foreach (ComplexSelector c in list.Items)
            {
                bool wide = anywhere || (!ReferenceEquals(list, relative) && c.Compounds.Length > 1);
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
                        _found.Add((FeatureKind.State, Validity, reach));
                    }
                    else if (s.Kind == SimpleKind.PseudoClass && s.Pseudo == PseudoKind.Default)
                    {
                        _found.Add((FeatureKind.State, Default, reach));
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
            Group(set.Reach, set).AddRange(origins);
        }
    }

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
    public IEnumerable<(IEnumerable<Node> Elements, List<Invalidation> Sets)> Resolve(Document doc, bool shadow, CancellationToken ct)
    {
        // Many groups start from the same elements and differ only in their anchor, so the walk up is made once for them.
        var climbed = new Dictionary<(bool Sideways, byte Depth), (List<int> Origins, List<int> Anchors)>();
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
                yield return (Walk(doc, reach, origins, climbed), sets);
            }
        }
    }

    private static List<Node> Walk(Document doc, Reach reach, List<int> origins, Dictionary<(bool Sideways, byte Depth), (List<int> Origins, List<int> Anchors)> climbed)
    {
        Arena a = doc.Arena;
        List<int> from;
        if (reach.Up == 0)
        {
            from = Elements(doc, origins);
        }
        else
        {
            (bool, byte) up = (reach.Up == 2, reach.Depth);
            List<int> anchors;
            if (climbed.TryGetValue(up, out (List<int> Origins, List<int> Anchors) known) && SameOrigins(known.Origins, origins))
            {
                anchors = known.Anchors;
            }
            else
            {
                anchors = Anchors(a, Elements(doc, origins), reach.Up == 2, reach.Depth);
                climbed[up] = (origins, anchors);
            }

            if (reach.Anchor is { } anchor)
            {
                string name = anchor[0] is '#' or '.' ? anchor[1..] : anchor;
                from = [];
                foreach (int i in anchors)
                {
                    if (CanBeAnchor(new Node(doc, i), anchor[0], name))
                    {
                        from.Add(i);
                    }
                }
            }
            else
            {
                from = anchors;
            }
        }

        if (reach.Side != 0)
        {
            from = Siblings(a, from, reach.Side);
        }

        if (reach.Cross)
        {
            from = Inside(doc, from);
        }
        else if (reach.Down != 0)
        {
            from = Below(a, from, reach.Down == 2);
        }

        var nodes = new List<Node>(from.Count);
        foreach (int i in from)
        {
            nodes.Add(new Node(doc, i));
        }

        return nodes;
    }

    // The elements among the origins, each once.
    private static List<int> Elements(Document doc, List<int> origins)
    {
        var from = new List<int>(origins.Count);
        var seen = new HashSet<int>(origins.Count);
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

    // Ids and classes without regard to case covers quirks mode, where they match so.
    // Whether the element has the anchor's id ('#'), class ('.') or type name. Read in place: this runs for every group and candidate.
    private static bool CanBeAnchor(Node e, char kind, string name)
    {
        if (kind == '#')
        {
            return e.FindAttr(N.Id) is int id && id >= 0 && e.AttrValue(id).Equals(name, StringComparison.OrdinalIgnoreCase);
        }

        if (kind != '.')
        {
            return e.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);
        }

        foreach (ReadOnlySpan<char> own in e.ClassList)
        {
            if (own.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // Each element and its ancestors, with their earlier siblings when asked; with a depth, the one ancestor that many levels up.
    private static List<int> Anchors(Arena a, List<int> from, bool sideways, int depth)
    {
        var result = new List<int>();
        var found = new HashSet<int>();
        var walked = new HashSet<int>();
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
                        Take(s);
                    }
                }
            }
        }

        return result;
    }

    private static List<int> Siblings(Arena a, List<int> from, byte side)
    {
        var result = new List<int>();
        var found = new HashSet<int>();
        var parents = new HashSet<int>();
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

    private static List<int> Below(Arena a, List<int> from, bool subtree)
    {
        var result = new List<int>();
        var found = new HashSet<int>();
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
