using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // Whether a style built below one of two styles is as good below the other: the two give the same values, and so does every style above
    // them. A restyle keeps what is below an element whose new style is alike in this way; only which declarations won differs. The answers
    // are remembered for the run, since elements share their parents.
    internal static bool Alike(ComputedStyle? a, ComputedStyle? b, ref Dictionary<(ComputedStyle, ComputedStyle), bool>? known)
    {
        ComputedStyle? x = a, y = b;
        bool alike = true;
        while (!ReferenceEquals(x, y))
        {
            if (x is null || y is null)
            {
                alike = false;
                break;
            }

            if (known is not null && known.TryGetValue((x, y), out bool was))
            {
                alike = was;
                break;
            }

            if (!x.GivesTheSame(y))
            {
                alike = false;
                break;
            }

            x = x.Parent;
            y = y.Parent;
        }

        if (!ReferenceEquals(a, b) && a is not null && b is not null)
        {
            (known ??= [])[(a, b)] = alike;
        }

        return alike;
    }

    // Every value the two styles give, custom properties among them, the parents aside. Which declarations won may differ.
    private bool GivesTheSame(ComputedStyle other)
    {
        // Values read from a container, the environment or an element's attributes are made for one element: left out. So is a change of
        // whether color, font-size or font-weight was declared, which decides where the typed value is read.
        if (_mode != other._mode || _declared != other._declared || AnimationScope != other.AnimationScope || !SameContainer(_container, other._container)
            || UsesContainerUnits || other.UsesContainerUnits || UsesEnvironment || other.UsesEnvironment || RefersToDocument || other.RefersToDocument
            || !Basis.ComputesAs(other.Basis)
            || !(ReferenceEquals(_custom, other._custom) || (_custom.Values.SameAs(other._custom.Values) && SameNames(_custom.Tainted, other._custom.Tainted) && SameAddresses(other))))
        {
            return false;
        }

        if (!ReferenceEquals(_inherited, other._inherited))
        {
            for (int slot = 0; slot < _inherited.Length; slot++)
            {
                if (!SameInheritedSlot(other, slot) || (_inherited[slot] is { } here && other._inherited[slot] is { } there && !SameBase(here, there)))
                {
                    return false;
                }
            }
        }

        // Both lists are sorted by property; a property in one of them only is at its initial value in the other.
        int i = 0, j = 0;
        while (i < _ownIds.Length || j < other._ownIds.Length)
        {
            int mine = i < _ownIds.Length ? _ownIds[i] : int.MaxValue;
            int theirs = j < other._ownIds.Length ? other._ownIds[j] : int.MaxValue;
            StyleValue a = mine <= theirs ? _ownValues[i++] : InitialOf(theirs);
            StyleValue b = theirs <= mine ? other._ownValues[j++] : InitialOf(mine);
            if (!ReferenceEquals(a, b) && (a.Pending || b.Pending ? !SameWritten(a, b) || !SameBase(a, b) : a.Text != b.Text || !SameBase(a, b)))
            {
                return false;
            }
        }

        return true;
    }
}
