using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    // The constructed sheets adopted now, by the key of the document node or shadow root that holds them. The dictionary is replaced, never edited,
    // so a version keeps the state it was committed with. All of this state is created by the first adopt or element-sheet call, and the commit and
    // style-option paths reach it only through the two delegates that call installs: a document that never adopts a sheet, and a program that never
    // calls the public API for it, keeps none of this code.
    private Dictionary<ulong, ConstructedStyleSheet[]>? _adoptedNow;
    private SortedDictionary<long, IReadOnlyDictionary<ulong, ConstructedStyleSheet[]>>? _adoptedAt;
    private List<ulong>? _txnAdopted;

    // The sheets the host set directly on style and link elements (CSSOM), by element key; replaced, never edited, like the adopted state.
    private Dictionary<ulong, ElementSheet>? _ownNow;
    private SortedDictionary<long, IReadOnlyDictionary<ulong, ElementSheet>>? _ownAt;

    // Every node key some kept state may name, so that releasing any other node costs one look-up.
    private HashSet<ulong>? _sheetKeys;
    private Action<List<ulong>>? _forgetSheets;

    // Versions up to this one were committed before any sheet state existed: they held none.
    private long _sheetsFrom;
    private bool _adoptedEver;
    private bool _ownEver;
    private Func<long, List<MutableNode>>? _takeAdoptedTxn;
    private Func<WorkingSnapshot, StyleSourceOptions, StyleSourceOptions>? _adoptedOptions;

    private void EnsureSheetState()
    {
        if (_adoptedNow is not null)
        {
            return;
        }

        _adoptedNow = new Dictionary<ulong, ConstructedStyleSheet[]>();
        _adoptedAt = new SortedDictionary<long, IReadOnlyDictionary<ulong, ConstructedStyleSheet[]>>();
        _txnAdopted = new List<ulong>();
        _ownNow = new Dictionary<ulong, ElementSheet>();
        _ownAt = new SortedDictionary<long, IReadOnlyDictionary<ulong, ElementSheet>>();
        _sheetsFrom = _version;
        _sheetKeys = [];
        _forgetSheets = ForgetSheets;
        _takeAdoptedTxn = TakeAdoptedTxnCore;
        _adoptedOptions = BuildStyleSourceOptions;
    }

    internal ElementSheet? OwnSheetOf(int slot) => _ownNow is not null && _ownNow.TryGetValue(KeyOf(slot), out ElementSheet? r) ? r : null;

    internal void SetOwnSheet(int slot, ElementSheet? sheet)
    {
        EnsureSheetState();
        ulong key = KeyOf(slot);
        var next = new Dictionary<ulong, ElementSheet>(_ownNow!);
        if (sheet is null)
        {
            if (!next.Remove(key))
            {
                return;
            }
        }
        else
        {
            next[key] = sheet;
        }

        _ownNow = next;
        _ownEver = true;
        _sheetKeys!.Add(key);
        if (!_txnAdopted!.Contains(key))
        {
            _txnAdopted.Add(key);
        }

        _dirty = true;
    }

    internal IReadOnlyList<ConstructedStyleSheet> AdoptedOf(int slot)
    {
        ulong key = KeyOf(slot);
        return _adoptedNow is not null && _adoptedNow.TryGetValue(key, out ConstructedStyleSheet[]? l) ? l : [];
    }

    internal void SetAdopted(int slot, IReadOnlyList<ConstructedStyleSheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        for (int j = 0; j < sheets.Count; j++)
        {
            ArgumentNullException.ThrowIfNull(sheets[j]);
        }

        EnsureSheetState();
        ulong key = KeyOf(slot);
        var next = new Dictionary<ulong, ConstructedStyleSheet[]>(_adoptedNow!);
        if (sheets.Count == 0)
        {
            if (!next.Remove(key))
            {
                return;
            }
        }
        else
        {
            var copy = new ConstructedStyleSheet[sheets.Count];
            for (int j = 0; j < copy.Length; j++)
            {
                copy[j] = sheets[j];
            }

            next[key] = copy;
        }

        _adoptedNow = next;
        _adoptedEver = true;
        _sheetKeys!.Add(key);
        if (!_txnAdopted!.Contains(key))
        {
            _txnAdopted.Add(key);
        }

        _dirty = true;
    }

    // Takes released nodes out of the current state and of every version kept, so that no sheet of theirs stays referenced.
    private void ForgetSheets(List<ulong> keys)
    {
        _adoptedNow = (Dictionary<ulong, ConstructedStyleSheet[]>)Without(_adoptedNow!, keys, null);
        _ownNow = (Dictionary<ulong, ElementSheet>)Without(_ownNow!, keys, null);
        ForgetSheets(_adoptedAt!, keys);
        ForgetSheets(_ownAt!, keys);
    }

    private static void ForgetSheets<T>(SortedDictionary<long, IReadOnlyDictionary<ulong, T>> history, List<ulong> keys)
    {
        // Versions in a row share one table, which is then copied once.
        var copies = new Dictionary<IReadOnlyDictionary<ulong, T>, IReadOnlyDictionary<ulong, T>>(ReferenceEqualityComparer.Instance);
        var versions = new List<long>(history.Keys);
        foreach (long version in versions)
        {
            IReadOnlyDictionary<ulong, T> table = history[version];
            history[version] = Without(table, keys, copies);
        }
    }

    // The table without these keys: the table itself when it has none of them, otherwise a copy, as tables are replaced and never edited.
    private static IReadOnlyDictionary<ulong, T> Without<T>(IReadOnlyDictionary<ulong, T> table, List<ulong> keys, Dictionary<IReadOnlyDictionary<ulong, T>, IReadOnlyDictionary<ulong, T>>? copies)
    {
        if (copies is not null && copies.TryGetValue(table, out IReadOnlyDictionary<ulong, T>? known))
        {
            return known;
        }

        Dictionary<ulong, T>? next = null;
        foreach (ulong key in keys)
        {
            if (table.ContainsKey(key))
            {
                (next ??= new Dictionary<ulong, T>(table)).Remove(key);
            }
        }

        IReadOnlyDictionary<ulong, T> result = next ?? table;
        copies?.Add(table, result);
        return result;
    }

    // Called at a commit: the holders set in the transaction (those still alive), and the state this version keeps.
    private IReadOnlyList<MutableNode> TakeAdoptedTxn(long newVersion) => _takeAdoptedTxn is { } take ? take(newVersion) : Array.Empty<MutableNode>();

    private List<MutableNode> TakeAdoptedTxnCore(long newVersion)
    {
        var holders = new List<MutableNode>();
        foreach (ulong key in _txnAdopted!)
        {
            if (Alive(key))
            {
                holders.Add(HandleOf(key));
            }
        }

        _txnAdopted.Clear();
        _adoptedAt![newVersion] = _adoptedNow!;
        _ownAt![newVersion] = _ownNow!;
        while (_adoptedAt.Count > Math.Max(_opt.JournalCommits, 1) + 8)
        {
            long first = long.MaxValue;
            foreach (long k in _adoptedAt.Keys)
            {
                first = k;
                break;
            }

            _adoptedAt.Remove(first);
            _ownAt.Remove(first);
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
        return _adoptedOptions is { } build ? build(snapshot, o) : o;
    }

    private StyleSourceOptions BuildStyleSourceOptions(WorkingSnapshot snapshot, StyleSourceOptions o)
    {
        if (!_adoptedEver && !_ownEver)
        {
            return o;
        }

        bool ownEver = _ownEver;
        Dictionary<Node, ElementSheet>? elementSheets = null;
        if (ownEver)
        {
            IReadOnlyDictionary<ulong, ElementSheet> own = _ownAt!.TryGetValue(snapshot.Version, out IReadOnlyDictionary<ulong, ElementSheet>? ownAt) ? ownAt : snapshot.Version <= _sheetsFrom ? new Dictionary<ulong, ElementSheet>() : _ownNow!;
            foreach (KeyValuePair<ulong, ElementSheet> kv in own)
            {
                int i = snapshot.IndexOf(kv.Key);
                if (i >= 0)
                {
                    (elementSheets ??= new Dictionary<Node, ElementSheet>())[snapshot.Document.GetNode(i)] = kv.Value;
                }
            }
        }

        IReadOnlyDictionary<ulong, ConstructedStyleSheet[]> state = _adoptedAt!.TryGetValue(snapshot.Version, out IReadOnlyDictionary<ulong, ConstructedStyleSheet[]>? at) ? at : snapshot.Version <= _sheetsFrom ? new Dictionary<ulong, ConstructedStyleSheet[]>() : _adoptedNow!;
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
            MaxImportedLength = o.MaxImportedLength,
            MaxMatchSteps = o.MaxMatchSteps,
            MatchLimitBehavior = o.MatchLimitBehavior,
            MaxSheets = o.MaxSheets,
            MaxRules = o.MaxRules,
            MaxLayers = o.MaxLayers,
            MaxNestedSelectorLength = o.MaxNestedSelectorLength,
            ValueCacheCapacity = o.ValueCacheCapacity,
            DeclarationValidator = o.DeclarationValidator,
            ElementSheets = elementSheets ?? (ownEver ? null : o.ElementSheets),
            DocumentAdoptedStyleSheets = document,
            ShadowAdoptedStyleSheets = shadow.Count > 0 ? shadow : null,
        };
    }
}
