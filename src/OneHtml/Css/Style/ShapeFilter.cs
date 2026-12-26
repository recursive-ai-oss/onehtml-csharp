using System;
using System.Buffers;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The names of the elements a tree change involves: their types, ids, classes and attribute names, taken together. A compound selector that
/// requires a name none of them has matches none of them. A selector whose answer the change could turn only through such an element is then
/// left out of the comparison, so that removing one plain element does not compare a whole page for every selector that reads positions or
/// has a <c>:has()</c>. The test is one of necessity only: it may keep a selector that cannot change, never drop one that can.
/// </summary>
internal sealed class ElementNames
{
    private const SelectorDependencies Positions = SelectorDependencies.Structural | SelectorDependencies.SiblingCombinator | SelectorDependencies.Empty;

    // What the interaction state answers. It reads the focused, hovered and active elements and what is above them.
    private const SelectorDependencies Interaction =
        SelectorDependencies.Hover | SelectorDependencies.Active | SelectorDependencies.Focus | SelectorDependencies.FocusWithin;

    // Without regard to case, which covers quirks mode and type and attribute names in HTML.
    private readonly HashSet<string> _types = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _classes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _attributes = new(StringComparer.OrdinalIgnoreCase);

    public void Add(Node element)
    {
        _types.Add(element.LocalName);
        foreach (Attr a in element.Attributes)
        {
            _attributes.Add(a.LocalName);
            _attributes.Add(a.QualifiedName);
        }

        if (element.GetAttribute("id") is { } id)
        {
            _ids.Add(id);
        }

        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> classes = _classes.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (ReadOnlySpan<char> name in element.ClassList)
        {
            classes.Add(name);
        }
    }

    // Whether one of the elements could match the compound. Selector nesting is bounded by the parser's limit.
    private bool CouldMatch(Compound compound)
    {
        // The names beside ::slotted() and ::part() are those of the slot or the host, not of the element the pseudo-classes read.
        if (compound.Slotted is not null || compound.Part is not null || compound.HasHostForm)
        {
            return true;
        }

        foreach (Simple part in compound.Parts)
        {
            bool possible = part.Kind switch
            {
                SimpleKind.Type => part.IsUniversal || _types.Contains(part.Name),
                SimpleKind.Id => _ids.Contains(part.Name),
                SimpleKind.Class => _classes.Contains(part.Name),
                SimpleKind.Attribute => _attributes.Contains(part.Name),
                SimpleKind.Logical when part.Logical is LogicalKind.Is or LogicalKind.Where && part.Sub is { } sub => CouldMatchSubject(sub),
                _ => true,
            };
            if (!possible)
            {
                return false;
            }
        }

        return true;
    }

    private bool CouldMatchSubject(SelectorList list)
    {
        foreach (ComplexSelector item in list.Items)
        {
            if (!item.Invalid && item.Compounds.Length > 0 && CouldMatch(item.Compounds[^1]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether inserting, moving or removing the named elements can change what a <c>:has()</c> of the selector answers. A match of an argument
    /// made of descendant and child steps that comes or goes holds one of those elements. An argument that reads positions, or holds another
    /// <c>:has()</c>, can change with no such element in it, and with no element at all where it reads text, state or slots.
    /// </summary>
    /// <remarks>
    /// Interaction state is left out of what can turn an argument: the caller compares every element with the rules that read it whenever a
    /// focused, hovered or active element, or one above it, changed its place.
    /// </remarks>
    public bool CanTurnHas(ComplexSelector selector)
    {
        foreach (Compound compound in selector.Compounds)
        {
            foreach (Simple part in compound.Parts)
            {
                if (part.Sub is not { } sub)
                {
                    continue;
                }

                bool has = part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has;
                foreach (ComplexSelector item in sub.Items)
                {
                    if (item.Invalid)
                    {
                        continue;
                    }

                    if (!has)
                    {
                        if (CanTurnHas(item))
                        {
                            return true;
                        }

                        continue;
                    }

                    if (CanTurnArgument(item))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // Whether the change can turn what one argument of a :has() answers below or beside an anchor.
    private bool CanTurnArgument(ComplexSelector item)
    {
        // While the state stays where it was, it answers the same for every element that was there, and no new element is in it.
        SelectorDependencies reads = item.Deps & ~Interaction;

        // Text that comes or goes leaves every element where it stands.
        bool elements = _types.Count > 0;
        if (!elements)
        {
            reads &= ~(SelectorDependencies.Structural | SelectorDependencies.SiblingCombinator);
        }

        // A pseudo-class may read state that follows from elsewhere in the tree (a radio group, a disabled fieldset, a slot).
        if (reads != SelectorDependencies.None || (elements && item.Leading is Combinator.NextSibling or Combinator.SubsequentSibling)
            || Array.Exists(item.Compounds, c => Array.Exists(c.Parts, x => x.Kind == SimpleKind.PseudoClass && x.Pseudo == PseudoKind.HasSlotted)))
        {
            return true;
        }

        // A subject that has to be in a state that stayed is one of the elements the state is on, and all that the steps above it match
        // are above that one. None of them came, went or moved, or the state would have moved.
        if (!elements || RequiresState(item.Compounds[^1]))
        {
            return false;
        }

        foreach (Compound inner in item.Compounds)
        {
            if (CouldMatch(inner))
            {
                return true;
            }
        }

        return false;
    }

    // Whether the compound itself asks for the interaction state, not inside :not() or a list of alternatives.
    private static bool RequiresState(Compound compound) =>
        compound.Slotted is null && compound.Part is null && Array.Exists(compound.Parts, x => x.Kind == SimpleKind.PseudoClass
            && x.Pseudo is PseudoKind.Hover or PseudoKind.Active or PseudoKind.Focus or PseudoKind.FocusVisible or PseudoKind.FocusWithin);

    /// <summary>
    /// Whether a part of the selector that reads positions can answer otherwise for one of the named elements, where these are the elements
    /// whose place among their siblings changed, or that became or stopped being empty.
    /// </summary>
    /// <param name="selector">A selector with a sibling combinator or a positional pseudo-class.</param>
    /// <param name="parents">The names of the elements whose children changed.</param>
    public bool CanMove(ComplexSelector selector, ElementNames parents)
    {
        bool found = false;
        for (int j = 0; j < selector.Compounds.Length; j++)
        {
            if (ReadsOwnPosition(selector, j))
            {
                found = true;
                if (CouldMatch(selector.Compounds[j]) && ParentCouldMatch(selector, j, parents))
                {
                    return true;
                }
            }

            if (MovesInside(selector.Compounds[j], parents, ref found))
            {
                return true;
            }
        }

        // Nothing found that reads a position: the selector reads one in a way this walk does not know.
        return !found;
    }

    // Whether matching compound j reads where its own element stands: by a combinator before it, by a pseudo-class, or by a list in it
    // (other than :has()) whose subject does.
    private static bool ReadsOwnPosition(ComplexSelector selector, int j)
    {
        if (j > 0 ? selector.Combs[j - 1] is Combinator.NextSibling or Combinator.SubsequentSibling
            : selector.IsRelative && selector.Leading is Combinator.NextSibling or Combinator.SubsequentSibling)
        {
            return true;
        }

        foreach (Simple part in selector.Compounds[j].Parts)
        {
            if (part.Kind == SimpleKind.Nth || (part.Kind == SimpleKind.PseudoClass && (part.Deps & Positions) != 0))
            {
                return true;
            }

            if (part.Sub is { } sub && !(part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has) && part.Kind != SimpleKind.Nth)
            {
                foreach (ComplexSelector item in sub.Items)
                {
                    if (!item.Invalid && item.Compounds.Length > 0 && ReadsOwnPosition(item, item.Compounds.Length - 1))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the selector reads where another element than its subject stands. One that does not can only answer otherwise for the
    /// elements whose own place among their siblings changed, and for none of what is inside them.
    /// </summary>
    public static bool ReadsPositionsElsewhere(ComplexSelector selector)
    {
        if (selector.HasHostForm)
        {
            return true;
        }

        for (int j = 0; j < selector.Compounds.Length; j++)
        {
            Compound compound = selector.Compounds[j];
            if (compound.Slotted is not null || compound.Part is not null
                || (j < selector.Compounds.Length - 1 && ReadsOwnPosition(selector, j)) || ListReadsElsewhere(compound))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The names an element must have one of for a move among its siblings to change what these selectors match inside it, or null when
    /// that may be any element. It is the element a selector reads the position of before going on to what is inside.
    /// </summary>
    public static PivotNames? Pivots(List<RuleSel> selectors)
    {
        var names = new PivotNames();
        foreach (RuleSel rs in selectors)
        {
            ComplexSelector selector = rs.Rule.Selectors!.Items[rs.Sel];
            if (selector.HasHostForm)
            {
                return null;
            }

            for (int j = 0; j < selector.Compounds.Length; j++)
            {
                Compound compound = selector.Compounds[j];
                if (compound.Slotted is not null || compound.Part is not null || ListReadsElsewhere(compound))
                {
                    return null;
                }

                // Before a + or ~ the next compound reads a position too, and it is that sibling which holds the subjects.
                if (j < selector.Compounds.Length - 1 && selector.Combs[j] is not (Combinator.NextSibling or Combinator.SubsequentSibling)
                    && ReadsOwnPosition(selector, j) && !names.Add(compound))
                {
                    return null;
                }
            }
        }

        return names;
    }

    // The same for the lists in one compound: a position read by a compound that is not the subject of its list, or anywhere in a :has().
    // Selector nesting is bounded by the parser's limit.
    private static bool ListReadsElsewhere(Compound compound)
    {
        foreach (Simple part in compound.Parts)
        {
            if (part.Sub is not { } sub)
            {
                continue;
            }

            bool has = part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has;
            foreach (ComplexSelector item in sub.Items)
            {
                for (int k = 0; !item.Invalid && k < item.Compounds.Length; k++)
                {
                    if (((has || k < item.Compounds.Length - 1) && ReadsOwnPosition(item, k)) || ListReadsElsewhere(item.Compounds[k]))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // Positions read of other elements than the compound's own: the other compounds of a list in it, and every compound of a :has().
    private bool MovesInside(Compound compound, ElementNames parents, ref bool found)
    {
        foreach (Simple part in compound.Parts)
        {
            if (part.Sub is not { } sub)
            {
                continue;
            }

            bool has = part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has;
            foreach (ComplexSelector item in sub.Items)
            {
                if (item.Invalid)
                {
                    continue;
                }

                for (int k = 0; k < item.Compounds.Length; k++)
                {
                    if ((has || k < item.Compounds.Length - 1) && ReadsOwnPosition(item, k))
                    {
                        found = true;
                        if (CouldMatch(item.Compounds[k]) && ParentCouldMatch(item, k, parents))
                        {
                            return true;
                        }
                    }

                    if (MovesInside(item.Compounds[k], parents, ref found))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // The parent of the compound's element, where the selector names it with a child combinator, is one whose children changed. An element
    // that only became or stopped being :empty is itself such a parent, so selectors with :empty are not asked.
    private static bool ParentCouldMatch(ComplexSelector selector, int j, ElementNames parents)
    {
        if ((selector.Deps & SelectorDependencies.Empty) != 0)
        {
            return true;
        }

        while (j > 0 && selector.Combs[j - 1] is Combinator.NextSibling or Combinator.SubsequentSibling)
        {
            j--;
        }

        return j == 0 || selector.Combs[j - 1] != Combinator.Child || parents.CouldMatch(selector.Compounds[j - 1]);
    }
}

/// <summary>Ids, classes and types, of which an element is asked to have one. Compared without regard to case, which covers quirks mode.</summary>
internal sealed class PivotNames
{
    private readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _classes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _types = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Takes one name the compound requires; false when it requires none.</summary>
    public bool Add(Compound compound)
    {
        string? type = null, name = null;
        foreach (Simple part in compound.Parts)
        {
            if (part.Kind == SimpleKind.Id)
            {
                _ids.Add(part.Name);
                return true;
            }

            if (part.Kind == SimpleKind.Class)
            {
                name = part.Name;
            }
            else if (part.Kind == SimpleKind.Type && !part.IsUniversal)
            {
                type = part.Name;
            }
        }

        if (name is not null)
        {
            _classes.Add(name);
        }
        else if (type is not null)
        {
            _types.Add(type);
        }

        return name is not null || type is not null;
    }

    public bool Has(Node element)
    {
        if (_types.Count > 0 && _types.Contains(element.LocalName))
        {
            return true;
        }

        if (_ids.Count > 0 && element.TryGetAttributeValue("id", out ReadOnlySpan<char> id) && _ids.GetAlternateLookup<ReadOnlySpan<char>>().Contains(id))
        {
            return true;
        }

        if (_classes.Count > 0)
        {
            HashSet<string>.AlternateLookup<ReadOnlySpan<char>> classes = _classes.GetAlternateLookup<ReadOnlySpan<char>>();
            foreach (ReadOnlySpan<char> name in element.ClassList)
            {
                if (classes.Contains(name))
                {
                    return true;
                }
            }
        }

        return false;
    }
}

/// <summary>What a tree change involves, by name: see <see cref="ElementNames"/>.</summary>
internal sealed class ShapeNames
{
    /// <summary>The elements inserted, moved and removed, with everything inside them.</summary>
    public readonly ElementNames Changed = new();

    /// <summary>The elements whose place among their siblings can have changed, and the parents whose children changed.</summary>
    public readonly ElementNames Beside = new();

    /// <summary>The parents whose children changed.</summary>
    public readonly ElementNames Parents = new();

    /// <summary>The selectors of the sets that <paramref name="can"/> keeps, with their reaches; the set itself when it keeps all of one.</summary>
    public static List<Invalidation> Relevant(IReadOnlyList<Invalidation> sets, Func<ComplexSelector, bool> can)
    {
        var relevant = new List<Invalidation>();
        foreach (Invalidation set in sets)
        {
            // Rented, so that asking the same of a thousand selectors again costs no list of a thousand.
            RuleSel[] kept = ArrayPool<RuleSel>.Shared.Rent(set.Selectors.Count);
            int count = 0;
            foreach (RuleSel rs in set.Selectors)
            {
                if (can(rs.Rule.Selectors!.Items[rs.Sel]))
                {
                    kept[count++] = rs;
                }
            }

            if (count == set.Selectors.Count)
            {
                relevant.Add(set);
            }
            else if (count > 0)
            {
                relevant.Add(set.Part(kept.AsSpan(0, count)));
            }

            ArrayPool<RuleSel>.Shared.Return(kept, clearArray: true);
        }

        return relevant;
    }
}
