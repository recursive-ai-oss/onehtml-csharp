using System;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Setting one element's sheet, or one root's adopted sheets, costs no more when many others hold sheets.</summary>
public sealed class SheetSettingCostTests
{
    private const int Holders = 4000;

    [Fact]
    public void One_element_sheet_does_not_copy_the_others()
    {
        MutableDocument d = MutableDocument.Parse("<body></body>");
        var sheet = new ElementSheet(new StylesheetResource("p{}"));
        var other = new ElementSheet(new StylesheetResource("b{}"));
        MutableNode style = default;
        for (int i = 0; i < Holders; i++)
        {
            style = d.CreateElement("style");
            style.OwnSheet = sheet;
        }

        d.Commit();
        int pass = 0;
        long bytes = AllocationProbe.Smallest(() =>
        {
            ElementSheet next = (++pass & 1) == 0 ? sheet : other;
            long before = GC.GetAllocatedBytesForCurrentThread();
            style.OwnSheet = next;
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            d.Commit();
            return used;
        });
        Assert.InRange(bytes, 0, 4096);
        Assert.Same((pass & 1) == 0 ? sheet : other, style.OwnSheet);
    }

    [Fact]
    public void One_adopted_list_does_not_copy_the_others()
    {
        MutableDocument d = MutableDocument.Parse("<body></body>");
        ConstructedStyleSheet[] sheets = [ConstructedStyleSheet.Create("p{}")];
        ConstructedStyleSheet[] two = [sheets[0], ConstructedStyleSheet.Create("b{}")];
        MutableNode root = default;
        for (int i = 0; i < Holders; i++)
        {
            root = d.CreateElement("div").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            root.AdoptedStyleSheets = sheets;
        }

        d.Commit();
        int pass = 0;
        long bytes = AllocationProbe.Smallest(() =>
        {
            ConstructedStyleSheet[] next = (++pass & 1) == 0 ? sheets : two;
            long before = GC.GetAllocatedBytesForCurrentThread();
            root.AdoptedStyleSheets = next;
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            d.Commit();
            return used;
        });
        Assert.InRange(bytes, 0, 4096);
        Assert.Equal((pass & 1) == 0 ? 1 : 2, root.AdoptedStyleSheets.Count);
    }
}
