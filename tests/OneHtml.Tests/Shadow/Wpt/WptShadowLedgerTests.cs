using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RecursiveAI.OneHtml.Tests.Wpt;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>Every page of the translated areas is either the subject of a <see cref="WptShadowAttribute"/> test or listed with a reason in <see cref="WptShadowExclusions"/>.</summary>
public class WptShadowLedgerTests
{
    private static readonly string[] Areas = ["dom-model", "declarative", "serialization", "mutation"];

    private static HashSet<string> Translated() =>
        typeof(WptShadowLedgerTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .SelectMany(m => m.GetCustomAttributes<WptShadowAttribute>())
            .Select(a => a.Path)
            .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Every_translate_page_of_the_four_areas_is_translated_or_excluded_with_a_reason()
    {
        HashSet<string> translated = Translated();
        List<string> missing = [];
        foreach (ShadowTestEntry e in WptShadowSuiteTests.Inventory.Where(e => e.Class == "translate" && Areas.Contains(e.Area)))
        {
            bool t = translated.Contains(e.Path);
            bool x = WptShadowExclusions.Reasons.ContainsKey(e.Path);
            if (!t && !x)
            {
                missing.Add(e.Path);
            }

            Assert.False(t && x, $"{e.Path} is both translated and excluded");
        }

        Assert.True(missing.Count == 0, "not translated and not excluded:\n" + string.Join('\n', missing));
    }

    [Fact]
    public void Translated_and_excluded_paths_exist_in_the_inventory_and_exclusions_have_reasons()
    {
        var known = WptShadowSuiteTests.Inventory.Select(e => e.Path).ToHashSet(StringComparer.Ordinal);
        foreach (string p in Translated())
        {
            Assert.True(known.Contains(p), $"unknown page {p}");
        }

        foreach ((string p, string reason) in WptShadowExclusions.Reasons)
        {
            Assert.True(known.Contains(p), $"unknown excluded page {p}");
            Assert.True(reason.Length > 20, p);
        }
    }
}
