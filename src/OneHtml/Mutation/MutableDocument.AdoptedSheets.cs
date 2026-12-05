using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    // Constructed sheets by the slot of the document node or shadow root that adopted them.
    private readonly Dictionary<int, ConstructedStyleSheet[]> _adopted = [];

    internal IReadOnlyList<ConstructedStyleSheet> AdoptedOf(int slot) => _adopted.TryGetValue(slot, out ConstructedStyleSheet[]? l) ? l : [];

    internal void SetAdopted(int slot, IReadOnlyList<ConstructedStyleSheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        foreach (ConstructedStyleSheet s in sheets)
        {
            ArgumentNullException.ThrowIfNull(s);
        }

        if (sheets.Count == 0)
        {
            _adopted.Remove(slot);
        }
        else
        {
            _adopted[slot] = [.. sheets];
        }
    }

    /// <summary>
    /// The style source options for <paramref name="snapshot"/> with the constructed sheets that the document and its shadow roots hold now
    /// (<see cref="MutableNode.AdoptedStyleSheets"/>) mapped to the snapshot's nodes. Call it after the commit that made the snapshot, with no
    /// change to the sheets in between; a change to adopted sheets is not part of a commit's change set, so make new styles with
    /// <see cref="DocumentStyles.Create"/> from the options it returns.
    /// </summary>
    /// <param name="snapshot">A snapshot of this document.</param>
    /// <param name="baseOptions">The options to copy; defaults when null.</param>
    /// <exception cref="ArgumentException">The snapshot is of another document.</exception>
    public StyleSourceOptions CreateStyleSourceOptions(WorkingSnapshot snapshot, StyleSourceOptions? baseOptions = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!ReferenceEquals(snapshot.Source, this))
        {
            throw new ArgumentException("The snapshot is of another document.", nameof(snapshot));
        }

        StyleSourceOptions o = baseOptions ?? new StyleSourceOptions();
        IReadOnlyList<ConstructedStyleSheet>? document = null;
        var shadow = new Dictionary<Node, IReadOnlyList<ConstructedStyleSheet>>();
        foreach (KeyValuePair<int, ConstructedStyleSheet[]> kv in _adopted)
        {
            MutableNode holder = Make(kv.Key);
            if (holder.IsNull || !snapshot.Contains(holder))
            {
                continue;
            }

            if (holder.IsShadowRoot)
            {
                shadow[snapshot.ToNode(holder)] = kv.Value;
            }
            else if (holder.Kind == NodeKind.Document)
            {
                document = kv.Value;
            }
        }

        return new StyleSourceOptions
        {
            BaseUrl = o.BaseUrl,
            Resolver = o.Resolver,
            UserSheets = o.UserSheets,
            IncludeUserAgentSheet = o.IncludeUserAgentSheet,
            ParseOptions = o.ParseOptions,
            MaxImportDepth = o.MaxImportDepth,
            MaxSheets = o.MaxSheets,
            MaxRules = o.MaxRules,
            MaxLayers = o.MaxLayers,
            DeclarationValidator = o.DeclarationValidator,
            DocumentAdoptedStyleSheets = document ?? o.DocumentAdoptedStyleSheets,
            ShadowAdoptedStyleSheets = shadow.Count > 0 ? shadow : o.ShadowAdoptedStyleSheets,
        };
    }
}
