using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml;

public sealed partial class Document
{
    private ShadowData? _shadow;

    /// <summary>
    /// Slot assignments for the mutable layer's manual slot assignment: slot index to the indices of the nodes
    /// assigned to it, in order. Null for a parsed document.
    /// </summary>
    internal IReadOnlyDictionary<int, int[]>? ManualSlotAssignments { get; init; }

    /// <summary>The slot assignments and flat tree navigation of this snapshot; built on first use.</summary>
    internal ShadowData Shadow
    {
        get
        {
            ShadowData? s = Volatile.Read(ref _shadow);
            if (s is null)
            {
                s = ShadowData.Build(this);
                s = Interlocked.CompareExchange(ref _shadow, s, null) ?? s;
            }

            return s;
        }
    }
}
