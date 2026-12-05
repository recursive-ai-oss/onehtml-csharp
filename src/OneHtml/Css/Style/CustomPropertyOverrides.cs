using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>Which cascade origin a custom-property override takes part in (CSS Cascade 5 section 6.4).</summary>
public enum CustomPropertyOverrideOrigin
{
    /// <summary>
    /// The animation origin: an override beats every normal declaration, but an <c>!important</c> declaration of any origin still beats it.
    /// This is where the value of a running CSS or Web Animations animation sits.
    /// </summary>
    Animation = 0,

    /// <summary>The transition origin: the highest origin, above even <c>!important</c> declarations.</summary>
    Transition = 1,
}

/// <summary>
/// Values a caller supplies for custom properties of particular elements, applied at the place the animation (or transition) origin has in the
/// cascade: after the author's declarations are ranked and before computed-value time. A page animating <c>--angle</c> (a registered property)
/// hands the interpolated value here, and every standard property that reads <c>var(--angle)</c>, on that element and on the descendants that inherit
/// it, follows. Pass the object to <see cref="DocumentStyles.GetStyle(Node, CustomPropertyOverrides?)"/> or
/// <see cref="LiveDocumentStyles.GetStyle(Node, CustomPropertyOverrides?)"/>.
/// <para>
/// An override is a declared value, so it goes through everything a declared value does: <c>var()</c> in it is substituted, a registered property
/// computes it to its typed form under the element's own font size, <c>color-scheme</c> and viewport, and a value that does not match the registered
/// syntax is invalid at computed-value time (the property then behaves as <c>unset</c>: the inherited value for an inheriting property, the initial
/// value otherwise). A CSS-wide keyword works as in a declaration. Descendants inherit the computed result as they would an authored one.
/// </para>
/// <para>
/// Reads with an object that holds no overrides are the plain reads and cost nothing extra. Styles computed under overrides are cached in this
/// object (per element, and shared through the document's style table where they equal), so reading the same element again allocates nothing; changing
/// the overrides empties the cache. Reads may run on several threads; changing the overrides while another thread reads is not supported.
/// </para>
/// </summary>
public sealed class CustomPropertyOverrides
{
    private readonly Dictionary<int, List<(StyleValue Value, bool Transition)>> _byElement = [];
    private readonly object _gate = new();
    private Document? _document;
    private int _count;
    private object? _owner;
    private long _stamp;
    private ConcurrentDictionary<int, ComputedStyle> _cache = new();

    /// <summary>The number of overrides held.</summary>
    public int Count => _count;

    /// <summary>
    /// Sets (or replaces) the override of one custom property on one element for an origin.
    /// </summary>
    /// <param name="element">An element. All elements of one object must belong to the same document.</param>
    /// <param name="name">The custom property name, with its <c>--</c> prefix; case-sensitive.</param>
    /// <param name="value">The value as CSS text, as it would follow the colon in a declaration (no <c>!important</c>). Empty text is the empty value; a CSS-wide keyword is honoured.</param>
    /// <param name="origin">The origin; <see cref="CustomPropertyOverrideOrigin.Animation"/> by default.</param>
    /// <exception cref="ArgumentException">The node is not an element, belongs to another document than the earlier overrides, the name is not a custom property name, or the value is not valid in a custom property (an unbalanced bracket, a malformed <c>var()</c>).</exception>
    public void Set(Node element, string name, string value, CustomPropertyOverrideOrigin origin = CustomPropertyOverrideOrigin.Animation)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        if (element.IsNull || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element.", nameof(element));
        }

        if (name.Length < 3 || !name.StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException("A custom property name starts with two hyphens and has at least one more character.", nameof(name));
        }

        if (_document is not null && !ReferenceEquals(_document, element.Document))
        {
            throw new ArgumentException("The element belongs to another document than the earlier overrides.", nameof(element));
        }

        ComponentValueList tokens = CssTree.ParseComponentValueList(value).Values.Trimmed();
        if (!VarSubstitution.IsValidSyntax(tokens) || !IsDeclarationValue(tokens))
        {
            throw new ArgumentException("The value is not valid in a custom property.", nameof(value));
        }

        var v = new StyleValue(-1, name, tokens, CssWideKeywords.Detect(tokens), null, false, null);
        bool transition = origin == CustomPropertyOverrideOrigin.Transition;
        if (!_byElement.TryGetValue(element.Index, out List<(StyleValue Value, bool Transition)>? list))
        {
            _byElement[element.Index] = list = [];
        }

        int at = list.FindIndex(e => e.Transition == transition && string.Equals(e.Value.CustomName, name, StringComparison.Ordinal));
        if (at >= 0)
        {
            list[at] = (v, transition);
        }
        else
        {
            list.Add((v, transition));
            _count++;
        }

        _document = element.Document;
        Changed();
    }

    /// <summary>Removes the override of a custom property on an element for an origin.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The custom property name.</param>
    /// <param name="origin">The origin.</param>
    /// <returns>True when there was one.</returns>
    public bool Remove(Node element, string name, CustomPropertyOverrideOrigin origin = CustomPropertyOverrideOrigin.Animation)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (element.IsNull || !_byElement.TryGetValue(element.Index, out List<(StyleValue Value, bool Transition)>? list) || !ReferenceEquals(element.Document, _document))
        {
            return false;
        }

        bool transition = origin == CustomPropertyOverrideOrigin.Transition;
        int at = list.FindIndex(e => e.Transition == transition && string.Equals(e.Value.CustomName, name, StringComparison.Ordinal));
        if (at < 0)
        {
            return false;
        }

        list.RemoveAt(at);
        _count--;
        if (list.Count == 0)
        {
            _byElement.Remove(element.Index);
        }

        Changed();
        return true;
    }

    /// <summary>Removes every override.</summary>
    public void Clear()
    {
        _byElement.Clear();
        _count = 0;
        _document = null;
        Changed();
    }

    // A custom property's value may hold any tokens (CSS Variables 1 section 2) except the ones that would end a declaration: a bad string or bad url
    // anywhere, and at the top level a semicolon or a closing bracket with no opener.
    private static bool IsDeclarationValue(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) is CssTokenKind.BadString or CssTokenKind.BadUrl)
            {
                return false;
            }
        }

        for (int i = r.From; i < r.To; i = r.Next(i))
        {
            if (r.Kind(i) is CssTokenKind.Semicolon or CssTokenKind.RightBracket or CssTokenKind.RightParen or CssTokenKind.RightBrace)
            {
                return false;
            }
        }

        return true;
    }

    private void Changed()
    {
        lock (_gate)
        {
            _cache = new ConcurrentDictionary<int, ComputedStyle>();
            _owner = null;
        }
    }

    internal bool Has(int elementIndex) => _byElement.ContainsKey(elementIndex);

    internal List<(StyleValue Value, bool Transition)>? For(int elementIndex) => _byElement.TryGetValue(elementIndex, out var l) ? l : null;

    /// <summary>
    /// The style of an element under these overrides. <paramref name="owner"/> and <paramref name="stamp"/> identify the style view the cache belongs to
    /// (the view object, and a counter the view changes whenever any of its styles changes).
    /// </summary>
    internal ComputedStyle Resolve(object owner, long stamp, Document doc, StyleEngine engine, SelectorMatchOptions? match, RuleSel[]?[]? staticMatches, Func<int, ComputedStyle> baseStyle, int index)
    {
        if (_count == 0)
        {
            return baseStyle(index);
        }

        if (!ReferenceEquals(doc, _document))
        {
            throw new ArgumentException("The overrides were made for elements of another document.");
        }

        Arena a = doc.Arena;
        bool flat = doc.Shadow.HasRoots;

        // The highest element on the way up that has an override; everything above it keeps its plain style.
        int top = -1;
        int depth = 0;
        for (int k = index; k >= 0 && a.Kind[k] == (byte)NodeKind.Element; k = flat ? doc.Shadow.FlatParent(a, k) : a.Parent[k])
        {
            depth++;
            if (_byElement.ContainsKey(k))
            {
                top = depth;
            }
        }

        if (top < 0)
        {
            return baseStyle(index);
        }

        ConcurrentDictionary<int, ComputedStyle> cache;
        lock (_gate)
        {
            if (!ReferenceEquals(_owner, owner) || _stamp != stamp)
            {
                _cache = new ConcurrentDictionary<int, ComputedStyle>();
                _owner = owner;
                _stamp = stamp;
            }

            cache = _cache;
        }

        if (cache.TryGetValue(index, out ComputedStyle? hit))
        {
            return hit;
        }

        // The path from the top overridden element down to the one asked for. The walk is a loop over indices, never recursion.
        int[] path = new int[top];
        int n = 0;
        int cur = index;
        for (int i = 0; i < top; i++)
        {
            path[n++] = cur;
            cur = flat ? doc.Shadow.FlatParent(a, cur) : a.Parent[cur];
        }

        int parentIndex = flat ? doc.Shadow.FlatParent(a, path[n - 1]) : a.Parent[path[n - 1]];
        ComputedStyle? parent = parentIndex >= 0 && a.Kind[parentIndex] == (byte)NodeKind.Element ? baseStyle(parentIndex) : null;
        for (int i = n - 1; i >= 0; i--)
        {
            int idx = path[i];
            if (!cache.TryGetValue(idx, out ComputedStyle? built))
            {
                var node = new Node(doc, idx);
                List<(StyleValue Value, bool Transition)>? own = For(idx);
                if (own is null && parent is not null)
                {
                    // Nothing declared here changed: only what it inherits did, so the winning declarations are the plain style's.
                    built = engine.Reparent(baseStyle(idx), parent);
                }

                built ??= engine.Compute(node, parent, match, staticMatches, own);
                built = cache.GetOrAdd(idx, built);
            }

            parent = built;
        }

        return parent!;
    }
}
