using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The computed custom properties of a style, by name. A page often defines hundreds or thousands of them on the root and changes a few further
/// down, so a set is a table shared with other sets plus this set's own differences from it: memory follows what changes, not what is
/// inherited. A lookup probes at most the differences and then the table. Immutable; safe to read from any thread.
/// </summary>
internal sealed class CustomValues : IReadOnlyDictionary<string, string>
{
    // How many differences a set may carry before the sets built on it get a table of their own (made once and shared by all of them),
    // so that a chain of elements each changing something copies a short list, not an ever longer one.
    private const int MinInheritedChanges = 32;
    private const int InheritedChangesDivisor = 32;

    public static readonly CustomValues Empty = new(new Dictionary<string, string>(StringComparer.Ordinal), null, 0);

    // Neither dictionary is written after the constructor. A null value in _changes means the name is removed.
    private readonly Dictionary<string, string> _table;
    private readonly Dictionary<string, string?>? _changes;

    // One bit for each changed name (see Bit): most lookups are of names this set does not change, and they then hash the name once.
    private readonly ulong _changedBits;
    private CustomValues? _flat;
    private Dictionary<string, string>? _dictionary;

    private CustomValues(Dictionary<string, string> table, Dictionary<string, string?>? changes, int count)
    {
        _table = table;
        _changes = changes;
        Count = count;
        if (changes is not null)
        {
            foreach (string name in changes.Keys)
            {
                _changedBits |= Bit(name);
            }
        }
    }

    public int Count { get; }

    public string this[string key] => TryGetValue(key, out string? value) ? value : throw new KeyNotFoundException(key);

    public IEnumerable<string> Keys
    {
        get
        {
            foreach (KeyValuePair<string, string> kv in this)
            {
                yield return kv.Key;
            }
        }
    }

    public IEnumerable<string> Values
    {
        get
        {
            foreach (KeyValuePair<string, string> kv in this)
            {
                yield return kv.Value;
            }
        }
    }

    // The two tables last found to hold the same names and values on this thread. After the rules are gathered again every
    // element compares a set built on the old table with one built on the new, so one comparison answers for all of them.
    [ThreadStatic]
    private static Dictionary<string, string>? t_tableA;

    [ThreadStatic]
    private static Dictionary<string, string>? t_tableB;

    /// <summary>Whether both sets hold the same names with the same values.</summary>
    public bool SameAs(CustomValues other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (Count != other.Count)
        {
            return false;
        }

        if (SameTable(_table, other._table))
        {
            // Over equal tables only a changed name can differ.
            return ChangesAgree(this, other) && ChangesAgree(other, this);
        }

        foreach (KeyValuePair<string, string> kv in this)
        {
            if (!other.TryGetValue(kv.Key, out string? value) || !string.Equals(value, kv.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ChangesAgree(CustomValues from, CustomValues to)
    {
        if (from._changes is null)
        {
            return true;
        }

        foreach (string name in from._changes.Keys)
        {
            bool here = from.TryGetValue(name, out string? a);
            if (here != to.TryGetValue(name, out string? b) || (here && !string.Equals(a, b, StringComparison.Ordinal)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameTable(Dictionary<string, string> a, Dictionary<string, string> b)
    {
        if (ReferenceEquals(a, b) || (ReferenceEquals(a, t_tableA) && ReferenceEquals(b, t_tableB)))
        {
            return true;
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (KeyValuePair<string, string> kv in a)
        {
            if (!b.TryGetValue(kv.Key, out string? value) || !string.Equals(value, kv.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        t_tableA = a;
        t_tableB = b;
        return true;
    }

    public bool ContainsKey(string key) => TryGetValue(key, out _);

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_changes is not null && (_changedBits & Bit(key)) != 0 && _changes.TryGetValue(key, out string? changed))
        {
            value = changed;
            return changed is not null;
        }

        return _table.TryGetValue(key, out value);
    }

    // Reads a few characters only; names that share them merely probe the differences and miss.
    private static ulong Bit(string name)
    {
        int n = name.Length;
        return n == 0 ? 1UL : 1UL << ((((n * 31) + name[n - 1]) * 31 + name[n / 2]) & 63);
    }

    /// <summary>This set with <paramref name="edits"/> applied (a null value removes the name): this instance when none of them changes anything.</summary>
    public CustomValues With(Dictionary<string, string?> edits)
    {
        List<(string Name, string? Value, bool Had)>? real = null;
        foreach (KeyValuePair<string, string?> e in edits)
        {
            bool had = TryGetValue(e.Key, out string? old);
            if (e.Value is null ? had : !had || !string.Equals(old, e.Value, StringComparison.Ordinal))
            {
                (real ??= new(edits.Count)).Add((e.Key, e.Value, had));
            }
        }

        if (real is null)
        {
            return this;
        }

        CustomValues from = _changes is { } own && own.Count > Math.Max(MinInheritedChanges, _table.Count / InheritedChangesDivisor) ? Flat() : this;
        var changes = new Dictionary<string, string?>((from._changes?.Count ?? 0) + real.Count, StringComparer.Ordinal);
        if (from._changes is not null)
        {
            foreach (KeyValuePair<string, string?> kv in from._changes)
            {
                changes.Add(kv.Key, kv.Value);
            }
        }

        int count = from.Count;
        foreach ((string name, string? value, bool had) in real)
        {
            count += (value is null ? 0 : 1) - (had ? 1 : 0);
            bool asInTable = from._table.TryGetValue(name, out string? shared) ? string.Equals(shared, value, StringComparison.Ordinal) : value is null;
            if (asInTable)
            {
                changes.Remove(name);
            }
            else
            {
                changes[name] = value;
            }
        }

        if (changes.Count == 0)
        {
            return new CustomValues(from._table, null, count);
        }

        var result = new CustomValues(from._table, changes, count);

        // Differences of half the table's size save too little to be worth a second probe per lookup.
        return changes.Count > (from._table.Count / 2) + 16 ? result.Flat() : result;
    }

    // The same set as one table, built on first need and kept: every set derived from this one shares it.
    private CustomValues Flat()
    {
        if (_changes is null)
        {
            return this;
        }

        if (Volatile.Read(ref _flat) is { } made)
        {
            return made;
        }

        var table = new Dictionary<string, string>(Count, StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> kv in this)
        {
            table.Add(kv.Key, kv.Value);
        }

        var flat = new CustomValues(table, null, Count);
        return Interlocked.CompareExchange(ref _flat, flat, null) ?? flat;
    }

    // The set as callers of the public API get it: a dictionary of its own, so that nothing done to it reaches the tables the cascade shares.
    // Built on first request and kept, so that styles holding this set all return one instance.
    public Dictionary<string, string> ToDictionary()
    {
        if (Volatile.Read(ref _dictionary) is { } made)
        {
            return made;
        }

        Dictionary<string, string> dictionary;
        if (_changes is null)
        {
            dictionary = new Dictionary<string, string>(_table, StringComparer.Ordinal);
        }
        else
        {
            dictionary = new Dictionary<string, string>(Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> kv in this)
            {
                dictionary.Add(kv.Key, kv.Value);
            }
        }

        return Interlocked.CompareExchange(ref _dictionary, dictionary, null) ?? dictionary;
    }

    // Order: the shared table's names in its order (a changed value in place), then the names only this set has. It follows from the
    // declarations alone, so it is the same on every run.
    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => _changes is null ? _table.GetEnumerator() : Merged(_changes);

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private IEnumerator<KeyValuePair<string, string>> Merged(Dictionary<string, string?> changes)
    {
        foreach (KeyValuePair<string, string> kv in _table)
        {
            if (!changes.TryGetValue(kv.Key, out string? changed))
            {
                yield return kv;
            }
            else if (changed is not null)
            {
                yield return new(kv.Key, changed);
            }
        }

        foreach (KeyValuePair<string, string?> kv in changes)
        {
            if (kv.Value is not null && !_table.ContainsKey(kv.Key))
            {
                yield return new(kv.Key, kv.Value);
            }
        }
    }
}
