using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Encodings;

namespace RecursiveAI.OneHtml.Mutation;

// Markup into the working document (innerHTML and its relatives): the fragment parser builds into an arena the thread keeps, and the nodes are
// written into the document's columns from there. No snapshot document is made and no value passes through a string on the way.
public sealed partial class MutableDocument
{
    // The parser's work space. A parse takes it out while it runs and until its nodes are copied, so that markup set from a hook in the middle
    // gets its own. A set that grew large is not kept.
    private sealed class FragmentScratch
    {
        private const int KeepNodes = 16_384;
        private const int KeepAttributes = 32_768;
        private const int KeepSideChars = 1 << 17;
        private const int KeepNames = 1024;

        [ThreadStatic]
        private static FragmentScratch? t_kept;

        public readonly Arena Arena = new(64, 64, int.MaxValue, int.MaxValue);
        public readonly NameTable Names = new();
        public readonly List<(int Source, int Target, RegSel Registry, bool InTemplate, bool Copy)> Open = [];

        public static FragmentScratch Rent()
        {
            FragmentScratch? s = t_kept;
            t_kept = null;
            return s ?? new FragmentScratch();
        }

        public void Return()
        {
            if (Arena.Kind.Length <= KeepNodes && Arena.AName.Length <= KeepAttributes && Arena.Side.Length <= KeepSideChars && Names.DynamicCount <= KeepNames)
            {
                Open.Clear();
                t_kept = this;
            }
        }
    }

    // For tests: markup goes through a snapshot document that is then imported, the path declarative shadow roots take.
    internal bool ImportsFragments { get; set; }

    private MutableNode TakeFragment(string html, FragmentContext context, ParseOptions options, RegSel registry, bool tplCtx)
    {
        SourceText source = SourceText.FromString(html, options.Limits);
        FragmentScratch scratch = FragmentScratch.Rent();
        var builder = new TreeBuilder(source, options, context, scratch.Arena, scratch.Names);
        Document? shadowed = builder.RunFragment(ImportsFragments, CancellationToken.None);
        MutableNode fragment = CreateDocumentFragment();
        if (shadowed is not null)
        {
            // Declarative shadow roots (setHTMLUnsafe) are copied, not taken: as an import copies them. The document keeps the arena.
            for (Node n = shadowed.Root.FirstChild; !n.IsNull; n = n.NextSibling)
            {
                AppendRaw(fragment.Slot, ImportCore(n, true, allRoots: true, registry, tplCtx).Slot);
            }

            return fragment;
        }

        var parsed = new ParsedFragment(builder.Arena, builder.Names, source.Text);
        int root = -1;
        try
        {
            for (int top = parsed.Arena.First[0]; top >= 0; top = parsed.Arena.Next[top])
            {
                root = -1;
                HashSet<int>? copies = null;
                root = TakeSubtree(parsed, top, registry, tplCtx, scratch.Open, ref copies);
                RecomputeHeights(root);
                FireAppendedAttributesInTree(root, copies);
                AppendRaw(fragment.Slot, root);
                root = -1;
            }
        }
        catch (DomException e) when (e.Kind == DomExceptionKind.LimitExceeded)
        {
            // Nothing of markup that does not fit stays behind.
            if (root >= 0 && IsLiveDetached(root))
            {
                Release(Make(root));
            }

            Release(fragment);
            throw;
        }

        scratch.Return();
        return fragment;
    }

    private bool IsLiveDetached(int slot) => (_flags[slot] & FLive) != 0 && _parent[slot] < 0;

    private readonly record struct ParsedFragment(Arena Arena, NameTable Names, string Text)
    {
        public ReadOnlySpan<char> Data(int node) =>
            (Arena.Flags[node] & F.DataSide) != 0 ? Arena.Side.AsSpan(Arena.DataOff[node], Arena.DataLen[node]) : Text.AsSpan(Arena.DataOff[node], Arena.DataLen[node]);

        public ReadOnlySpan<char> Value(int row) =>
            (Arena.AFlags[row] & AF.ValueSide) != 0 ? Arena.Side.AsSpan(Arena.AValOff[row], Arena.AValLen[row]) : Text.AsSpan(Arena.AValOff[row], Arena.AValLen[row]);
    }

    // The order the slots are taken in is the order custom element reactions are queued in: each parent's children in turn, the last child's
    // subtree first.
    // copies gets the elements the parser itself copied into a selectedcontent, for hooks (IsCopying); it stays null without hooks or copies.
    private int TakeSubtree(in ParsedFragment p, int top, RegSel context, bool inTemplate, List<(int Source, int Target, RegSel Registry, bool InTemplate, bool Copy)> open, ref HashSet<int>? copies)
    {
        Arena a = p.Arena;
        int root = TakeNode(p, top, context, out RegSel rootSel);
        open.Clear();
        open.Add((top, root, rootSel, inTemplate, false));
        while (open.Count > 0)
        {
            (int s, int d, RegSel sel, bool tpl, bool copied) = open[^1];
            open.RemoveAt(open.Count - 1);
            if (a.Kind[s] == (byte)NodeKind.Element && a.Aux[s] >= 0 && a.Kind[a.Aux[s]] == (byte)NodeKind.DocumentFragment && _aux[d] >= 0)
            {
                // The content of a template belongs to an inert document, which has no registry.
                open.Add((a.Aux[s], _aux[d], RegSel.Null, true, copied));
            }

            for (int c = a.First[s]; c >= 0; c = a.Next[c])
            {
                int cd = TakeNode(p, c, sel, out RegSel childSel);
                AppendRaw(d, cd);

                // HTML 4.10.7: what a selectedcontent holds with no source of its own is a clone of the selected option's content.
                bool copy = copied || (a.Name[s] == N.Selectedcontent && a.Ns[s] == (byte)ElementNamespace.Html && (a.Flags[c] & F.Synthesized) != 0);
                if (copy && _hooks is not null && a.Kind[c] == (byte)NodeKind.Element)
                {
                    (copies ??= []).Add(cd);
                }

                if (a.First[c] >= 0 || a.Kind[c] == (byte)NodeKind.Element)
                {
                    open.Add((c, cd, childSel, tpl, copy));
                }
            }
        }

        return root;
    }

    private int AtomOf(NameTable names, int atom) => atom < N.Count ? atom : InternName(names.NameOf(atom));

    // ImportShallow, read from the arena.
    private int TakeNode(in ParsedFragment p, int n, RegSel parentSel, out RegSel sel)
    {
        Arena a = p.Arena;
        sel = parentSel;
        var kind = (NodeKind)a.Kind[n];
        if (kind != NodeKind.Element)
        {
            // A fragment parse makes no doctype.
            int t = NewSlot(kind, ElementNamespace.Html, kind == NodeKind.ProcessingInstruction ? AtomOf(p.Names, a.Name[n]) : 0);
            ReadOnlySpan<char> data = p.Data(n);
            CheckValue(data.Length);
            _dataOff[t] = PoolAdd(data);
            _dataLen[t] = data.Length;
            return t;
        }

        var ns = (ElementNamespace)a.Ns[n];
        int s = CreateElementAtom(ns, AtomOf(p.Names, a.Name[n]));
        bool nullMarker = false;
        int isRow = -1;
        try
        {
            for (int row = a.AttrStart[n], end = row + a.AttrCount[n]; row < end; row++)
            {
                var attrNs = (AttributeNamespace)((a.AFlags[row] & AF.NsMask) >> AF.NsShift);
                int name = AtomOf(p.Names, a.AName[row]);
                AddAttrCore(s, attrNs, name, p.Value(row));
                if (ns == ElementNamespace.Html && attrNs == AttributeNamespace.None)
                {
                    string local = _names.NameOf(name);
                    if (local == "customelementregistry")
                    {
                        nullMarker = true;
                    }
                    else if (local == "is" && isRow < 0)
                    {
                        isRow = row;
                    }
                }
            }
        }
        catch
        {
            // Not linked anywhere yet, so the caller's clean-up would not find it.
            Release(Make(s));
            throw;
        }

        // The parser gives an element with a customelementregistry attribute a null registry, and its descendants inherit it (HTML 4.13.6).
        if (nullMarker)
        {
            sel = RegSel.Null;
        }

        if (_ceRegistry is not null || !IsDocDefault(sel))
        {
            CeFinishCreatedFromMarkup(s, isRow >= 0 ? p.Value(isRow).ToString() : null, sel);
            if (nullMarker)
            {
                CeEnsure(s).KeepNull = true;
            }
        }

        return s;
    }
}
