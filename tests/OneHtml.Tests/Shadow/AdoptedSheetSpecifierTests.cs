using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Tests.Shadow.Wpt;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>
/// The <c>shadowrootadoptedstylesheets</c> attribute of declarative shadow roots: parsing and serialization, resolution through the host's resolver
/// (ready, pending and unresolvable specifiers), stand-in replacement, clone and import, and lossless edits. Together with the script-host run of
/// <c>shadow-dom/declarative/tentative/shadowrootadoptedstylesheets</c> these are the tentative WPT files' semantics.
/// </summary>
public class AdoptedSheetSpecifierTests
{
    private const string Host = "<div id=h><template shadowrootmode=open shadowrootserializable shadowrootclonable shadowrootadoptedstylesheets=\"{0}\"><span id=t>x</span></template></div>";

    private static readonly ConstructedStyleSheet Blue = ConstructedStyleSheet.Create("span { color: blue; }");

    private static MutableDocument Make(string attr, Func<string, AdoptedSheetResolution>? resolver)
        => MutableDocument.Parse("<body>" + HostWith(attr) + "</body>", null,
            new MutableDocumentOptions { AdoptedSheetSpecifierResolver = resolver is null ? null : new MutableDocument.AdoptedSheetResolver(resolver) });

    private static string HostWith(string attr) => Host.Replace("{0}", attr, StringComparison.Ordinal);

    private static MutableNode Root(MutableDocument d) => d.Root.GetElementById("h").ShadowRoot;

    [Fact]
    public void The_raw_value_is_kept_and_absent_is_null()
    {
        Document d = ShadowDomModelTests.Parse("<div id=a><template shadowrootmode=open></template></div><div id=b><template shadowrootmode=open shadowrootadoptedstylesheets></template></div><div id=c><template shadowrootmode=open shadowrootadoptedstylesheets='  foo   bar  '></template></div>");
        Assert.Null(ShadowDomModelTests.ById(d, "a").ShadowRoot.AdoptedStyleSheetSpecifiers);
        Assert.Equal(string.Empty, ShadowDomModelTests.ById(d, "b").ShadowRoot.AdoptedStyleSheetSpecifiers);
        Assert.Equal("  foo   bar  ", ShadowDomModelTests.ById(d, "c").ShadowRoot.AdoptedStyleSheetSpecifiers);
        Assert.Null(ShadowDomModelTests.ById(d, "c").AdoptedStyleSheetSpecifiers);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-serialization.html")]
    public void Serialization_writes_the_authored_value_only_for_serializable_roots_and_the_root_alone_writes_none()
    {
        Document d = ShadowDomModelTests.Parse(HostWith("  foo   bar  "));
        Node h = ShadowDomModelTests.ById(d, "h");
        string html = d.SerializeChildren(h.Parent, new SerializeOptions { SerializableShadowRoots = true });
        Assert.Contains("shadowrootadoptedstylesheets=\"  foo   bar  \"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("shadowrootadoptedstylesheets", d.SerializeChildren(h.Parent), StringComparison.Ordinal);
        Assert.DoesNotContain("shadowrootadoptedstylesheets", d.SerializeChildren(h.ShadowRoot), StringComparison.Ordinal);
        // Present and empty stays present and empty; the output parses back to the same value.
        Document e = ShadowDomModelTests.Parse(HostWith(string.Empty));
        string empty = e.SerializeChildren(ShadowDomModelTests.ById(e, "h").Parent, new SerializeOptions { SerializableShadowRoots = true });
        Assert.Contains("shadowrootadoptedstylesheets=\"\"", empty, StringComparison.Ordinal);
        Document back = ShadowDomModelTests.Parse(empty);
        Assert.Equal(string.Empty, ShadowDomModelTests.ById(back, "h").ShadowRoot.AdoptedStyleSheetSpecifiers);
    }

    [Fact]
    public void Without_a_resolver_nothing_is_adopted_but_the_value_survives_getHtml()
    {
        MutableDocument d = Make("foo", null);
        Assert.Empty(Root(d).AdoptedStyleSheets);
        Assert.Equal("foo", Root(d).AdoptedStyleSheetSpecifiers);
        Assert.Contains("shadowrootadoptedstylesheets=\"foo\"", d.Root.GetElementById("h").GetHtml(serializableShadowRoots: true), StringComparison.Ordinal);
    }

    [Fact]
    public void Tokens_resolve_in_order_unresolvable_ones_are_skipped_and_duplicates_collapse()
    {
        var asked = new List<string>();
        MutableDocument d = Make("bad foo  foo\tbad2 bar", s =>
        {
            asked.Add(s);
            return s == "foo" ? AdoptedSheetResolution.Ready(Blue) : s == "bar" ? AdoptedSheetResolution.Pending("u:bar") : AdoptedSheetResolution.Unresolvable;
        });
        Assert.Equal(["bad", "foo", "bad2", "bar"], asked);
        IReadOnlyList<ConstructedStyleSheet> list = Root(d).AdoptedStyleSheets;
        Assert.Equal(2, list.Count);
        Assert.Same(Blue, list[0]);
        Assert.Equal("u:bar", list[1].PendingKey);
        Assert.Equal(string.Empty, list[1].Text);
        // A bare name and its resolved URL are different tokens, both kept.
        MutableDocument two = Make("m ./a.css", s => AdoptedSheetResolution.Ready(Blue));
        Assert.Equal(2, Root(two).AdoptedStyleSheets.Count);
    }

    [Fact]
    public void A_ready_sheet_is_shared_between_roots_and_the_stand_in_is_not_the_sheet_that_replaces_it()
    {
        MutableDocument d = MutableDocument.Parse("<body>" + HostWith("u") + "</body>", null,
            new MutableDocumentOptions { AdoptedSheetSpecifierResolver = _ => AdoptedSheetResolution.Pending("k") });
        MutableNode a = Root(d);
        MutableNode copy = d.Root.GetElementById("h").CloneNode(true);
        d.Root.GetElementById("h").Parent.AppendChild(copy);
        ConstructedStyleSheet standIn = a.AdoptedStyleSheets[0];
        Assert.Single(copy.ShadowRoot.AdoptedStyleSheets);
        Assert.Equal(2, d.CompleteAdoptedSheet("k", Blue));
        Assert.Same(Blue, a.AdoptedStyleSheets[0]);
        Assert.Same(Blue, copy.ShadowRoot.AdoptedStyleSheets[0]);
        Assert.NotSame(standIn, a.AdoptedStyleSheets[0]);
        Assert.Equal(string.Empty, standIn.Text);
    }

    [Fact]
    public void Completion_follows_stand_ins_through_script_changes_and_never_puts_back_a_removed_one()
    {
        MutableDocument d = Make("r b g", s => AdoptedSheetResolution.Pending("u:" + s));
        MutableNode root = Root(d);
        ConstructedStyleSheet r = root.AdoptedStyleSheets[0], b = root.AdoptedStyleSheets[1], g = root.AdoptedStyleSheets[2];
        // Script inserts a rule into a stand-in: the derived sheet keeps the key and is still replaced.
        ConstructedStyleSheet edited = r.ReplaceSync("span { color: purple; }");
        Assert.Equal("u:r", edited.PendingKey);
        // Remove the middle one and swap the others.
        root.AdoptedStyleSheets = [g, edited];
        ConstructedStyleSheet red = ConstructedStyleSheet.Create("span { color: red; }"), blue = Blue, green = ConstructedStyleSheet.Create("span { color: green; }");
        Assert.Equal(1, d.CompleteAdoptedSheet("u:r", red));
        Assert.Equal(0, d.CompleteAdoptedSheet("u:b", blue));
        Assert.Equal(1, d.CompleteAdoptedSheet("u:g", green));
        Assert.Equal([green, red], root.AdoptedStyleSheets);
        Assert.Same(b, b);
        // Clearing before the fetch ends means nothing comes back.
        MutableDocument c = Make("x", _ => AdoptedSheetResolution.Pending("u:x"));
        Root(c).AdoptedStyleSheets = [];
        Assert.Equal(0, c.CompleteAdoptedSheet("u:x", Blue));
        Assert.Empty(Root(c).AdoptedStyleSheets);
    }

    [Fact]
    public void A_root_whose_host_is_detached_still_gets_the_sheet()
    {
        MutableDocument d = Make("x", _ => AdoptedSheetResolution.Pending("u:x"));
        MutableNode host = d.Root.GetElementById("h");
        MutableNode root = host.ShadowRoot;
        MutableNode body = host.Parent;
        host.Remove();
        Assert.Equal(1, d.CompleteAdoptedSheet("u:x", Blue));
        Assert.Same(Blue, root.AdoptedStyleSheets[0]);
        body.AppendChild(host);
        Assert.Same(Blue, host.ShadowRoot.AdoptedStyleSheets[0]);
    }

    [Fact]
    public void Completion_is_reported_in_the_next_commit_and_changes_the_styles()
    {
        MutableDocument d = Make("x", _ => AdoptedSheetResolution.Pending("u:x"));
        d.Commit();
        d.CompleteAdoptedSheet("u:x", Blue);
        DocumentCommit c = d.Commit();
        Assert.Contains(c.Changes.AdoptedStyleSheetsChanged, n => n.Kind == NodeKind.ShadowRoot);
        DocumentStyles styles = DocumentStyles.Create(c.Snapshot.Document, null, d.CreateStyleSourceOptions(c.Snapshot));
        Node span = ShadowDomModelTests.ById(c.Snapshot.Document, "t");
        Assert.True(styles.GetStyle(span).GetPropertyValue("color") is "blue" or "rgb(0, 0, 255)");
    }

    [Fact]
    public void A_copy_resolves_again_against_the_destination_document()
    {
        MutableDocument source = Make("only-here", s => AdoptedSheetResolution.Ready(Blue));
        var dest = new MutableDocumentOptions { AdoptedSheetSpecifierResolver = _ => AdoptedSheetResolution.Unresolvable };
        MutableDocument other = MutableDocument.Parse("<body></body>", null, dest);
        MutableNode imported = other.ImportNode(source.Root.GetElementById("h"), true);
        Assert.Equal("only-here", imported.ShadowRoot.AdoptedStyleSheetSpecifiers);
        Assert.Empty(imported.ShadowRoot.AdoptedStyleSheets);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-clonenode.html")]
    public void A_clone_in_the_same_document_adopts_the_same_sheets()
    {
        MutableDocument d = Make("foo", s => AdoptedSheetResolution.Ready(Blue));
        MutableNode clone = d.Root.GetElementById("h").CloneNode(true);
        Assert.Same(Blue, clone.ShadowRoot.AdoptedStyleSheets[0]);
        Assert.Equal("foo", clone.ShadowRoot.AdoptedStyleSheetSpecifiers);
    }

    [Fact]
    public void Fragment_parsing_with_declarative_roots_resolves()
    {
        MutableDocument d = MutableDocument.Parse("<body><div id=x></div></body>", null,
            new MutableDocumentOptions { AdoptedSheetSpecifierResolver = s => s == "foo" ? AdoptedSheetResolution.Ready(Blue) : AdoptedSheetResolution.Unresolvable });
        d.Root.GetElementById("x").SetHtmlUnsafe(HostWith("nope foo"));
        Assert.Equal([Blue], d.Root.GetElementById("h").ShadowRoot.AdoptedStyleSheets);
    }

    [Fact]
    public void An_edit_elsewhere_leaves_the_attribute_bytes_alone()
    {
        string html = "<body><div id=h><template shadowrootmode=open shadowrootadoptedstylesheets='  a   b '><p id=a class=c>one</p></template></div></body>";
        Document d = ShadowDomModelTests.Parse(html);
        EditResult r = d.Apply([Edit.SetAttribute(ShadowDomModelTests.ById(d, "a"), "class", "z")]);
        Assert.True(r.Succeeded, r.Failure);
        Assert.Empty(r.Fallbacks);
        Assert.Equal(html.Replace("class=c", "class=z", StringComparison.Ordinal), r.Document!.Source.Text);
        Assert.Equal("  a   b ", ShadowDomModelTests.ById(r.Document, "h").ShadowRoot.AdoptedStyleSheetSpecifiers);
    }

    [Fact]
    public void Inserted_markup_with_the_attribute_keeps_it()
    {
        Document d = ShadowDomModelTests.Parse("<body><div id=h></div></body>");
        EditResult r = d.Apply([Edit.Append(ShadowDomModelTests.ById(d, "h"), "<div id=n><template shadowrootmode=open shadowrootadoptedstylesheets='q r'><i>x</i></template></div>")]);
        Assert.True(r.Succeeded, r.Failure);
        Assert.Equal("q r", ShadowDomModelTests.ById(r.Document!, "n").ShadowRoot.AdoptedStyleSheetSpecifiers);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-clonenode-async-fetch.html")]
    public void A_clone_before_completion_has_its_own_stand_in_and_one_after_shares_the_sheet()
    {
        var module = new Dictionary<string, ConstructedStyleSheet>(StringComparer.Ordinal);
        MutableDocument d = Make("u:c", s => module.TryGetValue(s, out ConstructedStyleSheet? m) ? AdoptedSheetResolution.Ready(m) : AdoptedSheetResolution.Pending(s));
        MutableNode host = d.Root.GetElementById("h");
        MutableNode before = host.CloneNode(true);
        Assert.Single(before.ShadowRoot.AdoptedStyleSheets);
        Assert.Equal("u:c", before.ShadowRoot.AdoptedStyleSheets[0].PendingKey);
        Assert.NotSame(host.ShadowRoot.AdoptedStyleSheets[0], before.ShadowRoot.AdoptedStyleSheets[0]);
        module["u:c"] = Blue;
        d.CompleteAdoptedSheet("u:c", Blue);
        MutableNode after = host.CloneNode(true);
        Assert.Same(Blue, host.ShadowRoot.AdoptedStyleSheets[0]);
        Assert.Same(Blue, after.ShadowRoot.AdoptedStyleSheets[0]);
    }

    [Fact]
    public void A_clone_follows_the_attribute_not_script_changes_and_a_non_clonable_host_gives_no_root()
    {
        MutableDocument d = Make("foo", _ => AdoptedSheetResolution.Ready(Blue));
        MutableNode root = Root(d);
        root.AdoptedStyleSheets = [.. root.AdoptedStyleSheets, ConstructedStyleSheet.Create("i { color: red; }")];
        MutableNode clone = d.Root.GetElementById("h").CloneNode(true);
        Assert.Equal([Blue], clone.ShadowRoot.AdoptedStyleSheets);
        Assert.Contains("shadowrootadoptedstylesheets=\"foo\"", clone.GetHtml(serializableShadowRoots: true), StringComparison.Ordinal);
        MutableDocument plain = MutableDocument.Parse("<body><div id=h><template shadowrootmode=open shadowrootadoptedstylesheets=foo></template></div></body>", null,
            new MutableDocumentOptions { AdoptedSheetSpecifierResolver = _ => AdoptedSheetResolution.Ready(Blue) });
        Assert.True(plain.Root.GetElementById("h").CloneNode(true).ShadowRoot.IsNull);
    }
}
