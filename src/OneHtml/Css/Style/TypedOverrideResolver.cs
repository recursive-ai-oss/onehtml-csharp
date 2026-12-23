using System;
using System.Threading;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// <see cref="DocumentStyles.ResolveInto"/>: the values the custom property overrides of one element change, for the element and the descendants
/// that inherit them. Typed overrides of registered properties take a path that builds no style objects and allocates nothing once the buffers and
/// the per-declaration caches are warm; everything else is computed by the ordinary cascade and written as text, so the answer is the same either way.
/// </summary>
internal static class TypedOverrideResolver
{
    // Properties whose value changes what other properties compute to (a font size changes every em length below, a writing mode changes how logical
    // properties map). A change in one of them leaves the typed path, which only follows var() and inheritance.
    private static readonly int[] ContextSlots = BuildContextSlots();

    // Per (property, kind of substituted value): 1 when every probe value of the kind is valid for the property, 2 when some is not, 0 when not probed.
    private static readonly sbyte[] Verdicts = new sbyte[PropertyIds.Count * 4];

    private static int[] BuildContextSlots()
    {
        string[] names = ["font-size", "zoom", "line-height", "color-scheme", "direction", "writing-mode", "text-orientation", "text-align", "container-type", "container-name", "font-size-adjust", "-webkit-text-size-adjust"];
        var ids = new System.Collections.Generic.List<int>();
        foreach (string n in names)
        {
            int id = PropertyIds.Get(n);
            if (id >= 0)
            {
                ids.Add(id);
            }
        }

        return [.. ids];
    }

    public static void Resolve(Document doc, StyleEngine engine, Func<int, ComputedStyle> plainOf, Func<Node, CustomPropertyOverrides, ComputedStyle> classicOf, Node element, CustomPropertyOverrides overrides, StyleScratch scratch)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        ArgumentNullException.ThrowIfNull(scratch);
        if (element.IsNull || !ReferenceEquals(element.Document, doc) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this document.", nameof(element));
        }

        if (overrides.Count > 0 && !ReferenceEquals(overrides.Document, doc))
        {
            throw new ArgumentException("The overrides were made for elements of another document.", nameof(overrides));
        }

        scratch.Begin(doc);
        if (overrides.Count == 0 || overrides.SlotsOf(element.Index) is not { } own)
        {
            return;
        }

        uint all = Prepare(doc, engine, plainOf, element.Index, overrides, own, scratch, out bool nothing);
        if (nothing)
        {
            return;
        }

        if (all == 0 && doc.Shadow.HasRoots)
        {
            ScanFlat(doc, plainOf, classicOf, element.Index, overrides, scratch);
            return;
        }

        scratch.Push(new StyleScratch.Frame { Index = element.Index, ParentMask = all, ParentStart = 0, ParentCount = 0, Classic = all == 0 });
        Arena a = doc.Arena;
        while (scratch.FrameCount > 0)
        {
            StyleScratch.Frame f = scratch.Frames[--scratch.FrameCount];
            int d = f.Index;
            ComputedStyle plain = plainOf(d);
            bool classic = f.Classic;
            uint mask = 0;
            int start = scratch.Count;
            if (!classic)
            {
                bool isTop = d == element.Index;
                if (!isTop && overrides.Has(d))
                {
                    classic = true;
                }
                else
                {
                    mask = isTop ? f.ParentMask : AffectedMask(plain, f.ParentMask, scratch);
                    if (!TryFast(doc, d, plain, mask, f, scratch, out int standard))
                    {
                        scratch.Truncate(start);
                        classic = true;
                    }
                    else if (mask == 0 && standard == 0)
                    {
                        continue;
                    }
                }
            }

            if (classic)
            {
                EmitDiff(doc, d, plain, classicOf(new Node(doc, d), overrides), scratch);
            }

            int count = scratch.Count - start;
            int first = scratch.FrameCount;
            for (int c = a.First[d]; c >= 0; c = a.Next[c])
            {
                if (a.Kind[c] == (byte)NodeKind.Element)
                {
                    scratch.Push(new StyleScratch.Frame { Index = c, ParentMask = mask, ParentStart = start, ParentCount = count, Classic = classic });
                }
            }

            // Pushed in document order, popped last first: reverse the run so elements come out in document order.
            scratch.Frames.AsSpan(first, scratch.FrameCount - first).Reverse();
        }
    }

    // The typed names of the element, computed under its own style; returns the bit set of names that take the typed path, or 0 for "use the ordinary path".
    private static uint Prepare(Document doc, StyleEngine engine, Func<int, ComputedStyle> plainOf, int element, CustomPropertyOverrides overrides, CustomPropertyOverrides.ElementSlots own, StyleScratch scratch, out bool nothing)
    {
        nothing = false;
        Arena a = doc.Arena;
        PropertyRegistry? registry = engine.Registry;
        var slots = own.Slots;
        if (registry is null || doc.Shadow.HasRoots || slots.Count > 32)
        {
            return 0;
        }

        for (int p = a.Parent[element]; p >= 0 && a.Kind[p] == (byte)NodeKind.Element; p = a.Parent[p])
        {
            if (overrides.Has(p))
            {
                return 0;
            }
        }

        ComputedStyle plain = plainOf(element);
        plain.GetKey(out _, out _, out string[] cNames, out StyleValue[] cVals);
        uint mask = 0;
        int n = 0;
        for (int i = 0; i < slots.Count; i++)
        {
            CustomPropertyOverrides.Slot s = slots[i];
            for (int k = 0; k < i; k++)
            {
                if (string.Equals(slots[k].Name, s.Name, StringComparison.Ordinal))
                {
                    return 0;
                }
            }

            if (!s.IsTyped || !s.Typed.RoundTripsAsText() || !registry.TryGet(s.Name, out RegisteredProperty? rp) || rp!.IsUniversal)
            {
                return 0;
            }

            // The animation origin gives way to an important declaration of any origin (Cascade 5 section 6.4); the transition origin does not.
            if (!s.Transition)
            {
                int at = IndexOfName(cNames, s.Name);
                if (at >= 0 && cVals[at].Declaration is { Important: true })
                {
                    continue;
                }
            }

            LengthContext ctx = s.Typed.Kind == TypedCustomValueKind.Length && !CssUnits.IsAbsoluteLength(s.Typed.Unit) ? LengthOf(engine, plain, scratch) : engine.BaseLength;
            if (!rp.TryComputeTyped(s.Typed, in ctx, out TypedCustomValue computed))
            {
                return 0;
            }

            scratch.Names[n] = s.Name;
            scratch.Registered[n] = rp;
            scratch.Computed[n] = computed;
            mask |= 1u << n;
            n++;
        }

        if (mask == 0)
        {
            nothing = true;
        }

        return mask;
    }

    private static LengthContext LengthOf(StyleEngine engine, ComputedStyle plain, StyleScratch scratch)
    {
        if (scratch.Lengths.TryGetValue(plain, out LengthContext known))
        {
            return known;
        }

        plain.GetKey(out int[] ids, out StyleValue[] vals, out _, out _);
        LengthContext made = engine.CustomLengthContext(plain.Parent, ids, vals) with { DarkScheme = engine.UsedDarkFor(plain.Parent, ids, vals) };
        scratch.Lengths[plain] = made;
        return made;
    }

    private static int IndexOfName(string[] names, string name)
    {
        for (int i = 0; i < names.Length; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    // Which of the parent's overridden names this element takes from the parent: an element that declares the property itself does not, unless it
    // declares inherit (or unset, for an inheriting property).
    private static uint AffectedMask(ComputedStyle plain, uint parentMask, StyleScratch scratch)
    {
        plain.GetKey(out _, out _, out string[] cNames, out StyleValue[] cVals);
        uint mask = 0;
        for (int i = 0; i < 32 && (parentMask >> i) != 0; i++)
        {
            if ((parentMask & (1u << i)) == 0)
            {
                continue;
            }

            bool inherits = scratch.Registered[i]!.Inherits;
            int at = IndexOfName(cNames, scratch.Names[i]);
            bool affected = at < 0
                ? inherits
                : cVals[at].Keyword switch
                {
                    CssWideKeyword.Inherit => true,
                    CssWideKeyword.None or CssWideKeyword.Initial => false,
                    _ => inherits,
                };
            if (affected)
            {
                mask |= 1u << i;
            }
        }

        return mask;
    }

    // The allocation-free computation for one element. False means something here needs the ordinary cascade (the caller discards what was written).
    private static bool TryFast(Document doc, int d, ComputedStyle plain, uint mask, in StyleScratch.Frame frame, StyleScratch scratch, out int standard)
    {
        standard = 0;
        var node = new Node(doc, d);
        plain.GetKey(out int[] ids, out StyleValue[] vals, out string[] cNames, out StyleValue[] cVals);
        if (plain.Parent is { } parentStyle && parentStyle.Mode != plain.Mode)
        {
            return false;
        }

        for (int i = 0; i < 32 && (mask >> i) != 0; i++)
        {
            if ((mask & (1u << i)) != 0)
            {
                scratch.Add(new ResolvedValue(node, scratch.Names[i], true, true, scratch.Computed[i], null), -1);
            }
        }

        // A custom property of this element built from an overridden one changes too, and so does everything built from that.
        if (mask != 0)
        {
            for (int j = 0; j < cVals.Length; j++)
            {
                if (VarShape.Of(cVals[j]) is { UsesVar: true } shape && ReadsAny(shape, mask, scratch))
                {
                    return false;
                }
            }
        }

        for (int j = 0; j < ids.Length && mask != 0; j++)
        {
            StyleValue v = vals[j];
            if (v.Keyword != CssWideKeyword.None || VarShape.Of(v) is not { UsesVar: true } shape || !ReadsAny(shape, mask, scratch))
            {
                continue;
            }

            int slot = ids[j];
            int which = shape.SoleName is null ? -1 : IndexOfName(scratch.Names, shape.SoleName, mask);
            if (which < 0 || v.NeedsAttrs || v.Declaration is not { ShorthandName: null } || PropertyIds.Info[slot].IsShorthand || Array.IndexOf(ContextSlots, slot) >= 0
                || !AlwaysValid(slot, scratch.Computed[which].Kind))
            {
                return false;
            }

            scratch.Add(new ResolvedValue(node, PropertyIds.Info[slot].Name, false, true, scratch.Computed[which], null), slot);
            standard++;
        }

        // What the parent's changed properties pass on: inherited ones unless this element declares its own, and any it takes with inherit.
        for (int e = frame.ParentStart; e < frame.ParentStart + frame.ParentCount; e++)
        {
            int slot = scratch.SlotAt(e);
            if (slot < 0)
            {
                continue;
            }

            int at = Array.IndexOf(ids, slot);
            bool inherited = PropertyIds.Inherited[slot];
            bool take = at < 0
                ? inherited
                : vals[at].Keyword switch
                {
                    CssWideKeyword.Inherit => true,
                    CssWideKeyword.Unset => inherited,
                    _ => false,
                };
            if (take)
            {
                ResolvedValue from = scratch.At(e);
                scratch.Add(new ResolvedValue(node, from.Property, false, from.HasTypedValue, from.Typed, from.Text), slot);
                standard++;
            }
        }

        return true;
    }

    private static int IndexOfName(string[] names, string name, uint mask)
    {
        for (int i = 0; i < 32 && (mask >> i) != 0; i++)
        {
            if ((mask & (1u << i)) != 0 && string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool ReadsAny(VarShape shape, uint mask, StyleScratch scratch)
    {
        for (int i = 0; i < 32 && (mask >> i) != 0; i++)
        {
            if ((mask & (1u << i)) != 0 && shape.Reads(scratch.Names[i]))
            {
                return true;
            }
        }

        return false;
    }

    // Whether the properties's grammar accepts every probe value of the kind; if it accepts only some (a range, integers only) the typed path cannot
    // tell from the kind alone and the element takes the ordinary path.
    private static bool AlwaysValid(int slot, TypedCustomValueKind kind)
    {
        int k = slot * 4 + (int)kind;
        sbyte v = Volatile.Read(ref Verdicts[k]);
        if (v == 0)
        {
            v = Probe(slot, kind) ? (sbyte)1 : (sbyte)2;
            Volatile.Write(ref Verdicts[k], v);
        }

        return v == 1;
    }

    private static readonly string[] Magnitudes = ["-1000000", "-1", "-0.5", "0", "0.5", "1", "2", "100", "1000000"];

    private static readonly string[] Colors = ["rgb(0, 0, 0)", "rgb(255, 255, 255)", "rgba(0, 0, 0, 0)", "rgba(10, 20, 30, 0.5)"];

    private static bool Probe(int slot, TypedCustomValueKind kind)
    {
        string name = PropertyIds.Info[slot].Name;
        if (PropertyIds.Info[slot].IsShorthand)
        {
            return false;
        }

        string[] texts = kind == TypedCustomValueKind.Color ? Colors : Magnitudes;
        string suffix = kind switch { TypedCustomValueKind.Length => "px", TypedCustomValueKind.Percentage => "%", _ => string.Empty };
        foreach (string t in texts)
        {
            ComponentValueList value = CssTree.ParseComponentValueList(t + suffix).Values;
            if (!ParsedDeclaration.IsValidLonghand(name, value))
            {
                return false;
            }
        }

        return true;
    }

    // Everything the overrides changed for an element, found by comparing its style under them with the plain style.
    private static void EmitDiff(Document doc, int d, ComputedStyle plain, ComputedStyle with, StyleScratch scratch)
    {
        if (ReferenceEquals(plain, with))
        {
            return;
        }

        var node = new Node(doc, d);
        if (!ReferenceEquals(plain.Custom.Values, with.Custom.Values))
        {
            foreach (System.Collections.Generic.KeyValuePair<string, string> kv in with.Custom.Values)
            {
                if (!plain.Custom.Values.TryGetValue(kv.Key, out string? before) || !string.Equals(before, kv.Value, StringComparison.Ordinal))
                {
                    scratch.Add(new ResolvedValue(node, kv.Key, true, false, default, kv.Value), -1);
                }
            }

            foreach (System.Collections.Generic.KeyValuePair<string, string> kv in plain.Custom.Values)
            {
                if (!with.Custom.Values.ContainsKey(kv.Key))
                {
                    scratch.Add(new ResolvedValue(node, kv.Key, true, false, default, null), -1);
                }
            }
        }

        for (int slot = 0; slot < PropertyIds.Count; slot++)
        {
            PropertyInfo info = PropertyIds.Info[slot];
            if (info.IsShorthand || info.LegacyAliasOf is not null || LogicalMap.IsLogical(slot))
            {
                continue;
            }

            StyleValue x = plain.Get(slot);
            StyleValue y = with.Get(slot);
            if (!ReferenceEquals(x, y) && !string.Equals(x.Text, y.Text, StringComparison.Ordinal))
            {
                scratch.Add(new ResolvedValue(node, info.Name, false, false, default, y.Text), slot);
            }
        }
    }

    // A document with shadow roots: the elements below the overridden one are the ones whose flat-tree ancestors include it.
    private static void ScanFlat(Document doc, Func<int, ComputedStyle> plainOf, Func<Node, CustomPropertyOverrides, ComputedStyle> classicOf, int top, CustomPropertyOverrides overrides, StyleScratch scratch)
    {
        Arena a = doc.Arena;
        for (int i = 0; i < a.Count; i++)
        {
            if (a.Kind[i] != (byte)NodeKind.Element)
            {
                continue;
            }

            int k = i;
            while (k >= 0 && k != top && a.Kind[k] == (byte)NodeKind.Element)
            {
                k = doc.Shadow.FlatParent(a, k);
            }

            if (k == top)
            {
                EmitDiff(doc, i, plainOf(i), classicOf(new Node(doc, i), overrides), scratch);
            }
        }
    }
}
