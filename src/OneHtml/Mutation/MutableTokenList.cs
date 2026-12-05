using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// A DOMTokenList over one attribute of an element (DOM 7.1), as <c>classList</c> and <c>part</c> are: a set of space-separated tokens in the order they first
/// appear. It holds no state of its own, so any number of copies see the same attribute. Reads parse the attribute each time; writes follow the DOM's
/// "update steps" (an add or remove that leaves an absent attribute with an empty set does not create the attribute).
/// </summary>
public readonly struct MutableTokenList
{
    private readonly MutableNode _node;
    private readonly string _attribute;

    internal MutableTokenList(MutableNode node, string attribute)
    {
        _node = node;
        _attribute = attribute;
    }

    private MutableDocument Doc => _node.Document!;

    private List<string> Tokens() => MutableDocument.ClassTokens(_node.GetAttribute(_attribute));

    /// <summary>The number of tokens (<c>length</c>).</summary>
    public int Count => Tokens().Count;

    /// <summary>The token at a position (<c>item</c>), or <see langword="null"/> when the index is out of range.</summary>
    /// <param name="index">A zero-based index.</param>
    public string? Item(int index)
    {
        List<string> t = Tokens();
        return (uint)index < (uint)t.Count ? t[index] : null;
    }

    /// <summary>The tokens in order.</summary>
    public IReadOnlyList<string> ToList() => Tokens();

    /// <summary>True when the set holds <paramref name="token"/> (<c>contains</c>; case sensitive).</summary>
    /// <param name="token">A token.</param>
    public bool Contains(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Tokens().Contains(token);
    }

    /// <summary>The attribute's value, or the empty string when it is absent (<c>value</c>). Setting it writes the attribute as given.</summary>
    public string Value
    {
        get => _node.GetAttribute(_attribute) ?? string.Empty;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _node.SetAttribute(_attribute, value);
        }
    }

    /// <summary>Adds tokens that are not in the set (<c>add</c>); all are checked before anything changes.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.SyntaxError"/> for an empty token; <see cref="DomExceptionKind.InvalidCharacterError"/> for a token with ASCII whitespace.</exception>
    public void Add(params string[] tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        foreach (string t in tokens)
        {
            MutableDocument.CheckToken(t);
        }

        List<string> set = Tokens();
        foreach (string t in tokens)
        {
            if (!set.Contains(t))
            {
                set.Add(t);
            }
        }

        Update(set);
    }

    /// <summary>Removes tokens (<c>remove</c>); all are checked before anything changes.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <exception cref="DomException">As for <see cref="Add"/>.</exception>
    public void Remove(params string[] tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        foreach (string t in tokens)
        {
            MutableDocument.CheckToken(t);
        }

        List<string> set = Tokens();
        foreach (string t in tokens)
        {
            set.Remove(t);
        }

        Update(set);
    }

    /// <summary>Adds the token when absent and removes it when present, or forces one outcome (<c>toggle</c>).</summary>
    /// <param name="token">The token.</param>
    /// <param name="force">True to make it present, false to make it absent, null to flip.</param>
    /// <returns>True when the token is in the set afterwards.</returns>
    /// <exception cref="DomException">As for <see cref="Add"/>.</exception>
    public bool Toggle(string token, bool? force = null)
    {
        MutableDocument.CheckToken(token);
        List<string> set = Tokens();
        if (set.Contains(token))
        {
            if (force is null or false)
            {
                set.Remove(token);
                Update(set);
                return false;
            }

            return true;
        }

        if (force is null or true)
        {
            set.Add(token);
            Update(set);
            return true;
        }

        return false;
    }

    /// <summary>Replaces <paramref name="token"/> with <paramref name="newToken"/> in place, dropping duplicates (<c>replace</c>).</summary>
    /// <param name="token">The token to replace.</param>
    /// <param name="newToken">Its replacement.</param>
    /// <returns>False when <paramref name="token"/> was not in the set.</returns>
    /// <exception cref="DomException">As for <see cref="Add"/>.</exception>
    public bool Replace(string token, string newToken)
    {
        MutableDocument.CheckToken(token);
        MutableDocument.CheckToken(newToken);
        List<string> set = Tokens();
        if (!set.Contains(token))
        {
            return false;
        }

        // DOM "replace" on an ordered set: the first instance of either goes to the replacement and every other instance goes.
        int first = set.FindIndex(t => t == token || t == newToken);
        set[first] = newToken;
        for (int i = set.Count - 1; i > first; i--)
        {
            if (set[i] == token || set[i] == newToken)
            {
                set.RemoveAt(i);
            }
        }

        Update(set);
        return true;
    }

    /// <summary><c>supports</c>: the attributes <c>class</c> and <c>part</c> define no supported tokens, so this always throws, as the DOM requires.</summary>
    /// <param name="token">A token.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.TypeError"/>.</exception>
    public bool Supports(string token) => throw new DomException(DomExceptionKind.TypeError, "The " + _attribute + " attribute has no supported tokens.");

    /// <summary>The attribute value.</summary>
    public override string ToString() => Value;

    private void Update(List<string> set)
    {
        MutableDocument d = Doc;
        int s = _node.Slot;
        if (d.AttrValue(s, _attribute) is null && set.Count == 0)
        {
            return;
        }

        bool own = d.CeBegin(false);
        try
        {
            d.SetAttrValue(s, AttributeNamespace.None, _attribute, string.Join(' ', set));
        }
        finally
        {
            d.CeEnd(own);
        }
    }
}
