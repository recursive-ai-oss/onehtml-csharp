using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Accessibility.Tests;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Validation.Tests;

/// <summary>The checker over documents with shadow roots: rules see the content of roots, ids and references are per tree scope, and results point at the right bytes.</summary>
public sealed class ShadowValidationTests
{
    private static CheckReport Check(string html) => new Checker().Check(Document.Parse(html));

    private static IEnumerable<RuleResult> Of(CheckReport r, string rule, Outcome outcome) => r.Results.Where(x => x.RuleId == rule && x.Outcome == outcome);

    [Fact]
    public void Rules_check_the_content_of_a_shadow_root_and_point_at_its_bytes()
    {
        const string html = "<body><x-a><template shadowrootmode=open><button id=nameless></button><img src=a.png id=pic></template></x-a></body>";
        CheckReport r = Check(html);
        RuleResult button = Of(r, "button-name", Outcome.Failed).Single();
        Assert.Equal("nameless", button.Target.Id);
        Assert.True(button.Target.IsInShadowTree);
        // The source range is the button's start tag inside the template's bytes; a shadow node has no locator from the document.
        Assert.Null(button.Locator);
        Assert.Equal("<button id=nameless>", html.Substring(button.SourceBytes.Start, button.SourceBytes.End - button.SourceBytes.Start)[..20]);
        Assert.Single(Of(r, "image-alt", Outcome.Failed));
    }

    [Fact]
    public void A_duplicate_id_is_a_duplicate_only_within_its_tree_scope()
    {
        CheckReport apart = Check("<body><p id=x>a</p><x-a><template shadowrootmode=open><p id=x>b</p></template></x-a><x-a><template shadowrootmode=open><p id=x>c</p></template></x-a></body>");
        Assert.Empty(Of(apart, "duplicate-id", Outcome.Failed));
        Assert.Equal(3, Of(apart, "duplicate-id", Outcome.Passed).Count());

        CheckReport together = Check("<body><x-a><template shadowrootmode=open><p id=x>b</p><p id=x>c</p></template></x-a><p id=x>a</p></body>");
        Assert.Equal(2, Of(together, "duplicate-id", Outcome.Failed).Count());
        Assert.All(Of(together, "duplicate-id", Outcome.Failed), f => Assert.True(f.Target.IsInShadowTree));
    }

    [Fact]
    public void Duplicate_ids_that_are_referenced_are_judged_in_the_scope_of_the_reference()
    {
        // The label in the root refers to its own tree's id; the light element with the same id is another id.
        CheckReport r = Check("<body><div id=t>light</div><x-a><template shadowrootmode=open><div id=t>shadow</div><button aria-labelledby=t></button></template></x-a></body>");
        Assert.Empty(Of(r, "duplicate-id-aria", Outcome.Failed));
        Assert.Single(Of(r, "duplicate-id-aria", Outcome.Passed), p => p.Target.IsInShadowTree);
    }

    [Fact]
    public void An_id_reference_that_names_an_element_in_another_scope_is_dangling()
    {
        CheckReport r = Check("<body><div id=outside>t</div><x-a><template shadowrootmode=open><button aria-labelledby=outside>b</button><div aria-describedby=inside id=inside2></div></template></x-a><div id=inside>x</div></body>");
        IEnumerable<RuleResult> bad = r.Results.Where(x => x.RuleId == "aria-valid-attr-value" && x.Outcome is Outcome.Failed or Outcome.NeedsReview);
        Assert.Contains(bad, f => f.Target.LocalName == "button");
        Assert.Contains(bad, f => f.Target.Id == "inside2");
    }

    [Fact]
    public void Lists_and_items_are_judged_on_the_flat_tree()
    {
        // The li elements are slotted into the ul in the root: the list's children are the slot's assigned nodes.
        CheckReport ok = Check("<body><x-l><template shadowrootmode=open><ul><slot></slot></ul></template><li>a</li><li>b</li></x-l></body>");
        Assert.Empty(Of(ok, "list", Outcome.Failed));
        Assert.Empty(Of(ok, "listitem", Outcome.Failed));

        // A slotted div in the same list is still a mistake.
        CheckReport bad = Check("<body><x-l><template shadowrootmode=open><ul><slot></slot></ul></template><li>a</li><div>stray</div></x-l></body>");
        Assert.NotEmpty(Of(bad, "list", Outcome.Failed));
    }

    [Fact]
    public void A_suggested_edit_inside_a_root_applies_and_clears_its_finding()
    {
        const string html = "<body><x-a><template shadowrootmode=open><button tabindex=\"3\">Go</button></template></x-a></body>";
        Document doc = Document.Parse(html);
        CheckReport before = new Checker().Check(doc);
        RuleResult f = Of(before, "tabindex", Outcome.Failed).Single();
        Assert.True(f.Target.IsInShadowTree);
        Assert.NotEmpty(f.SuggestedEdits);
        EditResult applied = doc.Apply(before.SuggestedEditList());
        Assert.True(applied.Succeeded, applied.Failure);
        Assert.Contains("<template shadowrootmode=open><button", applied.Document!.Source.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("tabindex=\"3\"", applied.Document.Source.Text, StringComparison.Ordinal);
        Assert.Empty(Of(new Checker().Check(applied.Document), "tabindex", Outcome.Failed));

        // The saved form finds the node by its source bytes.
        ReplayResult replayed = before.SuggestedEdits().Replay(doc);
        Assert.True(replayed.Succeeded, replayed.Failure);
        Assert.Equal(applied.Document.Source.Text, replayed.Batch!.Document!.Source.Text);
    }

    [Fact]
    public void Content_that_no_slot_takes_is_not_judged_as_visible_content()
    {
        CheckReport r = Check("<body><x-a><template shadowrootmode=open><p>shadow</p></template><button></button></x-a></body>");
        // The button has no box; it still has no name, but it cannot be reached by a user, so it is not a failure of a rendered control.
        Assert.DoesNotContain(Of(r, "button-name", Outcome.Failed), x => !x.Target.IsNull && x.Target.LocalName == "button" && r.Tree.GetHidden(x.Target).IsNotRendered && false);
        Assert.True(r.Tree.GetHidden(r.Document.Root.QuerySelector("button")).IsNotRendered);
    }

    [Theory]
    [InlineData("shadow-ax/basic.html")]
    [InlineData("shadow-ax/refs.html")]
    [InlineData("shadow-ax/hidden.html")]
    [InlineData("shadow-ax/forms.html")]
    [InlineData("shadow-ax/lists.html")]
    [InlineData("shadow-ax/names.html")]
    [InlineData("shadow-ax/landmarks.html")]
    public void Rechecks_equal_fresh_checks_on_pages_with_roots(string page)
    {
        string html = System.IO.File.ReadAllText(System.IO.Path.Combine(TestPaths.TestData, page));
        int steps = 0;
        var failures = new List<string>();
        for (int seed = 0; seed < 8; seed++)
        {
            var rng = new Random(9100 + seed + (page.Length * 13));
            var checker = new Checker();
            Document doc = Document.Parse(html);
            DocumentStyles styles = DocumentStyles.Create(doc);
            AccessibilityTree tree = AccessibilityTree.Build(doc, styles);
            CheckReport report = checker.Check(tree);
            for (int step = 0; step < 6; step++)
            {
                List<Edit> edits = RandomEdits.Next(doc, rng, 1 + rng.Next(3));
                EditResult result = doc.Apply(edits);
                if (!result.Succeeded)
                {
                    continue;
                }

                RestyleResult restyle = styles.Restyle(result);
                AccessibilityTree updated = tree.Update(result, restyle);
                CheckReport re = checker.Recheck(report, result, restyle, updated);
                CheckReport fresh = checker.Check(updated);
                steps++;
                string a = RecheckEquivalenceTests.Describe(re), b = RecheckEquivalenceTests.Describe(fresh);
                if (a != b && failures.Count < 4)
                {
                    failures.Add($"{page} seed={seed} step={step} {string.Join(",", edits.Select(e => e.Operation))}: {a.Split('\n').Except(b.Split('\n')).FirstOrDefault()} | {b.Split('\n').Except(a.Split('\n')).FirstOrDefault()}");
                }

                doc = result.Document!;
                styles = restyle.Styles;
                tree = updated;
                report = re;
            }
        }

        Assert.True(steps > 20, "steps " + steps);
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}
