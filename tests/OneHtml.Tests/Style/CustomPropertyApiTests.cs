using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The runtime types behind interface-typed members are part of what callers depend on: <c>CustomProperties</c> is a
/// <see cref="Dictionary{TKey, TValue}"/> and <c>ChangedElements</c> a list, however the library stores them.
/// </summary>
public class CustomPropertyApiTests
{
    private const string Page = "<!doctype html><style>" +
        ":root{--a:1;--b:2;--c:3}.own{--a:own;--new:n}.gone{--b:initial}.p::before{content:'x';--c:pseudo}.x{--a:x}.y{--a:y}" +
        "</style><div id=plain><p id=child></p></div><div id=own class=own></div><div id=gone class=gone></div>" +
        "<div id=p class=p></div><div id=t class=x><i id=i></i></div>";

    private static Dictionary<string, string> Read(ComputedStyle style)
    {
        Dictionary<string, string> read = Assert.IsType<Dictionary<string, string>>(style.CustomProperties);
        Assert.Same(StringComparer.Ordinal, read.Comparer);
        Assert.Same(read, style.CustomProperties);
        return read;
    }

    private static string Text(Dictionary<string, string> set) =>
        string.Join(' ', set.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value));

    [Fact]
    public void Custom_properties_are_an_ordinal_dictionary_with_the_computed_set()
    {
        Document doc = Document.Parse(Page);
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node Id(string id) => doc.GetElementById(id);
        Dictionary<string, string> Of(string id) => Read(styles.GetStyle(Id(id)));

        Assert.Equal("--a=1 --b=2 --c=3", Text(Of("plain")));
        Assert.Same(Of("plain"), Of("child"));
        Assert.Equal("--a=own --b=2 --c=3 --new=n", Text(Of("own")));
        Assert.Equal("--a=1 --c=3", Text(Of("gone")));
        Assert.Equal("--a=1 --b=2 --c=pseudo", Text(Read(styles.GetPseudoStyle(Id("p"), PseudoElementKind.Before)!)));

        var overrides = new CustomPropertyOverrides();
        overrides.Set(Id("plain"), "--a", "over");
        Assert.Equal("--a=over --b=2 --c=3", Text(Read(styles.GetStyle(Id("child"), overrides))));
        Assert.Equal("--a=1 --b=2 --c=3", Text(Of("child")));

        Document bare = Document.Parse("<!doctype html><p id=n></p>");
        Assert.Empty(Read(DocumentStyles.Create(bare).GetStyle(bare.GetElementById("n"))));
    }

    [Fact]
    public void A_restyle_reports_a_change_of_a_custom_property_alone_and_leaves_the_earlier_dictionary()
    {
        Document doc = Document.Parse(Page);
        DocumentStyles before = DocumentStyles.Create(doc);
        Node t = doc.GetElementById("t");
        Dictionary<string, string> kept = Read(before.GetStyle(t));
        _ = before.GetStyle(doc.GetElementById("i"));

        EditResult edit = doc.Apply([Edit.SetAttribute(t, "class", "y")]);
        RestyleResult result = before.Restyle(edit);
        Node after = edit.Document!.GetElementById("t");
        Node inner = edit.Document!.GetElementById("i");

        Assert.False(result.FullRecompute);
        Assert.Contains(after.Index, result.RestyledElements);
        Assert.Contains(inner.Index, result.RestyledElements);
        Assert.Equal("--a=y --b=2 --c=3", Text(Read(result.Styles.GetStyle(after))));
        Assert.Equal("--a=x --b=2 --c=3", Text(kept));
    }

    [Fact]
    public void Changed_elements_stay_a_list_after_views_are_merged()
    {
        Document doc = Document.Parse("<!doctype html><style>.on{color:red}</style><p id=a></p>");
        DocumentStyles view = DocumentStyles.Create(doc);

        // Each restyle of an already restyled view merges their overlays, which stores the changed elements differently.
        for (int round = 0; round < 4; round++)
        {
            Node a = doc.GetElementById("a");
            _ = view.GetStyle(a);
            EditResult edit = doc.Apply([Edit.SetAttribute(a, "class", round % 2 == 0 ? "on" : "off")]);
            doc = edit.Document!;
            view = view.Restyle(edit).Styles;

            List<int> changed = Assert.IsType<List<int>>(view.ChangedElements);
            Assert.Equal([doc.GetElementById("a").Index], changed);

            // Each read is a list of the caller's own.
            changed.Add(-1);
            Assert.Single(view.ChangedElements);
        }
    }
}
