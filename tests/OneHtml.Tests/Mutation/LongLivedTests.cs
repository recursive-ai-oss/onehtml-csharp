using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>A document that lives long: released nodes leave nothing behind.</summary>
public class LongLivedTests
{
    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // Separate methods, so that no local of the test keeps what it looks at.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (MutableNode Div, ListenerToken Token, WeakReference Behavior, WeakReference Sheet, WeakReference Own) Dress(MutableDocument d, bool drop)
    {
        MutableNode div = d.CreateElement("div");
        MutableNode style = d.CreateElement("style");
        MutableNode shadow = div.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        shadow.AppendChild(style);
        MutableDocumentTests.Find(d, "w").AppendChild(div);
        ListenerToken token = div.AddEventListener("click", _ => div.Remove());
        var behavior = new Behavior(div);
        div.SetActivationBehavior(behavior);
        var sheet = ConstructedStyleSheet.Create("p{color:red}");
        shadow.AdoptedStyleSheets = [sheet];
        var own = ElementSheet.FromText("p{color:blue}");
        style.OwnSheet = own;

        // Several versions that hold the sheets.
        for (int i = 0; i < 5; i++)
        {
            d.Commit();
            div.SetAttribute("data-n", i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        div.Remove();
        d.Commit();
        if (drop)
        {
            shadow.AdoptedStyleSheets = [];
            style.OwnSheet = null;
            div.SetActivationBehavior(null);
        }

        return (div, token, new WeakReference(behavior), new WeakReference(sheet), new WeakReference(own));
    }

    private sealed class Behavior(MutableNode owner) : ActivationBehavior
    {
        public override void Activate(MutableNode element, DomEvent e) => _ = owner;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Release_drops_what_the_document_keeps_for_the_nodes(bool hostDroppedFirst)
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=w></div>");
        var (div, token, behavior, sheet, own) = Dress(d, hostDroppedFirst);
        Assert.True(EventDispatcher.HasListeners(d.Root, "click"));

        d.Release(div);
        d.Commit();
        Collect();

        Assert.False(token.IsActive);
        Assert.False(EventDispatcher.HasListeners(d.Root, "click"));
        Assert.False(behavior.IsAlive);
        Assert.False(sheet.IsAlive);
        Assert.False(own.IsAlive);
    }

    [Fact]
    public void A_slot_used_again_starts_clean()
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=w></div>");
        var (div, _, _, _, _) = Dress(d, false);
        d.Release(div);
        d.Commit();

        var made = new List<MutableNode>();
        for (int i = 0; i < 8; i++)
        {
            MutableNode e = d.CreateElement(i % 2 == 0 ? "div" : "style");
            MutableDocumentTests.Find(d, "w").AppendChild(e);
            made.Add(e);
        }

        d.Commit();
        foreach (MutableNode e in made)
        {
            Assert.False(e.HasEventListeners("click"));
            Assert.Null(e.OwnSheet);
            Assert.True(e.ShadowRoot.IsNull);
        }
    }

    [Fact]
    public void A_node_released_during_a_dispatch_is_still_called_and_then_dropped()
    {
        MutableDocument d = MutableDocumentTests.Doc("<div id=w><div id=a><b id=b></b></div></div>");
        MutableNode a = MutableDocumentTests.Find(d, "a"), b = MutableDocumentTests.Find(d, "b");
        var log = new List<string>();
        ListenerToken outer = a.AddEventListener("x", _ => log.Add("a"));
        b.AddEventListener("x", _ =>
        {
            log.Add("b");
            a.Remove();
            d.Release(a);
        });

        b.DispatchEvent(new DomEvent("x", bubbles: true));

        Assert.Equal(["b", "a"], log);
        Assert.False(outer.IsActive);
        Assert.False(EventDispatcher.HasListeners(d.Root, "x"));
    }
}
