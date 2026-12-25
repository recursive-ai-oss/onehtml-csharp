using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>
/// Positions among siblings on a live tree, numbered one parent at a time when a match asks and kept until the tree changes. A table of the
/// whole document, as a snapshot builds, would be built again after every edit and cost by every node the document ever made.
/// </summary>
internal sealed class LiveSiblings
{
    // Three numbers per slot: the version at which the slot's element children were numbered, and the slot's own position and total. In
    // pages, so that the first match of a long-lived document does not pay for every node it ever made.
    private const int PageSlots = 1024;

    private const int Numbered = 0;
    private const int Position = 1;
    private const int Total = 2;

    private int[]?[] _all = [];
    private int[]?[] _types = [];
    private Dictionary<long, int>? _counts;
    private int _version = 1;

    /// <summary>The tree changed: every parent is numbered again when next asked for.</summary>
    public void Forget()
    {
        if (++_version == 0)
        {
            _all = [];
            _types = [];
            _version = 1;
        }
    }

    /// <summary>The 1-based position of the element <paramref name="el"/> among the element children of <paramref name="parent"/>, or among those of its type.</summary>
    public void Of(Arena a, int parent, int el, bool byType, out int pos, out int total)
    {
        ref int[]?[] pages = ref byType ? ref _types : ref _all;
        if (pages.Length <= (a.Count - 1) / PageSlots)
        {
            Array.Resize(ref pages, Math.Max((a.Count - 1) / PageSlots + 1, pages.Length * 2));
        }

        if (At(pages, parent, Numbered) != _version)
        {
            Number(a, parent, pages, byType);
            At(pages, parent, Numbered) = _version;
        }

        pos = At(pages, el, Position);
        total = At(pages, el, Total);
    }

    private static ref int At(int[]?[] pages, int slot, int field) => ref (pages[slot / PageSlots] ??= new int[PageSlots * 3])[slot % PageSlots * 3 + field];

    private void Number(Arena a, int parent, int[]?[] pages, bool byType)
    {
        Dictionary<long, int>? counts = byType ? _counts ??= [] : null;
        counts?.Clear();
        int k = 0;
        for (int x = a.First[parent]; x >= 0; x = a.Next[x])
        {
            if (a.Kind[x] != (byte)NodeKind.Element)
            {
                continue;
            }

            if (counts is null)
            {
                At(pages, x, Position) = ++k;
            }
            else
            {
                long key = ((long)a.Ns[x] << 32) | (uint)a.Name[x];
                counts.TryGetValue(key, out int before);
                counts[key] = before + 1;
                At(pages, x, Position) = before + 1;
            }
        }

        for (int x = a.First[parent]; x >= 0; x = a.Next[x])
        {
            if (a.Kind[x] == (byte)NodeKind.Element)
            {
                At(pages, x, Total) = counts is null ? k : counts[((long)a.Ns[x] << 32) | (uint)a.Name[x]];
            }
        }
    }
}
