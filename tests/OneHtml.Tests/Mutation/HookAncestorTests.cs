using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

// The insertion is checked before any step runs, so a step can make what was allowed impossible.
public sealed class HookAncestorTests
{
    private sealed class Once(System.Action<MutableNode> step) : MutationHooks
    {
        private bool _done;

        public override void InsertionSteps(MutableNode inserted)
        {
            if (!_done && inserted.LocalName == "i")
            {
                _done = true;
                step(inserted);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_step_that_puts_the_parent_inside_a_node_still_to_be_inserted_makes_no_cycle(bool throughShadowRoot)
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body><p></p></body>"));
        MutableNode p = d.Root.QuerySelector("p");
        MutableNode first = d.CreateElement("i");
        MutableNode second = d.CreateElement("div");
        MutableNode inside = throughShadowRoot ? second.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)) : second.AppendChild(d.CreateElement("span"));
        MutableNode fragment = d.CreateDocumentFragment();
        fragment.AppendChild(first);
        fragment.AppendChild(second);
        d.AddMutationHooks(new Once(_ => inside.AppendChild(p)));

        p.AppendChild(fragment);

        Assert.True(second.Parent.IsNull);
        Assert.Equal(inside, p.Parent);
        Assert.Equal(first, p.FirstChild);
        Assert.Equal(first, p.LastChild);
        d.Commit();
    }

    private sealed class Removing(System.Action<MutableNode> step) : MutationHooks
    {
        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => step(removed);
    }

    [Fact]
    public void A_node_a_removing_step_releases_while_it_is_moved_is_not_linked()
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body><p></p><div></div></body>"));
        MutableNode p = d.Root.QuerySelector("p");
        MutableNode moved = d.Root.QuerySelector("div");
        d.AddMutationHooks(new Removing(n => d.Release(n)));

        p.AppendChild(moved);

        Assert.True(moved.IsStale);
        Assert.True(p.FirstChild.IsNull);
        Assert.Single(d.Commit().Changes.Removed);
    }

    [Fact]
    public void A_step_that_disposes_the_last_hooks_does_not_stop_the_checks_of_the_nodes_after_it()
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body><p></p></body>"));
        MutableNode p = d.Root.QuerySelector("p");
        MutableNode first = d.CreateElement("i");
        MutableNode second = d.CreateElement("div");
        MutableNode inside = second.AppendChild(d.CreateElement("span"));
        MutableNode fragment = d.CreateDocumentFragment();
        fragment.AppendChild(first);
        fragment.AppendChild(second);
        System.IDisposable? registration = null;
        registration = d.AddMutationHooks(new Once(_ =>
        {
            registration!.Dispose();
            inside.AppendChild(p);
        }));

        p.AppendChild(fragment);

        Assert.True(second.Parent.IsNull);
        Assert.Equal(inside, p.Parent);
        d.Commit();
    }
}
