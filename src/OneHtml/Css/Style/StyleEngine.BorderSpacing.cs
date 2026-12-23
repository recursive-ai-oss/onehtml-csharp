using System;

namespace RecursiveAI.OneHtml.Css;

internal sealed partial class StyleEngine
{
    private readonly BoundedCache<(StyleValue Horizontal, StyleValue Vertical), StyleValue> _borderSpacings = new(1024);

    // border-spacing is the shorthand of -webkit-border-horizontal-spacing and -webkit-border-vertical-spacing, which is what cascades, as in
    // Chrome 156. The style also holds what the two form under the shorthand's own name, so that GetValue("border-spacing") reads it: one
    // length when both are written alike, else two. It is called for an element that declares either half; any other inherits the parent's.
    private void ComposeBorderSpacing(ref StyleValue?[]? inherited, StyleValue?[] parentTable)
    {
        StyleValue?[] own = inherited ?? parentTable;
        StyleValue? h = own[PropertyIds.InheritedSlot[PropertyIds.BorderHorizontalSpacing]];
        StyleValue? v = own[PropertyIds.InheritedSlot[PropertyIds.BorderVerticalSpacing]];
        StyleValue? whole;
        if (ReferenceEquals(h, parentTable[PropertyIds.InheritedSlot[PropertyIds.BorderHorizontalSpacing]])
            && ReferenceEquals(v, parentTable[PropertyIds.InheritedSlot[PropertyIds.BorderVerticalSpacing]]))
        {
            whole = parentTable[PropertyIds.InheritedSlot[PropertyIds.BorderSpacing]];
        }
        else if (h is not { IsInitial: false } && v is not { IsInitial: false })
        {
            whole = null;
        }
        else
        {
            (StyleValue, StyleValue) key = (h ?? ComputedStyle.InitialOf(PropertyIds.BorderHorizontalSpacing), v ?? ComputedStyle.InitialOf(PropertyIds.BorderVerticalSpacing));
            if (!_borderSpacings.TryGet(key, out whole))
            {
                _borderSpacings.Add(key, whole = Join(key.Item1, key.Item2));
            }
        }

        SetInherited(ref inherited, parentTable, PropertyIds.BorderSpacing, whole);
    }

    private static StyleValue Join(StyleValue h, StyleValue v)
    {
        string first = h.Text.Trim();
        string second = v.Text.Trim();
        string text = string.Equals(first, second, StringComparison.Ordinal) ? first : first + " " + second;
        return new StyleValue(PropertyIds.BorderSpacing, null, CssTree.ParseComponentValueList(text).Values, CssWideKeyword.None, h.Declaration ?? v.Declaration, false, text)
        {
            IsInherited = h.IsInherited && v.IsInherited,
        };
    }
}
