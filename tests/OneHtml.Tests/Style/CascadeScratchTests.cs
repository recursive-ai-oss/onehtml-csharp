using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The working storage an element's cascade reuses from the element before it.</summary>
public class CascadeScratchTests
{
    [Fact]
    public void SortedCustomPropertiesMatchAPlainSortWhateverThePreviousElementDeclared()
    {
        var random = new Random(7);
        string[] pool = Enumerable.Range(0, 40).Select(i => "--v" + i).ToArray();
        var s = new CascadeScratch();
        string[] names = [];
        for (int round = 0; round < 3000; round++)
        {
            // Half the elements declare what the one before them did, in the same order: the case that reuses the last answer.
            if (round == 0 || random.Next(2) == 0)
            {
                names = pool.OrderBy(_ => random.Next()).Take(random.Next(1, pool.Length + 1)).ToArray();
            }

            s.ClearCustom();
            var values = new Dictionary<string, StyleValue>(StringComparer.Ordinal);
            foreach (string name in names)
            {
                var value = new StyleValue(0, name, default, CssWideKeyword.None, null, false, string.Empty);
                values[name] = value;
                s.Custom[name] = new Cand { V = value };
            }

            // The buffer is replaced now and then, as it is when an element declares more names than it holds.
            if (s.KeyCNames.Length < names.Length || random.Next(20) == 0)
            {
                s.KeyCNames = new string[Math.Max(8, names.Length * 2)];
            }

            s.SortCustomNames();

            string[] expected = [.. names.Order(StringComparer.Ordinal)];
            Assert.Equal(expected, s.KeyCNames.Take(names.Length));
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.Same(values[expected[i]], s.SortedCustom(i).Value);
            }
        }
    }

    [Fact]
    public void ALargeCustomPropertyTableIsDroppedOnceAnElementBarelyUsesIt()
    {
        var s = new CascadeScratch();
        void Fill(int count)
        {
            s.ClearCustom();
            Assert.Empty(s.Custom);
            for (int i = 0; i < count; i++)
            {
                s.Custom["--v" + i] = default;
            }
        }

        Fill(4000);
        Fill(3);
        Assert.True(s.Custom.EnsureCapacity(0) > CascadeScratch.KeptCustomCapacity);
        Fill(3);
        Assert.True(s.Custom.EnsureCapacity(0) <= CascadeScratch.KeptCustomCapacity);
    }
}
