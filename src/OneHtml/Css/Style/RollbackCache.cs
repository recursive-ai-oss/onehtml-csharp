using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The copies <c>revert</c>, <c>revert-layer</c> and <c>revert-rule</c> make of the value they fall back to (<see cref="StyleValue.RolledBackFrom"/>),
/// kept so that elements rolling back the same way share a style. The value fallen back to is often a user-agent one, which lives as long as the
/// process, so the copies hang off the value that held the keyword, weakly: they go when the declaration that asked for them does. Each copy is
/// itself held weakly, since a long-lived keyword can fall back to one value after another (a presentational hint that keeps changing).
/// </summary>
internal sealed class RollbackCache
{
    private sealed class Copies
    {
        public (WeakReference<StyleValue> Of, WeakReference<StyleValue> Result)[] List = [];
    }

    private readonly ConditionalWeakTable<StyleValue, Copies> _byKeyword = [];

    /// <summary><paramref name="value"/> as chosen by the rollback keyword in <paramref name="keyword"/>; the same object for the same two while it is in use.</summary>
    public StyleValue Get(StyleValue value, StyleValue keyword)
    {
        Copies copies = _byKeyword.GetValue(keyword, static _ => new Copies());
        if (Find(System.Threading.Volatile.Read(ref copies.List), value) is { } held)
        {
            return held;
        }

        lock (copies)
        {
            if (Find(copies.List, value) is { } raced)
            {
                return raced;
            }

            StyleValue made = value.RolledBack(keyword);
            var list = new List<(WeakReference<StyleValue> Of, WeakReference<StyleValue> Result)>(copies.List.Length + 1);
            foreach ((WeakReference<StyleValue> of, WeakReference<StyleValue> result) in copies.List)
            {
                if (result.TryGetTarget(out _))
                {
                    list.Add((of, result));
                }
            }

            list.Add((new WeakReference<StyleValue>(value), new WeakReference<StyleValue>(made)));
            System.Threading.Volatile.Write(ref copies.List, [.. list]);
            return made;
        }
    }

    private static StyleValue? Find((WeakReference<StyleValue> Of, WeakReference<StyleValue> Result)[] list, StyleValue value)
    {
        foreach ((WeakReference<StyleValue> of, WeakReference<StyleValue> result) in list)
        {
            if (of.TryGetTarget(out StyleValue? held) && ReferenceEquals(held, value) && result.TryGetTarget(out StyleValue? copy))
            {
                return copy;
            }
        }

        return null;
    }
}
