using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// What tells one run of a source sheet from another: flattening two runs with equal keys, in databases built under the same options and
/// media answers, gives the same rules.
/// </summary>
internal readonly record struct SegmentKey(
    Stylesheet Sheet, StyleOrigin Origin, string? Url, string? BaseUrl, int ScopeTree, int Layer, bool Constructed);

/// <summary>The sheets a shadow tree applies, in order. Trees with equal lists read one set of rules.</summary>
internal sealed class TreeSheets : IEquatable<TreeSheets>
{
    private readonly (Stylesheet Sheet, string? Url, bool Constructed)[] _sheets;
    private readonly int _hash;

    public TreeSheets((Stylesheet Sheet, string? Url, bool Constructed)[] sheets)
    {
        _sheets = sheets;
        var hash = new HashCode();
        foreach ((Stylesheet Sheet, string? Url, bool Constructed) s in sheets)
        {
            hash.Add(s);
        }

        _hash = hash.ToHashCode();
    }

    public bool Equals(TreeSheets? other) => other is not null && _hash == other._hash && _sheets.AsSpan().SequenceEqual(other._sheets);

    public override bool Equals(object? obj) => Equals(obj as TreeSheets);

    public override int GetHashCode() => _hash;
}

/// <summary>One lookup or creation of a layer: a named part below a parent, or an anonymous layer (no name, numbered below its parent).</summary>
internal readonly record struct LayerStep(int Parent, string? Name, int Anonymous, int Result);

/// <summary>
/// Everything one source sheet (a user sheet, a <c>style</c> or <c>link</c> element or an adopted sheet, with what it imports) gave a
/// gather. A later gather that finds the same source takes it over without flattening the sheet again, so its rules are the same
/// objects and only the indexes of the sheets that came and went have to change. A segment is not written after its gather.
/// </summary>
internal sealed class GatherSegment
{
    public SegmentKey Key;

    /// <summary>The element that owned the sheet when it was flattened; the rules report it, and keep its document alive.</summary>
    public Node Owner;

    /// <summary>The number the segment's rules look their place in the cascade order up by, the same in every database that holds it.</summary>
    public int Slot;

    public StyleRule[] Rules = [];

    /// <summary>
    /// For each rule, which of the rules of the sheet's own list it is or stands in; made when the sheet is first changed rule by rule.
    /// </summary>
    public int[]? RuleAt;

    /// <summary>
    /// How many times rules were put into this segment from a later version of its sheet. Each such rule keeps its version alive, so the
    /// sheet is flattened again after a few.
    /// </summary>
    public int Versions;

    /// <summary>The layer path of the tree the segment is in, checked when it is taken over.</summary>
    public string LayerPath = string.Empty;

    public readonly List<LayerStep> Layers = [];
    public readonly List<(Stylesheet Sheet, string? Url, bool IsImport)> Sheets = [];
    public readonly List<(string Url, Stylesheet Sheet)> Imports = [];

    /// <summary>The characters of the sheets in <see cref="Imports"/>.</summary>
    public long ImportedLength;
    public readonly List<StyleDiagnostic> Diagnostics = [];
    public readonly List<KeyframeEntry> Keyframes = [];
    public readonly List<CounterStyleEntry> CounterStyles = [];
    public readonly List<(string Name, RegisteredProperty Property)> Properties = [];
    public readonly List<(CssNode Node, ParsedPrelude Parsed)> Unlisted = [];
    public readonly List<MediaQueryList> Queries = [];
    public bool HasContainerRules;
    public bool HasContainerCustomReaders;

    /// <summary>What the sheet's nested rules count towards <see cref="StyleSourceOptions.MaxNestedSelectorLength"/>.</summary>
    public long NestedLength;

    /// <summary>False when what the sheet gave depends on more than its key: a limit was reached or an import could not be fetched.</summary>
    public bool Reusable = true;

    private InvalidationPart? _invalidation;

    /// <summary>What the rules list in an invalidation map: made when first asked for, and kept as long as the segment is.</summary>
    public InvalidationPart Invalidation(bool quirks) => LazyInitializer.EnsureInitialized(ref _invalidation, () => new InvalidationPart(Rules, quirks))!;

    /// <summary>Starts from what the segment this one succeeds has made, where it has.</summary>
    public void DeriveInvalidation(Successor successor, RuleDatabase asking)
    {
        _invalidation = successor.Earlier._invalidation?.Derive(
            Rules, new HashSet<StyleRule>(successor.Removed), successor.Added, successor.Kept, asking);
    }

    /// <summary>What indexing the rules found; set by the gather that made the segment.</summary>
    public SegmentFacts Facts = SegmentFacts.None;
}

/// <summary>What the rules of one segment add to the flags of a database that holds them.</summary>
internal sealed record SegmentFacts(
    StyleEngine.RuleSummary Summary, bool StateNestedReach, bool PseudoElementDynamic, bool PseudoAnyDynamic, bool SidewaysFocus, StyleRule[] Scoped)
{
    public static readonly SegmentFacts None = new(new StyleEngine.RuleSummary(), false, false, false, false, []);
}
