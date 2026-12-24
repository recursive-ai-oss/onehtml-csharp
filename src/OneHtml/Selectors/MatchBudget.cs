using System;
using System.Collections.Concurrent;
using System.Threading;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// The match steps of one computation of a document's styles (<see cref="Css.StyleSourceOptions.MaxMatchSteps"/>). Every piece of work is
/// charged under a key, once however often it is done, so the total depends neither on caches nor on how many threads compute: an element or
/// pseudo-element by its index, and what many elements share (the marks of a <c>:has()</c> argument, the table of <c>:nth-child(of)</c>) by
/// what it was built for, when it is first used.
/// </summary>
internal sealed class MatchBudget(long max, bool throws)
{
    private readonly ConcurrentDictionary<(object Owner, long Index), bool> _charged = new();
    private long _spent;
    private volatile bool _exceeded;

    public long Max { get; } = max;

    /// <summary>True for a caller that wants an exception; false stops applying author and user rules instead.</summary>
    public bool Throws { get; } = throws;

    public bool Exceeded => _exceeded;

    public long Spent => Interlocked.Read(ref _spent);

    public bool IsCharged((object, long) key) => _charged.ContainsKey(key);

    public void Exceed() => _exceeded = true;

    /// <summary>Charges work not charged before. False when it would pass the limit, and from then on for every new key.</summary>
    public bool TryCharge((object, long) key, long steps)
    {
        if (_charged.ContainsKey(key))
        {
            return true;
        }

        if (_exceeded)
        {
            return false;
        }

        if (!_charged.TryAdd(key, true))
        {
            return true;
        }

        if (Interlocked.Add(ref _spent, steps) <= Max)
        {
            return true;
        }

        _exceeded = true;
        _charged.TryRemove(key, out _);
        return false;
    }
}

/// <summary>The steps of the one element or pseudo-element being cascaded, on one thread.</summary>
internal sealed class MatchMeter(MatchBudget budget, (object, long) key)
{
    public MatchBudget Budget { get; } = budget;

    public (object, long) Key { get; } = key;

    /// <summary>Its own steps so far; shared work is charged to the budget under its own key.</summary>
    public long Steps;

    /// <summary>The steps at which matching may give up; unbounded for what has been charged before.</summary>
    public long Allowance;

    /// <summary>Set when the limit was passed while matching.</summary>
    public bool Over;

    /// <summary>The limit has been passed: only the user-agent sheet's rules are tried, and nothing is counted.</summary>
    public bool UserAgentOnly;

    public void Share(object owner, long index, long steps)
    {
        // What was charged before keeps its rules, so work it shares is let through.
        if (!Budget.TryCharge((owner, index), steps) && Allowance != long.MaxValue)
        {
            Over = true;
        }
    }
}
