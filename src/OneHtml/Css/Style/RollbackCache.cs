using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The copies <c>revert</c>, <c>revert-layer</c> and <c>revert-rule</c> make of the value they fall back to (<see cref="StyleValue.RolledBackFrom"/>),
/// kept so that elements rolling back the same way share a style. The value fallen back to is often a user-agent one, which lives as long as the
/// process, so the copies hang off the value that held the keyword, weakly: they go when the declaration that asked for them does.
/// </summary>
internal sealed class RollbackCache
{
    private sealed class Copies
    {
        public (StyleValue Of, StyleValue Result)[] List = [];
    }

    private readonly ConditionalWeakTable<StyleValue, Copies> _byKeyword = [];

    /// <summary><paramref name="value"/> as chosen by the rollback keyword in <paramref name="keyword"/>; the same object for the same two.</summary>
    public StyleValue Get(StyleValue value, StyleValue keyword)
    {
        Copies copies = _byKeyword.GetValue(keyword, static _ => new Copies());
        foreach ((StyleValue of, StyleValue result) in System.Threading.Volatile.Read(ref copies.List))
        {
            if (ReferenceEquals(of, value))
            {
                return result;
            }
        }

        lock (copies)
        {
            foreach ((StyleValue of, StyleValue result) in copies.List)
            {
                if (ReferenceEquals(of, value))
                {
                    return result;
                }
            }

            StyleValue made = value.RolledBack(keyword);
            System.Threading.Volatile.Write(ref copies.List, [.. copies.List, (value, made)]);
            return made;
        }
    }
}
