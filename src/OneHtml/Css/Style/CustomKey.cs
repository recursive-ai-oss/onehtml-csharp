using System;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// What the custom properties of an element are computed from: the parent's set and the declarations that won, compared as objects. Elements that
/// share a parent set and the rules they match give the same key. The arrays must not change after they are used in one.
/// </summary>
internal readonly struct CustomKey : IEquatable<CustomKey>
{
    private readonly CustomProps _inherited;
    private readonly string[] _names;
    private readonly StyleValue[] _values;
    private readonly int _hash;

    public CustomKey(CustomProps inherited, string[] names, StyleValue[] values, int valuesHash)
    {
        _inherited = inherited;
        _names = names;
        _values = values;
        _hash = HashCode.Combine(RuntimeHelpers.GetHashCode(inherited), valuesHash);
    }

    public bool Equals(CustomKey other)
    {
        if (_hash != other._hash || !ReferenceEquals(_inherited, other._inherited) || _values.Length != other._values.Length)
        {
            return false;
        }

        if (ReferenceEquals(_values, other._values) && ReferenceEquals(_names, other._names))
        {
            return true;
        }

        for (int i = 0; i < _values.Length; i++)
        {
            if (!ReferenceEquals(_values[i], other._values[i]) || !string.Equals(_names[i], other._names[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => obj is CustomKey other && Equals(other);

    public override int GetHashCode() => _hash;
}
