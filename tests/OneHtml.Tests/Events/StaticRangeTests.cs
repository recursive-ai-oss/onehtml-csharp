using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>
/// DOM 5.4 <c>StaticRange</c> (web-platform-tests dom/ranges/StaticRange-constructor.html, one test per case there) and Input Events 2
/// <c>getTargetRanges()</c>. The TypeError cases for missing dictionary members have no counterpart in a typed constructor; a null
/// node is the one that can be written, and it is an <see cref="ArgumentException"/>.
/// </summary>
public class StaticRangeTests
{
    private static MutableDocument D() => EV.Doc("<div id=t>abc<span>def</span>ghi</div>");

    private static StaticRange Make(MutableNode s, int so, MutableNode e, int eo) => new(new StaticRangeInit(s, so, e, eo));

    private static void Check(StaticRange r, MutableNode s, int so, MutableNode e, int eo, bool collapsed)
    {
        Assert.Equal(s, r.StartContainer);
        Assert.Equal(so, r.StartOffset);
        Assert.Equal(e, r.EndContainer);
        Assert.Equal(eo, r.EndOffset);
        Assert.Equal(collapsed, r.Collapsed);
    }

    [Fact] // Construct static range with Element container
    public void Element_container()
    {
        MutableNode t = EV.In(D(), "t");
        Check(Make(t, 1, t, 2), t, 1, t, 2, false);
    }

    [Fact] // Text container; Element start and Text end; Text start and Element end
    public void Text_and_mixed_containers()
    {
        MutableNode t = EV.In(D(), "t");
        MutableNode text = t.FirstChild;
        Check(Make(text, 1, text, 2), text, 1, text, 2, false);
        Check(Make(t, 0, text, 1), t, 0, text, 1, false);
        Check(Make(text, 0, t, 3), text, 0, t, 3, false);
    }

    [Fact] // ProcessingInstruction, Comment and CDATASection containers
    public void Character_data_containers()
    {
        MutableDocument d = D();
        MutableNode pi = d.CreateProcessingInstruction("foo", "abc");
        MutableNode comment = d.CreateComment("abc");
        MutableNode cdata = MutableDocument.ParseXml("<a/>").CreateCDataSection("abc");
        Check(Make(pi, 1, pi, 2), pi, 1, pi, 2, false);
        Check(Make(comment, 1, comment, 2), comment, 1, comment, 2, false);
        Check(Make(cdata, 1, cdata, 2), cdata, 1, cdata, 2, false);
    }

    [Fact] // Document and DocumentFragment containers
    public void Document_and_fragment_containers()
    {
        MutableDocument d = D();
        MutableNode root = d.Root;
        Check(Make(root, 0, root, 1), root, 0, root, 1, false);
        MutableNode frag = d.CreateDocumentFragment();
        Check(Make(frag, 0, frag, 1), frag, 0, frag, 1, false);
    }

    [Fact] // Construct collapsed static range
    public void Collapsed_range()
    {
        MutableNode t = EV.In(D(), "t");
        Check(Make(t, 0, t, 0), t, 0, t, 0, true);
        Assert.False(Make(t, 0, t.FirstChild, 0).Collapsed);
    }

    [Fact] // Construct inverted static range; offset greater than length
    public void Inverted_and_oversized_offsets_are_kept()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "t");
        Check(Make(t, 1, d.DocumentElement.LastChild, 0), t, 1, d.DocumentElement.LastChild, 0, false);
        Check(Make(t, 0, t, 15), t, 0, t, 15, false);
        Check(Make(t, 3, t, 0), t, 3, t, 0, false);
        Assert.Equal(new BoundaryPoint(t, 3), Make(t, 3, t, 0).Start);
        Assert.Equal(new BoundaryPoint(t, 0), Make(t, 3, t, 0).End);
    }

    [Fact] // standalone Node container; endpoints in disconnected trees and documents
    public void Detached_and_cross_document_containers()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "t");
        MutableNode text = d.CreateTextNode("abc");
        Check(Make(text, 1, text, 2), text, 1, text, 2, false);
        MutableNode div = d.CreateElement("div");
        div.AppendChild(d.CreateTextNode("ab"));
        Check(Make(t, 1, div, 2), t, 1, div, 2, false);
        MutableDocument other = MutableDocument.CreateEmpty();
        Check(Make(d.Root, 0, other.Root, 0), d.Root, 0, other.Root, 0, false);
    }

    [Fact] // Throw on DocumentType or Attr container
    public void Document_type_is_refused()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "t");
        MutableNode doctype = d.CreateDocumentType("html", "", "");
        DomException e = Assert.Throws<DomException>(() => Make(doctype, 0, doctype, 0));
        Assert.Equal("InvalidNodeTypeError", e.Name);
        Assert.Equal(DomExceptionKind.InvalidNodeTypeError, Assert.Throws<DomException>(() => Make(t, 0, doctype, 0)).Kind);
        Assert.Equal(DomExceptionKind.InvalidNodeTypeError, Assert.Throws<DomException>(() => Make(doctype, 0, t, 0)).Kind);
    }

    [Fact] // Throw on missing or invalid arguments (null containers)
    public void Null_container_is_refused()
    {
        MutableNode t = EV.In(D(), "t");
        Assert.Throws<ArgumentException>(() => Make(default, 0, t, 0));
        Assert.Throws<ArgumentException>(() => Make(t, 0, default, 0));
    }

    [Fact]
    public void Range_does_not_follow_the_tree()
    {
        MutableDocument d = D();
        MutableNode text = EV.In(d, "t").FirstChild;
        StaticRange r = Make(text, 2, text, 3);
        text.ReplaceData(0, 3, "z");
        Assert.Equal(2, r.StartOffset);
        Assert.Equal(3, r.EndOffset);
        Assert.Equal(0, d.LiveRanges.RangeCount);
    }

    private static InputEvent Before(StaticRange[]? ranges, bool cancelable = true, string type = "beforeinput")
        => new(type, bubbles: true, cancelable: cancelable) { InputType = "insertText", TargetRanges = ranges };

    [Fact]
    public void Target_ranges_pass_through_dispatch()
    {
        MutableDocument d = D();
        MutableNode t = EV.In(d, "t");
        StaticRange r1 = Make(t.FirstChild, 1, t.FirstChild, 2);
        StaticRange r2 = Make(t, 1, t, 2);
        InputEvent e = Before([r1, r2]);
        var seen = new List<IReadOnlyList<StaticRange>>();
        EV.In(d, "t").AddEventListener("beforeinput", ev => seen.Add(((InputEvent)ev).GetTargetRanges()));
        d.Root.AddEventListener("beforeinput", ev => seen.Add(((InputEvent)ev).GetTargetRanges()));
        EV.In(d, "t").DispatchEvent(e);
        Assert.Equal(2, seen.Count);
        Assert.All(seen, s => Assert.Equal([r1, r2], s));
    }

    [Fact]
    public void Target_ranges_are_empty_when_the_spec_says_so()
    {
        MutableNode t = EV.In(D(), "t");
        StaticRange r = Make(t, 0, t, 0);
        Assert.Single(Before([r]).GetTargetRanges());
        Assert.Empty(Before([r], cancelable: false).GetTargetRanges());      // a beforeinput that cannot be canceled
        Assert.Empty(Before([r], type: "input").GetTargetRanges());          // not beforeinput
        Assert.Empty(Before(null).GetTargetRanges());                        // a synthetic event made without ranges
        Assert.Empty(new InputEvent("beforeinput", cancelable: true).GetTargetRanges());
        Assert.Empty(new InputEvent().GetTargetRanges());
    }

    [Fact]
    public void Reset_clears_target_ranges_and_reads_allocate_nothing()
    {
        MutableNode t = EV.In(D(), "t");
        InputEvent e = Before([Make(t, 0, t, 0)]);
        e.Reset("beforeinput", true, true, false);
        Assert.Null(e.TargetRanges);
        Assert.Empty(e.GetTargetRanges());
        e.TargetRanges = [Make(t, 0, t, 0)];
        IReadOnlyList<StaticRange> first = e.GetTargetRanges();
        Assert.Same(first, e.GetTargetRanges());
    }
}
