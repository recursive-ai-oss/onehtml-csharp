using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    // The constructed sheets adopted now, by the key of the document node or shadow root that holds them. The dictionary is replaced, never edited,
    // so a version keeps the state it was committed with.
    private Dictionary<ulong, ConstructedStyleSheet[]> _adoptedNow = new Dictionary<ulong, ConstructedStyleSheet[]>();
    private readonly SortedDictionary<long, IReadOnlyDictionary<ulong, ConstructedStyleSheet[]>> _adoptedAt = [];
    private readonly List<ulong> _txnAdopted = [];
    private bool _adoptedEver;

    internal IReadOnlyList<ConstructedStyleSheet> AdoptedOf(int slot)
    {
        ulong key = KeyOf(slot);
        return _adoptedNow.TryGetValue(key, out ConstructedStyleSheet[]? l) ? l : [];
    }

    internal void SetAdopted(int slot, IReadOnlyList<ConstructedStyleSheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        foreach (ConstructedStyleSheet s in sheets)
        {
            ArgumentNullException.ThrowIfNull(s);
        }

        ulong key = KeyOf(slot);
        var next = new Dictionary<ulong, ConstructedStyleSheet[]>(_adoptedNow);
        if (sheets.Count == 0)
        {
            if (!next.Remove(key))
            {
                return;
            }
        }
        else
        {
            next[key] = [.. sheets];
        }

        _adoptedNow = next;
        _adoptedEver = true;
        if (!_txnAdopted.Contains(key))
        {
            _txnAdopted.Add(key);
        }

        _dirty = true;
    }

    // Called at a commit: the holders set in the transaction (those still alive), and the state this version keeps.
    private List<MutableNode> TakeAdoptedTxn(long newVersion)
    {
        var holders = new List<MutableNode>();
        foreach (ulong key in _txnAdopted)
        {
            if (Alive(key))
            {
                holders.Add(HandleOf(key));
            }
        }

        _txnAdopted.Clear();
        _adoptedAt[newVersion] = _adoptedNow;
        while (_adoptedAt.Count > Math.Max(_opt.JournalCommits, 1) + 8)
        {
            long first = long.MaxValue;
            foreach (long k in _adoptedAt.Keys)
            {
                first = k;
                break;
            }

            _adoptedAt.Remove(first);
        }

        return holders;
    }

    /// <summary>
    /// The style source options for <paramref name="snapshot"/>: <paramref name="baseOptions"/> with the constructed sheets that the document and its
    /// shadow roots held when the snapshot's version was committed (<see cref="MutableNode.AdoptedStyleSheets"/>), mapped to the snapshot's nodes.
    /// <see cref="Css.DocumentStylesMutation.Restyle(DocumentStyles, DocumentCommit, System.Threading.CancellationToken)"/> and
    /// <see cref="LiveDocumentStyles.Rebase"/> use it themselves; call it to make new <see cref="DocumentStyles"/> for a snapshot.
    /// </summary>
    /// <param name="snapshot">A snapshot of this document.</param>
    /// <param name="baseOptions">The options to copy; defaults when null.</param>
    /// <exception cref="ArgumentException">The snapshot is of another document.</exception>
    public StyleSourceOptions CreateStyleSourceOptions(WorkingSnapshot snapshot, StyleSourceOptions? baseOptions = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!ReferenceEquals(snapshot.Source, this))
        {
            throw new ArgumentException("The snapshot is of another document.", nameof(snapshot));
        }

        StyleSourceOptions o = baseOptions ?? new StyleSourceOptions();
        if (!_adoptedEver)
        {
            return o;
        }

        IReadOnlyDictionary<ulong, ConstructedStyleSheet[]> state = _adoptedAt.TryGetValue(snapshot.Version, out IReadOnlyDictionary<ulong, ConstructedStyleSheet[]>? at) ? at : _adoptedNow;
        IReadOnlyList<ConstructedStyleSheet>? document = null;
        var shadow = new Dictionary<Node, IReadOnlyList<ConstructedStyleSheet>>();
        foreach (KeyValuePair<ulong, ConstructedStyleSheet[]> kv in state)
        {
            int i = snapshot.IndexOf(kv.Key);
            if (i < 0)
            {
                continue;
            }

            Node n = snapshot.Document.GetNode(i);
            if (n.IsShadowRoot)
            {
                shadow[n] = kv.Value;
            }
            else if (n.Kind == NodeKind.Document)
            {
                document = kv.Value;
            }
        }

        return new StyleSourceOptions
        {
            BaseUrl = o.BaseUrl,
            Resolver = o.Resolver,
            UserSheets = o.UserSheets,
            IncludeUserAgentSheet = o.IncludeUserAgentSheet,
            ParseOptions = o.ParseOptions,
            MaxImportDepth = o.MaxImportDepth,
            MaxSheets = o.MaxSheets,
            MaxRules = o.MaxRules,
            MaxLayers = o.MaxLayers,
            DeclarationValidator = o.DeclarationValidator,
            DocumentAdoptedStyleSheets = document,
            ShadowAdoptedStyleSheets = shadow.Count > 0 ? shadow : null,
        };
    }
}
