using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// The DOM steps that keep a select's selectedcontent elements in step with its selected option (HTML 4.10.7 and 4.10.10, 4.10.17), for a
// select without the multiple attribute. They run from the primitives that link and unlink nodes and change attributes, and from the parser
// when an option's children have been parsed ("option HTML element children parsed steps"), so a parse into the working document and a script's
// edits give the same result. Everything returns at once while the document has never held a selectedcontent element.
//
// Choices the standard leaves to the host's task model: its "queue a microtask" runs here as soon as the mutation is done (a mutation that
// moves, inserts or replaces children runs it once, when the whole change is done); a select with the multiple attribute is not given clones of its options.
public sealed partial class MutableDocument
{
    private sealed class ScCache
    {
        public int Selected = -1;
        public int FirstEnabled = -1;
        public bool Valid;

        // The select's enabled selectedcontent elements in tree order, good while ContentsVersion is current.
        public List<int>? Contents;
        public int ContentsVersion;
    }

    private bool _scEver;
    private int _scBusy;
    private int _scDefer;
    private HashSet<int>? _scPending;
    private Dictionary<ulong, ScCache>? _scCache;

    // The elements in any remembered list, and a count of the times one of them, or a new enabled one, was linked or unlinked. Without the lists
    // every option a parser appends would walk its whole select again.
    private HashSet<int>? _scListed;
    private int _scContentsVersion;

    // The node the parser is inserting, and a selectedcontent it appended that waits for its copy until the insertion is recorded.
    private int _scParserNode = -1;
    private (int Select, int Content)? _scAppended;

    private bool ScIs(int s, int name) => _kind[s] == (byte)NodeKind.Element && _ns[s] == (byte)ElementNamespace.Html && _name[s] == name;

    // HTML 4.10.7 "get the nearest ancestor select" for an element whose parent chain starts at `start`.
    private int ScNearestSelectFrom(int start)
    {
        bool optgroup = false;
        for (int a = start; a >= 0; a = _parent[a])
        {
            if (_kind[a] != (byte)NodeKind.Element || _ns[a] != (byte)ElementNamespace.Html)
            {
                continue;
            }

            int name = _name[a];
            if (name is N.Datalist or N.Hr or N.Option or N.Selectedcontent)
            {
                return -1;
            }

            if (name == N.Optgroup)
            {
                if (optgroup)
                {
                    return -1;
                }

                optgroup = true;
            }
            else if (name == N.Select)
            {
                return a;
            }
        }

        return -1;
    }

    // HTML 4.10.17 "recalculate a selectedcontent element's disabledness": the nearest select, and false when the element is disabled.
    private int ScContentSelect(int content)
    {
        int nearest = -1;
        for (int a = _parent[content]; a >= 0; a = _parent[a])
        {
            if (_kind[a] != (byte)NodeKind.Element || _ns[a] != (byte)ElementNamespace.Html)
            {
                continue;
            }

            int name = _name[a];
            if (name == N.Select)
            {
                if (nearest >= 0)
                {
                    return -1;
                }

                nearest = a;
            }
            else if (name is N.Option or N.Selectedcontent)
            {
                return -1;
            }
        }

        return nearest;
    }

    private bool ScHasAttr(int e, int atom) => FindAttr(e, AttributeNamespace.None, atom) >= 0;

    private long ScDisplaySize(int select)
    {
        long size = ScHasAttr(select, N.Multiple) ? 4 : 1;
        int i = FindAttr(select, AttributeNamespace.None, N.Size);
        if (i >= 0 && ScParseNonNegative(_pool.AsSpan(_aOff[i], _aLen[i]), out long v))
        {
            size = v;
        }

        return size;
    }

    // HTML 2.3.4.2 "rules for parsing non-negative integers".
    private static bool ScParseNonNegative(ReadOnlySpan<char> s, out long value)
    {
        value = 0;
        int i = 0;
        while (i < s.Length && s[i] is ' ' or '\t' or '\n' or '\f' or '\r')
        {
            i++;
        }

        bool negative = false;
        if (i < s.Length && s[i] is '-' or '+')
        {
            negative = s[i] == '-';
            i++;
        }

        if (i >= s.Length || s[i] is < '0' or > '9')
        {
            return false;
        }

        while (i < s.Length && s[i] is >= '0' and <= '9')
        {
            value = Math.Min((value * 10) + (s[i] - '0'), int.MaxValue);
            i++;
        }

        return !negative || value == 0;
    }

    private bool ScIsDisabledOption(int option) =>
        ScHasAttr(option, N.Disabled) || (_parent[option] >= 0 && ScIs(_parent[option], N.Optgroup) && ScHasAttr(_parent[option], N.Disabled));

    // The selectedness setting algorithm (HTML 4.10.7): the last option with the selected attribute, else the first enabled option when the display size is 1.
    private ScCache ScCompute(int select)
    {
        var stack = new Stack<int>();
        stack.Push(select);
        int lastSelected = -1;
        int firstEnabled = -1;
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            if (n != select && ScIs(n, N.Option) && ScNearestSelectFrom(_parent[n]) == select)
            {
                if (ScHasAttr(n, N.Selected))
                {
                    lastSelected = n;
                }

                if (firstEnabled < 0 && !ScIsDisabledOption(n))
                {
                    firstEnabled = n;
                }
            }

            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }
        }

        var cache = new ScCache { FirstEnabled = firstEnabled, Valid = true };
        cache.Selected = lastSelected >= 0 ? lastSelected : (firstEnabled >= 0 && ScDisplaySize(select) == 1 ? firstEnabled : -1);
        (_scCache ??= [])[KeyOf(select)] = cache;
        return cache;
    }

    private int ScSelected(int select)
    {
        if (_scCache is not null && _scCache.TryGetValue(KeyOf(select), out ScCache? c) && c.Valid)
        {
            return c.Selected;
        }

        return ScCompute(select).Selected;
    }

    private void ScInvalidate(int select)
    {
        if (_scCache is not null && _scCache.TryGetValue(KeyOf(select), out ScCache? c))
        {
            c.Valid = false;
        }
    }

    private static bool ScExcluded(MutableDocument d, int n) =>
        d._kind[n] == (byte)NodeKind.Element
        && ((d._ns[n] == (byte)ElementNamespace.Html && d._name[n] is N.Script or N.Frame or N.Iframe or N.Embed or N.Object)
            || (d._ns[n] == (byte)ElementNamespace.Svg && d._name[n] == N.Script));

    // HTML 4.10.7 "update a select's descendant selectedcontent elements": for each selectedcontent of the select, clone the selected option's children into it.
    private void ScUpdateSelect(int select)
    {
        if (_scBusy > 0)
        {
            return;
        }

        if (_scDefer > 0)
        {
            (_scPending ??= []).Add(select);
            return;
        }

        if (ScHasAttr(select, N.Multiple))
        {
            return;
        }

        _scBusy++;
        try
        {
            int option = ScSelected(select);
            List<int> contents = ScContentsOf(select);
            ScCheckCopiesFit(option, contents.Count);
            foreach (int content in contents)
            {
                ScFill(content, option);
            }
        }
        finally
        {
            _scBusy--;
        }
    }

    // Every selectedcontent element gets its own copy of the option, so their number times its size is checked against MaxNodes
    // before the first copy, instead of after millions of nodes. Replaced copies keep their slots until the next commit, so the sum
    // is never more than what the copies would take.
    private void ScCheckCopiesFit(int option, int copies)
    {
        if (option < 0 || copies < 2)
        {
            return;
        }

        long nodes = 0;
        var work = new Stack<int>();
        work.Push(option);
        while (work.Count > 0)
        {
            for (int c = _first[work.Pop()]; c >= 0; c = _next[c])
            {
                if (ScExcluded(this, c))
                {
                    continue;
                }

                nodes++;
                if (_kind[c] == (byte)NodeKind.Element && _aux[c] >= 0 && _kind[_aux[c]] == (byte)NodeKind.DocumentFragment)
                {
                    nodes++;
                    work.Push(_aux[c]);
                }

                work.Push(c);
            }
        }

        if (_live + _pendingFree.Count + (nodes * copies) > _opt.MaxNodes)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxNodes (" + _opt.MaxNodes + ") would be exceeded.");
        }
    }

    // A selectedcontent the parser appended after everything else in its select changes neither the selectedness nor what the others
    // hold, so it alone is filled, as Document.Parse does. Updating all of them for each one would copy the option a quadratic number
    // of times. False when the remembered list cannot simply take it at its end.
    private bool ScAppendedContent(int content)
    {
        int select = ScContentSelect(content);
        if (select < 0 || _first[content] >= 0 || _scCache is null || !_scCache.TryGetValue(KeyOf(select), out ScCache? c) || !c.Valid
            || c.Contents is null || c.ContentsVersion != _scContentsVersion || ScHasAttr(select, N.Multiple))
        {
            return false;
        }

        for (int x = content; x != select; x = _parent[x])
        {
            if (_next[x] >= 0)
            {
                return false;
            }
        }

        c.Contents.Add(content);
        (_scListed ??= []).Add(content);
        c.ContentsVersion = ++_scContentsVersion;
        _scAppended = (select, content);
        return true;
    }

    // "update a selectedcontent": replace all with the clones of the option's children, or with nothing when no option is selected.
    private void ScFill(int content, int option)
    {
        if ((option < 0 || _first[option] < 0) && _first[content] < 0)
        {
            return;
        }

        var clones = new List<int>();
        if (option >= 0)
        {
            for (int c = _first[option]; c >= 0; c = _next[c])
            {
                if (ScExcluded(this, c))
                {
                    continue;
                }

                int clone = CloneNode(Make(c), true).Slot;
                ScPrune(clone);
                clones.Add(clone);
            }
        }

        ReplaceAllChildren(content, clones.ToArray());
    }

    // The clone algorithm's excludeDescendant: scripts, frames, embeds and objects are left out of the copy.
    private void ScPrune(int root)
    {
        var stack = new Stack<int>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            int c = _first[n];
            while (c >= 0)
            {
                int next = _next[c];
                if (ScExcluded(this, c))
                {
                    UnlinkFromParent(c);
                }
                else
                {
                    stack.Push(c);
                }

                c = next;
            }
        }
    }

    private List<int> ScContentsOf(int select)
    {
        ScCache? cache = null;
        _scCache?.TryGetValue(KeyOf(select), out cache);
        if (cache?.Contents is { } known && cache.ContentsVersion == _scContentsVersion)
        {
            return known;
        }

        var stack = new Stack<int>();
        var contents = new List<int>();
        stack.Push(select);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            if (n != select && ScIs(n, N.Selectedcontent) && ScContentSelect(n) == select)
            {
                contents.Add(n);
                (_scListed ??= []).Add(n);
            }

            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }
        }

        if (cache is not null)
        {
            cache.Contents = contents;
            cache.ContentsVersion = _scContentsVersion;
        }

        return contents;
    }

    // A selectedcontent element was linked or unlinked: the lists are stale when it is in one, or could now belong in one.
    private void ScContentMoved(int n, bool linked)
    {
        if ((_scListed is not null && _scListed.Contains(n)) || (linked && ScContentSelect(n) >= 0))
        {
            _scContentsVersion++;
        }
    }

    // The same for every one in a subtree that the steps below do not otherwise walk (the copies the update itself makes and drops).
    private void ScContentsMoved(int root, bool linked)
    {
        var stack = new Stack<int>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            if (ScIs(n, N.Selectedcontent))
            {
                ScContentMoved(n, linked);
            }

            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }
        }
    }

    private void ScNote(int select)
    {
        ScInvalidate(select);
        ScUpdateSelect(select);
    }

    // After `node` was linked into the tree.
    private void ScAfterInsert(int node)
    {
        if (!_scEver)
        {
            return;
        }

        if (_scBusy > 0)
        {
            ScContentsMoved(node, linked: true);
            return;
        }

        int single = -1;
        List<int>? several = null;
        var stack = new Stack<int>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            if (_kind[n] == (byte)NodeKind.Element && _ns[n] == (byte)ElementNamespace.Html)
            {
                int select = -1;
                if (_name[n] == N.Option)
                {
                    select = ScNearestSelectFrom(_parent[n]);
                    if (select >= 0 && n == node && ScAppendedOption(select, n))
                    {
                        continue;
                    }
                }
                else if (_name[n] == N.Selectedcontent)
                {
                    if (n == _scParserNode && n == node && ScAppendedContent(n))
                    {
                        continue;
                    }

                    ScContentMoved(n, linked: true);
                    select = ScContentSelect(n);
                }
                else if (_name[n] == N.Select)
                {
                    select = n;
                }

                if (select >= 0 && select != single && (several is null || !several.Contains(select)))
                {
                    if (single < 0)
                    {
                        single = select;
                    }
                    else
                    {
                        (several ??= []).Add(select);
                    }
                }
            }

            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }
        }

        if (single >= 0)
        {
            ScNote(single);
        }

        if (several is not null)
        {
            foreach (int s in several)
            {
                ScNote(s);
            }
        }
    }

    // An option that went in at the end of the select's options changes the selectedness only when it has the selected attribute or is the first enabled one;
    // true when the cache has taken it in (the common case while a parser appends options one by one).
    private bool ScAppendedOption(int select, int option)
    {
        if (_scCache is null || !_scCache.TryGetValue(KeyOf(select), out ScCache? c) || !c.Valid || _first[option] >= 0)
        {
            return false;
        }

        for (int x = option; x != select; x = _parent[x])
        {
            if (_next[x] >= 0)
            {
                return false;
            }
        }

        if (ScHasAttr(option, N.Selected))
        {
            // The last option with the attribute is the selected one, and this one is last.
            if (c.FirstEnabled < 0 && !ScIsDisabledOption(option))
            {
                c.FirstEnabled = option;
            }

            c.Selected = option;
            ScUpdateSelect(select);
            return true;
        }

        if (c.FirstEnabled < 0 && !ScIsDisabledOption(option))
        {
            c.FirstEnabled = option;
            if (c.Selected < 0 && ScDisplaySize(select) == 1)
            {
                c.Selected = option;
                return false;
            }
        }

        return true;
    }

    // After `node` was unlinked from `oldParent`.
    private void ScAfterRemove(int oldParent, int node)
    {
        if (!_scEver)
        {
            return;
        }

        if (_scListed is not null)
        {
            ScContentsMoved(node, linked: false);
        }

        if (_scBusy > 0)
        {
            return;
        }

        bool hasOption = false;
        var stack = new Stack<int>();
        stack.Push(node);
        while (stack.Count > 0 && !hasOption)
        {
            int n = stack.Pop();
            if (ScIs(n, N.Option))
            {
                hasOption = true;
                break;
            }

            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }
        }

        if (!hasOption)
        {
            return;
        }

        int select = ScNearestSelectFrom(oldParent);
        if (select >= 0)
        {
            ScNote(select);
        }
    }

    private void ScAttributeChanged(int e, int atom)
    {
        if (!_scEver || _scBusy > 0 || _kind[e] != (byte)NodeKind.Element || _ns[e] != (byte)ElementNamespace.Html)
        {
            return;
        }

        int name = _name[e];
        if (name == N.Option && atom is N.Selected or N.Disabled)
        {
            int select = ScNearestSelectFrom(_parent[e]);
            if (select >= 0)
            {
                ScNote(select);
            }
        }
        else if (name == N.Optgroup && atom == N.Disabled)
        {
            int select = ScNearestSelectFrom(e);
            if (select >= 0)
            {
                ScNote(select);
            }
        }
        else if (name == N.Select && atom is N.Size or N.Multiple)
        {
            ScNote(e);
        }
    }

    private void ScBeginDefer() => _scDefer++;

    private void ScEndDefer()
    {
        if (--_scDefer > 0)
        {
            return;
        }

        if (_scAppended is (int select, int content))
        {
            _scAppended = null;
            if (_scBusy == 0 && (_flags[content] & FLive) != 0)
            {
                _scBusy++;
                try
                {
                    ScFill(content, ScSelected(select));
                }
                finally
                {
                    _scBusy--;
                }
            }
        }

        if (_scPending is null)
        {
            return;
        }

        int[] selects = [.. _scPending];
        _scPending.Clear();
        foreach (int s in selects)
        {
            if ((_flags[s] & FLive) != 0)
            {
                // Whatever changed the selectedness has already said so; an appended option is in the cache already.
                ScUpdateSelect(s);
            }
        }
    }

    // "option HTML element children parsed steps" (HTML 4.10.10): the parser popped an option; when it is the selected one, the select's selectedcontent elements are updated.
    internal void ParserOptionPopped(int option)
    {
        if (!_scEver || _scBusy > 0 || !ScIs(option, N.Option))
        {
            return;
        }

        int select = ScNearestSelectFrom(_parent[option]);
        if (select < 0 || ScHasAttr(select, N.Multiple) || ScSelected(select) != option)
        {
            return;
        }

        ScUpdateSelect(select);
    }
}
