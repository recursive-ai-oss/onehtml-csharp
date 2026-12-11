using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The values <c>env()</c> reads (CSS Environment Variables 1). An immutable map from a variable name, with the integer indices of an array-like variable, to the CSS
/// text it stands for. <see cref="Default"/> holds what a plain rectangular window without an on-screen keyboard has: the safe-area insets and keyboard insets are
/// <c>0px</c>, <c>preferred-text-scale</c> is <c>1</c>, and nothing else is defined (the <c>titlebar-area-*</c> variables exist only for an app that draws into its
/// title bar, so a host that does says so with <see cref="With(string, string)"/>). Names are case-sensitive. A host builds the values it wants and gives them to
/// <see cref="StyleContext.Environment"/>; a name that is not defined makes <c>env()</c> use its fallback.
/// </summary>
public sealed class EnvironmentValues : IEquatable<EnvironmentValues>
{
    /// <summary>The longest value text a variable may have, in UTF-16 units.</summary>
    public const int MaxValueLength = 1024;

    private static readonly string[] DefaultZeroLengths =
    [
        "safe-area-inset-top", "safe-area-inset-right", "safe-area-inset-bottom", "safe-area-inset-left",
        "safe-area-max-inset-top", "safe-area-max-inset-right", "safe-area-max-inset-bottom", "safe-area-max-inset-left",
        "keyboard-inset-top", "keyboard-inset-right", "keyboard-inset-bottom", "keyboard-inset-left", "keyboard-inset-width", "keyboard-inset-height",
    ];

    private readonly Dictionary<string, string> _values;
    private int _hash;

    private EnvironmentValues(Dictionary<string, string> values) => _values = values;

    /// <summary>The values of a plain rectangular window: see the type remarks. Shared; never changes.</summary>
    public static EnvironmentValues Default { get; } = CreateDefault();

    private static EnvironmentValues CreateDefault()
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in DefaultZeroLengths)
        {
            d[name] = "0px";
        }

        d["preferred-text-scale"] = "1";
        return new EnvironmentValues(d);
    }

    /// <summary>The number of variable entries (a variable with indices counts once per index combination).</summary>
    public int Count => _values.Count;

    /// <summary>The value text of a variable without indices, or null when it is not defined.</summary>
    /// <param name="name">The variable name, for example <c>safe-area-inset-top</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public string? Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _values.TryGetValue(name, out string? v) ? v : null;
    }

    /// <summary>The value text of a variable, or null when it is not defined for exactly these indices.</summary>
    /// <param name="name">The variable name.</param>
    /// <param name="indices">The integer indices of an array-like variable, such as <c>viewport-segment-width 0 1</c>; empty for a plain one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public string? Get(string name, ReadOnlySpan<int> indices)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _values.TryGetValue(Key(name, indices), out string? v) ? v : null;
    }

    /// <summary>The same values with a variable (without indices) set.</summary>
    /// <param name="name">The variable name: a CSS identifier. Setting a name again replaces its value.</param>
    /// <param name="value">The CSS text <c>env()</c> is replaced by, for example <c>24px</c>. Not empty, at most <see cref="MaxValueLength"/> characters, with no <c>;</c>, <c>!</c> or bad string.</param>
    /// <exception cref="ArgumentException">The name is not an identifier, or the value is not usable text.</exception>
    public EnvironmentValues With(string name, string value) => With(name, [], value);

    /// <summary>The same values with a variable set, for the given indices.</summary>
    /// <param name="name">The variable name: a CSS identifier.</param>
    /// <param name="indices">Zero or more non-negative integers addressing one entry of an array-like variable.</param>
    /// <param name="value">The CSS text; see <see cref="With(string, string)"/>.</param>
    /// <exception cref="ArgumentException">The name is not an identifier, an index is negative, or the value is not usable text.</exception>
    public EnvironmentValues With(string name, ReadOnlySpan<int> indices, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        CheckName(name);
        foreach (int i in indices)
        {
            if (i < 0)
            {
                throw new ArgumentException("An index is negative.", nameof(indices));
            }
        }

        CheckValue(value);
        var copy = new Dictionary<string, string>(_values, StringComparer.Ordinal)
        {
            [Key(name, indices)] = value.Trim(),
        };
        return new EnvironmentValues(copy);
    }

    /// <summary>The same values with a variable (without indices) undefined, so <c>env()</c> uses its fallback. Returns this when it was not defined.</summary>
    /// <param name="name">The variable name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public EnvironmentValues Without(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_values.ContainsKey(name))
        {
            return this;
        }

        var copy = new Dictionary<string, string>(_values, StringComparer.Ordinal);
        copy.Remove(name);
        return new EnvironmentValues(copy);
    }

    /// <summary>Value equality: the same variables with the same texts.</summary>
    /// <param name="other">The values to compare with.</param>
    public bool Equals(EnvironmentValues? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || other._values.Count != _values.Count)
        {
            return false;
        }

        foreach (KeyValuePair<string, string> kv in _values)
        {
            if (!other._values.TryGetValue(kv.Key, out string? v) || !string.Equals(v, kv.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as EnvironmentValues);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        if (_hash == 0)
        {
            int h = _values.Count;
            foreach (KeyValuePair<string, string> kv in _values)
            {
                // Order-independent, so equal maps agree.
                h += StringComparer.Ordinal.GetHashCode(kv.Key) ^ (StringComparer.Ordinal.GetHashCode(kv.Value) * 31);
            }

            _hash = h == 0 ? 1 : h;
        }

        return _hash;
    }

    internal string? Lookup(string name, int indices, TokenRange args)
    {
        // Indices are rare: the plain case is a direct lookup.
        if (indices == 0)
        {
            return _values.TryGetValue(name, out string? v) ? v : null;
        }

        var list = new List<int>(indices);
        int j = args.SkipWs(args.Next(args.SkipWs(args.From)));
        while (j < args.To && args.Kind(j) == CssTokenKind.Number && list.Count < indices)
        {
            list.Add((int)Math.Min(args.Number(j), int.MaxValue));
            j = args.SkipWs(args.Next(j));
        }

        return _values.TryGetValue(Key(name, list.ToArray()), out string? w) ? w : null;
    }

    private static string Key(string name, ReadOnlySpan<int> indices)
    {
        if (indices.IsEmpty)
        {
            return name;
        }

        var sb = new StringBuilder(name);
        foreach (int i in indices)
        {
            sb.Append(' ').Append(i.ToString(CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    private static void CheckName(string name)
    {
        if (name.Length == 0 || name.Length > 256)
        {
            throw new ArgumentException("The name is empty or too long.", nameof(name));
        }

        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            bool ok = c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_' or '-' or > '\u007f' || (i > 0 && c is >= '0' and <= '9');
            if (!ok || (i == 0 && c == '-' && name.Length > 1 && name[1] is >= '0' and <= '9'))
            {
                throw new ArgumentException("The name is not a CSS identifier.", nameof(name));
            }
        }
    }

    private static void CheckValue(string value)
    {
        string t = value.Trim();
        if (t.Length == 0 || t.Length > MaxValueLength)
        {
            throw new ArgumentException("The value is empty or longer than " + MaxValueLength.ToString(CultureInfo.InvariantCulture) + " characters.", nameof(value));
        }

        ComponentValueList list = CssTree.ParseComponentValueList(t).Values;
        TokenRange r = TokenRange.Of(list);
        int tokens = 0;
        for (int i = r.From; i < r.To; i = r.Next(i))
        {
            tokens++;
            if (r.Kind(i) is CssTokenKind.BadString or CssTokenKind.BadUrl or CssTokenKind.Semicolon or CssTokenKind.RightParen or CssTokenKind.RightBracket or CssTokenKind.RightBrace || r.IsDelim(i, '!'))
            {
                throw new ArgumentException("The value is not usable CSS text.", nameof(value));
            }
        }

        if (tokens == 0)
        {
            throw new ArgumentException("The value has no tokens.", nameof(value));
        }
    }
}
