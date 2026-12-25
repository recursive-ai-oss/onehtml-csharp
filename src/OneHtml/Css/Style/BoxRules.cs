using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

internal sealed partial class RuleIndex
{
    /// <summary>A new index of the selectors of this one, and of the shared one it builds on, whose rules pass <paramref name="keep"/>, filed as they are here.</summary>
    public RuleIndex Where(Func<StyleRule, bool> keep)
    {
        var made = new RuleIndex(_quirks, _base?.Where(keep));
        CopyAll(_byId, made._byId);
        CopyAll(_byClass, made._byClass);
        CopyAll(_byTag, made._byTag);
        CopyAll(_byAttribute, made._byAttribute);
        Copy(_generic, made._generic);
        Copy(_documentElement, made._documentElement);
        return made;

        void Copy(List<RuleSel> from, List<RuleSel> to)
        {
            foreach (RuleSel rs in from)
            {
                if (keep(rs.Rule))
                {
                    to.Add(rs);
                }
            }
        }

        void CopyAll(Dictionary<string, List<RuleSel>> from, Dictionary<string, List<RuleSel>> to)
        {
            var kept = new List<RuleSel>();
            foreach ((string name, List<RuleSel> bucket) in from)
            {
                Copy(bucket, kept);
                if (kept.Count > 0)
                {
                    to.Add(name, kept);
                    kept = [];
                }
            }
        }
    }
}

internal sealed partial class StyleEngine
{
    // For ::before and ::after, the rules that declare content: the only ones that can give an element a box.
    private readonly RuleIndex?[] _boxRules = new RuleIndex?[2];

    /// <summary>
    /// False when the element cannot have the <c>::before</c> or <c>::after</c> box: no rule that declares <c>content</c>, itself or through
    /// <c>all</c>, is among its candidates. Pages give nearly every element rules such as <c>*, ::before { box-sizing: border-box }</c> and few of
    /// them a box, so this looks at the other rules alone, matches no selector and keeps nothing. True means that the rules have to be matched.
    /// </summary>
    public bool MayHaveBox(Node el, PseudoElementKind kind, SelectorMatchOptions? options)
    {
        // A match limit counts the work of the rules that are matched, and a shadow tree's rules are filed elsewhere.
        if (options?.Budget is not null || (Db.HasScopedRules && el.Document!.Shadow.HasRoots))
        {
            return true;
        }

        int which = kind == PseudoElementKind.Before ? 0 : 1;
        RuleIndex? index = Volatile.Read(ref _boxRules[which]);
        if (index is null)
        {
            index = PseudoRulesOf(kind)!.Where(DeclaresContent);
            Volatile.Write(ref _boxRules[which], index);
        }

        CascadeScratch s = GetScratch();
        s.Buckets.Clear();
        index.Collect(el, s.Buckets);
        return s.Buckets.Count > 0;
    }

    // By name alone, so that no declaration is parsed for a rule no element asks about.
    private static bool DeclaresContent(StyleRule rule)
    {
        foreach (CssNode declaration in rule.DeclNodes)
        {
            string name = declaration.Name;
            if (name.Equals("content", StringComparison.OrdinalIgnoreCase) || name.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
