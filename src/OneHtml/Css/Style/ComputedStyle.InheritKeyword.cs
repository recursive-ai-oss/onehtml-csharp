using System.Text;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // What children inherit by default: the inherited table itself, or, while null, a copy with finished lengths that is still to be made.
    private StyleValue?[]? _forChildren;

    /// <summary>
    /// The inherited values as a child takes them (CSS Cascade 5 section 7.1: the parent's computed value). This style's own table, except where this element
    /// itself put a relative length in it: there a copy, made once and shared by all children, holds the pixels, while this element keeps the written text.
    /// </summary>
    internal StyleValue?[] InheritedByChildren => Volatile.Read(ref _forChildren) ?? FinishLengths();

    /// <summary>Says that this element put a value in the inherited table that reads differently on a child.</summary>
    internal void HasRelativeLengths() => _forChildren = null;

    private StyleValue?[] FinishLengths()
    {
        var table = (StyleValue?[])_inherited.Clone();
        for (int k = 0; k < table.Length; k++)
        {
            if (table[k] is { } value)
            {
                table[k] = Finished(PropertyIds.InheritedIds[k], value);
            }
        }

        return Interlocked.CompareExchange(ref _forChildren, table, null) ?? table;
    }

    /// <summary>
    /// This style's value of a property with the lengths a child must not resolve again written as pixels: <c>em</c>, <c>rem</c>, <c>lh</c>, <c>rlh</c>,
    /// viewport and container units, and the percentages of <c>font-size</c> and <c>line-height</c>. <c>ex</c>, <c>ch</c>, <c>cap</c> and <c>ic</c> need
    /// the metrics of a real font and stay as written. Returns <paramref name="value"/> itself when there is nothing to write.
    /// </summary>
    internal StyleValue Finished(int slot, StyleValue value)
    {
        if (!value.ReadsDifferentlyOnAChild(slot))
        {
            return value;
        }

        string? text = slot == PropertyIds.FontSize ? CssUnits.FormatNumber(FontSizePx) + "px" : LineHeightLength(slot, value) ?? InPixels(slot, value, fontMetrics: false);
        return text is null
            ? value
            : new StyleValue(slot, null, CssTree.ParseComponentValueList(text).Values, CssWideKeyword.None, value.Declaration, false, text)
            {
                IsInherited = value.IsInherited,
                RolledBackFrom = value.RolledBackFrom,
            };
    }

    /// <summary>
    /// The value a child gets from an explicit <c>inherit</c> (CSS Cascade 4 section 7.2): this style's computed value, not its specified tokens read again
    /// in the child's context. A length in a font-relative unit (<c>em</c>, <c>ex</c>, <c>ch</c>, <c>lh</c>, ...), a viewport or a container unit, alone or
    /// inside <c>calc()</c>, <c>min()</c> and the like, and a percentage of <c>line-height</c>, is written as the pixels it computes to here, so the child's
    /// font size and container do not change it. Other percentages, colours (including <c>currentcolor</c>, which computes to itself) and keywords stay as
    /// they are.
    /// </summary>
    /// <param name="slot">The property id.</param>
    /// <param name="value">This style's value of the property.</param>
    internal StyleValue ForInheritKeyword(int slot, StyleValue value)
    {
        if (value.IsInitial)
        {
            return value;
        }

        if (slot == PropertyIds.FontSize)
        {
            // The font size's own em, percentages and keywords resolve against the parent's size (CSS Fonts 4 section 2.5), so reading the specified tokens
            // against this style's size again would scale them twice. The computed size is the pixels already worked out along the chain.
            string px = CssUnits.FormatNumber(FontSizePx) + "px";
            return Flag(slot, value, CssTree.ParseComponentValueList(px).Values, px);
        }

        string? text = LineHeightLength(slot, value) ?? InPixels(slot, value, fontMetrics: true);
        return text is null ? Flag(slot, value, value.Tokens, null) : Flag(slot, value, CssTree.ParseComponentValueList(text).Values, text);
    }

    // A line height given as a length or percentage computes to one length, whatever it is written in: lh there is not this element's own.
    private string? LineHeightLength(int slot, StyleValue value) =>
        slot == PropertyIds.LineHeight && LineHeightPx is var px && px >= 0
            && CssQuantity.TryParse(value.Tokens, QuantityKinds.Number | QuantityKinds.Percentage | QuantityKinds.Length, out CssQuantity q) && q.Dimension != CssDimension.Number
            && value.ReadsDifferentlyOnAChild(slot)
            ? CssUnits.FormatNumber(px) + "px"
            : null;

    // The value's text with its relative lengths written as this element's pixels, or null when it has none. With fontMetrics the units that come from the
    // font's own metrics are written too, from the fallback ratios.
    private string? InPixels(int slot, StyleValue value, bool fontMetrics)
    {
        TokenRange r = TokenRange.Of(value.Tokens);
        if (r.IsEmpty)
        {
            return null;
        }

        StringBuilder? sb = null;
        LengthContext? ctx = null;
        int cursor = r.Tree.Tokens[r.From].Start;
        for (int i = r.From; i < r.To; i++)
        {
            double px;
            if (r.Kind(i) == CssTokenKind.Dimension && r.TryUnit(i, out CssUnit unit) && IsRelativeLength(unit, fontMetrics)
                && CssQuantity.TryParse(r, i, QuantityKinds.Length, null, out CssQuantity q, out _))
            {
                px = q.Resolve(ctx ??= LengthContextFor(FontSizePx));
            }
            else
            {
                continue;
            }

            // A size out of the range of numbers cannot be written; the text stays.
            if (!double.IsFinite(px))
            {
                continue;
            }

            sb ??= new StringBuilder();
            sb.Append(r.Tree.Text, cursor, r.Tree.Tokens[i].Start - cursor);
            sb.Append(CssUnits.FormatNumber(px)).Append("px");
            cursor = r.Tree.Tokens[i].End;
        }

        return sb?.Append(r.Tree.Text, cursor, r.Tree.Tokens[r.To - 1].End - cursor).ToString();
    }

    /// <summary>Whether a length in the unit depends on where it is read: <paramref name="fontMetrics"/> adds the units that need a font's metrics.</summary>
    internal static bool IsRelativeLength(CssUnit unit, bool fontMetrics) =>
        unit is CssUnit.Em or CssUnit.Rem or CssUnit.Lh or CssUnit.Rlh
        || CssUnits.IsViewportRelative(unit) || CssUnits.IsContainerRelative(unit)
        || (fontMetrics && CssUnits.IsFontRelative(unit));

    private static StyleValue Flag(int slot, StyleValue value, ComponentValueList tokens, string? text) =>
        value.IsInherited && text is null ? value : new StyleValue(slot, null, tokens, CssWideKeyword.None, value.Declaration, false, text) { IsInherited = true };
}
