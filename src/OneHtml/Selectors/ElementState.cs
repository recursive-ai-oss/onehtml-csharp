using System;
using System.Globalization;
using System.Text;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// The static form and element state behind <c>:checked</c>, <c>:disabled</c>, <c>:required</c>, <c>:valid</c> and the like
/// (HTML §4.16 "Selectors"), computed from attributes and tree position only. Script-set state (dirty values and
/// checkedness, custom validity, user edits) does not exist here; where a rule depends on it the static reading is
/// used and noted in <c>docs/selectors.md</c>.
/// </summary>
internal static class ElementState
{
    // ---- attribute helpers ----

    public static bool Has(Node n, string name) => Find(n, name) >= 0;

    public static string AttrString(Node n, string name)
    {
        int i = Find(n, name);
        return i < 0 ? string.Empty : n.AttrValue(i).ToString();
    }

    public static ReadOnlySpan<char> AttrSpan(Node n, string name)
    {
        int i = Find(n, name);
        return i < 0 ? default : n.AttrValue(i);
    }

    private static int Find(Node n, string name)
    {
        Arena a = n.Document!.Arena;
        NameTable names = n.Document.Names;
        int start = a.AttrStart[n.Index];
        int end = start + a.AttrCount[n.Index];
        for (int i = start; i < end; i++)
        {
            if ((a.AFlags[i] & (AF.NsMask | AF.Ext)) == 0 && string.Equals(names.NameOf(a.AName[i]), name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    public static bool IsHtml(Node n, string localName) =>
        n.IsElement && n.Namespace == ElementNamespace.Html && string.Equals(n.LocalName, localName, StringComparison.Ordinal);

    private static bool IsHtmlIn(Node n, string a, string b) => IsHtml(n, a) || IsHtml(n, b);

    private static bool EqualsIgnoreAsciiCase(ReadOnlySpan<char> s, string lower) => LowerEquals(s, lower);

    internal static bool LowerEquals(ReadOnlySpan<char> s, string lower)
    {
        if (s.Length != lower.Length)
        {
            return false;
        }

        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c is >= 'A' and <= 'Z')
            {
                c = (char)(c + 0x20);
            }

            if (c != lower[i])
            {
                return false;
            }
        }

        return true;
    }

    // The parent element, or the host when the parent is a shadow root: what HTML's directionality and language steps climb (HTML 3.2.6.1 "dir").
    public static Node ParentAcrossRoot(Node n)
    {
        Arena a = n.Document!.Arena;
        int p = a.Parent[n.Index];
        if (p >= 0 && a.Kind[p] == (byte)NodeKind.ShadowRoot && a.Aux[p] >= 0)
        {
            return new Node(n.Document, a.Aux[p]);
        }

        return p >= 0 && a.Kind[p] == (byte)NodeKind.Element ? new Node(n.Document, p) : default;
    }

    public static Node Parent(Node n)
    {
        Arena a = n.Document!.Arena;
        int p = a.Parent[n.Index];
        return p >= 0 && a.Kind[p] == (byte)NodeKind.Element ? new Node(n.Document, p) : default;
    }

    // ---- input types ----

    public static InputType GetInputType(Node n)
    {
        if (!IsHtml(n, "input"))
        {
            return InputType.NotInput;
        }

        ReadOnlySpan<char> t = AttrSpan(n, "type");
        return t.Length switch
        {
            0 => InputType.Text,
            _ => Classify(t),
        };
    }

    private static InputType Classify(ReadOnlySpan<char> t)
    {
        if (LowerEquals(t, "hidden"))
        {
            return InputType.Hidden;
        }

        if (LowerEquals(t, "text"))
        {
            return InputType.Text;
        }

        if (LowerEquals(t, "search"))
        {
            return InputType.Search;
        }

        if (LowerEquals(t, "tel"))
        {
            return InputType.Tel;
        }

        if (LowerEquals(t, "url"))
        {
            return InputType.Url;
        }

        if (LowerEquals(t, "email"))
        {
            return InputType.Email;
        }

        if (LowerEquals(t, "password"))
        {
            return InputType.Password;
        }

        if (LowerEquals(t, "date"))
        {
            return InputType.Date;
        }

        if (LowerEquals(t, "month"))
        {
            return InputType.Month;
        }

        if (LowerEquals(t, "week"))
        {
            return InputType.Week;
        }

        if (LowerEquals(t, "time"))
        {
            return InputType.Time;
        }

        if (LowerEquals(t, "datetime-local"))
        {
            return InputType.DatetimeLocal;
        }

        if (LowerEquals(t, "number"))
        {
            return InputType.Number;
        }

        if (LowerEquals(t, "range"))
        {
            return InputType.Range;
        }

        if (LowerEquals(t, "color"))
        {
            return InputType.Color;
        }

        if (LowerEquals(t, "checkbox"))
        {
            return InputType.Checkbox;
        }

        if (LowerEquals(t, "radio"))
        {
            return InputType.Radio;
        }

        if (LowerEquals(t, "file"))
        {
            return InputType.File;
        }

        if (LowerEquals(t, "submit"))
        {
            return InputType.Submit;
        }

        if (LowerEquals(t, "image"))
        {
            return InputType.Image;
        }

        if (LowerEquals(t, "reset"))
        {
            return InputType.Reset;
        }

        if (LowerEquals(t, "button"))
        {
            return InputType.Button;
        }

        return InputType.Text;
    }

    private static bool ReadonlyApplies(InputType t) =>
        t is InputType.Text or InputType.Search or InputType.Url or InputType.Tel or InputType.Email or InputType.Password
            or InputType.Date or InputType.Month or InputType.Week or InputType.Time or InputType.DatetimeLocal or InputType.Number;

    private static bool RequiredApplies(InputType t) =>
        ReadonlyApplies(t) || t is InputType.Checkbox or InputType.Radio or InputType.File;

    private static bool PlaceholderApplies(InputType t) =>
        t is InputType.Text or InputType.Search or InputType.Url or InputType.Tel or InputType.Email or InputType.Password or InputType.Number;

    public static bool IsSubmitButton(Node n)
    {
        if (IsHtml(n, "button"))
        {
            ReadOnlySpan<char> t = AttrSpan(n, "type");
            return !(LowerEquals(t, "reset") || LowerEquals(t, "button"));
        }

        InputType it = GetInputType(n);
        return it is InputType.Submit or InputType.Image;
    }

    // ---- form owner ----

    /// <summary>The form owner (HTML 4.10.18.3) as an arena index, or -1.</summary>
    public static int FormOwner(Node n)
    {
        int f = Find(n, "form");
        if (f >= 0)
        {
            // The id is looked up in the control's own tree scope; a host found there stands for the form its root's reference target names.
            Node target = n.ReferencedElementOf(n.AttrValue(f));
            return IsHtml(target, "form") ? target.Index : -1;
        }

        for (Node p = Parent(n); !p.IsNull; p = Parent(p))
        {
            if (IsHtml(p, "form"))
            {
                return p.Index;
            }
        }

        return -1;
    }

    // ---- :disabled / :enabled ----

    private static bool IsFormControl(Node n) => IsHtml(n, "button") || IsHtml(n, "input") || IsHtml(n, "select") || IsHtml(n, "textarea");

    public static bool IsDisabledByFieldset(Node n) => IsDisabledByFieldset(n, null);

    public static bool IsDisabledByFieldset(Node n, FormStateOverrides? ov)
    {
        Node child = n;
        for (Node p = Parent(n); !p.IsNull; child = p, p = Parent(p))
        {
            if (IsHtml(p, "fieldset") && DisabledAttribute(p, ov))
            {
                // Descendants of the fieldset's first legend child are not disabled by it.
                Node firstLegend = default;
                foreach (Node c in p.Children)
                {
                    if (IsHtml(c, "legend"))
                    {
                        firstLegend = c;
                        break;
                    }
                }

                if (firstLegend.IsNull || firstLegend != child)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether the element is one that <c>:enabled</c>/<c>:disabled</c> apply to.</summary>
    public static bool CanBeDisabled(Node n) =>
        IsFormControl(n) || IsHtml(n, "fieldset") || IsHtml(n, "optgroup") || IsHtml(n, "option");

    public static bool IsDisabled(Node n) => IsDisabled(n, null);

    /// <summary>The <c>disabled</c> attribute's presence, or the override that replaces it (a script setting <c>disabled</c> sets the attribute).</summary>
    private static bool DisabledAttribute(Node n, FormStateOverrides? ov) =>
        ov is not null && FormStateOverrides.DisabledOf(ov.Get(n.Index)) is { } v ? v : Has(n, "disabled");

    /// <summary>The checkedness of a checkbox or radio: the override, or the <c>checked</c> attribute (the default checkedness).</summary>
    private static bool CheckednessOf(Node n, FormStateOverrides? ov) =>
        ov is not null && FormStateOverrides.CheckedOf(ov.Get(n.Index)) is { } v ? v : Has(n, "checked");

    public static bool IsDisabled(Node n, FormStateOverrides? ov)
    {
        if (IsFormControl(n))
        {
            return DisabledAttribute(n, ov) || IsDisabledByFieldset(n, ov);
        }

        if (IsHtml(n, "fieldset"))
        {
            return DisabledAttribute(n, ov) || IsDisabledByFieldset(n, ov);
        }

        if (IsHtml(n, "optgroup"))
        {
            return DisabledAttribute(n, ov);
        }

        if (IsHtml(n, "option"))
        {
            if (DisabledAttribute(n, ov))
            {
                return true;
            }

            Node p = Parent(n);
            return IsHtml(p, "optgroup") && DisabledAttribute(p, ov);
        }

        return false;
    }

    // ---- :checked, selectedness ----

    public static bool IsChecked(Node n) => IsChecked(n, null);

    public static bool IsChecked(Node n, FormStateOverrides? ov)
    {
        InputType t = GetInputType(n);
        if (t is InputType.Checkbox or InputType.Radio)
        {
            return CheckednessOf(n, ov);
        }

        if (!IsHtml(n, "option"))
        {
            return false;
        }

        // An override is the option's selectedness itself; the rest of the select is not touched (see FormStateOverrides).
        return ov is not null && FormStateOverrides.CheckedOf(ov.Get(n.Index)) is { } v ? v : IsSelectedOption(n);
    }

    private static Node SelectOf(Node option)
    {
        Node p = Parent(option);
        if (IsHtml(p, "optgroup"))
        {
            p = Parent(p);
        }

        return IsHtml(p, "select") ? p : default;
    }

    /// <summary>The option's selectedness after the HTML "selectedness setting algorithm" and "ask for a reset", from content attributes.</summary>
    public static bool IsSelectedOption(Node option)
    {
        Node select = SelectOf(option);
        bool own = Has(option, "selected");
        if (select.IsNull)
        {
            return own;
        }

        if (Has(select, "multiple"))
        {
            return own;
        }

        // Single-select: the last option with the attribute wins; with none, a one-row select selects the first enabled option.
        Node lastSelected = default;
        Node firstEnabled = default;
        foreach (Node c in select.Children)
        {
            if (IsHtml(c, "option"))
            {
                Note(c, false, ref lastSelected, ref firstEnabled);
            }
            else if (IsHtml(c, "optgroup"))
            {
                bool groupDisabled = Has(c, "disabled");
                foreach (Node o in c.Children)
                {
                    if (IsHtml(o, "option"))
                    {
                        Note(o, groupDisabled, ref lastSelected, ref firstEnabled);
                    }
                }
            }
        }

        if (!lastSelected.IsNull)
        {
            return lastSelected == option;
        }

        return DisplaySize(select) == 1 && firstEnabled == option;
    }

    private static void Note(Node option, bool inDisabledGroup, ref Node lastSelected, ref Node firstEnabled)
    {
        if (Has(option, "selected"))
        {
            lastSelected = option;
        }

        if (firstEnabled.IsNull && !Has(option, "disabled") && !inDisabledGroup)
        {
            firstEnabled = option;
        }
    }

    private static int DisplaySize(Node select)
    {
        ReadOnlySpan<char> s = AttrSpan(select, "size");
        if (s.Length > 0 && int.TryParse(s.Trim(" \t\n\f\r"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) && v > 0)
        {
            return v;
        }

        return Has(select, "multiple") ? 4 : 1;
    }

    private static void ForEachOption(Node select, Action<Node> action)
    {
        foreach (Node c in select.Children)
        {
            if (IsHtml(c, "option"))
            {
                action(c);
            }
            else if (IsHtml(c, "optgroup"))
            {
                foreach (Node o in c.Children)
                {
                    if (IsHtml(o, "option"))
                    {
                        action(o);
                    }
                }
            }
        }
    }

    // ---- :required / :optional ----

    public static bool RequiredOrOptionalApplies(Node n)
    {
        InputType t = GetInputType(n);
        return t != InputType.NotInput ? RequiredApplies(t) : IsHtml(n, "select") || IsHtml(n, "textarea");
    }

    // ---- :read-write / :read-only ----

    public static bool IsReadWrite(Node n) => IsReadWrite(n, null);

    public static bool IsReadWrite(Node n, FormStateOverrides? ov)
    {
        if (!n.IsElement || n.Namespace != ElementNamespace.Html)
        {
            return false;
        }

        InputType t = GetInputType(n);
        if (t != InputType.NotInput)
        {
            return ReadonlyApplies(t) && !Has(n, "readonly") && !IsDisabled(n, ov);
        }

        if (IsHtml(n, "textarea"))
        {
            return !Has(n, "readonly") && !IsDisabled(n, ov);
        }

        return IsEditable(n);
    }

    /// <summary>A text-entry control (<c>textarea</c>, or an <c>input</c> that takes typed text) or an editing host: the elements that match <c>:focus-visible</c> after pointer focus.</summary>
    public static bool IsTextEntryOrEditingHost(Node n)
    {
        if (!n.IsElement || n.Namespace != ElementNamespace.Html)
        {
            return false;
        }

        InputType t = GetInputType(n);
        if (t != InputType.NotInput)
        {
            return ReadonlyApplies(t);
        }

        return IsHtml(n, "textarea") || IsEditable(n);
    }

    private static bool IsEditable(Node n)
    {
        for (Node p = n; !p.IsNull; p = Parent(p))
        {
            int i = Find(p, "contenteditable");
            if (i < 0)
            {
                continue;
            }

            ReadOnlySpan<char> v = p.AttrValue(i);
            if (v.Length == 0 || LowerEquals(v, "true") || LowerEquals(v, "plaintext-only"))
            {
                return true;
            }

            if (LowerEquals(v, "false"))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the element can have the parts of a range slider (<c>::slider-thumb</c> and the others): an <c>input</c> whose type state is Range
    /// (HTML Standard 4.10.5.1.13; the <c>type</c> value is matched ASCII case-insensitively).
    /// </summary>
    public static bool HasRangeBox(Node n) => GetInputType(n) == InputType.Range;

    /// <summary>Whether the element is an HTML <c>meter</c>, which has the <c>::slider-track</c> and <c>::slider-fill</c> parts (CSS Forms 1, "Styling Parts for Sliders").</summary>
    public static bool IsMeter(Node n) => IsHtml(n, "meter");

    /// <summary>
    /// The region of a <c>meter</c>'s gauge that its value falls in (HTML "The meter element", "the user agent requirements for the gauge"):
    /// 1 optimum, 2 suboptimum, 3 even less good, or 0 for an element that is not an HTML meter.
    /// A missing or unparsable <c>min</c>, <c>max</c>, <c>value</c>, <c>low</c>, <c>high</c> or <c>optimum</c> takes its default; every point is clamped
    /// into <c>[minimum, maximum]</c>. The regions are half-open at the outer boundaries: below <c>low</c> and above <c>high</c> are the outer
    /// regions, and a value equal to a boundary belongs to the region between low and high. The spec leaves the boundary points open
    /// except for the optimum point itself, which counts as between the boundaries when it equals one of them.
    /// </summary>
    public static int MeterRegion(Node n)
    {
        if (!IsMeter(n))
        {
            return 0;
        }

        double min = MeterNumber(n, "min") ?? 0;
        double max = MeterNumber(n, "max") ?? 1;
        if (max < min)
        {
            max = min;
        }

        double value = Math.Clamp(MeterNumber(n, "value") ?? 0, min, max);
        double low = Math.Clamp(MeterNumber(n, "low") ?? min, min, max);
        double high = Math.Clamp(MeterNumber(n, "high") ?? max, min, max);
        if (high < low)
        {
            high = low;
        }

        double optimum = Math.Clamp(MeterNumber(n, "optimum") ?? ((min + max) / 2), min, max);
        int zone = value < low ? 0 : value > high ? 2 : 1;
        int optimumZone = optimum < low ? 0 : optimum > high ? 2 : 1;
        int distance = Math.Abs(zone - optimumZone);
        return distance + 1;
    }

    private static double? MeterNumber(Node n, string name)
    {
        return ParseFloatingPoint(AttrString(n, name));
    }

    /// <summary>
    /// HTML 2.3.4.3 "rules for parsing floating-point number values": leading ASCII whitespace is skipped, one sign is allowed, and the longest
    /// number prefix is taken ("1.5px" is 1.5, "1." is 1, "1e" is 1). Null when no number starts the string or the value overflows.
    /// </summary>
    internal static double? ParseFloatingPoint(string s)
    {
        int i = 0;
        while (i < s.Length && s[i] is ' ' or '\t' or '\n' or '\f' or '\r')
        {
            i++;
        }

        int start = i;
        if (i < s.Length && s[i] is '-' or '+')
        {
            i++;
        }

        int digits = 0;
        while (i < s.Length && char.IsAsciiDigit(s[i]))
        {
            i++;
            digits++;
        }

        if (i + 1 < s.Length && s[i] == '.' && char.IsAsciiDigit(s[i + 1]))
        {
            i++;
            while (i < s.Length && char.IsAsciiDigit(s[i]))
            {
                i++;
                digits++;
            }
        }

        if (digits == 0)
        {
            return null;
        }

        if (i < s.Length && s[i] is 'e' or 'E')
        {
            int j = i + 1;
            if (j < s.Length && s[j] is '-' or '+')
            {
                j++;
            }

            if (j < s.Length && char.IsAsciiDigit(s[j]))
            {
                while (j < s.Length && char.IsAsciiDigit(s[j]))
                {
                    j++;
                }

                i = j;
            }
        }

        return double.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;
    }

    // ---- :placeholder-shown ----

    /// <summary>Whether the element can have a <c>::placeholder</c>: a text-like <c>input</c> or a <c>textarea</c> with a non-empty <c>placeholder</c> attribute.</summary>
    public static bool HasPlaceholderBox(Node n)
    {
        InputType t = GetInputType(n);
        return ((t != InputType.NotInput && PlaceholderApplies(t)) || IsHtml(n, "textarea")) && AttrSpan(n, "placeholder").Length > 0;
    }

    /// <summary>Whether the element is an HTML <c>details</c> element, which has a <c>::details-content</c> box.</summary>
    public static bool IsDetails(Node n) => IsHtml(n, "details");

    public static bool IsPlaceholderShown(Node n) => IsPlaceholderShown(n, null);

    /// <summary>
    /// <c>:placeholder-shown</c>: the control has a non-empty placeholder and its value is empty. The value is the one a user or script set
    /// (<see cref="FormStateKind.Value"/>) when the overrides have it, else the <c>value</c> attribute (a <c>textarea</c>'s text).
    /// </summary>
    public static bool IsPlaceholderShown(Node n, FormStateOverrides? ov)
    {
        InputType t = GetInputType(n);
        bool isTextarea = IsHtml(n, "textarea");
        if (!(t != InputType.NotInput && PlaceholderApplies(t)) && !isTextarea)
        {
            return false;
        }

        if (AttrSpan(n, "placeholder").Length == 0)
        {
            return false;
        }

        return isTextarea ? TextareaValue(n, ov).Length == 0 : InputValue(n, t, ov).Length == 0;
    }

    /// <summary>The value a <c>textarea</c> has: what a user or script set, else its text with newlines normalized (HTML 4.10.11 API value).</summary>
    internal static string TextareaValue(Node n, FormStateOverrides? ov) =>
        ov?.GetValue(n) is { } set ? set : NormalizeNewlines(n.TextContent ?? string.Empty);

    internal static string NormalizeNewlines(string s) =>
        s.Contains('\r', StringComparison.Ordinal) ? s.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n') : s;

    /// <summary>
    /// The value of an <c>input</c> of a type whose value mode is "value" (HTML 4.10.5.4): what a user or script set, else the <c>value</c> attribute,
    /// then the value sanitization algorithm of the type.
    /// </summary>
    internal static string InputValue(Node n, InputType t, FormStateOverrides? ov)
    {
        string v = ov?.GetValue(n) ?? AttrString(n, "value");
        return Sanitize(t, v);
    }

    /// <summary>The value sanitization algorithm (HTML 4.10.5.1) for the types where it matters here.</summary>
    private static string Sanitize(InputType t, string v)
    {
        switch (t)
        {
            case InputType.Text:
            case InputType.Search:
            case InputType.Tel:
            case InputType.Password:
                return v.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
            case InputType.Url:
            case InputType.Email:
                return v.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal).Trim(' ', '\t', '\f');
            case InputType.Number:
                return TryParseNumber(v, out _) ? v : string.Empty;
            case InputType.Date:
                return TryParseTemporal(t, v, out _) ? v : string.Empty;
            case InputType.Month:
            case InputType.Week:
            case InputType.Time:
            case InputType.DatetimeLocal:
                return TryParseTemporal(t, v, out _) ? v : string.Empty;
            default:
                return v;
        }
    }

    /// <summary>
    /// HTML 4.10.5.4: how <c>input.value</c> behaves for a type, its value mode: 0 "value" (the element has its own value, with a dirty flag), 1 "default"
    /// (the <c>value</c> attribute), 2 "default/on" (the attribute, or "on"), 3 "filename".
    /// </summary>
    internal static int ValueMode(InputType t) => t switch
    {
        InputType.Hidden or InputType.Submit or InputType.Image or InputType.Reset or InputType.Button => 1,
        InputType.Checkbox or InputType.Radio => 2,
        InputType.File => 3,
        _ => 0,
    };

    /// <summary>
    /// The value sanitization algorithm of every type with the "value" mode (HTML 4.10.5.1.1 to 4.10.5.1.20), applied to a value a user or script sets.
    /// Unlike <see cref="Sanitize"/>, which the cascade uses to decide emptiness, this also builds the values that need the element: a range's
    /// clamped, step-aligned number, a color's lowercase form, an e-mail list without its spaces and a normalized local date and time.
    /// </summary>
    internal static string SanitizeForSet(Node n, InputType t, string v)
    {
        switch (t)
        {
            case InputType.Email when Has(n, "multiple"):
            {
                string flat = v.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
                string[] parts = flat.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    parts[i] = parts[i].Trim(' ', '\t', '\f');
                }

                return string.Join(',', parts);
            }

            case InputType.Color:
                return v.Length == 7 && v[0] == '#' && IsAllHex(v.AsSpan(1)) ? v.ToLowerInvariant() : "#000000";
            case InputType.DatetimeLocal:
                return TryParseTemporal(t, v, out _) ? NormalizeLocalDateTime(v) : string.Empty;
            case InputType.Range:
                return SanitizeRange(n, v);
            default:
                return Sanitize(t, v);
        }
    }

    private static bool IsAllHex(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    // HTML 2.3.5.5: the shortest form of a local date and time: a T between the parts, and seconds only when they or their fraction are not zero.
    private static string NormalizeLocalDateTime(string s)
    {
        int sep = s.IndexOfAny(['T', ' ']);
        string date = s[..sep];
        string time = s[(sep + 1)..];
        if (time.Length > 5)
        {
            string secs = time[6..];
            int dot = secs.IndexOf('.', StringComparison.Ordinal);
            string whole = dot < 0 ? secs : secs[..dot];
            string frac = dot < 0 ? string.Empty : secs[(dot + 1)..].TrimEnd('0');
            time = whole == "00" && frac.Length == 0 ? time[..5] : frac.Length == 0 ? time[..8] : time[..8] + "." + frac;
        }

        return date + "T" + time;
    }

    // HTML 4.10.5.1.13: an invalid value becomes the default (the middle of the range), then the value is clamped and moved to the nearest step.
    private static string SanitizeRange(Node n, string v)
    {
        double min = TryParseNumber(AttrString(n, "min"), out double mn) ? mn : 0;
        double max = TryParseNumber(AttrString(n, "max"), out double mx) ? mx : 100;
        if (max < min)
        {
            max = min;
        }

        double step = 1;
        bool any = false;
        string stepAttr = AttrString(n, "step");
        if (stepAttr.Equals("any", StringComparison.OrdinalIgnoreCase))
        {
            any = true;
        }
        else if (stepAttr.Length > 0 && TryParseNumber(stepAttr, out double st) && st > 0)
        {
            step = st;
        }

        if (!TryParseNumber(v, out double value))
        {
            value = min + ((max - min) / 2);
        }

        value = Math.Clamp(value, min, max);
        if (!any)
        {
            double q = Math.Round((value - min) / step, MidpointRounding.AwayFromZero);
            double snapped = min + (q * step);
            if (snapped > max)
            {
                snapped = min + (Math.Floor((max - min) / step) * step);
            }

            value = Math.Clamp(snapped, min, max);
        }

        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    // ---- :default ----

    public static bool IsDefault(Node n)
    {
        InputType t = GetInputType(n);
        if (t is InputType.Checkbox or InputType.Radio)
        {
            return Has(n, "checked");
        }

        if (IsHtml(n, "option"))
        {
            return Has(n, "selected");
        }

        return IsSubmitButton(n) && n.Document!.Index.Forms.DefaultButtons.Contains(n.Index);
    }

    // ---- :indeterminate ----

    public static bool IsIndeterminate(Node n) => IsIndeterminate(n, null);

    public static bool IsIndeterminate(Node n, FormStateOverrides? ov)
    {
        if (IsHtml(n, "progress"))
        {
            return !Has(n, "value");
        }

        InputType type = GetInputType(n);
        if (type == InputType.Checkbox)
        {
            return ov is not null && FormStateOverrides.IndeterminateOf(ov.Get(n.Index)) is true;
        }

        if (type != InputType.Radio)
        {
            return false;
        }

        if (AttrSpan(n, "name").Length == 0)
        {
            return !CheckednessOf(n, ov);
        }

        // A named group is indeterminate when no member is checked: the members whose attribute says checked, adjusted by the overrides.
        if (ov is not null && n.Document!.Index.Forms is { } forms && forms.RadioGroupOf.TryGetValue(n.Index, out int group))
        {
            return forms.RadioGroupBaseChecked[group] + ov.GroupDelta(group) <= 0;
        }

        string name = AttrString(n, "name");

        var key = (FormOwner(n), Node.RootIndex(n.Document!.Arena, n.Index), name);
        return !n.Document.Index.Forms.RadioGroupChecked.TryGetValue(key, out bool any) || !any;
    }

    // ---- constraint validation (:valid, :invalid, :in-range, :out-of-range) ----

    private static bool IsBarred(Node n)
    {
        // HTML 4.10.18.3: disabled, readonly (where it applies), a datalist descendant, and some types are barred.
        if (IsDisabled(n))
        {
            return true;
        }

        for (Node p = Parent(n); !p.IsNull; p = Parent(p))
        {
            if (IsHtml(p, "datalist"))
            {
                return true;
            }
        }

        InputType t = GetInputType(n);
        if (t != InputType.NotInput)
        {
            return t is InputType.Hidden or InputType.Reset or InputType.Button || (ReadonlyApplies(t) && Has(n, "readonly"));
        }

        if (IsHtml(n, "textarea"))
        {
            return Has(n, "readonly");
        }

        if (IsHtml(n, "button"))
        {
            return !IsSubmitButton(n);
        }

        return false;
    }

    private static bool IsCandidate(Node n) => IsFormControl(n) && !IsBarred(n);

    // HTML 4.13.7.4 and 4.16.3: a form-associated custom element is a candidate for constraint validation unless barred. Its validity flags live in
    // the host's Valid state (ElementInternals.SetValidity writes it, and an upgraded form-associated element starts valid), so an autonomous
    // custom element with that state is the one that counts; the state is what tells a form-associated definition from a plain one.
    private static bool IsFaceCandidate(Node n, FormStateOverrides? ov) =>
        ov is not null && !IsFormControl(n) && IsCustomElementName(n) && FormStateOverrides.ValidOf(ov.Get(n.Index)) is not null && !IsFaceBarred(n);

    private static bool IsCustomElementName(Node n) => n.IsElement && n.Namespace == ElementNamespace.Html && IsValidCustomElementName(n.LocalName);

    private static bool IsFaceBarred(Node n)
    {
        if (Has(n, "disabled") || Has(n, "readonly") || IsDisabledByFieldset(n))
        {
            return true;
        }

        for (Node p = Parent(n); !p.IsNull; p = Parent(p))
        {
            if (IsHtml(p, "datalist"))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsCandidate(Node n, FormStateOverrides? ov) => IsCandidate(n) || IsFaceCandidate(n, ov);

    public static bool IsValidMatch(Node n, bool wantValid) => IsValidMatch(n, wantValid, null);

    /// <summary>
    /// <c>:valid</c> and <c>:invalid</c> (HTML 4.16.3). A validity the host supplied (<see cref="FormStateKind.Valid"/>) replaces the attribute-based
    /// approximation for that element; a <c>form</c> or <c>fieldset</c> without one is valid when none of its candidate descendants is invalid.
    /// </summary>
    public static bool IsValidMatch(Node n, bool wantValid, FormStateOverrides? ov)
    {
        bool? given = ov is not null ? FormStateOverrides.ValidOf(ov.Get(n.Index)) : null;
        if (IsHtml(n, "form") || IsHtml(n, "fieldset"))
        {
            if (given is { } g)
            {
                return g == wantValid;
            }

            // Valid when no candidate descendant control is invalid.
            Node root = n;
            for (Node d = n.NextInDocumentOrder(root); !d.IsNull; d = d.NextInDocumentOrder(root))
            {
                if (d.IsElement && IsCandidate(d, ov) && !IsControlValid(d, ov))
                {
                    return !wantValid;
                }
            }

            return wantValid;
        }

        if (!IsCandidate(n, ov))
        {
            return false;
        }

        return IsControlValid(n, ov) == wantValid;
    }

    /// <summary>
    /// <c>:user-valid</c> and <c>:user-invalid</c> (Selectors 4 6.3): a candidate control the user has interacted with (the host's
    /// <see cref="FormStateKind.UserInteracted"/> flag) that is valid or invalid. They never match without the flag, so a page matches neither until the host reports interaction.
    /// </summary>
    public static bool IsUserValidMatch(Node n, bool wantValid, FormStateOverrides? ov) =>
        ov is not null && FormStateOverrides.UserInteractedOf(ov.Get(n.Index)) is true && IsCandidate(n, ov) && IsValidMatch(n, wantValid, ov);

    private static bool IsControlValid(Node n, FormStateOverrides? ov) =>
        ov is not null && FormStateOverrides.ValidOf(ov.Get(n.Index)) is { } g ? g : ComputeControlValid(n, ov);

    private static bool ComputeControlValid(Node n, FormStateOverrides? ov)
    {
        InputType t = GetInputType(n);
        if (IsHtml(n, "select"))
        {
            return !(Has(n, "required") && SelectValueMissing(n, ov));
        }

        if (IsHtml(n, "textarea"))
        {
            return !(Has(n, "required") && TextareaValue(n, ov).Length == 0);
        }

        if (t == InputType.NotInput)
        {
            return true;
        }

        if (Has(n, "required") && RequiredApplies(t) && ValueMissing(n, t, ov))
        {
            return false;
        }

        string value = t is InputType.Checkbox or InputType.Radio or InputType.File ? string.Empty : InputValue(n, t, ov);
        if (value.Length == 0)
        {
            return true;
        }

        switch (t)
        {
            case InputType.Email:
                if (Has(n, "multiple"))
                {
                    foreach (string part in value.Split(','))
                    {
                        if (!IsValidEmail(part.Trim(' ', '\t', '\n', '\f', '\r')))
                        {
                            return false;
                        }
                    }
                }
                else if (!IsValidEmail(value))
                {
                    return false;
                }

                break;
            case InputType.Url:
                if (!Uri.TryCreate(value, UriKind.Absolute, out _))
                {
                    return false;
                }

                break;
        }

        if (t is InputType.Text or InputType.Search or InputType.Url or InputType.Tel or InputType.Email or InputType.Password
            && !PatternMatches(AttrString(n, "pattern"), value, PatternFirstLimit))
        {
            return false;
        }

        return RangeState(n, t, ov) == 0 && StepOk(n, t, value);
    }

    /// <summary>
    /// HTML 4.10.5.3.6: the value must match <c>^(?:pattern)$</c>. The engine is the BCL's in ECMAScript mode with a
    /// timeout; a pattern it cannot compile (or that runs out of time) is ignored, as an invalid pattern is. The timeout is wall-clock time,
    /// so a short match can exceed the first limit when the thread is preempted or the matcher is still being compiled; a second, much longer
    /// attempt keeps the answer from depending on the machine's load, and only a runaway pattern fails both.
    /// </summary>
    internal static bool PatternMatches(string pattern, string value, TimeSpan firstLimit)
    {
        if (pattern.Length == 0 || pattern.Length > 4096)
        {
            return true;
        }

        string anchored = "^(?:" + pattern + ")$";
        return TryMatch(value, anchored, firstLimit) ?? TryMatch(value, anchored, PatternRetryLimit) ?? true;
    }

    private static bool? TryMatch(string value, string anchored, TimeSpan limit)
    {
        try
        {
            return System.Text.RegularExpressions.Regex.IsMatch(value, anchored, System.Text.RegularExpressions.RegexOptions.ECMAScript, limit);
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private static readonly TimeSpan PatternFirstLimit = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan PatternRetryLimit = TimeSpan.FromMilliseconds(500);

    private static bool ValueMissing(Node n, InputType t, FormStateOverrides? ov)
    {
        switch (t)
        {
            case InputType.Checkbox:
                return !CheckednessOf(n, ov);
            case InputType.Radio:
            {
                string name = AttrString(n, "name");
                if (name.Length == 0)
                {
                    return !CheckednessOf(n, ov);
                }

                if (ov is not null && n.Document!.Index.Forms is { } groups && groups.RadioGroupOf.TryGetValue(n.Index, out int group))
                {
                    return groups.RadioGroupBaseChecked[group] + ov.GroupDelta(group) <= 0;
                }

                var key = (FormOwner(n), Node.RootIndex(n.Document!.Arena, n.Index), name);
                return !n.Document.Index.Forms.RadioGroupChecked.TryGetValue(key, out bool any) || !any;
            }

            case InputType.File:
                return true;
            default:
                return InputValue(n, t, ov).Length == 0;
        }
    }

    private static bool SelectValueMissing(Node select, FormStateOverrides? ov)
    {
        bool multiple = Has(select, "multiple");
        bool any = false;
        bool onlyPlaceholder = false;
        Node first = default;
        ForEachOption(select, o =>
        {
            if (first.IsNull)
            {
                first = o;
            }

            if (IsChecked(o, ov))
            {
                any = true;
                if (!multiple && o == first && IsHtml(Parent(o), "select") && OptionValue(o).Length == 0 && DisplaySize(select) == 1)
                {
                    onlyPlaceholder = true;
                }
            }
        });
        return !any || onlyPlaceholder;
    }

    private static string OptionValue(Node o) => Has(o, "value") ? AttrString(o, "value") : (o.TextContent ?? string.Empty).Trim(' ', '\t', '\n', '\f', '\r');

    /// <summary>HTML 4.10.5.1.5: the "valid e-mail address" production.</summary>
    private static bool IsValidEmail(string s)
    {
        int at = s.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at == s.Length - 1 || s.IndexOf('@', at + 1) >= 0)
        {
            return false;
        }

        for (int i = 0; i < at; i++)
        {
            char c = s[i];
            if (!(char.IsAsciiLetterOrDigit(c) || ".!#$%&'*+/=?^_`{|}~-".Contains(c, StringComparison.Ordinal)))
            {
                return false;
            }
        }

        string[] labels = s[(at + 1)..].Split('.');
        foreach (string label in labels)
        {
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-')
            {
                return false;
            }

            foreach (char c in label)
            {
                if (!(char.IsAsciiLetterOrDigit(c) || c == '-'))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // ---- ranges ----

    /// <summary>0 in range or no limits; -1 underflow; 1 overflow. Only for types with range limitations.</summary>
    private static int RangeState(Node n, InputType t, FormStateOverrides? ov)
    {
        if (!HasRange(t))
        {
            return 0;
        }

        string raw = InputValue(n, t, ov);
        double? min = ParseLimit(n, t, "min");
        double? max = ParseLimit(n, t, "max");
        if (t == InputType.Range)
        {
            return 0; // The slider clamps its value into [min, max].
        }

        if (raw.Length == 0 || !ParseValue(t, raw, out double v))
        {
            return 0;
        }

        if (t == InputType.Time && min is not null && max is not null && min > max)
        {
            // A reversed range wraps around midnight: the value is out of range between max and min.
            return v > max && v < min ? 1 : 0;
        }

        if (min is not null && v < min)
        {
            return -1;
        }

        if (max is not null && v > max)
        {
            return 1;
        }

        return 0;
    }

    private static bool HasRange(InputType t) =>
        t is InputType.Number or InputType.Range or InputType.Date or InputType.Month or InputType.Week or InputType.Time or InputType.DatetimeLocal;

    public static bool IsInOutOfRange(Node n, bool wantOut) => IsInOutOfRange(n, wantOut, null);

    /// <summary><c>:in-range</c> and <c>:out-of-range</c>, reading the value a user or script set when the overrides have it.</summary>
    public static bool IsInOutOfRange(Node n, bool wantOut, FormStateOverrides? ov)
    {
        InputType t = GetInputType(n);
        if (!HasRange(t) || !IsCandidate(n))
        {
            return false;
        }

        bool limits = t == InputType.Range || ParseLimit(n, t, "min") is not null || ParseLimit(n, t, "max") is not null;
        if (!limits)
        {
            return false;
        }

        bool out_ = RangeState(n, t, ov) != 0;
        return out_ == wantOut;
    }

    private static double? ParseLimit(Node n, InputType t, string name)
    {
        string s = AttrString(n, name);
        if (s.Length == 0)
        {
            return null;
        }

        return ParseValue(t, s, out double v) ? v : null;
    }

    private static bool ParseValue(InputType t, string s, out double v)
    {
        if (t is InputType.Number or InputType.Range)
        {
            return TryParseNumber(s, out v);
        }

        return TryParseTemporal(t, s, out v);
    }

    private static bool StepOk(Node n, InputType t, string value)
    {
        if (t is not (InputType.Number or InputType.Range))
        {
            return true;
        }

        string stepAttr = AttrString(n, "step");
        double step = 1;
        if (stepAttr.Length > 0)
        {
            if (stepAttr.Equals("any", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!TryParseNumber(stepAttr, out step) || step <= 0)
            {
                step = 1;
            }
        }

        double min = ParseLimit(n, t, "min") ?? (TryParseNumber(AttrString(n, "value"), out double dv) ? dv : 0);
        if (!TryParseNumber(value, out double v))
        {
            return true;
        }

        double q = (v - min) / step;
        return Math.Abs(q - Math.Round(q)) < 1e-9 * Math.Max(1, Math.Abs(q));
    }

    /// <summary>HTML 2.3.4.3 "rules for parsing floating-point number values", for valid numbers only.</summary>
    internal static bool TryParseNumber(string s, out double v)
    {
        v = 0;
        int i = 0;
        int n = s.Length;
        if (i < n && s[i] == '-')
        {
            i++;
        }

        int digits = 0;
        while (i < n && char.IsAsciiDigit(s[i]))
        {
            i++;
            digits++;
        }

        if (i < n && s[i] == '.')
        {
            i++;
            int frac = 0;
            while (i < n && char.IsAsciiDigit(s[i]))
            {
                i++;
                frac++;
            }

            if (frac == 0)
            {
                return false;
            }

            digits += frac;
        }

        if (digits == 0)
        {
            return false;
        }

        if (i < n && s[i] is 'e' or 'E')
        {
            i++;
            if (i < n && s[i] is '+' or '-')
            {
                i++;
            }

            int exp = 0;
            while (i < n && char.IsAsciiDigit(s[i]))
            {
                i++;
                exp++;
            }

            if (exp == 0)
            {
                return false;
            }
        }

        return i == n && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    /// <summary>Parses date, month, week, time and datetime-local strings into a comparable number.</summary>
    internal static bool TryParseTemporal(InputType t, string s, out double v)
    {
        v = 0;
        switch (t)
        {
            case InputType.Date:
                return TryDate(s.AsSpan(), out v);
            case InputType.Month:
            {
                if (s.Length < 7 || s[^3] != '-' || !TryInt(s.AsSpan(0, s.Length - 3), 4, out int y) || !TryInt(s.AsSpan(s.Length - 2), 2, out int m) || y < 1 || m is < 1 or > 12)
                {
                    return false;
                }

                v = ((y - 1970) * 12) + m - 1;
                return true;
            }

            case InputType.Week:
            {
                int w = s.IndexOf("-W", StringComparison.Ordinal);
                if (w < 4 || s.Length != w + 4 || !TryInt(s.AsSpan(0, w), 4, out int y) || !TryInt(s.AsSpan(w + 2), 2, out int wk) || y < 1 || wk < 1 || wk > WeeksInYear(y))
                {
                    return false;
                }

                v = (y * 53) + wk;
                return true;
            }

            case InputType.Time:
                return TryTime(s.AsSpan(), out v);
            case InputType.DatetimeLocal:
            {
                int sep = s.IndexOfAny(['T', ' ']);
                if (sep < 0 || !TryDate(s.AsSpan(0, sep), out double d) || !TryTime(s.AsSpan(sep + 1), out double tm))
                {
                    return false;
                }

                v = d + tm;
                return true;
            }

            default:
                return false;
        }
    }

    private static int WeeksInYear(int y)
    {
        // A year has 53 weeks when January 1 is a Thursday, or a Wednesday in a leap year.
        var jan1 = new DateTime(Math.Min(y, 9999), 1, 1);
        DayOfWeek d = jan1.DayOfWeek;
        return d == DayOfWeek.Thursday || (d == DayOfWeek.Wednesday && DateTime.IsLeapYear(Math.Min(y, 9999))) ? 53 : 52;
    }

    private static bool TryInt(ReadOnlySpan<char> s, int minDigits, out int v)
    {
        v = 0;
        if (s.Length < minDigits || s.Length > 9)
        {
            return false;
        }

        foreach (char c in s)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }

            v = (v * 10) + (c - '0');
        }

        return true;
    }

    private static bool TryDate(ReadOnlySpan<char> s, out double v)
    {
        v = 0;
        if (s.Length < 10 || s[^3] != '-' || s[^6] != '-' || !TryInt(s[..^6], 4, out int y) || !TryInt(s.Slice(s.Length - 5, 2), 2, out int m) || !TryInt(s[^2..], 2, out int d))
        {
            return false;
        }

        if (y < 1 || y > 9999 || m is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, m))
        {
            return false;
        }

        v = (new DateTime(y, m, d) - DateTime.UnixEpoch).TotalDays * 86400000d;
        return true;
    }

    private static bool TryTime(ReadOnlySpan<char> s, out double v)
    {
        v = 0;
        if (s.Length < 5 || s[2] != ':' || !TryInt(s[..2], 2, out int h) || !TryInt(s.Slice(3, 2), 2, out int mi) || h > 23 || mi > 59)
        {
            return false;
        }

        double ms = ((h * 60) + mi) * 60000d;
        if (s.Length > 5)
        {
            if (s[5] != ':' || s.Length < 8 || !TryInt(s.Slice(6, 2), 2, out int sec) || sec > 59)
            {
                return false;
            }

            ms += sec * 1000d;
            if (s.Length > 8)
            {
                if (s[8] != '.' || s.Length is < 10 or > 12)
                {
                    return false;
                }

                ReadOnlySpan<char> frac = s[9..];
                if (!TryInt(frac, 1, out int f))
                {
                    return false;
                }

                ms += f * Math.Pow(10, 3 - frac.Length);
            }
        }

        v = ms;
        return true;
    }

    // ---- :defined, :link, :open, headings ----

    public static bool IsDefined(Node n)
    {
        if (n.Namespace != ElementNamespace.Html)
        {
            return true;
        }

        // A snapshot of a mutable document carries the custom element states; a parsed one has no registry, so every candidate is undefined.
        if (n.Document!.CustomFacts is { } facts)
        {
            return !facts.IsUndefined(n.Index);
        }

        return !(IsValidCustomElementName(n.LocalName) || Has(n, "is"));
    }

    private static bool IsValidCustomElementName(string s) => Dom.TreeBuilder.IsValidCustomElementName(s);

    public static bool IsLink(Node n) => n.Namespace == ElementNamespace.Html && (IsHtml(n, "a") || IsHtml(n, "area")) && Has(n, "href");

    public static bool IsOpen(Node n) => (IsHtml(n, "details") || IsHtml(n, "dialog")) && Has(n, "open");

    public static int HeadingLevel(Node n)
    {
        if (n.Namespace != ElementNamespace.Html)
        {
            return 0;
        }

        string name = n.LocalName;
        return name.Length == 2 && name[0] == 'h' && name[1] is >= '1' and <= '6' ? name[1] - '0' : 0;
    }

    // ---- :lang() ----

    /// <summary>
    /// HTML 3.2.6.2 "language of a node": an element's <c>lang</c> in the XML namespace wins over its <c>lang</c> in no namespace (the latter
    /// only counts on HTML and SVG elements), then the parent element's, crossing from a shadow root to its host; then the
    /// <c>content-language</c> pragma, then the transport language. A document parsed with an XML content type also reads the literal attribute
    /// <c>xml:lang</c> as the XML-namespace one, since the HTML parser keeps it as a plain name; in an HTML document that attribute has no effect.
    /// A slice of the document text; allocation-free.
    /// </summary>
    public static bool TryGetLanguage(Node el, out ReadOnlySpan<char> language)
    {
        long steps = 0;
        return TryGetLanguage(el, out language, ref steps);
    }

    // As above, adding the ancestors walked to the steps.
    internal static bool TryGetLanguage(Node el, out ReadOnlySpan<char> language, scoped ref long steps)
    {
        Document doc = el.Document!;
        bool xmlContent = doc.IsXmlContent;
        for (Node n = el.IsElement ? el : ParentAcrossRoot(el); !n.IsNull; n = ParentAcrossRoot(n))
        {
            steps++;
            AttributeList list = n.Attributes;
            bool plainAllowed = n.Namespace is ElementNamespace.Html or ElementNamespace.Svg;
            bool haveXml = false;
            bool havePlain = false;
            ReadOnlySpan<char> xml = default;
            ReadOnlySpan<char> plain = default;
            for (int i = 0; i < list.Count; i++)
            {
                Attr at = list[i];
                if (at.Namespace == AttributeNamespace.None && at.LocalName == "lang" && plainAllowed && !havePlain)
                {
                    plain = at.Value;
                    havePlain = true;
                }
                else if (!haveXml && ((at.Namespace == AttributeNamespace.Xml && at.LocalName == "lang")
                    || (xmlContent && at.Namespace == AttributeNamespace.None && at.LocalName == "xml:lang")))
                {
                    xml = at.Value;
                    haveXml = true;
                }
            }

            if (haveXml || havePlain)
            {
                language = haveXml ? xml : plain;
                return true;
            }
        }

        string? pragma = doc.Index.PragmaLanguage ?? doc.ContentLanguage;
        language = pragma ?? string.Empty;
        return pragma is not null;
    }

    /// <summary>RFC 4647 §3.3.2 extended filtering, ASCII case-insensitive. Works on slices of both strings and allocates nothing.</summary>
    public static bool LangMatches(ReadOnlySpan<char> range, ReadOnlySpan<char> tag)
    {
        if (range.Length == 0)
        {
            return tag.Length == 0;
        }

        if (tag.Length == 0)
        {
            return false;
        }

        int rp = 0;
        int tp = 0;
        NextSubtag(range, ref rp, out ReadOnlySpan<char> r0);
        NextSubtag(tag, ref tp, out ReadOnlySpan<char> t0);
        if (!r0.SequenceEqual("*") && !SubtagEquals(r0, t0))
        {
            return false;
        }

        bool haveTag = NextSubtag(tag, ref tp, out ReadOnlySpan<char> ts);
        while (NextSubtag(range, ref rp, out ReadOnlySpan<char> rs))
        {
            if (rs.SequenceEqual("*"))
            {
                continue;
            }

            // Skip the tag's subtags until one equals this range subtag; a singleton subtag ends the search.
            while (true)
            {
                if (!haveTag)
                {
                    return false;
                }

                if (SubtagEquals(rs, ts))
                {
                    haveTag = NextSubtag(tag, ref tp, out ts);
                    break;
                }

                if (ts.Length == 1)
                {
                    return false;
                }

                haveTag = NextSubtag(tag, ref tp, out ts);
            }
        }

        return true;
    }

    // The next '-' separated subtag, as string.Split would give them (empty ones included); false once they are used up.
    private static bool NextSubtag(ReadOnlySpan<char> s, ref int pos, out ReadOnlySpan<char> subtag)
    {
        if (pos > s.Length)
        {
            subtag = default;
            return false;
        }

        ReadOnlySpan<char> rest = s[pos..];
        int dash = rest.IndexOf('-');
        if (dash < 0)
        {
            subtag = rest;
            pos = s.Length + 1;
        }
        else
        {
            subtag = rest[..dash];
            pos += dash + 1;
        }

        return true;
    }

    private static bool SubtagEquals(ReadOnlySpan<char> a, ReadOnlySpan<char> b) => a.Length == b.Length && ClassList.IsAsciiEqual(a, b);

    // ---- :dir() ----

    /// <summary>HTML 3.2.6.1: the directionality of an element: true for rtl.</summary>
    public static bool IsRtl(Node el)
    {
        long steps = 0;
        return IsRtl(el, ref steps);
    }

    // As above, adding the elements walked and the text read to the steps.
    internal static bool IsRtl(Node el, ref long steps)
    {
        for (Node n = el; !n.IsNull; n = ParentAcrossRoot(n))
        {
            steps++;
            if (n.Namespace != ElementNamespace.Html)
            {
                continue;
            }

            ReadOnlySpan<char> d = AttrSpan(n, "dir");
            if (LowerEquals(d, "ltr"))
            {
                return false;
            }

            if (LowerEquals(d, "rtl"))
            {
                return true;
            }

            bool auto = LowerEquals(d, "auto") || (IsHtml(n, "bdi") && !(LowerEquals(d, "ltr") || LowerEquals(d, "rtl")));
            if (auto)
            {
                return AutoIsRtl(n, ref steps);
            }

            if (GetInputType(n) == InputType.Tel)
            {
                return false;
            }
        }

        return false;
    }

    private static bool AutoIsRtl(Node n, ref long steps)
    {
        InputType t = GetInputType(n);
        if (IsHtml(n, "textarea") || t is InputType.Text or InputType.Search or InputType.Tel or InputType.Url or InputType.Email)
        {
            string text = IsHtml(n, "textarea") ? n.TextContent ?? string.Empty : AttrString(n, "value");
            steps += text.Length / 64;
            return FirstStrong(text.AsSpan()) == 2;
        }

        Arena a = n.Document!.Arena;
        int scope = n.Index;
        int i = Node.NextPreorder(a, scope, scope);
        while (i >= 0)
        {
            var d = new Node(n.Document, i);
            bool skip = false;
            if (a.Kind[i] == (byte)NodeKind.Element)
            {
                if (d.Namespace == ElementNamespace.Html
                    && (IsHtml(d, "bdi") || IsHtml(d, "script") || IsHtml(d, "style") || IsHtml(d, "textarea")))
                {
                    skip = true;
                }
                else
                {
                    ReadOnlySpan<char> dv = AttrSpan(d, "dir");
                    skip = d.Namespace == ElementNamespace.Html && (LowerEquals(dv, "ltr") || LowerEquals(dv, "rtl") || LowerEquals(dv, "auto"));
                }
            }
            else if (a.Kind[i] == (byte)NodeKind.Text)
            {
                int s = FirstStrong(d.Data);
                if (s != 0)
                {
                    return s == 2;
                }
            }

            if (skip)
            {
                // Step over the subtree.
                int j = i;
                int next = -1;
                while (j >= 0 && j != scope)
                {
                    if (a.Next[j] >= 0)
                    {
                        next = a.Next[j];
                        break;
                    }

                    j = a.Parent[j];
                }

                i = next;
            }
            else
            {
                i = Node.NextPreorder(a, i, scope);
            }
        }

        return false;
    }

    /// <summary>0 none, 1 left-to-right, 2 right-to-left (a simplified Unicode bidi class: letters in the right-to-left scripts are R/AL).</summary>
    private static int FirstStrong(ReadOnlySpan<char> text)
    {
        int i = 0;
        while (i < text.Length)
        {
            Rune.DecodeFromUtf16(text[i..], out Rune r, out int used);
            i += used;
            if (!Rune.IsLetter(r))
            {
                continue;
            }

            int v = r.Value;
            bool rtl = v is (>= 0x0590 and <= 0x08FF) or (>= 0xFB1D and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF) or (>= 0x10800 and <= 0x10FFF) or (>= 0x1E800 and <= 0x1EFFF);
            return rtl ? 2 : 1;
        }

        return 0;
    }
}
