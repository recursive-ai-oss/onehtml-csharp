using System;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Running the mutation hooks makes no list and no stack for each change.</summary>
public sealed class MutationHookCostTests
{
    private sealed class Counting : MutationHooks
    {
        public int Inserted;
        public int Removed;

        public override void InsertionSteps(MutableNode inserted) => Inserted++;

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => Removed++;
    }

    private sealed class RemovalOnly : MutationHooks
    {
        public int Removed;
        public int Other;

        public override MutationSteps Steps => MutationSteps.Removing;

        public override void InsertionSteps(MutableNode inserted) => Other++;

        public override void PostConnectionSteps(MutableNode connected) => Other++;

        public override void ChildrenChangedSteps(MutableNode parent) => Other++;

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value) => Other++;

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => Removed++;
    }

    [Fact]
    public void Steps_that_no_hook_asks_for_are_not_run_and_copy_nothing()
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body></body>"));
        var hooks = new RemovalOnly();
        IDisposable registration = d.AddMutationHooks(hooks);
        MutableNode body = d.Root.QuerySelector("body");
        MutableNode item = d.CreateElement("li");
        item.SetAttribute("class", "a");
        body.AppendChild(item);
        item.SetAttribute("class", "b");
        item.Remove();
        Assert.Equal(1, hooks.Removed);
        Assert.Equal(0, hooks.Other);
        d.Commit();

        // An old value is copied for the attribute change steps only, so with nobody asking none is.
        string[] values = ["c", "d"];
        long bytes = AllocationProbe.Smallest(
            () =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                {
                    item.SetAttribute("class", values[i & 1]);
                }

                long used = GC.GetAllocatedBytesForCurrentThread() - before;
                d.Commit();
                return used;
            },
            passes: 20);
        Assert.Equal(0, bytes);

        // Another registration that wants everything brings the other steps back, until it goes.
        var all = new Counting();
        using (d.AddMutationHooks(all))
        {
            body.AppendChild(item);
        }

        item.Remove();
        Assert.Equal(1, all.Inserted);
        Assert.Equal(0, hooks.Other);
        registration.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Appending_and_removing_a_subtree_with_hooks_allocates_nothing(bool connected)
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body></body>"));
        var hooks = new Counting();
        d.AddMutationHooks(hooks);
        MutableNode parent = connected ? d.Root.QuerySelector("body") : d.CreateElement("div");
        MutableNode item = d.CreateElement("li");
        item.AppendChild(d.CreateTextNode("x"));
        d.Commit();
        long bytes = AllocationProbe.Smallest(
            () =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                {
                    parent.AppendChild(item);
                    item.Remove();
                }

                long used = GC.GetAllocatedBytesForCurrentThread() - before;
                d.Commit();
                return used;
            });
        Assert.Equal(0, bytes);
        Assert.True(hooks.Inserted >= 400);
        // One insertion more than removals: the text put into the item above.
        Assert.Equal(hooks.Inserted - 1, hooks.Removed);
    }
}
