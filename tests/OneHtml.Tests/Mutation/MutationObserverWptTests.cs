using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// The WPT <c>dom/nodes/MutationObserver-*</c> pages (vendored in <c>testdata/wpt/mutation-observer</c>), translated by file. A page's
/// microtask is the host's call to <see cref="MutableDocument.NotifyMutationObservers"/>. What is not translated, and why, is listed in
/// <c>docs/mutation-observer.md</c>.
/// </summary>
public class MutationObserverWptTests
{
    // ---- the page helper (mutationobservers.js): a record the test expects ----

    internal sealed record Exp(
        string Type,
        MutableNode? Target = null,
        MutableNode[]? Added = null,
        MutableNode[]? Removed = null,
        MutableNode? Prev = null,
        MutableNode? Next = null,
        string? Name = null,
        string? Ns = null,
        string? Old = null);

    private const string Xml = "http://www.w3.org/XML/1998/namespace";

    internal static void Check(MutableNode defaultTarget, IReadOnlyList<MutationRecord> actual, params Exp[] expected)
    {
        Assert.Equal(expected.Length, actual.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            MutationRecord r = actual[i];
            Exp e = expected[i];
            Assert.Equal(e.Type, r.TypeName);
            Assert.Equal(e.Target ?? defaultTarget, r.Target);
            Assert.Equal((e.Added ?? []).AsEnumerable(), r.AddedNodes.AsEnumerable());
            Assert.Equal((e.Removed ?? []).AsEnumerable(), r.RemovedNodes.AsEnumerable());
            Assert.Equal(e.Prev ?? default, r.PreviousSibling);
            Assert.Equal(e.Next ?? default, r.NextSibling);
            Assert.Equal(e.Name, r.AttributeName);
            Assert.Equal(e.Ns, r.AttributeNamespace);
            Assert.Equal(e.Old, r.OldValue);
        }
    }

    // runMutationTest: observe, mutate, then the microtask; the callback runs once with the expected records.
    private static void Mut(MutableDocument d, MutableNode node, MutationObserverInit init, Action mutate, Func<Exp[]> expected, MutableNode? target = null)
    {
        int calls = 0;
        IReadOnlyList<MutationRecord>? got = null;
        MutationObserver? mo = null;
        mo = new MutationObserver((records, observer) =>
        {
            calls++;
            got = records;
            Assert.Same(mo, observer);
        });
        mo.Observe(node, init);
        mutate();
        d.NotifyMutationObservers();
        Assert.Equal(1, calls);
        Check(target ?? node, got!, expected());
        Assert.False(d.HasPendingMutationObservers);
    }

    private static readonly MutationObserverInit AttrOld = new() { Attributes = true, AttributeOldValue = true };

    private static MutableDocument Doc(string body) => MutableDocumentTests.Doc(body);

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static MutableNode El(MutableDocument d, string name = "div", string? id = null)
    {
        MutableNode e = d.CreateElement(name);
        if (id is not null)
        {
            e.SetAttribute("id", id);
        }

        return e;
    }

    // ================= MutationObserver-attributes.html =================

    [Fact]
    public void Attributes_id_update_without_old_value()
    {
        MutableDocument d = Doc("<p id=n></p>");
        MutableNode n = Find(d, "n");
        Mut(d, n, new() { Attributes = true }, () => n.SetAttribute("id", "n000"), () => [new("attributes", Name: "id")]);
    }

    [Fact]
    public void Attributes_id_update_with_old_value() => One("<p id=n00></p>", "n00", "id", "n000", old: "n00");

    [Fact]
    public void Attributes_id_set_to_empty_string() => One("<p id=n01></p>", "n01", "id", "", old: "n01");

    [Fact]
    public void Attributes_id_same_value_still_records()
    {
        MutableDocument d = Doc("<p id=n02></p>");
        MutableNode n = Find(d, "n02");
        Mut(d, n, AttrOld, () => { n.SetAttribute("id", "n02"); n.SetAttribute("class", "c01"); }, () => [new("attributes", Name: "id", Old: "n02"), new("attributes", Name: "class")]);
    }

    [Fact]
    public void Attributes_input_type_update()
    {
        MutableDocument d = Doc("<input id=n04 type=text>");
        MutableNode n = Find(d, "n04");
        Mut(d, n, AttrOld, () => { n.SetAttribute("type", "unknown"); n.SetAttribute("id", "n040"); }, () => [new("attributes", Name: "type", Old: "text"), new("attributes", Name: "id", Old: "n04")]);
    }

    [Fact]
    public void Attributes_class_name_new_value() => One("<p id=n10></p>", "n10", "class", "c01", old: null);

    [Fact]
    public void Attributes_class_name_empty_string_on_a_missing_attribute() => One("<p id=n11></p>", "n11", "class", "", old: null);

    [Fact]
    public void Attributes_class_name_same_value() => One("<p id=n12 class=c01></p>", "n12", "class", "c01", old: "c01");

    [Fact]
    public void Attributes_class_name_same_multiple_values() => One("<p id=n13 class='c01 c02'></p>", "n13", "class", "c01 c02", old: "c01 c02");

    private static void One(string html, string id, string attr, string value, string? old)
    {
        MutableDocument d = Doc(html);
        MutableNode n = Find(d, id);
        Mut(d, n, AttrOld, () => n.SetAttribute(attr, value), () => [new("attributes", Name: attr, Old: old)]);
    }

    [Fact]
    public void Attributes_class_list_add_single_token()
    {
        MutableDocument d = Doc("<p id=n20></p>");
        MutableNode n = Find(d, "n20");
        Mut(d, n, AttrOld, () => Assert.True(n.AddClass("c01")), () => [new("attributes", Name: "class")]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("c 02")]
    public void Attributes_class_list_add_with_a_syntax_or_character_error_changes_nothing(string token)
    {
        MutableDocument d = Doc("<p id=n22></p>");
        MutableNode n = Find(d, "n22");
        Mut(d, n, AttrOld, () =>
        {
            Assert.Equal(token.Length == 0 ? DomExceptionKind.SyntaxError : DomExceptionKind.InvalidCharacter, Assert.Throws<DomException>(() => n.AddClass(token)).Kind);
            n.SetAttribute("id", "n220");
        }, () => [new("attributes", Name: "id", Old: "n22")]);
    }

    [Fact]
    public void Attributes_class_list_add_existing_token_still_records()
    {
        MutableDocument d = Doc("<p id=n24 class='c01 c02'></p>");
        MutableNode n = Find(d, "n24");
        Mut(d, n, AttrOld, () => { Assert.False(n.AddClass("c02")); n.SetAttribute("id", "n240"); }, () => [new("attributes", Name: "class", Old: "c01 c02"), new("attributes", Name: "id", Old: "n24")]);
    }

    [Fact]
    public void Attributes_class_list_remove_token()
    {
        MutableDocument d = Doc("<p id=n30 class='c01 c02'></p>");
        MutableNode n = Find(d, "n30");
        Mut(d, n, AttrOld, () => Assert.True(n.RemoveClass("c01")), () => [new("attributes", Name: "class", Old: "c01 c02")]);
    }

    [Fact]
    public void Attributes_class_list_remove_missing_token_still_records()
    {
        MutableDocument d = Doc("<p id=n32 class='c01 c02'></p>");
        MutableNode n = Find(d, "n32");
        Mut(d, n, AttrOld, () => { Assert.False(n.RemoveClass("c03")); n.SetAttribute("id", "n320"); }, () => [new("attributes", Name: "class", Old: "c01 c02"), new("attributes", Name: "id", Old: "n32")]);
    }

    [Theory]
    [InlineData("c01", null, true)]   // n40: removal
    [InlineData("c03", null, true)]   // n41: addition
    [InlineData("c01", false, true)]  // n42: forced removal
    [InlineData("c03", true, true)]   // n45: forced addition
    [InlineData("c03", false, false)] // n43: forced removal of a missing token changes nothing
    [InlineData("c01", true, false)]  // n44: forced addition of an existing token changes nothing
    public void Attributes_class_list_toggle(string token, bool? force, bool records)
    {
        MutableDocument d = Doc("<p id=n40 class='c01 c02'></p>");
        MutableNode n = Find(d, "n40");
        Mut(d, n, AttrOld, () => { n.ToggleClass(token, force); if (!records) { n.SetAttribute("id", "n430"); } }, () => records ? [new("attributes", Name: "class", Old: "c01 c02")] : [new("attributes", Name: "id", Old: "n40")]);
    }

    [Fact]
    public void Attributes_set_attribute_classname_is_a_different_attribute() => One("<p id=n62></p>", "n62", "classname", "c01", old: null);

    [Fact]
    public void Attributes_remove_attribute_records_the_old_value()
    {
        MutableDocument d = Doc("<p id=n70 class=c01></p>");
        MutableNode n = Find(d, "n70");
        Mut(d, n, AttrOld, () => Assert.True(n.RemoveAttribute("class")), () => [new("attributes", Name: "class", Old: "c01")]);
    }

    [Fact]
    public void Attributes_removing_a_missing_attribute_records_nothing()
    {
        MutableDocument d = Doc("<p id=n71></p>");
        MutableNode n = Find(d, "n71");
        Mut(d, n, AttrOld, () => { Assert.False(n.RemoveAttribute("class")); n.SetAttribute("id", "n710"); }, () => [new("attributes", Name: "id", Old: "n71")]);
    }

    [Fact]
    public void Attributes_input_type_removal()
    {
        MutableDocument d = Doc("<input id=n72 type=text>");
        MutableNode n = Find(d, "n72");
        Mut(d, n, AttrOld, () => { n.RemoveAttribute("type"); n.SetAttribute("id", "n720"); }, () => [new("attributes", Name: "type", Old: "text"), new("attributes", Name: "id", Old: "n72")]);
    }

    [Fact]
    public void Attributes_namespaced_attribute_creation_reports_its_namespace()
    {
        MutableDocument d = Doc("<p id=n81></p>");
        MutableNode n = Find(d, "n81");
        Mut(d, n, AttrOld, () => n.SetAttribute(AttributeNamespace.Xml, "lang", "42"), () => [new("attributes", Name: "lang", Ns: Xml)]);
    }

    [Fact]
    public void Attributes_filter_ignores_other_names()
    {
        MutableDocument d = Doc("<p id=n1000></p>");
        MutableNode n = Find(d, "n1000");
        Mut(d, n, new() { Attributes = true, AttributeOldValue = true, AttributeFilter = ["id"] }, () => { n.SetAttribute("id", "abc"); n.SetAttribute("class", "c01"); }, () => [new("attributes", Name: "id", Old: "n1000")]);
    }

    [Fact]
    public void Attributes_filter_with_several_names()
    {
        MutableDocument d = Doc("<p id=n1001 class=c01></p>");
        MutableNode n = Find(d, "n1001");
        Mut(d, n, new() { Attributes = true, AttributeOldValue = true, AttributeFilter = ["id", "class"] }, () => { n.SetAttribute("id", "abc"); n.SetAttribute("class", "c02"); n.SetAttribute("lang", "fr"); },
            () => [new("attributes", Name: "id", Old: "n1001"), new("attributes", Name: "class", Old: "c01")]);
    }

    [Fact]
    public void Attributes_old_value_alone_turns_attributes_on()
    {
        MutableDocument d = Doc("<p id=n2000></p>");
        MutableNode n = Find(d, "n2000");
        Mut(d, n, new() { AttributeOldValue = true }, () => n.SetAttribute("id", "abc"), () => [new("attributes", Name: "id", Old: "n2000")]);
    }

    [Fact]
    public void Attributes_filter_alone_turns_attributes_on()
    {
        MutableDocument d = Doc("<p id=n2001 class=c01></p>");
        MutableNode n = Find(d, "n2001");
        Mut(d, n, new() { AttributeFilter = ["id", "class"] }, () => { n.SetAttribute("id", "abcd"); n.SetAttribute("class", "c02"); n.SetAttribute("lang", "fr"); },
            () => [new("attributes", Name: "id"), new("attributes", Name: "class")]);
    }

    [Fact]
    public void Attributes_child_list_false_gives_no_child_list_record()
    {
        MutableDocument d = Doc("<p id=n3000></p>");
        MutableNode n = Find(d, "n3000");
        Mut(d, n, new() { Subtree = true, ChildList = false, Attributes = true }, () => { n.SetTextContent("CHANGED"); n.SetAttribute("id", "abc"); }, () => [new("attributes", Name: "id")]);
    }

    // ================= MutationObserver-characterData.html =================

    private static void Data(Func<MutableNode, Action> change, string initial, string[] oldValues, bool oldOn = true, string kind = "text")
    {
        MutableDocument d = Doc("<p id=p>" + (kind == "text" ? initial : "<!--" + initial + "-->") + "</p>");
        MutableNode n = Find(d, "p").FirstChild;
        Mut(d, n, new() { CharacterData = true, CharacterDataOldValue = oldOn ? true : null }, change(n), () => oldValues.Select(o => new Exp("characterData", Old: oldOn ? o : null)).ToArray());
    }

    [Fact]
    public void CharacterData_set_data_without_old_value() => Data(n => () => n.SetData("NEW VALUE"), "text content", ["text content"], oldOn: false);

    [Fact]
    public void CharacterData_set_data() => Data(n => () => n.SetData("CHANGED"), "text content", ["text content"]);

    [Fact]
    public void CharacterData_append_data() => Data(n => () => n.AppendData("GED"), "CHAN", ["CHAN"]);

    [Fact]
    public void CharacterData_append_empty_string_still_records() => Data(n => () => n.AppendData(""), "CHANGED", ["CHANGED"]);

    [Fact]
    public void CharacterData_insert_data()
    {
        MutableDocument d = Doc("<p id=p>CHGED</p>");
        MutableNode n = Find(d, "p").FirstChild;
        Mut(d, n, new() { CharacterData = true, CharacterDataOldValue = true }, () => n.InsertData(2, "AN"), () => [new("characterData", Old: "CHGED")]);
        Assert.Equal("CHANGED", n.Data);
    }

    [Fact]
    public void CharacterData_insert_empty_string_still_records() => Data(n => () => n.InsertData(2, ""), "CHANGED", ["CHANGED"]);

    [Fact]
    public void CharacterData_delete_data()
    {
        MutableDocument d = Doc("<p id=p>CCCHANGED</p>");
        MutableNode n = Find(d, "p").FirstChild;
        Mut(d, n, new() { CharacterData = true, CharacterDataOldValue = true }, () => n.DeleteData(0, 2), () => [new("characterData", Old: "CCCHANGED")]);
        Assert.Equal("CHANGED", n.Data);
    }

    [Fact]
    public void CharacterData_delete_nothing_still_records() => Data(n => () => { n.DeleteData(0, 0); n.SetData("n31"); }, "CHANGED", ["CHANGED", "CHANGED"]);

    [Fact]
    public void CharacterData_replace_data()
    {
        MutableDocument d = Doc("<p id=p>CCCHANGED</p>");
        MutableNode n = Find(d, "p").FirstChild;
        Mut(d, n, new() { CharacterData = true, CharacterDataOldValue = true }, () => n.ReplaceData(0, 2, "CH"), () => [new("characterData", Old: "CCCHANGED")]);
        Assert.Equal("CHCHANGED", n.Data);
    }

    [Fact]
    public void CharacterData_replace_with_nothing_still_records() => Data(n => () => n.ReplaceData(0, 0, "CH"), "CHANGED", ["CHANGED"]);

    [Fact]
    public void CharacterData_comment_data_changes() => Data(n => () => { n.SetData("CHANGED"); n.DeleteData(0, 0); n.ReplaceData(0, 2, "CH"); }, " data ", [" data ", "CHANGED", "CHANGED"], kind: "comment");

    [Fact]
    public void CharacterData_old_value_alone_turns_character_data_on() => Data(n => () => n.SetData("CHANGED"), "CHANN", ["CHANN"]);

    [Fact]
    public void CharacterData_an_offset_past_the_end_is_an_index_size_error()
    {
        MutableDocument d = Doc("<p id=p>abc</p>");
        MutableNode n = Find(d, "p").FirstChild;
        Assert.Equal(DomExceptionKind.IndexSizeError, Assert.Throws<DomException>(() => n.InsertData(4, "x")).Kind);
        Assert.Equal(DomExceptionKind.IndexSizeError, Assert.Throws<DomException>(() => n.DeleteData(-1, 1)).Kind);
        n.ReplaceData(1, 100, "Z");
        Assert.Equal("aZ", n.Data);
    }

    // ================= MutationObserver-childList.html =================

    private static Exp[] None => [];

    [Fact]
    public void ChildList_text_content_replaces_content()
    {
        MutableDocument d = Doc("<p id=n10><span>text content</span></p>");
        MutableNode n = Find(d, "n10");
        MutableNode old = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.SetTextContent("new data"), () => [new("childList", Removed: [old], Added: [n.FirstChild])]);
    }

    [Fact]
    public void ChildList_text_content_with_no_previous_content()
    {
        MutableDocument d = Doc("<p id=n11></p>");
        MutableNode n = Find(d, "n11");
        Mut(d, n, new() { ChildList = true }, () => n.SetTextContent("new data"), () => [new("childList", Added: [n.FirstChild])]);
    }

    [Fact]
    public void ChildList_text_content_empty_on_an_empty_element_records_nothing()
    {
        MutableDocument d = Doc("<p id=n12></p>");
        MutableNode n = Find(d, "n12");
        Mut(d, n, new() { ChildList = true, Attributes = true }, () => { n.SetTextContent(""); n.SetAttribute("class", "dummy"); }, () => [new("attributes", Name: "class")]);
    }

    [Fact]
    public void ChildList_text_content_empty_string_removes()
    {
        MutableDocument d = Doc("<p id=n13><span>text content</span></p>");
        MutableNode n = Find(d, "n13");
        MutableNode old = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.SetTextContent(""), () => [new("childList", Removed: [old])]);
    }

    [Fact]
    public void ChildList_normalize_removes_a_text_node()
    {
        MutableDocument d = Doc("<p id=n20>PAS</p>");
        MutableNode n = Find(d, "n20");
        MutableNode s = n.AppendChild(d.CreateTextNode("S"));
        MutableNode pas = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.Normalize(), () => [new("childList", Removed: [s], Prev: pas)]);
        Assert.Equal("PASS", pas.Data);
    }

    [Fact]
    public void ChildList_normalize_removes_each_merged_text_node_in_turn()
    {
        MutableDocument d = Doc("<p id=n21>CH</p>");
        MutableNode n = Find(d, "n21");
        MutableNode an = n.AppendChild(d.CreateTextNode("AN"));
        MutableNode ged = n.AppendChild(d.CreateTextNode("GED"));
        MutableNode ch = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.Normalize(), () => [new("childList", Removed: [an], Prev: ch, Next: ged), new("childList", Removed: [ged], Prev: ch)]);
        Assert.Equal("CHANGED", ch.Data);
    }

    [Fact]
    public void ChildList_insert_before_addition()
    {
        MutableDocument d = Doc("<p id=dummies><span id=d30>x</span></p><p id=n30><span>text content</span></p>");
        MutableNode n = Find(d, "n30");
        MutableNode d30 = Find(d, "d30");
        MutableNode first = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.InsertBefore(d30, n.FirstChild), () => [new("childList", Added: [d30], Next: first)]);
    }

    [Fact]
    public void ChildList_insert_before_removal_from_this_parent()
    {
        MutableDocument d = Doc("<p id=dummies><span>x</span></p><p id=n31><span>text content</span></p>");
        MutableNode n = Find(d, "n31");
        MutableNode dummies = Find(d, "dummies");
        MutableNode s = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => dummies.InsertBefore(n.FirstChild, dummies.FirstChild), () => [new("childList", Removed: [s])]);
    }

    [Fact]
    public void ChildList_insert_before_a_move_within_the_parent_is_a_removal_then_an_addition()
    {
        MutableDocument d = Doc("<p id=n32><span>AN</span><span>CH</span><span>GED</span></p>");
        MutableNode n = Find(d, "n32");
        MutableNode a = n.FirstChild, b = a.NextSibling, c = b.NextSibling;
        Mut(d, n, new() { ChildList = true }, () => n.InsertBefore(b, a), () => [new("childList", Removed: [b], Prev: a, Next: c), new("childList", Added: [b], Next: a)]);
    }

    [Fact]
    public void ChildList_insert_before_fragment_addition()
    {
        MutableDocument d = Doc("<p id=n33><span>text content</span></p>");
        MutableNode n = Find(d, "n33");
        MutableNode f = Fragment(d, out MutableNode t1, out MutableNode t2);
        MutableNode first = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.InsertBefore(f, n.FirstChild), () => [new("childList", Added: [t1, t2], Next: first)]);
    }

    [Fact]
    public void ChildList_insert_before_fragment_removal_is_seen_on_the_fragment()
    {
        MutableDocument d = Doc("<p id=n34><span>text content</span></p>");
        MutableNode n = Find(d, "n34");
        MutableNode f = Fragment(d, out MutableNode t1, out MutableNode t2);
        Mut(d, f, new() { ChildList = true }, () => n.InsertBefore(f, n.FirstChild), () => [new("childList", Removed: [t1, t2])]);
    }

    private static MutableNode Fragment(MutableDocument d, out MutableNode first, out MutableNode last)
    {
        MutableNode f = d.CreateDocumentFragment();
        first = f.AppendChild(d.CreateTextNode("11"));
        last = f.AppendChild(d.CreateTextNode("22"));
        return f;
    }

    [Fact]
    public void ChildList_insert_before_null_appends()
    {
        MutableDocument d = Doc("<p id=dummies><span id=d35>x</span></p><p id=n35><span>text content</span></p>");
        MutableNode n = Find(d, "n35");
        MutableNode d35 = Find(d, "d35");
        MutableNode first = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.InsertBefore(d35, default), () => [new("childList", Added: [d35], Prev: first)]);
    }

    [Fact]
    public void ChildList_append_child_addition()
    {
        MutableDocument d = Doc("<p id=dummies><span id=d40>x</span></p><p id=n40><span>text content</span></p>");
        MutableNode n = Find(d, "n40");
        MutableNode d40 = Find(d, "d40");
        MutableNode first = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.AppendChild(d40), () => [new("childList", Added: [d40], Prev: first)]);
    }

    [Fact]
    public void ChildList_append_child_removal_from_this_parent()
    {
        MutableDocument d = Doc("<p id=dummies></p><p id=n41><span>text content</span></p>");
        MutableNode n = Find(d, "n41");
        MutableNode s = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => Find(d, "dummies").AppendChild(n.FirstChild), () => [new("childList", Removed: [s])]);
    }

    [Fact]
    public void ChildList_append_child_a_move_within_the_parent()
    {
        MutableDocument d = Doc("<p id=n42><span>CH</span><span>GED</span><span>AN</span></p>");
        MutableNode n = Find(d, "n42");
        MutableNode a = n.FirstChild, b = a.NextSibling, c = b.NextSibling;
        Mut(d, n, new() { ChildList = true }, () => n.AppendChild(b), () => [new("childList", Removed: [b], Prev: a, Next: c), new("childList", Added: [b], Prev: c)]);
    }

    [Fact]
    public void ChildList_append_child_fragment_addition()
    {
        MutableDocument d = Doc("<p id=n43><span>text content</span></p>");
        MutableNode n = Find(d, "n43");
        MutableNode f = Fragment(d, out MutableNode t1, out MutableNode t2);
        MutableNode first = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.AppendChild(f), () => [new("childList", Added: [t1, t2], Prev: first)]);
    }

    [Fact]
    public void ChildList_append_child_fragment_removal_is_seen_on_the_fragment()
    {
        MutableDocument d = Doc("<p id=n44><span>text content</span></p>");
        MutableNode n = Find(d, "n44");
        MutableNode f = Fragment(d, out MutableNode t1, out MutableNode t2);
        Mut(d, f, new() { ChildList = true }, () => n.AppendChild(f), () => [new("childList", Removed: [t1, t2])]);
    }

    [Fact]
    public void ChildList_append_child_outside_the_document_tree()
    {
        MutableDocument d = Doc("");
        MutableNode n = El(d, "p");
        MutableNode s = El(d, "span");
        Mut(d, n, new() { ChildList = true }, () => n.AppendChild(s), () => [new("childList", Added: [s])]);
    }

    [Fact]
    public void ChildList_replace_child()
    {
        MutableDocument d = Doc("<p id=dummies><span id=d50>x</span></p><p id=n50><span>text content</span></p>");
        MutableNode n = Find(d, "n50");
        MutableNode d50 = Find(d, "d50");
        MutableNode old = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.ReplaceChild(d50, n.FirstChild), () => [new("childList", Removed: [old], Added: [d50])]);
    }

    [Fact]
    public void ChildList_replace_child_removal_from_this_parent()
    {
        MutableDocument d = Doc("<p id=dummies><span id=d51>x</span></p><p id=n51><span>text content</span></p>");
        MutableNode n = Find(d, "n51");
        MutableNode d51 = Find(d, "d51");
        MutableNode s = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => d51.Parent.ReplaceChild(n.FirstChild, d51), () => [new("childList", Removed: [s])]);
    }

    [Fact]
    public void ChildList_replace_child_internal_replacement_adopts_the_node_first()
    {
        MutableDocument d = Doc("<p id=n52><span>NO </span><span>CHANGED</span></p>");
        MutableNode n = Find(d, "n52");
        MutableNode a = n.FirstChild, b = n.LastChild;
        Mut(d, n, new() { ChildList = true }, () => n.ReplaceChild(n.LastChild, n.FirstChild), () => [new("childList", Removed: [b], Prev: a), new("childList", Removed: [a], Added: [b])]);
        Assert.Equal(b, n.FirstChild);
    }

    [Fact]
    public void ChildList_replace_child_with_itself_is_a_removal_and_an_addition()
    {
        MutableDocument d = Doc("<p id=n53><span>text content</span></p>");
        MutableNode n = Find(d, "n53");
        MutableNode s = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.ReplaceChild(n.FirstChild, n.FirstChild), () => [new("childList", Removed: [s]), new("childList", Added: [s])]);
        Assert.Equal(s, n.FirstChild);
    }

    [Fact]
    public void ChildList_replace_child_with_itself_among_siblings_stays_in_place()
    {
        MutableDocument d = Doc("<p id=n><b>1</b><i>2</i><u>3</u></p>");
        MutableNode n = Find(d, "n");
        MutableNode i = n.FirstChild.NextSibling;
        Mut(d, n, new() { ChildList = true }, () => n.ReplaceChild(i, i), () => [new("childList", Removed: [i], Prev: n.FirstChild, Next: n.LastChild), new("childList", Added: [i], Prev: n.FirstChild, Next: n.LastChild)]);
        Assert.Equal("<b>1</b><i>2</i><u>3</u>", d.SerializeChildren(n));
    }

    [Fact]
    public void ChildList_remove_child()
    {
        MutableDocument d = Doc("<p id=n60><span>text content</span></p>");
        MutableNode n = Find(d, "n60");
        MutableNode s = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.RemoveChild(n.FirstChild), () => [new("childList", Removed: [s])]);
    }

    [Fact]
    public void ChildList_replace_children_moving_an_existing_child_folds_into_one_record()
    {
        MutableDocument d = Doc("<p id=n110><span>NO </span><span>CHANGED</span><span>TOO</span></p>");
        MutableNode n = Find(d, "n110");
        MutableNode[] kids = n.Children.ToArray();
        Mut(d, n, new() { ChildList = true }, () => n.ReplaceChildren([kids[1]]), () => [new("childList", Removed: kids, Added: [kids[1]])]);
        Assert.Equal(kids[1], n.FirstChild);
        Assert.Equal(kids[1], n.LastChild);
    }

    [Fact]
    public void ChildList_replace_children_self_replacement_of_only_child()
    {
        MutableDocument d = Doc("<p id=n111><span>text content</span></p>");
        MutableNode n = Find(d, "n111");
        MutableNode s = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.ReplaceChildren([n.FirstChild]), () => [new("childList", Removed: [s], Added: [s])]);
    }

    [Fact]
    public void ChildList_replace_children_with_several_nodes_pulls_each_out_of_its_place_first()
    {
        MutableDocument d = Doc("<p id=src><b>1</b><i>2</i></p><p id=dst><u>old</u></p>");
        MutableNode src = Find(d, "src"), dst = Find(d, "dst");
        MutableNode b = src.FirstChild, i = b.NextSibling, u = dst.FirstChild;
        var seen = new List<MutationRecord>();
        var mo = new MutationObserver((r, _) => seen.AddRange(r));
        mo.Observe(src, new() { ChildList = true });
        mo.Observe(dst, new() { ChildList = true });
        dst.ReplaceChildren([b, i]);
        d.NotifyMutationObservers();
        Check(src, seen, new("childList", Target: src, Removed: [b], Next: i), new("childList", Target: src, Removed: [i]), new("childList", Target: dst, Removed: [u], Added: [b, i]));
    }

    [Fact]
    public void ChildList_inner_html_replaces_the_children()
    {
        MutableDocument d = Doc("<p id=n00>old text</p>");
        MutableNode n = Find(d, "n00");
        MutableNode old = n.FirstChild;
        Mut(d, n, new() { ChildList = true, Attributes = true }, () => { n.SetInnerHtml("new text"); n.SetAttribute("class", "c01"); },
            () => [new("childList", Removed: [old], Added: [n.FirstChild]), new("attributes", Name: "class")]);
        Assert.Equal("new text", n.FirstChild.Data);
    }

    [Fact]
    public void ChildList_inner_html_with_two_children()
    {
        MutableDocument d = Doc("<p id=n01>old text</p>");
        MutableNode n = Find(d, "n01");
        MutableNode old = n.FirstChild;
        Mut(d, n, new() { ChildList = true }, () => n.SetInnerHtml("<span>new</span><span>text</span>"), () => [new("childList", Removed: [old], Added: [n.FirstChild, n.LastChild])]);
        Assert.Equal(2, n.Children.Count());
    }

    [Fact]
    public void ChildList_insert_adjacent_html_records_the_parsed_nodes()
    {
        MutableDocument d = Doc("<div id=n><p id=m>x</p></div>");
        MutableNode n = Find(d, "n"), m = Find(d, "m");
        Mut(d, n, new() { ChildList = true }, () => m.InsertAdjacentHtml(InsertPosition.AfterEnd, "<i>a</i><b>b</b>"), () => [new("childList", Added: [m.NextSibling, m.NextSibling.NextSibling], Prev: m)]);
    }

    // ================= MutationObserver-textContent.html =================

    [Fact]
    public void TextContent_setting_it_on_an_empty_element_adds_a_text_node()
    {
        MutableDocument d = Doc("");
        MutableNode el = El(d);
        var got = new List<MutationRecord>();
        var m = new MutationObserver((r, _) => got.AddRange(r));
        m.Observe(el, new() { ChildList = true });
        el.SetTextContent("foo");
        d.NotifyMutationObservers();
        MutationRecord rec = Assert.Single(got);
        MutableNode added = Assert.Single(rec.AddedNodes);
        Assert.Equal(NodeKind.Text, added.Kind);
        Assert.Equal("foo", added.Data);
    }

    [Theory]
    [InlineData("foo")]
    [InlineData("bar")]
    public void TextContent_setting_it_again_replaces_the_text_node_even_with_the_same_value(string value)
    {
        MutableDocument d = Doc("");
        MutableNode el = El(d);
        el.SetTextContent("foo");
        MutableNode old = el.FirstChild;
        var got = new List<MutationRecord>();
        var m = new MutationObserver((r, _) => got.AddRange(r));
        m.Observe(el, new() { ChildList = true });
        el.SetTextContent(value);
        d.NotifyMutationObservers();
        MutationRecord rec = Assert.Single(got);
        Assert.Equal(old, Assert.Single(rec.RemovedNodes));
        MutableNode added = Assert.Single(rec.AddedNodes);
        Assert.Equal(value, added.Data);
        Assert.NotEqual(old, added);
    }

    // ================= MutationObserver-sanity.html =================

    [Fact]
    public void Sanity_observing_nothing_is_a_type_error()
    {
        MutableDocument d = Doc("");
        var m = new MutationObserver((_, _) => { });
        Assert.Equal(DomExceptionKind.TypeError, Assert.Throws<DomException>(() => m.Observe(d.Root, new())).Kind);
    }

    [Theory]
    [InlineData("childList")]
    [InlineData("attributes")]
    [InlineData("characterData")]
    [InlineData("attributeOldValue")]
    [InlineData("characterDataOldValue")]
    [InlineData("attributeFilter")]
    [InlineData("attributeOldValue:false")]
    [InlineData("characterDataOldValue:false")]
    [InlineData("childList+attributeOldValue+attributes")]
    [InlineData("childList+attributeFilter+attributes")]
    [InlineData("childList+characterDataOldValue+characterData")]
    public void Sanity_options_that_are_accepted(string spec)
    {
        MutableDocument d = Doc("");
        var m = new MutationObserver((_, _) => { });
        m.Observe(d.Root, Init(spec));
        m.Disconnect();
    }

    [Theory]
    [InlineData("childList+attributeOldValue+!attributes")]
    [InlineData("childList+attributeFilter+!attributes")]
    [InlineData("childList+characterDataOldValue+!characterData")]
    public void Sanity_options_that_are_a_type_error(string spec)
    {
        MutableDocument d = Doc("");
        var m = new MutationObserver((_, _) => { });
        Assert.Equal(DomExceptionKind.TypeError, Assert.Throws<DomException>(() => m.Observe(d.Root, Init(spec))).Kind);
    }

    private static MutationObserverInit Init(string spec) => spec switch
    {
        "childList" => new() { ChildList = true },
        "attributes" => new() { Attributes = true },
        "characterData" => new() { CharacterData = true },
        "attributeOldValue" => new() { AttributeOldValue = true },
        "characterDataOldValue" => new() { CharacterDataOldValue = true },
        "attributeFilter" => new() { AttributeFilter = ["abc"] },
        "attributeOldValue:false" => new() { AttributeOldValue = false },
        "characterDataOldValue:false" => new() { CharacterDataOldValue = false },
        "childList+attributeOldValue+attributes" => new() { ChildList = true, AttributeOldValue = true, Attributes = true },
        "childList+attributeFilter+attributes" => new() { ChildList = true, AttributeFilter = ["abc"], Attributes = true },
        "childList+characterDataOldValue+characterData" => new() { ChildList = true, CharacterDataOldValue = true, CharacterData = true },
        "childList+attributeOldValue+!attributes" => new() { ChildList = true, AttributeOldValue = true, Attributes = false },
        "childList+attributeFilter+!attributes" => new() { ChildList = true, AttributeFilter = ["abc"], Attributes = false },
        "childList+characterDataOldValue+!characterData" => new() { ChildList = true, CharacterDataOldValue = true, CharacterData = false },
        _ => throw new ArgumentException(spec),
    };

    [Fact]
    public void Sanity_old_value_false_still_turns_attributes_on()
    {
        MutableDocument d = Doc("");
        MutableNode target = El(d);
        var got = new List<MutationRecord>();
        var m = new MutationObserver((r, _) => got.AddRange(r));
        m.Observe(target, new() { AttributeOldValue = false });
        target.SetAttribute("data-x", "1");
        d.NotifyMutationObservers();
        MutationRecord rec = Assert.Single(got);
        Assert.Equal("attributes", rec.TypeName);
        Assert.Equal("data-x", rec.AttributeName);
        Assert.Null(rec.OldValue);
    }

    // ================= MutationObserver-takeRecords.html =================

    [Fact]
    public void TakeRecords_returns_everything_once_and_the_callback_never_runs()
    {
        MutableDocument d = Doc("<p id=n00></p>");
        MutableNode n = Find(d, "n00");
        var m = new MutationObserver((_, _) => Assert.Fail("the observer callback should not fire"));
        m.Observe(n, new() { Subtree = true, ChildList = true, Attributes = true, CharacterData = true, AttributeOldValue = true, CharacterDataOldValue = true });
        n.SetAttribute("id", "foo");
        n.SetAttribute("id", "bar");
        n.SetAttribute("class", "bar");
        n.SetTextContent("old data");
        n.FirstChild.SetData("new data");
        Check(n, m.TakeRecords(),
            new("attributes", Name: "id", Old: "n00"), new("attributes", Name: "id", Old: "foo"), new("attributes", Name: "class"),
            new("childList", Added: [n.FirstChild]), new("characterData", Target: n.FirstChild, Old: "old data"));
        Check(n, m.TakeRecords());
        d.NotifyMutationObservers();
    }

    // ================= MutationObserver-disconnect.html =================

    [Fact]
    public void Disconnect_does_not_affect_other_observers_and_drops_queued_records()
    {
        MutableDocument d = Doc("<section id=s><p id=n00></p></section>");
        MutableNode n = Find(d, "n00");
        int masterRecords = -1;
        new MutationObserver((r, _) => masterRecords = r.Count).Observe(Find(d, "s"), new() { Subtree = true, Attributes = true });
        IReadOnlyList<MutationRecord>? got = null;
        MutationObserver? observer = null;
        observer = new MutationObserver((r, _) => got = r);
        observer.Observe(n, new() { Attributes = true });
        n.SetAttribute("id", "foo");
        n.SetAttribute("id", "bar");
        observer.Disconnect();
        observer.Observe(n, new() { Attributes = true, AttributeOldValue = true });
        n.SetAttribute("id", "latest");
        observer.Disconnect();
        observer.Observe(n, new() { Attributes = true, AttributeOldValue = true });
        n.SetAttribute("id", "n0000");
        d.NotifyMutationObservers();
        Assert.Equal(4, masterRecords);
        MutationRecord r1 = Assert.Single(got!);
        Assert.Equal("id", r1.AttributeName);
        Assert.Equal("latest", r1.OldValue);
    }

    // ================= MutationObserver-callback-arguments.html and -tricky.html =================

    [Fact]
    public void Callback_gets_the_observer_and_a_list_of_records()
    {
        MutableDocument d = Doc("<div id=mo-target></div>");
        MutableNode t = Find(d, "mo-target");
        int calls = 0;
        MutationObserver? mo = null;
        mo = new MutationObserver((records, observer) =>
        {
            calls++;
            Assert.Single(records);
            Assert.IsType<MutationRecord>(records[0]);
            Assert.Same(mo, observer);
            mo!.Disconnect();
        });
        mo.Observe(t, new() { Attributes = true });
        t.SetAttribute("class", "trigger-mutation");
        d.NotifyMutationObservers();
        Assert.Equal(1, calls);
    }

    [Fact]
    public void Callback_observing_another_node_does_not_lead_to_more_calls()
    {
        MutableDocument d = Doc("");
        int called = 0;
        MutableNode div1 = d.DocumentElement.LastChild.AppendChild(El(d));
        MutationObserver? m = null;
        m = new MutationObserver((_, _) =>
        {
            called++;
            MutableNode div2 = El(d);
            d.DocumentElement.LastChild.AppendChild(div2);
            m!.Observe(div2, new() { Attributes = true });
        });
        m.Observe(div1, new() { Attributes = true });
        div1.SetAttribute("data-test", "test");
        HostLoop(d);
        Assert.Equal(1, called);
    }

    [Fact]
    public void Callback_disconnecting_and_observing_again_does_not_lead_to_more_calls()
    {
        MutableDocument d = Doc("");
        int called = 0;
        MutableNode div1 = d.DocumentElement.LastChild.AppendChild(El(d));
        MutationObserver? m = null;
        m = new MutationObserver((_, _) =>
        {
            called++;
            m!.Disconnect();
            m.Observe(div1, new() { Attributes = true });
        });
        m.Observe(div1, new() { Attributes = true });
        div1.SetAttribute("data-test", "test");
        HostLoop(d);
        Assert.Equal(1, called);
    }

    // The host's microtask checkpoint: notify again for as long as a notification is requested.
    internal static void HostLoop(MutableDocument d)
    {
        for (int i = 0; d.HasPendingMutationObservers; i++)
        {
            Assert.True(i < 100, "the host loop does not settle");
            d.NotifyMutationObservers();
        }
    }

    // ================= MutationObserver-callback-order.window.js =================

    // A host with a microtask queue: the hook queues the notification, Promise.resolve().then queues a job.
    internal sealed class Host
    {
        private readonly Queue<Action> _jobs = new();

        public Host(MutableDocument d)
        {
            Doc = d;
            d.MutationObserverMicrotaskRequested = () => _jobs.Enqueue(d.NotifyMutationObservers);
        }

        public MutableDocument Doc { get; }

        public void Then(Action job) => _jobs.Enqueue(job);

        public void Run()
        {
            while (_jobs.Count > 0)
            {
                _jobs.Dequeue()();
            }
        }
    }

    [Fact]
    public void Order_observers_are_notified_in_creation_order_not_record_order()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        MutableNode firstTarget = El(d), secondTarget = El(d);
        var order = new List<string>();
        var first = new MutationObserver((_, _) => order.Add("first"));
        var second = new MutationObserver((_, _) => order.Add("second"));
        first.Observe(firstTarget, new() { Attributes = true });
        second.Observe(secondTarget, new() { Attributes = true });
        secondTarget.SetAttribute("data-test", "");
        firstTarget.SetAttribute("data-test", "");
        h.Run();
        Assert.Equal(["first", "second"], order);
    }

    [Fact]
    public void Order_also_when_one_observes_a_removed_subtree()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        MutableNode parent = El(d);
        MutableNode child = parent.AppendChild(El(d));
        var order = new List<string>();
        var first = new MutationObserver((_, _) => order.Add("first"));
        var second = new MutationObserver((_, _) => order.Add("second"));
        first.Observe(parent, new() { ChildList = true });
        second.Observe(parent, new() { Attributes = true, Subtree = true });
        child.Remove();
        child.SetAttribute("data-test", "");
        h.Run();
        Assert.Equal(["first", "second"], order);
    }

    [Fact]
    public void Order_the_microtask_is_only_queued_once_a_record_is_queued_for_an_observer()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        MutableNode target = El(d);
        var order = new List<string>();
        new MutationObserver((_, _) => order.Add("observer")).Observe(target, new() { Attributes = true });
        El(d).AppendChild(d.CreateTextNode("text"));
        Assert.False(d.HasPendingMutationObservers);
        h.Then(() => order.Add("promise"));
        target.SetAttribute("data-test", "");
        h.Run();
        Assert.Equal(["promise", "observer"], order);
    }

    // ================= MutationObserver-overlapping-registrations.html =================

    [Fact]
    public void Overlap_observers_on_separate_targets_do_not_share_registrations()
    {
        MutableDocument d = Doc("");
        MutableNode a = El(d), b = El(d);
        var first = new MutationObserver((_, _) => { });
        var second = new MutationObserver((_, _) => { });
        first.Observe(a, new() { Attributes = true });
        second.Observe(b, new() { Attributes = true });
        a.SetAttribute("data-value", "after");
        Assert.Single(first.TakeRecords());
        Assert.Empty(second.TakeRecords());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Overlap_one_observer_through_two_registrations_gets_one_record_with_the_requested_old_value(bool targetWantsOld, bool ancestorWantsOld)
    {
        MutableDocument d = Doc("");
        MutableNode ancestor = El(d);
        MutableNode target = ancestor.AppendChild(El(d));
        target.SetAttribute("data-value", "before");
        var observer = new MutationObserver((_, _) => { });
        observer.Observe(target, new() { Attributes = true, AttributeOldValue = targetWantsOld });
        observer.Observe(ancestor, new() { Attributes = true, AttributeOldValue = ancestorWantsOld, Subtree = true });
        target.SetAttribute("data-value", "after");
        MutationRecord r = Assert.Single(observer.TakeRecords());
        Assert.Equal("before", r.OldValue);
    }

    [Fact]
    public void Overlap_distinct_observers_use_their_own_options()
    {
        MutableDocument d = Doc("");
        MutableNode ancestor = El(d);
        MutableNode target = ancestor.AppendChild(El(d));
        target.SetAttribute("data-value", "before");
        var overlapping = new MutationObserver((_, _) => { });
        overlapping.Observe(target, new() { Attributes = true });
        var ancestorObserver = new MutationObserver((_, _) => { });
        ancestorObserver.Observe(ancestor, new() { Attributes = true, Subtree = true });
        overlapping.Observe(ancestor, new() { Attributes = true, AttributeOldValue = true, Subtree = true });
        target.SetAttribute("data-value", "after");
        Assert.Equal("before", Assert.Single(overlapping.TakeRecords()).OldValue);
        Assert.Null(Assert.Single(ancestorObserver.TakeRecords()).OldValue);
    }

    // ================= MutationObserver-nested-crash.html =================

    [Fact]
    public void Nested_an_observer_made_inside_another_callback_does_not_crash()
    {
        MutableDocument d = Doc("<div id=target></div>");
        MutableNode target = Find(d, "target");
        var observer = new MutationObserver((_, _) => new MutationObserver((_, _) => { }).Observe(target, new() { CharacterData = true }));
        observer.Observe(target, new() { Subtree = true, AttributeOldValue = true });
        target.SetAttribute("foo", "bar");
        HostLoop(d);
    }

    // ================= MutationObserver-cross-realm-callback-report-exception.html =================

    [Fact]
    public void An_exception_from_a_callback_is_reported_and_the_other_observers_still_run()
    {
        MutableDocument d = Doc("");
        MutableNode target = d.DocumentElement.LastChild;
        var reported = new List<Exception>();
        d.MutationObserverExceptionReporter = reported.Add;
        int later = 0;
        new MutationObserver((_, _) => throw new InvalidOperationException("PASS")).Observe(target, new() { ChildList = true, Subtree = true });
        new MutationObserver((_, _) => later++).Observe(target, new() { ChildList = true, Subtree = true });
        target.AppendChild(d.CreateTextNode("foo"));
        d.NotifyMutationObservers();
        Assert.Equal("PASS", Assert.Single(reported).Message);
        Assert.Equal(1, later);
    }

    [Fact]
    public void Without_a_reporter_the_exception_is_thrown_after_every_observer_ran()
    {
        MutableDocument d = Doc("");
        MutableNode target = d.DocumentElement.LastChild;
        int later = 0;
        new MutationObserver((_, _) => throw new InvalidOperationException("one")).Observe(target, new() { ChildList = true });
        new MutationObserver((_, _) => later++).Observe(target, new() { ChildList = true });
        target.AppendChild(d.CreateTextNode("foo"));
        Assert.Equal("one", Assert.Throws<InvalidOperationException>(d.NotifyMutationObservers).Message);
        Assert.Equal(1, later);
        Assert.False(d.HasPendingMutationObservers);
    }

    // ================= MutationObserver-transient-registered-observers.window.js =================

    private sealed class Tree
    {
        public Tree(MutableDocument d)
        {
            Parent = El(d, "div", "parent");
            Child = Parent.AppendChild(El(d, "div", "child"));
            Grandchild = Child.AppendChild(El(d, "div", "grandchild"));
        }

        public MutableNode Parent { get; }
        public MutableNode Child { get; }
        public MutableNode Grandchild { get; }
    }

    private static string[] Summarize(IReadOnlyList<MutationRecord> records) => records.Select(r =>
    {
        string s = r.TypeName + " " + r.Target.GetAttribute("id");
        foreach (MutableNode n in r.AddedNodes)
        {
            s += " +" + n.GetAttribute("id");
        }

        foreach (MutableNode n in r.RemovedNodes)
        {
            s += " -" + n.GetAttribute("id");
        }

        return r.AttributeName is null ? s : s + " " + r.AttributeName;
    }).ToArray();

    private static MutationObserver Watch(MutableNode n, MutationObserverInit init)
    {
        var o = new MutationObserver((_, _) => { });
        o.Observe(n, init);
        return o;
    }

    private static readonly MutationObserverInit ChildSubtree = new() { ChildList = true, Subtree = true };
    private static readonly MutationObserverInit AttrSubtree = new() { Attributes = true, Subtree = true };

    [Fact]
    public void Transient_mutations_in_a_removed_subtree_are_observed_until_notified()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        MutationObserver o = Watch(t.Parent, ChildSubtree);
        t.Child.Remove();
        t.Child.AppendChild(El(d, "span", "added"));
        Assert.Equal(["childList parent -child", "childList child +added"], Summarize(o.TakeRecords()));
    }

    [Fact]
    public void Transient_attribute_mutations_in_a_removed_subtree()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        MutationObserver o = Watch(t.Parent, AttrSubtree);
        t.Child.Remove();
        t.Child.SetAttribute("data-test", "");
        Assert.Equal(["attributes child data-test"], Summarize(o.TakeRecords()));
    }

    [Fact]
    public void Transient_subtree_removed_by_replace_children()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        MutationObserver o = Watch(t.Parent, ChildSubtree);
        t.Parent.ReplaceChildren([]);
        t.Child.AppendChild(El(d, "span", "added"));
        Assert.Equal(["childList parent -child", "childList child +added"], Summarize(o.TakeRecords()));
    }

    [Fact]
    public void Transient_take_records_does_not_stop_observing_a_removed_subtree()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        MutationObserver o = Watch(t.Parent, ChildSubtree);
        t.Child.Remove();
        Assert.Equal(["childList parent -child"], Summarize(o.TakeRecords()));
        t.Child.AppendChild(El(d, "span", "added"));
        Assert.Equal(["childList child +added"], Summarize(o.TakeRecords()));
    }

    [Fact]
    public void Transient_a_removed_subtree_is_no_longer_observed_after_notification()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        var t = new Tree(d);
        var delivered = new List<string>();
        var o = new MutationObserver((r, _) => delivered.AddRange(Summarize(r)));
        o.Observe(t.Parent, ChildSubtree);
        h.Then(() => t.Child.AppendChild(El(d, "span", "before")));
        t.Child.Remove();
        h.Run();
        Assert.Equal(["childList parent -child", "childList child +before"], delivered);
        t.Child.AppendChild(El(d, "span", "after"));
        Assert.Empty(o.TakeRecords());
    }

    [Fact]
    public void Transient_dropped_after_notification_even_if_no_record_was_queued()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        var t = new Tree(d);
        var o = new MutationObserver((_, _) => Assert.Fail("callback invoked"));
        o.Observe(t.Parent, AttrSubtree);
        t.Child.Remove();
        h.Run();
        t.Child.SetAttribute("data-test", "");
        Assert.Empty(o.TakeRecords());
    }

    [Fact]
    public void Transient_dropped_after_notification_even_if_the_callback_was_not_invoked()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        var t = new Tree(d);
        var o = new MutationObserver((_, _) => Assert.Fail("callback invoked"));
        o.Observe(t.Parent, ChildSubtree);
        t.Child.Remove();
        Assert.Equal(["childList parent -child"], Summarize(o.TakeRecords()));
        h.Run();
        t.Child.AppendChild(El(d, "span", "added"));
        Assert.Empty(o.TakeRecords());
    }

    [Fact]
    public void Transient_a_subtree_removed_from_a_removed_subtree_ends_with_notification()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        var t = new Tree(d);
        MutationObserver o = Watch(t.Parent, ChildSubtree);
        t.Child.Remove();
        t.Grandchild.Remove();
        t.Grandchild.AppendChild(El(d, "span", "before"));
        Assert.Equal(["childList parent -child", "childList child -grandchild", "childList grandchild +before"], Summarize(o.TakeRecords()));
        h.Run();
        t.Grandchild.AppendChild(El(d, "span", "after"));
        Assert.Empty(o.TakeRecords());
    }

    [Fact]
    public void Transient_removing_a_node_from_an_observed_subtree_queues_the_microtask()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        var t = new Tree(d);
        var order = new List<string>();
        new MutationObserver((_, _) => order.Add("observer")).Observe(t.Parent, AttrSubtree);
        t.Child.Remove();
        h.Then(() => order.Add("promise"));
        t.Child.SetAttribute("data-test", "");
        h.Run();
        Assert.Equal(["observer", "promise"], order);
    }

    [Fact]
    public void Transient_disconnect_stops_observing_a_removed_subtree()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        MutationObserver o = Watch(t.Parent, ChildSubtree);
        t.Child.Remove();
        o.Disconnect();
        t.Child.AppendChild(El(d, "span", "added"));
        Assert.Empty(o.TakeRecords());
    }

    [Fact]
    public void Transient_disconnect_stops_observing_a_subtree_removed_from_a_removed_subtree()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        MutationObserver o = Watch(t.Parent, ChildSubtree);
        t.Child.Remove();
        t.Grandchild.Remove();
        o.Disconnect();
        t.Child.AppendChild(El(d, "span", "added-to-child"));
        t.Grandchild.AppendChild(El(d, "span", "added-to-grandchild"));
        Assert.Empty(o.TakeRecords());
    }

    [Fact]
    public void Transient_disconnect_does_not_affect_another_observer()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        MutationObserver o = Watch(t.Parent, ChildSubtree);
        MutationObserver other = Watch(t.Parent, ChildSubtree);
        t.Child.Remove();
        o.Disconnect();
        t.Child.AppendChild(El(d, "span", "added"));
        Assert.Empty(o.TakeRecords());
        Assert.Equal(["childList parent -child", "childList child +added"], Summarize(other.TakeRecords()));
    }

    [Fact]
    public void Transient_observe_stops_a_removed_subtree_through_the_target_but_not_through_other_targets()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        var o = new MutationObserver((_, _) => { });
        o.Observe(t.Parent, ChildSubtree);
        o.Observe(t.Child, AttrSubtree);
        t.Grandchild.Remove();
        o.Observe(t.Child, AttrSubtree);
        t.Grandchild.AppendChild(El(d, "span", "added"));
        t.Grandchild.SetAttribute("data-test", "");
        Assert.Equal(["childList child -grandchild", "childList grandchild +added"], Summarize(o.TakeRecords()));
    }

    [Fact]
    public void Transient_observe_stops_subtrees_removed_from_a_removed_subtree()
    {
        MutableDocument d = Doc("");
        var t = new Tree(d);
        var o = new MutationObserver((_, _) => { });
        o.Observe(t.Parent, ChildSubtree);
        t.Child.Remove();
        t.Grandchild.Remove();
        o.Observe(t.Parent, ChildSubtree);
        t.Child.AppendChild(El(d, "span", "added-to-child"));
        t.Grandchild.AppendChild(El(d, "span", "added-to-grandchild"));
        Assert.Equal(["childList parent -child", "childList child -grandchild"], Summarize(o.TakeRecords()));
    }

    [Fact]
    public void Transient_observe_on_a_node_in_a_removed_subtree_keeps_observing_after_notification()
    {
        MutableDocument d = Doc("");
        var h = new Host(d);
        var t = new Tree(d);
        var o = new MutationObserver((_, _) => { });
        o.Observe(t.Parent, ChildSubtree);
        t.Child.Remove();
        o.Observe(t.Child, new() { Attributes = true });
        h.Run();
        t.Child.AppendChild(El(d, "span", "added"));
        t.Child.SetAttribute("data-test", "");
        Assert.Equal(["attributes child data-test"], Summarize(o.TakeRecords()));
    }

    // ================= shadow-dom/slotchange-event.html (the part that needs no shadow roots) =================

    [Fact]
    public void Slotchange_rounds_a_record_queued_in_a_callback_for_another_observer_is_delivered_in_the_next_round()
    {
        // The page checks that slotchange events fire between the two rounds. The slot part waits for the shadow model; here the rounds are
        // checked: the second observer is not in the first round's set, because it had no record when the round began.
        MutableDocument d = Doc("");
        MutableNode element = El(d);
        var log = new List<string>();
        var first = new MutationObserver((_, _) =>
        {
            log.Add("first");
            element.SetAttribute("title", "bar");
            Assert.True(d.HasPendingMutationObservers);
        });
        first.Observe(element, new() { Attributes = true, AttributeFilter = ["id"] });
        var second = new MutationObserver((_, _) => log.Add("second"));
        second.Observe(element, new() { Attributes = true, AttributeFilter = ["title"] });
        element.SetAttribute("id", "foo");
        d.NotifyMutationObservers();
        Assert.Equal(["first"], log);
        Assert.True(d.HasPendingMutationObservers);
        d.NotifyMutationObservers();
        Assert.Equal(["first", "second"], log);
    }
}
