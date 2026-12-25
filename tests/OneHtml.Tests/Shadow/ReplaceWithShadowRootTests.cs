using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

// A shadow root is a document fragment: putting it anywhere moves its children and leaves the root on its host (DOM 4.2.3 "insert").
public sealed class ReplaceWithShadowRootTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Replace_children_with_one_shadow_root_moves_its_children_while_the_tree_is_observed(bool hooked)
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body><div></div><p><i></i></p></body>"));
        MutableNode host = d.Root.QuerySelector("div");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode child = root.AppendChild(d.CreateElement("b"));
        MutableNode p = d.Root.QuerySelector("p");
        if (hooked)
        {
            d.AddMutationHooks(new MutationHooks());
        }
        else
        {
            new MutationObserver((_, _) => { }).Observe(p, new MutationObserverInit { ChildList = true });
        }

        p.ReplaceChildren([root]);

        Assert.Equal(child, p.FirstChild);
        Assert.Equal(child, p.LastChild);
        Assert.True(root.Parent.IsNull);
        Assert.True(root.FirstChild.IsNull);
        Assert.Equal(root, host.ShadowRoot);
        d.Commit();
    }
}
