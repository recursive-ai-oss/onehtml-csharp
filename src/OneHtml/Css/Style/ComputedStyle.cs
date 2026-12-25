using System;
using RecursiveAI.OneHtml.Selectors;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Physical counterparts of the flow-relative (logical) properties under a writing mode and direction (CSS Logical
/// Properties 1 §4, CSS Writing Modes 4 §6.2 and §6.3). Used to let a logical declaration compete with its physical
/// partner in the cascade (CSS Cascade 5 §6.4 "logical property groups").
/// </summary>
internal static class LogicalMap
{
    // Mode index = writing mode * 2 + (rtl ? 1 : 0); writing modes: 0 horizontal-tb, 1 vertical-rl, 2 vertical-lr, 3 sideways-rl, 4 sideways-lr.
    public const int ModeCount = 10;

    private static readonly int[][] Table = Build();

    /// <summary>The physical property id for a logical one in a mode, or -1 when the property is not flow-relative.</summary>
    public static int Physical(int id, int mode) => Table[id] is { } t ? t[mode] : -1;

    public static bool IsLogical(int id) => Table[id] is not null;

    /// <summary>
    /// The mode index of the used direction: under <c>vertical-rl</c> and <c>vertical-lr</c> with <c>text-orientation: upright</c> the used
    /// <c>direction</c> is <c>ltr</c> whatever was specified (CSS Writing Modes 4 section 5.1). The sideways modes keep the specified direction.
    /// </summary>
    public static int ModeIndex(string writingMode, bool rtl, string textOrientation) =>
        ModeIndex(writingMode, rtl && !(writingMode is "vertical-rl" or "vertical-lr" && textOrientation == "upright"));

    public static int ModeIndex(string writingMode, bool rtl)
    {
        int wm = writingMode switch
        {
            "vertical-rl" => 1,
            "vertical-lr" => 2,
            "sideways-rl" => 3,
            "sideways-lr" => 4,
            _ => 0,
        };
        return (wm * 2) + (rtl ? 1 : 0);
    }

    private static int[][] Build()
    {
        var table = new int[PropertyIds.Count][];
        for (int id = 0; id < PropertyIds.Count; id++)
        {
            string name = PropertyIds.Info[id].Name;
            if (PropertyIds.Info[id].LegacyAliasOf is not null || !(name.Contains("block", StringComparison.Ordinal) || name.Contains("inline", StringComparison.Ordinal) || name.Contains("-start-", StringComparison.Ordinal) || name.Contains("-end-", StringComparison.Ordinal)))
            {
                continue;
            }

            int[]? row = null;
            for (int mode = 0; mode < ModeCount; mode++)
            {
                string? phys = Transform(name, mode);
                if (phys is null)
                {
                    break;
                }

                int pid = PropertyIds.Get(phys);
                if (pid < 0 || pid == id)
                {
                    row = null;
                    break;
                }

                row ??= new int[ModeCount];
                row[mode] = pid;
            }

            table[id] = row!;
        }

        return table;
    }

    private static string? Transform(string name, int mode)
    {
        int wm = mode / 2;
        bool rtl = (mode & 1) != 0;
        bool horizontal = wm == 0;
        string blockStart = wm switch { 0 => "top", 1 or 3 => "right", _ => "left" };
        string blockEnd = wm switch { 0 => "bottom", 1 or 3 => "left", _ => "right" };
        string inlineStart;
        string inlineEnd;
        if (horizontal)
        {
            inlineStart = rtl ? "right" : "left";
            inlineEnd = rtl ? "left" : "right";
        }
        else
        {
            bool startTop = wm == 4 ? rtl : !rtl;
            inlineStart = startTop ? "top" : "bottom";
            inlineEnd = startTop ? "bottom" : "top";
        }

        // Corner shapes pair with the radii: corner-<block>-<inline>-shape is the physical corner border-<block>-<inline>-radius is. The shorthands
        // (corner-block-start, corner-inline-end-shape ...) are not mapped: they expand to their longhands before the cascade, and a computed value reads
        // them from those longhands.
        if (name.StartsWith("corner-", StringComparison.Ordinal))
        {
            string[] q = name.Split('-');
            if (q.Length == 4 && q[3] == "shape" && q[1] is "start" or "end" && q[2] is "start" or "end")
            {
                string v = q[1] == "start" ? blockStart : blockEnd;
                string h = q[2] == "start" ? inlineStart : inlineEnd;
                if (v is "left" or "right")
                {
                    (v, h) = (h, v);
                }

                return "corner-" + v + "-" + h + "-shape";
            }

            return null;
        }

        // Corner radii: border-<block>-<inline>-radius.
        if (name.StartsWith("border-", StringComparison.Ordinal) && name.EndsWith("-radius", StringComparison.Ordinal))
        {
            string[] p = name.Split('-');
            if (p.Length == 4 && p[1] is "start" or "end" && p[2] is "start" or "end")
            {
                string v = p[1] == "start" ? blockStart : blockEnd;
                string h = p[2] == "start" ? inlineStart : inlineEnd;
                if (v is "left" or "right")
                {
                    (v, h) = (h, v);
                }

                return "border-" + v + "-" + h + "-radius";
            }

            return null;
        }

        string r = name;
        if (r.Contains("block-start", StringComparison.Ordinal) || r.Contains("block-end", StringComparison.Ordinal) || r.Contains("inline-start", StringComparison.Ordinal) || r.Contains("inline-end", StringComparison.Ordinal))
        {
            r = r.Replace("block-start", blockStart, StringComparison.Ordinal)
                .Replace("block-end", blockEnd, StringComparison.Ordinal)
                .Replace("inline-start", inlineStart, StringComparison.Ordinal)
                .Replace("inline-end", inlineEnd, StringComparison.Ordinal);
            return r.StartsWith("inset-", StringComparison.Ordinal) ? r["inset-".Length..] : r;
        }

        if (r.EndsWith("inline-size", StringComparison.Ordinal))
        {
            return r[..^"inline-size".Length] + (horizontal ? "width" : "height");
        }

        if (r.EndsWith("block-size", StringComparison.Ordinal))
        {
            return r[..^"block-size".Length] + (horizontal ? "height" : "width");
        }

        if (r.EndsWith("-inline", StringComparison.Ordinal))
        {
            return r[..^"-inline".Length] + (horizontal ? "-x" : "-y");
        }

        if (r.EndsWith("-block", StringComparison.Ordinal))
        {
            return r[..^"-block".Length] + (horizontal ? "-y" : "-x");
        }

        return null;
    }
}

/// <summary>The computed custom properties of an element, shared with the parent when the element declares none.</summary>
internal sealed class CustomProps
{
    public static readonly CustomProps Empty = new(CustomValues.Empty, null);

    public CustomProps(CustomValues values, Dictionary<string, StyleValue>? winners, HashSet<string>? tainted = null)
    {
        Values = values;
        Winners = winners;
        Tainted = tainted;
    }

    /// <summary>The names whose values hold text an <c>attr()</c> produced (CSS Values 5 section 8.7.2), or null when none do; such a value may not become a URL however it is passed on.</summary>
    public HashSet<string>? Tainted { get; }

    /// <summary>All computed (valid) custom properties, own and inherited.</summary>
    public CustomValues Values { get; }

    /// <summary>The declarations that won for this element's own custom properties, or null when it has none.</summary>
    public Dictionary<string, StyleValue>? Winners { get; }
}

/// <summary>
/// The computed style of one element, or of many: styles are shared between elements that cascade to the same values
/// under the same parent style (most siblings). Immutable and safe to read from any thread; typed values are built on
/// first read and cached.
/// </summary>
/// <remarks>
/// A property's value is a <see cref="StyleValue"/> (the winning declaration's tokens, with CSS-wide keywords,
/// <c>var()</c> and inheritance resolved). Typed accessors parse those tokens lazily. Layout-dependent values (percentages
/// of a containing block, <c>auto</c> sizes) are kept as specified.
/// </remarks>
public sealed partial class ComputedStyle
{
    private static readonly StyleValue?[] Initials = new StyleValue?[PropertyIds.Count];

    private readonly int[] _ownIds;
    private readonly StyleValue[] _ownValues;
    private readonly StyleValue?[] _inherited;
    private readonly CustomProps _custom;
    private readonly int _mode;
    private int _declared;

    internal ComputedStyle(StyleEngine engine, ComputedStyle? parent, int[] ownIds, StyleValue[] ownValues, StyleValue?[] inherited, CustomProps custom, int mode)
    {
        Basis = engine.Basis;
        Parent = parent;
        Root = parent?.Root ?? this;
        _ownIds = ownIds;
        _ownValues = ownValues;
        _inherited = inherited;
        _forChildren = inherited;
        _custom = custom;
        _mode = mode;
        Id = engine.NextStyleId();
    }

    /// <summary>The number (<see cref="RuleDatabase.TreeIds"/>) of the shadow tree the winning <c>animation-name</c> declaration came from, or -1: <c>@keyframes</c> names are tree-scoped (CSS Scoping 1 §3.5). Part of the sharing key.</summary>
    internal int AnimationScope = -1;

    private int[] _keyIds = [];
    private StyleValue[] _keyVals = [];
    private string[] _keyCNames = [];
    private StyleValue[] _keyCVals = [];

    /// <summary>Bits for the chain-resolved properties (color, font-size, font-weight) that a declaration, not inheritance, gave this style.</summary>
    internal int Declared { set => _declared = value; }

    internal StyleBasis Basis { get; }

    internal void SetKey(int[] ids, StyleValue[] vals, string[] cNames, StyleValue[] cVals)
    {
        _keyIds = ids;
        _keyVals = vals;
        _keyCNames = cNames;
        _keyCVals = cVals;
        RefersToDocument = Parent?.RefersToDocument == true || AnyBound(vals) || AnyBound(cVals);

        static bool AnyBound(StyleValue[] values)
        {
            foreach (StyleValue v in values)
            {
                if (v.NeedsAttrs || !v.AttrElement.IsNull)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>True when this style or one it inherits from has a value made for an element's attributes, which refers to the element's document.</summary>
    internal bool RefersToDocument { get; private set; }

    internal void GetKey(out int[] ids, out StyleValue[] vals, out string[] cNames, out StyleValue[] cVals)
    {
        ids = _keyIds;
        vals = _keyVals;
        cNames = _keyCNames;
        cVals = _keyCVals;
    }

    /// <summary>Whether this style was built from the same parent and the same winning declarations (so it can be shared).</summary>
    internal bool KeyMatches(ComputedStyle? parent, ReadOnlySpan<int> ids, ReadOnlySpan<StyleValue> vals, ReadOnlySpan<string> cNames, ReadOnlySpan<StyleValue> cVals, int animationScope)
    {
        if (AnimationScope != animationScope || !ReferenceEquals(Parent, parent) || _keyIds.Length != ids.Length || _keyCNames.Length != cNames.Length)
        {
            return false;
        }

        for (int i = 0; i < ids.Length; i++)
        {
            if (_keyIds[i] != ids[i] || !ReferenceEquals(_keyVals[i], vals[i]))
            {
                return false;
            }
        }

        // Styles whose custom declarations come from the same rules hold the same arrays.
        if (cNames == _keyCNames.AsSpan() && cVals == _keyCVals.AsSpan())
        {
            return true;
        }

        for (int i = 0; i < cNames.Length; i++)
        {
            if (!string.Equals(_keyCNames[i], cNames[i], StringComparison.Ordinal) || !ReferenceEquals(_keyCVals[i], cVals[i]))
            {
                return false;
            }
        }

        return true;
    }

    // Built from the same parent and the same winning declarations as another, with nothing read from the container or the environment, which
    // the declarations do not say.
    // With parentsAlike the two parents may be different styles that the caller has found alike.
    internal bool IsBuiltAs(ComputedStyle other, bool parentsAlike = false) =>
        !UsesContainerUnits && !UsesEnvironment && !other.UsesContainerUnits && !other.UsesEnvironment
        && KeyMatches(parentsAlike ? Parent : other.Parent, other._keyIds, other._keyVals, other._keyCNames, other._keyCVals, other.AnimationScope);

    /// <summary>
    /// The style the parent element had when this style was computed, or null for the root element. Its values are those of the parent's
    /// current style; which declarations won may be older, here and further up. For those, read <see cref="DocumentStyles.GetStyle(Node)"/> of the
    /// parent element.
    /// </summary>
    public ComputedStyle? Parent { get; }

    /// <summary>A number unique among the styles of one <see cref="DocumentStyles"/>, for telling shared styles apart.</summary>
    public int Id { get; }

    /// <summary>
    /// True when the element's used direction is right-to-left: its <c>direction</c> is <c>rtl</c>, except that under <c>vertical-rl</c> or <c>vertical-lr</c> with
    /// <c>text-orientation: upright</c> the used direction is always <c>ltr</c> (CSS Writing Modes 4 section 5.1). The computed <c>direction</c> value is unaffected.
    /// </summary>
    public bool IsRightToLeft => (_mode & 1) != 0;

    /// <summary>The element's <c>writing-mode</c> keyword (<c>horizontal-tb</c>, <c>vertical-rl</c>, …).</summary>
    public string WritingMode => (_mode >> 1) switch { 1 => "vertical-rl", 2 => "vertical-lr", 3 => "sideways-rl", 4 => "sideways-lr", _ => "horizontal-tb" };

    internal int Mode => _mode;

    internal static StyleValue InitialOf(int id)
    {
        StyleValue? v = Volatile.Read(ref Initials[id]);
        if (v is null)
        {
            PropertyInfo info = PropertyIds.Info[id];
            v = new StyleValue(id, null, info.InitialValue, CssWideKeyword.None, null, false, null) { IsInitial = true };
            v = Interlocked.CompareExchange(ref Initials[id], v, null) ?? v;
        }

        return v;
    }

    internal StyleValue Get(int id)
    {
        int physical = LogicalMap.Physical(id, _mode);
        if (physical >= 0)
        {
            id = physical;
        }

        int slot = PropertyIds.InheritedSlot[id];
        if (slot >= 0)
        {
            return _inherited[slot] ?? InitialOf(id);
        }

        // Written out: Array.BinarySearch goes through a comparer object, and this is read for every property of every element.
        int[] ids = _ownIds;
        int lo = 0, hi = ids.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >>> 1;
            int at = ids[mid];
            if (at == id)
            {
                return _ownValues[mid];
            }

            if (at < id)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return InitialOf(id);
    }

    internal bool TryGetOwn(int id, out StyleValue value)
    {
        int slot = PropertyIds.InheritedSlot[id];
        if (slot >= 0)
        {
            StyleValue? v = _inherited[slot];
            value = v!;
            return v is not null;
        }

        int i = Array.BinarySearch(_ownIds, id);
        value = i >= 0 ? _ownValues[i] : null!;
        return i >= 0;
    }

    internal int[] OwnIds => _ownIds;

    internal StyleValue[] OwnValues => _ownValues;

    internal CustomProps Custom => _custom;

    /// <summary>
    /// The value of a property: the winning declaration's tokens after the cascade, or the initial value (inherited
    /// properties without a declaration take the parent's). Logical properties read through their physical partner
    /// under this element's writing mode. A shorthand reads as its own declared token list, if it was kept whole (a
    /// shorthand without an expansion grammar), else as its initial value; read the longhands instead.
    /// Custom properties are read with <see cref="TryGetCustomProperty"/>.
    /// </summary>
    /// <param name="property">A property name, any ASCII case; aliases (<c>-webkit-…</c>) read their standard property.</param>
    /// <returns>The value, or null for a name that is not a known property.</returns>
    public StyleValue? GetValue(string property)
    {
        ArgumentNullException.ThrowIfNull(property);
        int id = PropertyIds.Get(property);
        return id < 0 ? null : Get(id);
    }

    /// <summary>
    /// The value of a property by id (<see cref="PropertyTable.IdOf"/>), as <see cref="GetValue(string)"/> reads it. Allocation-free: the
    /// returned object is the shared one the style table holds.
    /// </summary>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <returns>The value, or null for an id that is not a property.</returns>
    public StyleValue? GetValue(int propertyId) => (uint)propertyId < (uint)PropertyIds.Count ? Get(propertyId) : null;

    /// <summary>The value of a property as CSS text, or the empty string for an unknown property. See <see cref="GetValue(string)"/>.</summary>
    /// <param name="property">A property name.</param>
    public string GetPropertyValue(string property)
    {
        ArgumentNullException.ThrowIfNull(property);
        int row = PropertyIds.RowOf(property);
        if (row >= 0)
        {
            return RowText(row, property);
        }

        if (property.StartsWith("--", StringComparison.Ordinal))
        {
            return TryGetCustomProperty(property, out string v) ? v : string.Empty;
        }

        return SerializeShorthand(property) ?? string.Empty;
    }

    /// <summary>
    /// As <see cref="GetPropertyValue(string)"/> of the property's name, by id (<see cref="PropertyTable.IdOf"/>): no name is looked up.
    /// An alias has the id of its standard property and reads as that property does.
    /// </summary>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <returns>The text, or the empty string for an id that is not a property.</returns>
    public string GetPropertyValue(int propertyId) =>
        (uint)propertyId < (uint)PropertyIds.Count ? RowText(propertyId, PropertyIds.Info[propertyId].Name) : string.Empty;

    private string RowText(int row, string name) => ShorthandText(row, name) ?? Get(PropertyIds.IdOfRow(row)).Text;

    // Whether a name is written back from longhands depends on the name alone. The rows that are not are remembered (one byte each,
    // written by any thread with the same value), so that they are not compared with every such name again.
    private static readonly byte[] PlainRows = new byte[PropertyIds.Count];

    private string? ShorthandText(int row, string name)
    {
        if (PlainRows[row] != 0)
        {
            return null;
        }

        string? text = SerializeShorthand(name);
        if (text is null)
        {
            PlainRows[row] = 1;
        }

        return text;
    }

    /// <summary>
    /// The value of <c>white-space</c> or <c>text-wrap</c> serialized from the longhands that carry it (CSS Text 4 sections 3.1 and 5.1: a
    /// shorthand's value is the shortest string its longhands' values form, as <c>getComputedStyle</c> shows it); null for any other property.
    /// </summary>
    internal string? SerializeShorthand(string property)
    {
        if (string.Equals(property, "white-space", StringComparison.OrdinalIgnoreCase))
        {
            string collapse = GetPropertyValue(PropertyIds.WhiteSpaceCollapse).Trim();
            bool nowrap = string.Equals(GetPropertyValue(PropertyIds.TextWrapMode).Trim(), "nowrap", StringComparison.OrdinalIgnoreCase);
            bool isCollapse = string.Equals(collapse, "collapse", StringComparison.OrdinalIgnoreCase);
            bool preserve = string.Equals(collapse, "preserve", StringComparison.OrdinalIgnoreCase);
            bool breaks = string.Equals(collapse, "preserve-breaks", StringComparison.OrdinalIgnoreCase);
            if (isCollapse)
            {
                return nowrap ? "nowrap" : "normal";
            }

            if (preserve)
            {
                return nowrap ? "pre" : "pre-wrap";
            }

            if (breaks && !nowrap)
            {
                return "pre-line";
            }

            return nowrap ? collapse + " nowrap" : collapse;
        }

        if (string.Equals(property, "text-wrap", StringComparison.OrdinalIgnoreCase))
        {
            string style = GetPropertyValue(PropertyIds.TextWrapStyle).Trim();
            bool nowrap = string.Equals(GetPropertyValue(PropertyIds.TextWrapMode).Trim(), "nowrap", StringComparison.OrdinalIgnoreCase);
            bool auto = string.Equals(style, "auto", StringComparison.OrdinalIgnoreCase);
            if (nowrap)
            {
                return auto ? "nowrap" : "nowrap " + style;
            }

            return auto ? "wrap" : style;
        }

        if (string.Equals(property, "grid-lanes", StringComparison.OrdinalIgnoreCase))
        {
            return SerializeGridLanes();
        }

        return SerializeCornerShorthand(property) ?? SerializePageBreak(property) ?? SerializePlacementShorthand(property);
    }

    // CSS Fragmentation 3 section 3.4: a legacy page-break-* name reads the break-* longhand in its own keywords, and is empty for a value it has
    // no keyword for. Chrome 156 also reads break-inside: avoid-page as avoid.
    private string? SerializePageBreak(string property)
    {
        string? longhand = property.AsciiLower() switch
        {
            "page-break-after" => "break-after",
            "page-break-before" => "break-before",
            "page-break-inside" => "break-inside",
            _ => null,
        };
        if (longhand is null)
        {
            return null;
        }

        bool inside = longhand == "break-inside";
        return GetPropertyValue(longhand).Trim().AsciiLower() switch
        {
            "auto" => "auto",
            "avoid" => "avoid",
            "avoid-page" when inside => "avoid",
            "page" when !inside => "always",
            "left" when !inside => "left",
            "right" when !inside => "right",
            _ => string.Empty,
        };
    }

    // The grid-lanes shorthand as its longhands form it: the area string, the track list, then the direction. The tracks of the axis the
    // direction does not use must be none, or the longhands cannot be written as one value and the serialization is empty (CSSOM 6.7.2).
    private string SerializeGridLanes()
    {
        string areas = GetPropertyValue(PropertyIds.GridTemplateAreas).Trim();
        string columns = GetPropertyValue(PropertyIds.GridTemplateColumns).Trim();
        string rows = GetPropertyValue(PropertyIds.GridTemplateRows).Trim();
        string direction = GetComputedValue(PropertyIds.GridLanesDirection);
        bool rowDirection = direction.StartsWith("row", StringComparison.Ordinal);
        string tracks = rowDirection ? rows : columns;
        string other = rowDirection ? columns : rows;
        if (!other.Equals("none", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var sb = new System.Text.StringBuilder();
        if (!areas.Equals("none", StringComparison.Ordinal))
        {
            // Rows name one track per string; the shorthand writes them as one string.
            string[] strings = areas.Split('"', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string[] words = strings;
            if (rowDirection)
            {
                foreach (string w in words)
                {
                    if (w.Contains(' ', StringComparison.Ordinal))
                    {
                        return string.Empty;
                    }
                }

                sb.Append('"').Append(string.Join(' ', words)).Append('"');
            }
            else
            {
                if (words.Length != 1)
                {
                    return string.Empty;
                }

                sb.Append('"').Append(words[0]).Append('"');
            }
        }

        if (!tracks.Equals("none", StringComparison.Ordinal))
        {
            sb.Append(sb.Length == 0 ? string.Empty : " ").Append(tracks);
        }

        if (sb.Length == 0 && direction == "column")
        {
            return "none";
        }

        return sb.Append(sb.Length == 0 ? string.Empty : " ").Append(direction).ToString();
    }

    /// <summary>
    /// How the cascade specified a property: by a CSS-wide keyword (which), by a system color keyword (which), by an ordinary value of the
    /// user-agent, user or author origin, or not at all. Read from the winning declaration, so <c>a { color: CanvasText }</c> and
    /// <c>a { color: inherit }</c> differ although both can compute to the same color; a <c>var()</c> reports what it substituted to. A
    /// rollback keyword (<c>revert</c>, <c>revert-layer</c>, <c>revert-rule</c>) reports as itself even though another declaration supplies the value.
    /// For a shorthand's longhand (<c>border-top-color</c> for <c>border-color</c>) it is the declaration that set the longhand.
    /// Allocation-free; call it on the UI thread or any thread, the style is immutable.
    /// </summary>
    /// <param name="property">A longhand property name, any ASCII case; aliases read their standard property. A shorthand or unknown name, or a custom property, reports <see cref="SpecifiedKind.None"/>.</param>
    /// <returns>How the value was specified.</returns>
    public SpecifiedValue GetSpecified(string property)
    {
        ArgumentNullException.ThrowIfNull(property);
        int id = PropertyIds.Get(property);
        return id < 0 ? default : GetSpecified(id);
    }

    /// <summary>As <see cref="GetSpecified(string)"/>, by property id (<see cref="PropertyTable.IdOf"/>); an id that is not a property reports <see cref="SpecifiedKind.None"/>.</summary>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <returns>How the value was specified.</returns>
    public SpecifiedValue GetSpecified(int propertyId)
    {
        if ((uint)propertyId >= (uint)PropertyIds.Count)
        {
            return default;
        }

        int slot = LogicalMap.Physical(propertyId, _mode) is var p and >= 0 ? p : propertyId;
        int at = Array.IndexOf(_keyIds, slot);
        if (at < 0)
        {
            return default;
        }

        StyleValue v = _keyVals[at];
        if (v.RolledBackFrom is { } from)
        {
            return new SpecifiedValue(SpecifiedKind.CssWide, from.Origin ?? StyleOrigin.Author, from.IsImportant, from.Keyword, null);
        }

        StyleOrigin origin = v.Origin ?? StyleOrigin.UserAgent;
        bool important = v.IsImportant;
        if (v.Keyword != CssWideKeyword.None)
        {
            return new SpecifiedValue(SpecifiedKind.CssWide, origin, important, v.Keyword, null);
        }

        // The computed value is what var() or attr() substituted to; an invalid substitution computes to the default, which nothing specified.
        StyleValue resolved = Get(slot);
        if (v.Pending && resolved.Declaration is null)
        {
            return default;
        }

        TokenRange r = TokenRange.Of(resolved.Tokens).Trim();
        if (!r.IsEmpty && r.Next(r.From) == r.To && r.Kind(r.From) == CssTokenKind.Ident
            && CssColorParser.SystemColorName(r.Name(r.From, out _)) is { } system)
        {
            return new SpecifiedValue(SpecifiedKind.SystemColor, origin, important, CssWideKeyword.None, system);
        }

        return new SpecifiedValue(SpecifiedKind.Value, origin, important, CssWideKeyword.None, null);
    }

    /// <summary>
    /// Where a property's value was declared (see <see cref="StyleValue.Source"/>); null for an initial value or unknown property. After a restyle or a
    /// change of the context that finds the same values, a style can be kept as it was and name the declaration that won before, which another one
    /// with the same value may have replaced since. Styles made by <see cref="DocumentStyles.Create"/> name the winning declaration.
    /// </summary>
    /// <param name="property">A property name; custom properties included.</param>
    public DeclarationSource? GetSource(string property)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (property.StartsWith("--", StringComparison.Ordinal))
        {
            for (ComputedStyle? s = this; s is not null; s = s.Parent)
            {
                if (s._custom.Winners is { } w && w.TryGetValue(property, out StyleValue? v))
                {
                    return v.Source;
                }
            }

            return null;
        }

        return GetValue(property)?.Source;
    }

    /// <summary>As <see cref="GetSource(string)"/>, by property id (<see cref="PropertyTable.IdOf"/>); custom properties have no id.</summary>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <returns>The source, or null for an initial value or an id that is not a property.</returns>
    public DeclarationSource? GetSource(int propertyId) => GetValue(propertyId)?.Source;

    /// <summary>
    /// True when a declaration of the property won the cascade for this element, whatever its value: <c>inherit</c>, <c>unset</c> and the
    /// other CSS-wide keywords count, which is what separates an element that sets <c>color: inherit</c> from one that merely inherits.
    /// False when the value is only inherited or initial, and for an unknown name or a custom property.
    /// </summary>
    /// <param name="property">A property name, any ASCII case.</param>
    public bool IsDeclared(string property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return IsDeclared(PropertyIds.Get(property));
    }

    /// <summary>As <see cref="IsDeclared(string)"/>, by property id (<see cref="PropertyTable.IdOf"/>).</summary>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <returns>False for an id that is not a property.</returns>
    public bool IsDeclared(int propertyId)
    {
        int id = propertyId;
        if ((uint)id >= (uint)PropertyIds.Count)
        {
            return false;
        }

        // A declaration of border-spacing is one of each of its halves.
        bool spacing = id == PropertyIds.BorderSpacing;
        foreach (int k in _keyIds)
        {
            if (k == id || (spacing && (k == PropertyIds.BorderHorizontalSpacing || k == PropertyIds.BorderVerticalSpacing)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when the cascade's winning declaration for the property is the CSS-wide keyword <c>inherit</c> (CSS Cascade 5 section 7.3), as
    /// opposed to a value that is inherited only because the property inherits by default. Longhands set through <c>all: inherit</c> or a
    /// shorthand given <c>inherit</c> count. A <c>var()</c> that substitutes to <c>inherit</c> does not: CSS Variables 1 section 3.1 makes that
    /// declaration invalid at computed-value time, which behaves as <c>unset</c>. <c>unset</c> never counts. A renderer needs the
    /// difference inside <c>::first-line</c> (CSS 2 section 5.12.1), where an inherited value follows the line's inline ancestors but an
    /// explicit <c>inherit</c> takes the parent block's value.
    /// </summary>
    /// <param name="property">A property name, any ASCII case; a logical property reads the physical one it maps to here.</param>
    /// <returns>False for an unknown name or a custom property.</returns>
    public bool IsExplicitInherit(string property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return IsExplicitInherit(PropertyIds.Get(property));
    }

    /// <summary>As <see cref="IsExplicitInherit(string)"/>, by property id (<see cref="PropertyTable.IdOf"/>).</summary>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <returns>False for an id that is not a property.</returns>
    public bool IsExplicitInherit(int propertyId)
    {
        int id = propertyId;
        if ((uint)id >= (uint)PropertyIds.Count)
        {
            return false;
        }

        int physical = LogicalMap.Physical(id, _mode);
        if (physical >= 0)
        {
            id = physical;
        }

        // border-spacing inherits as written when both of its halves do.
        if (id == PropertyIds.BorderSpacing)
        {
            return Inherits(PropertyIds.BorderHorizontalSpacing) && Inherits(PropertyIds.BorderVerticalSpacing);
        }

        return Inherits(id);

        bool Inherits(int which)
        {
            int i = Array.IndexOf(_keyIds, which);
            return i >= 0 && _keyVals[i].Keyword == CssWideKeyword.Inherit;
        }
    }

    /// <summary>The computed value of a custom property (after <c>var()</c> substitution), or false when it is unset or guaranteed-invalid.</summary>
    /// <param name="name">The property name with its <c>--</c>; case-sensitive.</param>
    /// <param name="value">The value as CSS text.</param>
    public bool TryGetCustomProperty(string name, out string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _custom.Values.TryGetValue(name, out value!);
    }

    /// <summary>All computed custom properties (own and inherited), by name.</summary>
    /// <remarks>
    /// The object is a <see cref="Dictionary{TKey, TValue}"/> with ordinal comparison, built on the first read and then kept: every read of one style
    /// returns the same instance, and styles with the same set (an element that declares none and its parent) may share it. Treat it as read-only.
    /// A style never changes, so a dictionary kept from an earlier style keeps the earlier values. To read single names,
    /// <see cref="TryGetCustomProperty"/> needs no dictionary.
    /// </remarks>
    public IReadOnlyDictionary<string, string> CustomProperties => _custom.Values.ToDictionary();

    /// <summary>
    /// True when every property of the two styles has the same value text and the custom properties are equal. Sources are not compared. This compares
    /// text, not computed values: two styles with equal text in relative units (<c>1.5em</c>, <c>10cqw</c>, <c>50%</c>) can compute differently, under
    /// another font size or container. To know that two styles compute alike, compare <see cref="GetComputedValue(string)"/> of the properties.
    /// </summary>
    /// <param name="other">Another style.</param>
    public bool ValueEquals(ComputedStyle other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return FirstDifference(other) is null;
    }

    /// <summary>
    /// The name of the first property whose value text differs from <paramref name="other"/> (custom properties included), or null when none does. As
    /// <see cref="ValueEquals"/>, this compares text, not computed values.
    /// </summary>
    /// <param name="other">Another style.</param>
    public string? FirstDifference(ComputedStyle other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(this, other))
        {
            return null;
        }

        for (int id = 0; id < PropertyIds.Count; id++)
        {
            if (PropertyIds.Info[id].LegacyAliasOf is not null)
            {
                continue;
            }

            StyleValue a = Get(id);
            StyleValue b = other.Get(id);
            if (!ReferenceEquals(a, b) && a.Text != b.Text)
            {
                return PropertyIds.Info[id].Name;
            }
        }

        if (_custom.Values.Count != other._custom.Values.Count)
        {
            return "--(count)";
        }

        foreach (KeyValuePair<string, string> kv in _custom.Values)
        {
            if (!other._custom.Values.TryGetValue(kv.Key, out string? ov) || ov != kv.Value)
            {
                return kv.Key;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether this style, built by another engine or again, can give way to <paramref name="other"/>, built under the same parent style: the two
    /// answer every read alike, and go on doing so when they are kept. Equal value text is not enough for that. An <c>em</c>, <c>%</c>, <c>bolder</c>,
    /// <c>currentcolor</c> or <c>light-dark()</c> an element declares resolves otherwise than the same text it inherits, and a kept style is rebuilt
    /// under a new parent from the declarations it was built from, so those have to say the same as well.
    /// </summary>
    internal bool FastValueEquals(ComputedStyle other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (_mode != other._mode || _ownIds.Length != other._ownIds.Length || AnimationScope != other.AnimationScope
            || !SameContainer(_container, other._container) || !SameDeclared(_keyIds, _keyVals, other._keyIds, other._keyVals)
            || !SameDeclared(_keyCNames, _keyCVals, other._keyCNames, other._keyCVals))
        {
            return false;
        }

        for (int i = 0; i < _ownIds.Length; i++)
        {
            // The value text is not all there is: the origin of the winning declaration tells a user-agent default from an
            // author's choice of the same value (the accessibility tree reads it for the hidden attribute).
            if (_ownIds[i] != other._ownIds[i] || (!ReferenceEquals(_ownValues[i], other._ownValues[i])
                && (_ownValues[i].Text != other._ownValues[i].Text || _ownValues[i].Origin != other._ownValues[i].Origin || !SameBase(_ownValues[i], other._ownValues[i]))))
            {
                return false;
            }
        }

        for (int i = 0; i < _inherited.Length; i++)
        {
            StyleValue? a = _inherited[i];
            StyleValue? b = other._inherited[i];
            if (!ReferenceEquals(a, b) && (a is null || b is null ? (a ?? InitialOf(PropertyIds.InheritedIds[i])).Text != (b ?? InitialOf(PropertyIds.InheritedIds[i])).Text : a.Text != b.Text || !SameBase(a, b)))
            {
                return false;
            }
        }

        return ReferenceEquals(_custom, other._custom)
            || (_custom.Values.SameAs(other._custom.Values) && SameNames(_custom.Tainted, other._custom.Tainted) && SameAddresses(other));
    }

    // A URL in a custom property is read against the sheet of its declaration (GetSource), which equal text does not tell. The declared
    // custom properties of both styles are in ordinal order of their names; a value is looked at only where the sheets differ, which is seldom.
    private bool SameAddresses(ComputedStyle other)
    {
        if (ReferenceEquals(_keyCVals, other._keyCVals))
        {
            return true;
        }

        string[] mine = _keyCNames, theirs = other._keyCNames;
        for (int i = 0, j = 0; i < mine.Length || j < theirs.Length;)
        {
            int order = i == mine.Length ? 1 : j == theirs.Length ? -1 : string.CompareOrdinal(mine[i], theirs[j]);
            if (order == 0)
            {
                StyleValue a = _keyCVals[i++], b = other._keyCVals[j++];
                if (!ReferenceEquals(a, b) && a.Declaration?.Rule.Url != b.Declaration?.Rule.Url && HoldsAddress(mine[i - 1]))
                {
                    return false;
                }
            }
            else if (order < 0 ? HoldsAddress(mine[i++]) : other.HoldsAddress(theirs[j++]))
            {
                return false;
            }
        }

        return true;
    }

    private bool HoldsAddress(string customProperty) => _custom.Values.TryGetValue(customProperty, out string? text) && !NeutralRules.ReadsNoSheetAddress(text);

    // The values of every property that is not custom. What an em or a percentage resolves to is then the same too, if the same holds up the tree.
    internal bool StandardValuesEqual(ComputedStyle other)
    {
        if (_mode != other._mode || !_ownIds.AsSpan().SequenceEqual(other._ownIds))
        {
            return false;
        }

        for (int i = 0; i < _ownIds.Length; i++)
        {
            if (!ReferenceEquals(_ownValues[i], other._ownValues[i]) && _ownValues[i].Text != other._ownValues[i].Text)
            {
                return false;
            }
        }

        for (int i = 0; i < _inherited.Length; i++)
        {
            StyleValue? a = _inherited[i];
            StyleValue? b = other._inherited[i];
            if (!ReferenceEquals(a, b) && (a ?? InitialOf(PropertyIds.InheritedIds[i])).Text != (b ?? InitialOf(PropertyIds.InheritedIds[i])).Text)
            {
                return false;
            }
        }

        return true;
    }

    // Whether an element that had this style and now has <c>other</c> reads alike in everything but custom properties. The caller has established
    // that the two parent styles pass down the same (PassesDownTheSame, all the way up):
    // an em, a percentage or currentcolor then resolves alike too, and so does everything only inherited. That leaves what the element declares to
    // compare, not every property.
    internal bool DiffersAtMostInCustomProperties(ComputedStyle other)
    {
        // A value in container units is computed for one element, under containers this does not look at.
        if (_mode != other._mode || _declared != other._declared || AnimationScope != other.AnimationScope || UsesContainerUnits || other.UsesContainerUnits
            || !SameContainer(_container, other._container) || (!ReferenceEquals(_keyVals, other._keyVals) && !SameDeclared(_keyIds, _keyVals, other._keyIds, other._keyVals))
            || !_ownIds.AsSpan().SequenceEqual(other._ownIds))
        {
            return false;
        }

        for (int i = 0; i < _ownIds.Length; i++)
        {
            if (!ReferenceEquals(_ownValues[i], other._ownValues[i])
                && (_ownValues[i].Text != other._ownValues[i].Text || _ownValues[i].Origin != other._ownValues[i].Origin))
            {
                return false;
            }
        }

        // Only a declaration puts another value than the parent's in the inherited table, apart from border-spacing, made of its two halves.
        foreach (int id in _keyIds)
        {
            if (PropertyIds.InheritedSlot[id] is var slot && slot >= 0 && !SameInheritedSlot(other, slot))
            {
                return false;
            }
        }

        return SameInheritedSlot(other, PropertyIds.InheritedSlot[PropertyIds.BorderSpacing]);
    }

    // Whether a child of an element that had this style and now has <c>other</c>, below parent styles that pass down the same, gets the same from it
    // apart from custom properties: what it inherits, how its logical properties map, and what its em, lh, bolder and currentcolor resolve against.
    // What it takes with an explicit inherit is a value of its own, which is compared with that.
    internal bool PassesDownTheSame(ComputedStyle other)
    {
        // Which of color, font-size and font-weight were declared says whether the typed value is read here or taken from above.
        if (_mode != other._mode || _declared != other._declared || UsesContainerUnits || other.UsesContainerUnits)
        {
            return false;
        }

        if (ReferenceEquals(_inherited, other._inherited))
        {
            return true;
        }

        for (int slot = 0; slot < _inherited.Length; slot++)
        {
            if (!SameInheritedSlot(other, slot))
            {
                return false;
            }
        }

        return true;
    }

    // A relative URL in a value is resolved against its sheet's (DeclarationSource.SheetUrl), so the same text from a sheet elsewhere
    // is another value.
    private static bool SameBase(StyleValue a, StyleValue b)
    {
        if (ReferenceEquals(a, b) || a.Declaration?.Rule.Url == b.Declaration?.Rule.Url)
        {
            return true;
        }

        // A value left for var() has its text in the declaration.
        return NeutralRules.ReadsNoSheetAddress(a.Pending && a.Declaration is { ShorthandName: not null } d ? d.FullValue.Raw : a.Text);
    }

    // A var() that stops resolving can leave the same text, inherited from a parent at the initial value: nothing specifies that.
    private bool SameInheritedSlot(ComputedStyle other, int slot)
    {
        StyleValue? x = _inherited[slot];
        StyleValue? y = other._inherited[slot];
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        StyleValue p = x ?? InitialOf(PropertyIds.InheritedIds[slot]);
        StyleValue q = y ?? InitialOf(PropertyIds.InheritedIds[slot]);
        return p.Text == q.Text && p.IsInitial == q.IsInitial && p.Origin == q.Origin;
    }

    // The winning declarations of two cascades: the same properties, each written the same way by the same kind of rule.
    private static bool SameDeclared<T>(T[] ids, StyleValue[] values, T[] otherIds, StyleValue[] otherValues)
        where T : IEquatable<T>
    {
        if (!ids.AsSpan().SequenceEqual(otherIds))
        {
            return false;
        }

        for (int i = 0; i < values.Length; i++)
        {
            StyleValue a = values[i], b = otherValues[i];
            if (!ReferenceEquals(a, b)
                && (a.PropertyId != b.PropertyId || a.Keyword != b.Keyword || a.Pending != b.Pending || a.RolledBackFrom?.Keyword != b.RolledBackFrom?.Keyword
                    || a.Origin != b.Origin || a.IsImportant != b.IsImportant || !SameWritten(a, b)))
            {
                return false;
            }
        }

        return true;
    }

    // A shorthand that waits for var() holds its text in the declaration.
    internal static string Written(StyleValue v) =>
        v.Pending && v.Declaration is { ShorthandName: { } shorthand } d ? shorthand + ":" + d.FullValue.Raw.ToString() : v.Text;

    // Whether the two would be written alike, found without making either text.
    internal static bool SameWritten(StyleValue a, StyleValue b)
    {
        string? first = WaitingShorthand(a), second = WaitingShorthand(b);
        if (first is null || second is null)
        {
            return string.Equals(Written(a), Written(b), StringComparison.Ordinal);
        }

        return string.Equals(first, second, StringComparison.Ordinal) && a.Declaration!.FullValue.Raw.SequenceEqual(b.Declaration!.FullValue.Raw);
    }

    private static string? WaitingShorthand(StyleValue v) => v.Pending ? v.Declaration?.ShorthandName : null;

    private static bool SameContainer(ContainerBox? a, ContainerBox? b) =>
        ReferenceEquals(a, b) || (a is not null && b is not null && a.HasWidth == b.HasWidth && a.HasHeight == b.HasHeight
            && a.Width.Equals(b.Width) && a.Height.Equals(b.Height));

    private static bool SameNames(HashSet<string>? a, HashSet<string>? b) =>
        ReferenceEquals(a, b) || (a is not null && b is not null && a.SetEquals(b));
}
