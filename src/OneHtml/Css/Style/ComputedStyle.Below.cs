using System;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    private static readonly int TextAlignId = PropertyIds.Get("text-align");

    // Whether building this style below another parent would resolve every declaration as before, so that only what it takes from the parent
    // is new. Not where a declaration reads the parent or a custom property while the style is built: var(), inherit, the rollback keywords,
    // match-parent, attributes, and border-spacing, which is composed with the inherited half. Everything else that depends on the parent
    // (em, percentages, currentcolor) is computed when it is read, along the new chain.
    internal bool ResolvesAlikeBelowAnyParent
    {
        get
        {
            for (int i = 0; i < _keyIds.Length; i++)
            {
                StyleValue v = _keyVals[i];
                int id = _keyIds[i];
                if (v.Pending || v.NeedsAttrs || v.Keyword is not (CssWideKeyword.None or CssWideKeyword.Initial or CssWideKeyword.Unset)
                    || id == TextAlignId || id == PropertyIds.BorderHorizontalSpacing || id == PropertyIds.BorderVerticalSpacing)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// This style below another parent and with the custom properties given: what building it from its winning declarations again would
    /// make, without doing that. Only where <see cref="ResolvesAlikeBelowAnyParent"/> holds.
    /// </summary>
    internal ComputedStyle Below(StyleEngine engine, ComputedStyle parent, CustomProps custom)
    {
        // The parent's table, except where the element's own declarations put something else in it. Its table can be the parent's very table
        // although it declares an inherited property, when the two declare the same value, so the declarations say which entries are its own.
        StyleValue?[] now = parent.InheritedByChildren, inherited = now;
        for (int i = 0; i < _keyIds.Length; i++)
        {
            if (PropertyIds.InheritedSlot[_keyIds[i]] is var slot && slot >= 0 && _keyVals[i].Keyword != CssWideKeyword.Unset && !ReferenceEquals(inherited[slot], _inherited[slot]))
            {
                if (ReferenceEquals(inherited, now))
                {
                    inherited = (StyleValue?[])now.Clone();
                }

                inherited[slot] = _inherited[slot];
            }
        }

        var style = new ComputedStyle(engine, parent, _ownIds, _ownValues, inherited, custom, _mode) { _declared = _declared, AnimationScope = AnimationScope };
        style.SetKey(_keyIds, _keyVals, _keyCNames, _keyCVals);
        if (!ReferenceEquals(Volatile.Read(ref _forChildren), _inherited))
        {
            style.HasRelativeLengths();
        }

        return style;
    }
}
