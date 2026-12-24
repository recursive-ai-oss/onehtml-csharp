using System;
using RecursiveAI.OneHtml.Selectors;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>Dense integer ids for the rows of the property table, used by the cascade for array-indexed lookups.</summary>
internal static class PropertyIds
{
    public static readonly PropertyInfo[] Info = [.. PropertyTable.All];

    public static readonly int Count = Info.Length;

    private static readonly FrozenDictionary<string, int> ByName = BuildNames();

    private static readonly FrozenDictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> Lookup = ByName.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>True for properties whose computed value is inherited by default (aliases and shorthands: false).</summary>
    public static readonly bool[] Inherited = BuildInherited();

    /// <summary>The ids of the inherited properties, ascending.</summary>
    public static readonly int[] InheritedIds = BuildInheritedIds();

    /// <summary>For each id, its position in <see cref="InheritedIds"/>, or -1.</summary>
    public static readonly int[] InheritedSlot = BuildInheritedSlots();

    public static readonly int Direction = Get("direction");
    public static readonly int TextOrientation = Get("text-orientation");
    public static readonly int WritingMode = Get("writing-mode");
    public static readonly int TextAlign = Get("text-align");
    public static readonly int Color = Get("color");
    public static readonly int FontSize = Get("font-size");
    public static readonly int LineHeight = Get("line-height");
    public static readonly int FontWeight = Get("font-weight");
    public static readonly int Display = Get("display");
    public static readonly int Visibility = Get("visibility");
    public static readonly int Opacity = Get("opacity");
    public static readonly int BackgroundColor = Get("background-color");
    public static readonly int All = Get("all");
    public static readonly int UnicodeBidi = Get("unicode-bidi");
    public static readonly int BorderSpacing = Get("border-spacing");
    public static readonly int BorderHorizontalSpacing = Get("-webkit-border-horizontal-spacing");
    public static readonly int BorderVerticalSpacing = Get("-webkit-border-vertical-spacing");

    /// <summary>The id of a property name (any ASCII case, aliases resolved to their target), or -1 for an unknown name.</summary>
    public static int Get(ReadOnlySpan<char> name) => Lookup.TryGetValue(name, out int id) ? id : -1;

    private static FrozenDictionary<string, int> BuildNames()
    {
        var index = new Dictionary<string, int>(Info.Length, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Info.Length; i++)
        {
            index[Info[i].Name] = i;
        }

        var d = new Dictionary<string, int>(Info.Length, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Info.Length; i++)
        {
            PropertyInfo target = PropertyTable.ResolveAlias(Info[i]);
            d[Info[i].Name] = index[target.Name];
        }

        return d.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static bool[] BuildInherited()
    {
        var r = new bool[Info.Length];
        for (int i = 0; i < Info.Length; i++)
        {
            PropertyInfo p = Info[i];
            r[i] = p.Inherited == PropertyInheritance.Yes && p.LegacyAliasOf is null;
        }

        return r;
    }

    private static int[] BuildInheritedIds()
    {
        var l = new List<int>();
        for (int i = 0; i < Info.Length; i++)
        {
            if (Inherited[i])
            {
                l.Add(i);
            }
        }

        return [.. l];
    }

    private static int[] BuildInheritedSlots()
    {
        var r = new int[Info.Length];
        Array.Fill(r, -1);
        for (int k = 0; k < InheritedIds.Length; k++)
        {
            r[InheritedIds[k]] = k;
        }

        return r;
    }
}

/// <summary>The cascade layers of the three origins: a tree per origin, ranked by CSS Cascade 5 §6.4.1.</summary>
internal sealed class LayerTree
{
    private readonly List<int> _parent = [];
    private readonly List<string> _name = [];
    private readonly List<Dictionary<string, int>?> _byName = [];
    private readonly List<List<int>> _children = [];
    private int[] _rank = [];
    private readonly int[] _max = new int[3];
    private readonly Dictionary<int, int> _anonymous = [];
    private readonly Dictionary<int, int> _trees = [];

    // A layer keeps its number from one gather of a document to the next, so that the rules of an unchanged sheet can be taken over whatever
    // came and went before them. Numbers known from earlier gathers are found here; _made lists those this gather declared, in the order it did.
    private readonly Dictionary<(int Parent, int Number), int> _anonymousIds = [];
    private readonly Dictionary<int, int> _treeNodes = [];
    private readonly List<bool> _declared = [];
    private readonly List<int> _made = [];

    /// <summary>When set, every layer looked up or made is noted here.</summary>
    public List<LayerStep>? Log;

    /// <summary>True when <see cref="Replay"/> of these steps would give the layers the numbers and names they were given when noted.</summary>
    public bool CanReplay(List<LayerStep> steps, int limit)
    {
        int live = Count, next = _parent.Count;
        HashSet<int>? declared = null;
        Dictionary<(int, string), int>? named = null;
        Dictionary<int, int>? anonymous = null;
        foreach (LayerStep step in steps)
        {
            int id;
            if (step.Name is { } name)
            {
                if (!(step.Parent < _parent.Count && _byName[step.Parent] is { } map && map.TryGetValue(name, out id))
                    && !(named ??= []).TryGetValue((step.Parent, name), out id))
                {
                    named![(step.Parent, name)] = id = next++;
                }
            }
            else
            {
                anonymous ??= [];
                int n = (anonymous.TryGetValue(step.Parent, out int made) ? made : _anonymous.GetValueOrDefault(step.Parent)) + 1;
                if (n != step.Anonymous)
                {
                    return false;
                }

                anonymous[step.Parent] = n;
                if (!_anonymousIds.TryGetValue((step.Parent, n), out id))
                {
                    id = next++;
                }
            }

            if (id != step.Result)
            {
                return false;
            }

            if ((id >= _parent.Count || !_declared[id]) && (declared ??= []).Add(id) && live++ >= limit)
            {
                return false;
            }
        }

        return true;
    }

    public void Replay(List<LayerStep> steps)
    {
        foreach (LayerStep step in steps)
        {
            if (step.Name is { } name)
            {
                Resolve(step.Parent, name, int.MaxValue);
            }
            else
            {
                CreateAnonymous(step.Parent, int.MaxValue);
            }
        }
    }

    public LayerTree()
    {
        for (int o = 0; o < 3; o++)
        {
            Add(-1, string.Empty);
        }
    }

    /// <summary>The layers this tree holds; numbers kept for layers of an earlier gather that were not declared again don't count.</summary>
    public int Count => _made.Count;

    /// <summary>The numbers in use or kept, which is more than <see cref="Count"/> once layers have gone.</summary>
    public int Numbers => _parent.Count;

    /// <summary>An empty tree in which the layers of <paramref name="earlier"/> get their numbers again when they are declared.</summary>
    public LayerTree(LayerTree earlier)
    {
        for (int i = 0; i < earlier._parent.Count; i++)
        {
            _parent.Add(earlier._parent[i]);
            _name.Add(earlier._name[i]);
            _byName.Add(earlier._byName[i] is { } map ? new Dictionary<string, int>(map, StringComparer.Ordinal) : null);
            _children.Add([]);
            _declared.Add(i < 3);
        }

        foreach (var (key, id) in earlier._anonymousIds)
        {
            _anonymousIds.Add(key, id);
        }

        foreach (var (layer, tree) in earlier._trees)
        {
            _trees.Add(layer, tree);
        }

        foreach (var (tree, layer) in earlier._treeNodes)
        {
            _treeNodes.Add(tree, layer);
        }

        _made.AddRange([0, 1, 2]);
    }

    /// <summary>The unlayered "layer" of an origin: the root, which sorts after every named layer.</summary>
    public static int RootOf(StyleOrigin origin) => (int)origin;

    public int Parent(int layer) => _parent[layer];

    private int Add(int parent, string name)
    {
        _parent.Add(parent);
        _name.Add(name);
        _byName.Add(null);
        _children.Add([]);
        _declared.Add(false);
        int id = _parent.Count - 1;
        Declare(id);
        return id;
    }

    // Places a layer after those declared before it.
    private void Declare(int id)
    {
        if (!_declared[id])
        {
            _declared[id] = true;
            _made.Add(id);
            if (_parent[id] >= 0)
            {
                _children[_parent[id]].Add(id);
            }
        }
    }

    /// <summary>Finds or creates the named (possibly dotted, <c>a.b</c>) layer below <paramref name="parent"/>. Returns -1 when the name is invalid or <paramref name="limit"/> layers exist.</summary>
    public int Resolve(int parent, string dottedName, int limit)
    {
        int cur = parent;
        int start = 0;
        while (true)
        {
            int dot = dottedName.IndexOf('.', start);
            string part = dot < 0 ? dottedName[start..] : dottedName[start..dot];
            if (part.Length == 0)
            {
                return -1;
            }

            Dictionary<string, int> map = _byName[cur] ??= new Dictionary<string, int>(StringComparer.Ordinal);
            if (!map.TryGetValue(part, out int child))
            {
                if (Count >= limit)
                {
                    return -1;
                }

                child = Add(cur, part);
                map[part] = child;
            }
            else if (!_declared[child])
            {
                if (Count >= limit)
                {
                    return -1;
                }

                Declare(child);
            }

            Log?.Add(new LayerStep(cur, part, 0, child));
            cur = child;
            if (dot < 0)
            {
                return cur;
            }

            start = dot + 1;
        }
    }

    /// <summary>
    /// Creates an anonymous layer below <paramref name="parent"/> (never referable by name). It is named by its place among its parent's
    /// anonymous layers, so the name does not depend on what other trees hold.
    /// </summary>
    public int CreateAnonymous(int parent, int limit)
    {
        if (Count >= limit)
        {
            return -1;
        }

        int n = _anonymous.GetValueOrDefault(parent) + 1;
        _anonymous[parent] = n;
        if (_anonymousIds.TryGetValue((parent, n), out int layer))
        {
            Declare(layer);
        }
        else
        {
            _anonymousIds[(parent, n)] = layer = Add(parent, "(anonymous " + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
        }

        Log?.Add(new LayerStep(parent, null, n, layer));
        return layer;
    }

    /// <summary>The layer that holds the sheets and layers of one shadow tree (CSS Cascade 5 section 6.1: layers are per tree context).</summary>
    public int CreateTree(int parent, int tree, int limit)
    {
        if (Count >= limit)
        {
            return -1;
        }

        if (_treeNodes.TryGetValue(tree, out int layer))
        {
            Declare(layer);
        }
        else
        {
            _treeNodes[tree] = layer = Add(parent, "(tree " + tree.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
            _trees[layer] = tree;
        }

        return layer;
    }

    /// <summary>
    /// Assigns each layer its rank within its origin: a layer's sub-layers in order of first appearance, then the layer
    /// itself (its own unlayered declarations form an implicit last sub-layer), so the root of an origin ranks highest.
    /// </summary>
    public void Rank()
    {
        _rank = new int[_parent.Count];
        for (int o = 0; o < 3; o++)
        {
            int counter = 0;
            var stack = new Stack<(int Node, int Next)>();
            stack.Push((o, 0));
            while (stack.Count > 0)
            {
                (int node, int next) = stack.Pop();
                if (next < _children[node].Count)
                {
                    stack.Push((node, next + 1));
                    stack.Push((_children[node][next], 0));
                    continue;
                }

                _rank[node] = counter++;
            }

            _max[o] = counter - 1;
        }
    }

    /// <summary>The layer's position in its origin's order, ascending; used as is for normal declarations.</summary>
    public int RankOf(int layer) => _rank[layer];

    /// <summary>The rank of the origin's unlayered root.</summary>
    public int MaxRank(StyleOrigin origin) => _max[(int)origin];

    /// <summary>The path of a layer, <c>a.b</c>; empty for a root.</summary>
    public string PathOf(int layer)
    {
        if (layer < 3)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        for (int l = layer; l >= 3; l = _parent[l])
        {
            parts.Add(_name[l]);
        }

        parts.Reverse();
        return string.Join('.', parts);
    }

    /// <summary>True when two layers, each of its own tree, have the same <see cref="PathOf"/> name by name; builds no string.</summary>
    public static bool SamePath(LayerTree a, int layerA, LayerTree b, int layerB)
    {
        for (; layerA >= 3 && layerB >= 3; layerA = a._parent[layerA], layerB = b._parent[layerB])
        {
            if (!string.Equals(a._name[layerA], b._name[layerB], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return layerA < 3 && layerB < 3;
    }

    /// <summary>A hash of what <see cref="SamePath"/> compares.</summary>
    public int PathHash(int layer)
    {
        var hash = new HashCode();
        for (; layer >= 3; layer = _parent[layer])
        {
            hash.Add(_name[layer], StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>The layers of each tree in the order they were made: entry 0 those outside every shadow tree, and one per tree number.</summary>
    public void Signatures(Dictionary<int, string> into)
    {
        var tree = new int[_parent.Count];
        var text = new Dictionary<int, System.Text.StringBuilder> { [0] = new() };
        var place = new int[_parent.Count];
        var made = new Dictionary<int, int>();
        for (int m = 3; m < _made.Count; m++)
        {
            // A layer is declared after its parent.
            int i = _made[m];
            tree[i] = _trees.TryGetValue(i, out int own) ? own : tree[_parent[i]];
            if (!text.TryGetValue(tree[i], out System.Text.StringBuilder? sb))
            {
                text[tree[i]] = sb = new();
            }

            // Each layer by its own name and its parent's place, not by its path: the paths of a chain of n layers hold n * n characters.
            int parent = _parent[i];
            place[i] = made[tree[i]] = made.GetValueOrDefault(tree[i]) + 1;
            sb.Append(parent < 3 ? -1 - parent : place[parent]).Append(':').Append(_name[i].Length).Append(':').Append(_name[i]);
        }

        foreach ((int id, System.Text.StringBuilder sb) in text)
        {
            into[id] = sb.ToString();
        }
    }
}

/// <summary>One style rule, or one run of declarations of a rule with nested rules, or an element's inline style or hints: the unit the cascade orders.</summary>
/// <summary>The kinds of declaration a rule holds (<see cref="StyleRule.Contents"/>).</summary>
[Flags]
internal enum RuleContents
{
    Known = 1,
    Standard = 2,
    Custom = 4,
    CustomAttr = 8,
    Content = 16,
}

internal sealed class StyleRule
{
    private ParsedDeclaration[]? _parsed;

    public int Id;
    public DeclarationKind Kind;
    public StyleOrigin Origin;
    public Stylesheet? Sheet;
    public Node Owner;
    public string? Url;
    public CssNode RuleNode;
    public List<CssNode> DeclNodes = [];
    public CssTree? DeclTree;
    public SelectorList? Selectors;
    public string SelectorText = string.Empty;
    public int Layer;
    /// <summary>The segment the rule came from (see <see cref="RuleDatabase.OrderOf"/>), or -1.</summary>
    public int Slot = -1;

    /// <summary>The order of appearance, within its segment when it has one.</summary>
    public int Order;
    public LayerTree? Layers;
    public bool Dynamic;

    /// <summary>The rule was parsed in quirks mode, so its values may be quirky (<see cref="QuirkyValues"/>).</summary>
    public bool Quirks;

    /// <summary>The condition of the innermost <c>@container</c> rule around this rule, or null; the rule applies to an element only when every condition in the chain is true for it.</summary>
    public ContainerCondition? Container;

    /// <summary>For <see cref="ScopeRoot"/>: the rule applies in every tree (user-agent and user sheets).</summary>
    public const int EveryTree = -2;

    /// <summary>
    /// The number of the shadow tree that owns the style sheet this rule came from (<see cref="RuleDatabase.TreeRoots"/>), -1 for the document tree, or
    /// <see cref="EveryTree"/>. A tree keeps its number while it is there, so a rule does not change when trees come and go around it.
    /// </summary>
    public int ScopeRoot = -1;

    public DeclarationValidator? Validator;

    /// <summary>
    /// True when two rules from two gathers say the same thing: origin, layer, container conditions, namespaces, selector text and declarations as written. A rule of a shadow
    /// tree has a layer of that tree, whose path names the tree. Compares in place, so a gather keeps nothing per rule for this.
    /// </summary>
    public static bool SaysTheSame(StyleRule a, StyleRule b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a.Origin != b.Origin || a.DeclNodes.Count != b.DeclNodes.Count || !string.Equals(a.SelectorText, b.SelectorText, StringComparison.Ordinal)
            || !LayerTree.SamePath(a.Layers!, a.Layer, b.Layers!, b.Layer)
            || !ContainerCondition.SameAs(a.Container, b.Container)
            || (!ReferenceEquals(a.Sheet, b.Sheet) && !string.Equals(a.Sheet?.NamespaceKey, b.Sheet?.NamespaceKey, StringComparison.Ordinal)))
        {
            return false;
        }

        for (int i = 0; i < a.DeclNodes.Count; i++)
        {
            if (!a.DeclNodes[i].Raw.SequenceEqual(b.DeclNodes[i].Raw))
            {
                return false;
            }
        }

        return true;
    }

    private int _contents;

    /// <summary>What <see cref="Parsed"/> declares, so that a cascade can tell without reading it; found on first use.</summary>
    public RuleContents Contents
    {
        get
        {
            int known = Volatile.Read(ref _contents);
            if (known == 0)
            {
                var found = RuleContents.Known;
                foreach (ParsedDeclaration d in Parsed)
                {
                    foreach (StyleValue v in d.Values)
                    {
                        if (v.CustomName is null)
                        {
                            found |= v.PropertyId == ContentId ? RuleContents.Standard | RuleContents.Content : RuleContents.Standard;
                        }
                        else
                        {
                            found |= v.NeedsAttrs ? RuleContents.Custom | RuleContents.CustomAttr : RuleContents.Custom;
                                                    }
                    }
                }

                Volatile.Write(ref _contents, known = (int)found);
            }

            return (RuleContents)known;
        }
    }

    private static readonly int ContentId = PropertyIds.Get("content");

    private int _matchSteps;

    /// <summary>What a match of this rule counts towards <see cref="StyleSourceOptions.MaxMatchSteps"/>: 32, and 4 for each declared longhand.</summary>
    public int MatchSteps
    {
        get
        {
            int known = Volatile.Read(ref _matchSteps);
            if (known == 0)
            {
                long steps = 32;
                foreach (ParsedDeclaration d in Parsed)
                {
                    steps += 4L * d.Values.Length;
                }

                Volatile.Write(ref _matchSteps, known = (int)Math.Min(steps, int.MaxValue));
            }

            return known;
        }
    }

    /// <summary>The declarations, validated and expanded to longhands; built on first use.</summary>
    public ParsedDeclaration[] Parsed
    {
        get
        {
            ParsedDeclaration[]? p = Volatile.Read(ref _parsed);
            if (p is null)
            {
                var list = new List<ParsedDeclaration>(DeclNodes.Count);
                for (int i = 0; i < DeclNodes.Count; i++)
                {
                    ParsedDeclaration? d = ParsedDeclaration.Create(DeclNodes[i], this, i);
                    if (d is not null)
                    {
                        list.Add(d);
                    }
                }

                p = [.. list];
                p = Interlocked.CompareExchange(ref _parsed, p, null) ?? p;
            }

            return p;
        }
    }

    public DeclarationSource MakeSource(ParsedDeclaration d) =>
        new(Kind, Origin, d.Node, RuleNode, Sheet, Owner, d.Important, Layers is null ? string.Empty : Layers.PathOf(Layer), Kind == DeclarationKind.Sheet ? SelectorText : null, Url);
}

/// <summary>A declaration parsed for the cascade: validated, shorthands expanded to longhands (or kept pending for <c>var()</c>).</summary>
internal sealed class ParsedDeclaration
{
    private DeclarationSource? _source;

    private ParsedDeclaration(CssNode node, StyleRule rule, int index, bool important)
    {
        Node = node;
        Rule = rule;
        Index = index;
        Important = important;
    }

    public CssNode Node { get; }

    public StyleRule Rule { get; }

    /// <summary>The position among the rule's declarations.</summary>
    public int Index { get; }

    public bool Important { get; }

    /// <summary>The shorthand's property name when this declaration expands (or is pending expansion), else null.</summary>
    public string? ShorthandName { get; private set; }

    /// <summary>The whole declaration value (for a shorthand pending <c>var()</c>).</summary>
    public ComponentValueList FullValue { get; private set; }

    public StyleValue[] Values { get; private set; } = [];

    public DeclarationSource Source => _source ??= Rule.MakeSource(this);

    public static ParsedDeclaration? Create(CssNode node, StyleRule rule, int index)
    {
        var d = new ParsedDeclaration(node, rule, index, node.IsImportant);
        ComponentValueList value = node.Value;
        if (rule.Quirks && PropertyTable.TryGet(node.Name, out PropertyInfo? quirky))
        {
            QuirkyValues.Rewrite(quirky.Name, ref value);
        }

        d.FullValue = value;
        if (node.IsCustomProperty)
        {
            string name = node.Name;
            CssWideKeyword kw = CssWideKeywords.Detect(value);
            d.Values = [new StyleValue(-1, name, value, kw, d, false, null) { NeedsAttrs = kw == CssWideKeyword.None && AttrFunction.ContainsAttr(value) }];
            return d;
        }

        string prop = node.Name;
        int id = PropertyIds.Get(prop);
        if (id < 0)
        {
            return null;
        }

        if (LegacyValues.IsRestricted(prop) && !LegacyValues.TryRewrite(prop, ref value))
        {
            return null;
        }

        LegacyValues.RewriteForm(prop, ref value);

        PropertyInfo info = PropertyIds.Info[id];

        // The name the value is judged and expanded under: the property's, or a legacy name that takes more than the property does.
        bool ownForms = LegacyValues.HasOwnForms(prop);
        string judged = ownForms ? prop : info.Name;
        if (id == PropertyIds.All)
        {
            // CSS Cascade 5 §3.2: `all` accepts only a CSS-wide keyword and sets every property but direction, unicode-bidi
            // and custom properties to it. A shorthand without an expansion grammar is stored under its own name too (see
            // below), so it is set as well; one with a grammar is covered by its longhands.
            CssWideKeyword all = CssWideKeywords.Detect(value);
            if (all == CssWideKeyword.None)
            {
                return null;
            }

            var list = new List<StyleValue>(PropertyIds.Count);
            for (int i = 0; i < PropertyIds.Count; i++)
            {
                PropertyInfo p = PropertyIds.Info[i];
                if (p.LegacyAliasOf is null && (!p.IsShorthand || !Shorthands.HasGrammar(p.Name)) && i != PropertyIds.Direction && i != PropertyIds.UnicodeBidi && i != PropertyIds.All)
                {
                    list.Add(new StyleValue(i, null, value, all, d, false, null));
                }
            }

            d.Values = [.. list];
            return d;
        }

        bool hasVar = VarSubstitution.ContainsSubstitution(value);
        bool hasAttr = hasVar && AttrFunction.ContainsAttr(value);
        if (hasVar && !VarSubstitution.IsValidSyntax(value))
        {
            return null;
        }

        // The caller's grammar sees only what the author or user wrote; the UA sheet and presentational hints are ours.
        DeclarationValidator? validator = rule.Kind != DeclarationKind.PresentationalHint && rule.Origin != StyleOrigin.UserAgent ? rule.Validator : null;

        CssWideKeyword keyword = hasVar ? CssWideKeyword.None : CssWideKeywords.Detect(value);
        if (info.IsShorthand)
        {
            d.ShorthandName = judged;
            ShorthandExpansion ex = Shorthands.Expand(judged, value);
            switch (ex.Status)
            {
                case ShorthandStatus.Invalid:
                    return null;
                case ShorthandStatus.PendingSubstitution when Shorthands.HasGrammar(info.Name):
                {
                    var list = new List<StyleValue>(ex.Longhands.Count);
                    foreach (ExpandedLonghand l in ex.Longhands)
                    {
                        int lid = PropertyIds.Get(l.Name);
                        if (lid >= 0)
                        {
                            list.Add(new StyleValue(lid, null, value, CssWideKeyword.None, d, true, null) { NeedsAttrs = hasAttr });
                        }
                    }

                    d.Values = [.. list];
                    return d;
                }

                case ShorthandStatus.Expanded:
                {
                    var list = new List<StyleValue>(ex.Longhands.Count);
                    foreach (ExpandedLonghand l in ex.Longhands)
                    {
                        if (validator is not null && !hasVar && !Accepts(validator, rule.Origin, l.Name, l.Keyword, l.Value))
                        {
                            return null;
                        }

                        int lid = PropertyIds.Get(l.Name);
                        if (lid >= 0)
                        {
                            list.Add(new StyleValue(lid, null, l.Value, l.Keyword, d, false, null));
                        }
                    }

                    if (keyword != CssWideKeyword.None && !Shorthands.HasGrammar(info.Name))
                    {
                        // A shorthand without an expansion grammar is also stored under its own name when written with a value
                        // (see the NotExpanded case below), so a CSS-wide keyword must reach that slot as well as the longhands:
                        // `vertical-align: inherit` is a shorthand in CSS Inline 3 and would otherwise read as its initial value.
                        list.Add(new StyleValue(id, null, value, keyword, d, false, null));
                    }

                    d.Values = [.. list];
                    return d;
                }

                default:
                    // NotExpanded: the shorthand's own token list is kept; there is no grammar to check it against.
                    if (hasVar)
                    {
                        d.ShorthandName = null;
                        d.Values = [new StyleValue(id, null, value, CssWideKeyword.None, d, true, null) { NeedsAttrs = hasAttr }];
                        return d;
                    }

                    d.ShorthandName = null;
                    if (keyword == CssWideKeyword.None && (AnimationGrammar.Handles(PropertyTable.ResolveAlias(info).Name) || info.Name is "-webkit-line-clamp" or "vertical-align"
                        || (info.Name == "text-align" && rule.Origin == StyleOrigin.Author)) && !IsValidLonghand(info.Name, value))
                    {
                        return null;
                    }

                    if (keyword == CssWideKeyword.None && QuirkyValues.HasBareNumber(info.Name, TokenRange.Of(value)))
                    {
                        return null;
                    }

                    if (validator is not null && !Accepts(validator, rule.Origin, info.Name, keyword, value))
                    {
                        return null;
                    }

                    d.Values = [new StyleValue(id, null, value, keyword, d, false, null)];
                    return d;
            }
        }

        if (hasVar)
        {
            d.Values = [new StyleValue(id, null, value, CssWideKeyword.None, d, true, null) { NeedsAttrs = hasAttr }];
            return d;
        }

        // A legacy name with forms of its own is held to them: what Chrome rejects under it is dropped.
        if (keyword == CssWideKeyword.None && !(ownForms ? DeclarationSupport.IsSupported(prop, value) : IsValidLonghand(info.Name, value)))
        {
            return null;
        }

        if (validator is not null && !Accepts(validator, rule.Origin, info.Name, keyword, value))
        {
            return null;
        }

        d.Values = [new StyleValue(id, null, value, keyword, d, false, null)];
        return d;
    }

    /// <summary>Asks the caller's validator about an untyped property's value; keywords, typed properties and values with <c>var()</c> are never asked.</summary>
    private static bool Accepts(DeclarationValidator validator, StyleOrigin origin, string name, CssWideKeyword keyword, ComponentValueList value)
    {
        if (keyword != CssWideKeyword.None || TypedProperties.IsTyped(name) || VarSubstitution.ContainsSubstitution(value))
        {
            return true;
        }

        TokenRange range = TokenRange.Of(value).Trim();
        return range.IsEmpty || validator(name, range, origin);
    }

    /// <summary>Whether a longhand's value is acceptable at parse time; an invalid declaration is dropped before the cascade (CSS Cascade 5 §4.3 "invalid at parse time").</summary>
    public static bool IsValidLonghand(string name, ComponentValueList value) =>
        TypedProperties.IsTyped(name) ? TypedProperties.IsValid(name, value) : DeclarationSupport.IsSupportedForCascade(name, value);
}
