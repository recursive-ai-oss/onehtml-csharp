using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// A supplied style sheet resource as a parse depends on it: the URL (stored as the sheet's location and the base of its relative
/// references), the encoding labels of a resource given as bytes, and the content itself. A later gather reuses a parsed sheet only
/// for an equal key, so a resolver that answers the same URL with other content is parsed again.
/// </summary>
internal readonly struct SheetResourceKey : IEquatable<SheetResourceKey>
{
    private const int Samples = 64;

    private readonly int _hash;

    public SheetResourceKey(StylesheetResource resource, string? url, string? charsetHint)
        : this(url, resource.Text, resource.Bytes, resource.Text is null ? resource.ProtocolEncodingLabel : null, resource.Text is null ? charsetHint : null)
    {
    }

    private SheetResourceKey(string? url, string? text, byte[]? bytes, string? label, string? hint)
    {
        Url = url;
        Text = text;
        Bytes = bytes;
        Label = label;
        Hint = hint;
        var hash = new HashCode();
        hash.Add(url, StringComparer.Ordinal);
        hash.Add(label, StringComparer.Ordinal);
        hash.Add(hint, StringComparer.Ordinal);

        // A key is made for every sheet at every gather, so the content is sampled and not read through: equality compares all of it, which
        // costs nothing for the same string and little for other equal content.
        int length = text?.Length ?? bytes!.Length;
        hash.Add(length);
        int step = Math.Max(1, length / Samples);
        for (int i = 0; i < length; i += step)
        {
            hash.Add(text is not null ? (int)text[i] : bytes![i]);
        }

        _hash = hash.ToHashCode();
    }

    public string? Url { get; }

    public string? Text { get; }

    public byte[]? Bytes { get; }

    public string? Label { get; }

    public string? Hint { get; }

    /// <summary>The same key over a private copy of the bytes: the caller keeps the array it gave and may write to it again.</summary>
    public SheetResourceKey Owned() => Bytes is null ? this : new(Url, null, (byte[])Bytes.Clone(), Label, Hint);

    public bool Equals(SheetResourceKey other) =>
        _hash == other._hash
        && string.Equals(Url, other.Url, StringComparison.Ordinal)
        && string.Equals(Label, other.Label, StringComparison.Ordinal)
        && string.Equals(Hint, other.Hint, StringComparison.Ordinal)
        && (Text is not null ? string.Equals(Text, other.Text, StringComparison.Ordinal) : other.Bytes is not null && Bytes.AsSpan().SequenceEqual(other.Bytes));

    public override bool Equals(object? obj) => obj is SheetResourceKey other && Equals(other);

    public override int GetHashCode() => _hash;
}

/// <summary>What parsing the selector of one style rule gave: the list and its canonical text, or why the rule is dropped.</summary>
internal readonly record struct ParsedPrelude(SelectorList? List, string? Text, string? Error);

/// <summary>
/// What an earlier gather parsed of one sheet, for flattening it again: selectors and declaration lists by the rule node they came from. A node names its
/// parse of one sheet, and what its selector means depends on that sheet alone (its namespaces and the rules around the node), so
/// an entry holds for as long as the sheet is the same object. Built for one gather and dropped with it.
/// Sheets that are taken over whole (see <see cref="GatherSegment"/>) are not flattened and need none.
/// </summary>
internal sealed class EarlierRules
{
    private readonly Dictionary<CssNode, StyleRule> _rules;
    private readonly Dictionary<CssNode, ParsedPrelude> _unlisted;

    public EarlierRules(List<GatherSegment> segments)
    {
        _rules = [];
        _unlisted = [];
        foreach (GatherSegment s in segments)
        {
            foreach (StyleRule r in s.Rules)
            {
                _rules.TryAdd(r.RuleNode, r);
            }

            foreach ((CssNode node, ParsedPrelude parsed) in s.Unlisted)
            {
                _unlisted.TryAdd(node, parsed);
            }
        }
    }

    public bool TryGetPrelude(CssNode rule, out ParsedPrelude parsed)
    {
        if (_rules.TryGetValue(rule, out StyleRule? r))
        {
            parsed = new ParsedPrelude(r.Selectors, r.SelectorText, null);
            return true;
        }

        return _unlisted.TryGetValue(rule, out parsed);
    }

    /// <summary>The earlier declaration list of a rule when it holds exactly these declarations, else null.</summary>
    public List<CssNode>? SameDeclarations(CssNode rule, List<CssNode> declarations)
    {
        if (!_rules.TryGetValue(rule, out StyleRule? r) || r.DeclNodes.Count != declarations.Count)
        {
            return null;
        }

        for (int i = 0; i < declarations.Count; i++)
        {
            if (r.DeclNodes[i] != declarations[i])
            {
                return null;
            }
        }

        return r.DeclNodes;
    }
}

/// <summary>What the gather was told that decides what a sheet flattens to.</summary>
internal sealed record GatherOptions(
    DeclarationValidator? Validator, int MaxRules, int MaxSheets, int MaxLayers, int MaxImportDepth, bool UserAgent, int MaxNestedSelectorLength, long? MaxImportedLength);
