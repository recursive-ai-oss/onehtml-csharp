using System;
using System.Collections;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The specified values of an element's winning custom properties, read from the winners: no table of their own.</summary>
internal sealed class WinnerTokens(Dictionary<string, StyleValue> winners) : IReadOnlyDictionary<string, ComponentValueList>
{
    public ComponentValueList this[string key] => winners[key].Tokens;

    public IEnumerable<string> Keys => winners.Keys;

    public IEnumerable<ComponentValueList> Values
    {
        get
        {
            foreach (StyleValue value in winners.Values)
            {
                yield return value.Tokens;
            }
        }
    }

    public int Count => winners.Count;

    public bool ContainsKey(string key) => winners.ContainsKey(key);

    public bool TryGetValue(string key, out ComponentValueList value)
    {
        bool found = winners.TryGetValue(key, out StyleValue? winner);
        value = found ? winner!.Tokens : default;
        return found;
    }

    public IEnumerator<KeyValuePair<string, ComponentValueList>> GetEnumerator()
    {
        foreach (KeyValuePair<string, StyleValue> kv in winners)
        {
            yield return new(kv.Key, kv.Value.Tokens);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
