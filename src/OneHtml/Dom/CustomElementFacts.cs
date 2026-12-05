using System.Collections;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>
/// What a snapshot of a mutable document knows about custom elements: which HTML elements are not <c>:defined</c> (custom element state
/// undefined, failed or precustomized) and each element's custom states for <c>:state()</c>. Built at snapshot time, immutable after.
/// </summary>
internal sealed class CustomElementFacts(BitArray undefined, Dictionary<int, string[]>? states)
{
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
