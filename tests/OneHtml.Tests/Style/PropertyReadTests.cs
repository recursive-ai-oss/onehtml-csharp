using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

// Reading a property by name and by id is one read: every name, in any case, and the ids the library keeps for itself.
public class PropertyReadTests
{
    private const string Page = """
        <!DOCTYPE html>
        <style>
          p { color: red; margin: 1px 2px; border: 2px solid blue; position: absolute; top: 2em; overflow: hidden; --x: 1;
              break-after: page; white-space: pre-wrap; place-content: center; font: bold 12px/2 serif; border-radius: 3px;
              background: url(a.png) red; grid-area: 1 / 2; transition: color 1s; text-decoration: underline; border-spacing: 3px;
              inset-inline-start: 4px; z-index: inherit; direction: rtl }
        </style>
        <p id="p" style="opacity: .5"><span>x</span></p>
        """;

    private static readonly string[] Unknown = ["", "xx", "colour", "colo", "color ", "-webkit-nothing", "border-top-widt", new string('a', 300)];

    public static IEnumerable<string> Names => PropertyTable.All.Select(p => p.Name);

    private static int Expected(string name)
    {
        RecursiveAI.OneHtml.Css.PropertyInfo target = PropertyTable.ResolveAlias(PropertyTable.All.Single(p => p.Name == name));
        return PropertyTable.All.Select((p, i) => (p, i)).Single(x => ReferenceEquals(x.p, target)).i;
    }

    [Fact]
    public void EveryNameHasItsIdInAnyCase()
    {
        foreach (string name in Names)
        {
            int id = Expected(name);
            Assert.Equal(id, PropertyTable.IdOf(name));
            Assert.Equal(id, PropertyTable.IdOf(new string(name.ToCharArray())));
            Assert.Equal(id, PropertyTable.IdOf(name.ToUpperInvariant()));
        }

        foreach (string name in Unknown)
        {
            Assert.Equal(-1, PropertyTable.IdOf(name));
        }
    }

    [Fact]
    public void ReadsByIdEqualReadsByName()
    {
        Document doc = Document.Parse(Page);
        DocumentStyles styles = DocumentStyles.Create(doc);
        var differing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string selector in new[] { "html", "p", "span" })
        {
            ComputedStyle style = styles.GetStyle(doc.Root.QuerySelector(selector));
            foreach (string name in Names)
            {
                int id = PropertyTable.IdOf(name);
                string upper = name.ToUpperInvariant();
                Assert.Same(style.GetValue(name), style.GetValue(id));
                Assert.Equal(style.IsDeclared(name), style.IsDeclared(id));
                Assert.Equal(style.IsExplicitInherit(name), style.IsExplicitInherit(id));
                Assert.Equal(style.GetSpecified(name), style.GetSpecified(id));
                Assert.Same(style.GetSource(name), style.GetSource(id));
                Assert.Equal(style.GetComputedValue(name), style.GetComputedValue(id));
                Assert.Equal(style.GetComputedValue(name), style.GetComputedValue(upper));
                Assert.Equal(style.GetPropertyValue(name), style.GetPropertyValue(upper));
                // By id is by the standard property's name; only an alias that is written another way than its property can differ by name.
                Assert.Equal(style.GetPropertyValue(PropertyTable.All[id].Name), style.GetPropertyValue(id));
                if (style.GetPropertyValue(name) != style.GetPropertyValue(id))
                {
                    Assert.NotNull(PropertyTable.All.Single(x => x.Name == name).LegacyAliasOf);
                    differing.Add(name);
                }
            }

            foreach (string name in Unknown)
            {
                Assert.Null(style.GetValue(name));
                Assert.Equal(string.Empty, style.GetPropertyValue(name));
                Assert.Equal(string.Empty, style.GetComputedValue(name));
                Assert.False(style.IsDeclared(name));
            }

            foreach (int id in new[] { -1, PropertyTable.Count, int.MaxValue, int.MinValue })
            {
                Assert.Null(style.GetValue(id));
                Assert.Equal(string.Empty, style.GetPropertyValue(id));
                Assert.Equal(string.Empty, style.GetComputedValue(id));
                Assert.False(style.IsDeclared(id));
                Assert.False(style.IsExplicitInherit(id));
                Assert.Null(style.GetSource(id));
            }
        }

        // These aliases of shorthands are not written back from longhands by name; by id they read as their standard properties do.
        Assert.Equal(["-webkit-border-radius", "-webkit-columns", "-webkit-mask"], differing);
        ComputedStyle p = styles.GetStyle(doc.Root.QuerySelector("p"));
        Assert.Equal("1", p.GetPropertyValue("--x"));
        Assert.Equal("1", p.GetComputedValue("--x"));
        Assert.Equal("always", p.GetPropertyValue("page-break-after"));
        Assert.Equal("always", p.GetPropertyValue(PropertyTable.IdOf("page-break-after")));
        Assert.Equal("pre-wrap", p.GetPropertyValue(PropertyTable.IdOf("white-space")));
    }

    [Fact]
    public void TheLibraryKeepsNoIdOfAnUnknownName()
    {
        Type ids = typeof(ComputedStyle).Assembly.GetType("RecursiveAI.OneHtml.Css.PropertyIds", throwOnError: true)!;
        foreach (FieldInfo field in ids.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(int)))
        {
            Assert.True((int)field.GetValue(null)! >= 0, field.Name);
        }
    }
}
