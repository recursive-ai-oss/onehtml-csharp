using System.Text;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    /// <summary>
    /// The value a child gets from an explicit <c>inherit</c> (CSS Cascade 4 section 7.2): this style's computed value, not its specified tokens read again
    /// in the child's context. A length in a font-relative unit (<c>em</c>, <c>ex</c>, <c>ch</c>, <c>lh</c>, ...) or a container unit, alone or inside
    /// <c>calc()</c>, <c>min()</c> and the like, is written as the pixels it computes to here, so the child's font size and container do not change it.
    /// Percentages, colours (including <c>currentcolor</c>, which computes to itself) and keywords stay as they are.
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

        TokenRange r = TokenRange.Of(value.Tokens);
        if (r.IsEmpty)
        {
            return Flag(slot, value, value.Tokens, null);
        }

        StringBuilder? sb = null;
        LengthContext? ctx = null;
        int cursor = r.Tree.Tokens[r.From].Start;
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) != CssTokenKind.Dimension || !r.TryUnit(i, out CssUnit unit) || !(CssUnits.IsFontRelative(unit) || CssUnits.IsContainerRelative(unit))
                || !CssQuantity.TryParse(r, i, QuantityKinds.Length, null, out CssQuantity q, out _))
            {
                continue;
            }

            LengthContext lc = ctx ??= LengthContextFor(FontSizePx);
            sb ??= new StringBuilder();
            int start = r.Tree.Tokens[i].Start;
            sb.Append(r.Tree.Text, cursor, start - cursor);
            sb.Append(CssUnits.FormatNumber(q.Resolve(lc))).Append("px");
            cursor = r.Tree.Tokens[i].End;
        }

        if (sb is null)
        {
            return Flag(slot, value, value.Tokens, null);
        }

        sb.Append(r.Tree.Text, cursor, r.Tree.Tokens[r.To - 1].End - cursor);
        string text = sb.ToString();
        return Flag(slot, value, CssTree.ParseComponentValueList(text).Values, text);
    }

    private static StyleValue Flag(int slot, StyleValue value, ComponentValueList tokens, string? text) =>
        value.IsInherited && text is null ? value : new StyleValue(slot, null, tokens, CssWideKeyword.None, value.Declaration, false, text) { IsInherited = true };
}
