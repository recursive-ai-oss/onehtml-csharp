using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>What the host knows about one specifier of a <c>shadowrootadoptedstylesheets</c> attribute (see <see cref="MutableDocument.AdoptedSheetSpecifierResolver"/>).</summary>
public readonly struct AdoptedSheetResolution
{
    private AdoptedSheetResolution(ConstructedStyleSheet? sheet, string? key)
    {
        Sheet = sheet;
        PendingKey = key;
    }

    /// <summary>The specifier does not resolve to a style sheet in this document (a bare name with no mapping, an invalid URL): it adds no entry.</summary>
    public static AdoptedSheetResolution Unresolvable => default;

    /// <summary>The sheet is already loaded: the root adopts this very object, shared with every other root that names it.</summary>
    /// <param name="sheet">The loaded sheet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is null.</exception>
    public static AdoptedSheetResolution Ready(ConstructedStyleSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new AdoptedSheetResolution(sheet, null);
    }

    /// <summary>
    /// The specifier resolves to a sheet that is not loaded yet. The root adopts an empty stand-in carrying <paramref name="key"/> (normally the resolved URL),
    /// and <see cref="MutableDocument.CompleteAdoptedSheet"/> swaps in the sheet when it arrives.
    /// </summary>
    /// <param name="key">An identifier of the pending sheet, such as its resolved URL.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public static AdoptedSheetResolution Pending(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new AdoptedSheetResolution(null, key);
    }

    internal ConstructedStyleSheet? Sheet { get; }

    internal string? PendingKey { get; }
}

public sealed partial class MutableDocument
{
    /// <summary>
    /// Resolves one specifier of a declarative shadow root's <c>shadowrootadoptedstylesheets</c> attribute against the host's module map and import map.
    /// Null (the default) resolves nothing, which is how a document with no module map behaves: roots made from the attribute adopt no sheets, though the
    /// attribute is kept and serialized. The library never fetches; the host answers from what it has and reports the rest as pending.
    /// </summary>
    /// <param name="specifier">One token of the attribute, case and spelling as authored.</param>
    public delegate AdoptedSheetResolution AdoptedSheetResolver(string specifier);

    /// <summary>
    /// The resolver used when a declarative shadow root with a <c>shadowrootadoptedstylesheets</c> attribute is made in this document: by the parser, by
    /// fragment parsing (<c>SetHtmlUnsafe</c>), and by cloning or importing a clonable host (the copy resolves again, against this document, not
    /// the source's). The attribute value is split at ASCII whitespace into an ordered set (duplicates dropped, exact string comparison), and each token
    /// that resolves adds one entry to the root's <see cref="MutableNode.AdoptedStyleSheets"/> in order. Not part of any commit.
    /// </summary>
    public AdoptedSheetResolver? AdoptedSheetSpecifierResolver
    {
        get => _specifierResolver;
        set
        {
            _specifierResolver = value;
            _resolveSpecs = value is null ? null : ResolveSpecsHook;
        }
    }

    private AdoptedSheetResolver? _specifierResolver;

    // The only reference from the parse and clone paths to the specifier code, so a program that never sets a resolver keeps none of it. The options
    // type installs the same delegate (see MutableDocumentOptions) because creating a document would otherwise reach the setter above.
    private Action<MutableDocument, int, string>? _resolveSpecs;

    internal static void ResolveSpecsHook(MutableDocument d, int root, string value) => d.ResolveAdoptedSpecs(root, value);

    /// <summary>
    /// Reports that the sheet a <see cref="AdoptedSheetResolution.Pending"/> answer promised has arrived: in every document node and shadow root of this
    /// document, each adopted stand-in with that key is replaced by <paramref name="sheet"/> (the same object everywhere, including copies derived from
    /// the stand-in by script and roots whose host is detached). A stand-in no longer adopted is not put back. Replacement is reported in the next
    /// commit's <see cref="DocumentChanges.AdoptedStyleSheetsChanged"/>. A failed load calls nothing: the stand-ins stay empty.
    /// </summary>
    /// <param name="key">The key given to <see cref="AdoptedSheetResolution.Pending"/>.</param>
    /// <param name="sheet">The loaded sheet.</param>
    /// <returns>The number of adopted lists that changed.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public int CompleteAdoptedSheet(string key, ConstructedStyleSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(sheet);
        List<(ulong Key, ConstructedStyleSheet[] Next)>? changes = null;
        if (_adoptedNow is null)
        {
            return 0;
        }

        foreach (KeyValuePair<ulong, ConstructedStyleSheet[]> kv in _adoptedNow)
        {
            ConstructedStyleSheet[]? next = null;
            for (int i = 0; i < kv.Value.Length; i++)
            {
                if (string.Equals(kv.Value[i].PendingKey, key, StringComparison.Ordinal))
                {
                    next ??= (ConstructedStyleSheet[])kv.Value.Clone();
                    next[i] = sheet;
                }
            }

            if (next is not null && Alive(kv.Key))
            {
                (changes ??= []).Add((kv.Key, next));
            }
        }

        if (changes is null)
        {
            return 0;
        }

        // The holders are reported in the order set here, which is that of their slots.
        changes.Sort(static (x, y) => ((uint)x.Key).CompareTo((uint)y.Key));
        foreach ((ulong k, ConstructedStyleSheet[] next) in changes)
        {
            SetAdopted((int)(uint)k, next);
        }

        return changes.Count;
    }

    // HTML (declarative shadow root adopted style sheets): the attribute is an ordered set of ASCII-whitespace-separated tokens; each one is resolved
    // against the document's own maps, so a copy made in another document resolves anew and a document without a resolver adopts nothing.
    private void ResolveAdoptedSpecs(int root, string value)
    {
        AdoptedSheetResolver? resolver = _specifierResolver;
        if (resolver is null)
        {
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var sheets = new List<ConstructedStyleSheet>();
        int i = 0;
        while (i < value.Length)
        {
            while (i < value.Length && value[i] is '\t' or '\n' or '\f' or '\r' or ' ')
            {
                i++;
            }

            int start = i;
            while (i < value.Length && value[i] is not ('\t' or '\n' or '\f' or '\r' or ' '))
            {
                i++;
            }

            if (i == start)
            {
                break;
            }

            string token = value.Substring(start, i - start);
            if (!seen.Add(token))
            {
                continue;
            }

            AdoptedSheetResolution r = resolver(token);
            if (r.Sheet is not null)
            {
                sheets.Add(r.Sheet);
            }
            else if (r.PendingKey is not null)
            {
                sheets.Add(ConstructedStyleSheet.CreatePending(r.PendingKey));
            }
        }

        if (sheets.Count > 0)
        {
            SetAdopted(root, sheets);
        }
    }
}
