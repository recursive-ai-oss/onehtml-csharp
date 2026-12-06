using System.Collections;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>
/// What a snapshot of a mutable document knows about custom elements: which HTML elements are not <c>:defined</c> (custom element state
/// undefined, failed or precustomized) and each element's custom states for <c>:state()</c>. Built at snapshot time, immutable after.
/// </summary>
internal sealed class CustomElementFacts(BitArray undefined, Dictionary<int, string[]>? states, Dictionary<int, KeyValuePair<string, string>[]>? aria = null, Dictionary<int, string>? isValues = null, HashSet<int>? registryAttributes = null, HashSet<int>? formAssociated = null)
{
    public bool IsFormAssociated(int index) => formAssociated is not null && formAssociated.Contains(index);

    public string? IsValueOf(int index) => isValues is not null && isValues.TryGetValue(index, out string? v) ? v : null;

    public bool EmitsRegistryAttribute(int index) => registryAttributes is not null && registryAttributes.Contains(index);

    public string? AriaDefault(int index, string name)
    {
        if (aria is null || !aria.TryGetValue(index, out KeyValuePair<string, string>[]? list))
        {
            return null;
        }

        foreach (KeyValuePair<string, string> kv in list)
        {
            if (string.Equals(kv.Key, name, System.StringComparison.Ordinal))
            {
                return kv.Value;
            }
        }

        return null;
    }

    public bool HasAria(int index) => aria is not null && aria.ContainsKey(index);

    public bool IsUndefined(int index) => index < undefined.Count && undefined[index];

    public bool HasState(int index, string name)
    {
        if (states is null || !states.TryGetValue(index, out string[]? list))
        {
            return false;
        }

        foreach (string s in list)
        {
            if (string.Equals(s, name, System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
