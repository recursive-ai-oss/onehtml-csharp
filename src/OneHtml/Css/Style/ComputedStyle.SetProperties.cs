using System;
using System.Numerics;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // For each writing mode, the flow-relative ids that read through each physical one (null where none does).
    private static readonly int[]?[]?[] LogicalPartners = new int[]?[]?[LogicalMap.ModeCount];

    /// <summary>
    /// Writes the ids (<see cref="PropertyTable.IdOf"/>) of the properties that may read as something other than their initial value, ascending
    /// and each once, so that a caller can read those and skip the rest. <b>A property that is not listed is initial, with no exception:</b> for
    /// every id of the table that is left out, <see cref="GetValue(int)"/> returns a value with <see cref="StyleValue.IsInitial"/> true and no
    /// <see cref="StyleValue.Source"/>. Listed are the declarations that won on the element, also one that says what the initial value is
    /// (<c>margin-top: 0</c>), and the values inherited from the parent that are not initial. Also listed is every inherited property the element
    /// declares (<see cref="IsDeclared(int)"/>), even when a CSS-wide keyword brought it to its initial value (<c>color: initial</c>): an
    /// inherited property that is not listed is initial and not declared here. A property that does not inherit and that a CSS-wide keyword
    /// brought back to its initial value has no source and is not listed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A flow-relative (logical) property such as <c>margin-inline-start</c> is listed when the physical property it reads through under the
    /// element's writing mode is, so both are in the list. The two halves of <c>border-spacing</c> and the shorthand itself are listed as
    /// <see cref="GetValue(int)"/> reads them. Other shorthands read as initial unless listed, also where
    /// <see cref="GetPropertyValue(int)"/> writes their text from longhands that are set. Custom properties have no id and are not part of the list.
    /// </para>
    /// <para>
    /// This is about the value <see cref="GetValue(int)"/> gives. What an initial value computes to can still depend on other properties
    /// (<c>currentcolor</c>, or a border width under <c>border-style: none</c>).
    /// </para>
    /// <para>Allocates nothing. <see cref="PropertyTable.Count"/> elements always suffice.</para>
    /// </remarks>
    /// <param name="destination">Where the ids are written. When it is too short it holds the first ids that fit, and the result says how many there are.</param>
    /// <returns>The number of ids in the list, which is greater than the length of <paramref name="destination"/> when not all of them were written.</returns>
    public int CopySetPropertyIds(Span<int> destination)
    {
        // One bit for each id of the table: it keeps the list in id order although logical ids are added for physical ones.
        Span<ulong> set = stackalloc ulong[(PropertyIds.Count + 63) / 64];
        set.Clear();
        int[]?[] partners = Volatile.Read(ref LogicalPartners[_mode]) ?? BuildLogicalPartners(_mode);

        foreach (int id in _ownIds)
        {
            Mark(set, partners, id);
        }

        StyleValue?[] inherited = _inherited;
        int[] inheritedIds = PropertyIds.InheritedIds;
        for (int slot = 0; slot < inherited.Length; slot++)
        {
            StyleValue? value = inherited[slot];
            if (value is not null && (!value.IsInitial || value.Declaration is not null))
            {
                Mark(set, partners, inheritedIds[slot]);
            }
        }

        // A declared inherited property is listed although it reads as initial: unlike an undeclared one it does not follow the parent, which a
        // caller handing values down has to know. A declaration of either half of border-spacing is one of the shorthand, as IsDeclared has it.
        foreach (int id in _keyIds)
        {
            if (PropertyIds.InheritedSlot[id] >= 0)
            {
                Mark(set, partners, id);
                if (id == PropertyIds.BorderHorizontalSpacing || id == PropertyIds.BorderVerticalSpacing)
                {
                    Mark(set, partners, PropertyIds.BorderSpacing);
                }
            }
        }

        int count = 0;
        for (int word = 0; word < set.Length; word++)
        {
            for (ulong bits = set[word]; bits != 0; bits &= bits - 1)
            {
                if ((uint)count < (uint)destination.Length)
                {
                    destination[count] = (word * 64) + BitOperations.TrailingZeroCount(bits);
                }

                count++;
            }
        }

        return count;
    }

    private static void Mark(Span<ulong> set, int[]?[] partners, int id)
    {
        set[id >> 6] |= 1UL << id;
        if (partners[id] is { } logical)
        {
            foreach (int other in logical)
            {
                set[other >> 6] |= 1UL << other;
            }
        }
    }

    // Written by any thread with the same content.
    private static int[]?[] BuildLogicalPartners(int mode)
    {
        var partners = new int[]?[PropertyIds.Count];
        for (int id = 0; id < PropertyIds.Count; id++)
        {
            int physical = LogicalMap.Physical(id, mode);
            if (physical >= 0)
            {
                partners[physical] = [.. partners[physical] ?? [], id];
            }
        }

        Volatile.Write(ref LogicalPartners[mode], partners);
        return partners;
    }
}
