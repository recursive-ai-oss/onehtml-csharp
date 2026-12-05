using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RecursiveAI.OneHtml.Accessibility.Tests;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Validation.Tests;

/// <summary>Rules that read a control's checkedness, disabled state or value read the form state of the context, and a re-check after a form-state change equals a fresh check.</summary>
public sealed class FormStateRecheckTests
{
    private static (AccessibilityTree Tree, MutableDocument Doc, WorkingSnapshot Snap) Build(string html)
    {
        MutableDocument d = MutableDocument.Parse(html);
        WorkingSnapshot snap = d.Snapshot();
        var context = new StyleContext { FormState = d.GetFormStateOverrides(snap) };
        return (AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document, context), context), d, snap);
    }

    [Fact] // aria-checked on a native checkbox is compared with the checkedness, not the attribute
    public void Aria_checked_is_compared_with_the_checkedness()
    {
        string html = "<input id=c type=checkbox checked aria-label=Agree aria-checked=true>";
        var checker = new Checker();
        RuleResult Result(AccessibilityTree tree) => checker.Check(tree).Results.First(r => r.RuleId == "aria-conditional-attr");

        var (plain, d, snap) = Build(html);
        Assert.Equal(Outcome.Passed, Result(plain).Outcome);

        d.Root.QuerySelector("#c").Checked = false;
        var context = new StyleContext { FormState = d.GetFormStateOverrides(snap) };
        AccessibilityTree after = AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document, context), context);
        Assert.Equal(Outcome.Failed, Result(after).Outcome);
    }

    private static IEnumerable<(string Name, string Html)> Pages()
    {
        foreach ((string name, string html) in RandomFormState.Pages)
        {
            yield return (name, html);
        }

        string golden = Path.Combine(TestPaths.TestData, "..", "tests", "OneHtml.Accessibility.Validation.Tests", "Golden");
        foreach (string f in Directory.EnumerateFiles(golden, "*.html").Order(StringComparer.Ordinal))
        {
            string html = File.ReadAllText(f);
            if (html.Contains("<input", StringComparison.OrdinalIgnoreCase) || html.Contains("<select", StringComparison.OrdinalIgnoreCase))
            {
                yield return (Path.GetFileName(f), html);
            }
        }

        foreach ((string name, string html) in RealisticPages.All)
        {
            if (html.Contains("<input", StringComparison.OrdinalIgnoreCase) || html.Contains("<select", StringComparison.OrdinalIgnoreCase))
            {
                yield return ("realistic:" + name, html);
            }
        }
    }

    [Fact]
    public void Rechecks_after_form_state_changes_equal_fresh_checks()
    {
        int seeds = int.TryParse(Environment.GetEnvironmentVariable("ONEHTML_FORMSTATE_SEEDS"), out int sd) ? sd : 3;
        var checker = new Checker();
        var failures = new List<string>();
        int total = 0, incremental = 0, carried = 0, partly = 0;
        foreach ((string name, string html) in Pages())
        {
            for (int seed = 1; seed <= seeds; seed++)
            {
                var rng = new Random(seed * 7727 + name.Length);
                Document doc = Document.Parse(html);
                AccessibilityTree tree = AccessibilityTree.Build(doc, DocumentStyles.Create(doc));
                CheckReport report = checker.Check(tree);
                FormStateOverrides form = FormStateOverrides.Empty;
                for (int step = 0; step < 10; step++)
                {
                    form = rng.Next(7) == 0 ? FormStateOverrides.Empty : RandomFormState.Next(doc, form, rng);
                    AccessibilityTree updated = tree.WithFormState(form);
                    CheckReport re = checker.Recheck(report, updated);
                    var context = new StyleContext { FormState = form };
                    CheckReport fresh = checker.Check(AccessibilityTree.Build(doc, DocumentStyles.Create(doc, context), context));
                    total++;
                    if (re.Recheck!.Incremental)
                    {
                        incremental++;
                        carried += re.Recheck.RulesCarried;
                        partly += re.Recheck.RulesRerunPartly;
                    }

                    string a = RecheckEquivalenceTests.Describe(re), b = RecheckEquivalenceTests.Describe(fresh);
                    if (a != b && failures.Count < 6)
                    {
                        string[] x = a.Split('\n'), y = b.Split('\n');
                        int i = 0;
                        while (i < Math.Min(x.Length, y.Length) && x[i] == y[i])
                        {
                            i++;
                        }

                        failures.Add($"{name} seed={seed} step={step} diff=[{string.Join(",", previousDiff(report.Tree.Context.FormState, form))}] info=({re.Recheck.RulesRerunInFull}/{re.Recheck.RulesRerunPartly}/{re.Recheck.RulesCarried})\n  incremental: {(i < x.Length ? x[i] : "<none>")}\n  fresh:       {(i < y.Length ? y[i] : "<none>")}");
                    }

                    tree = updated;
                    report = re;
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
        Assert.True(incremental * 10 >= total * 8, $"only {incremental} of {total} re-checks were incremental");
        Assert.True(carried > 0 && partly > 0, $"carried={carried} partly={partly}");

        static IEnumerable<int> previousDiff(FormStateOverrides before, FormStateOverrides after) => before.GetDifferences(after).Select(n => n.Index);
    }
}
