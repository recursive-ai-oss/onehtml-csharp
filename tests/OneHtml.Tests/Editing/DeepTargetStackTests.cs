using System;
using System.Threading;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Editing;

// An overflowing stack ends the test process, so a failure here is a crashed run rather than a failed assertion.
public sealed class DeepTargetStackTests
{
    [Fact]
    public void A_long_chain_of_parent_targets_throws_on_a_small_stack()
    {
        var target = new SavedTarget { Kind = SavedTargetKind.Element, Locator = "p", Tag = "p" };
        for (int i = 0; i < 100_000; i++)
        {
            target = new SavedTarget { Kind = SavedTargetKind.Text, ChildIndex = 0, TextHash = "sha256:0", Parent = target };
        }

        var envelope = new EditEnvelope([new SavedEdit { Op = "remove", Target = target }]);
        Document document = Document.Parse("<p>x</p>");

        Exception? written = null, replayed = null;
        var thread = new Thread(
            () =>
            {
                written = Record.Exception(() => envelope.ToJson());
                replayed = Record.Exception(() => envelope.Replay(document));
            },
            256 * 1024);
        thread.Start();
        thread.Join();

        Assert.True(written is InsufficientExecutionStackException or InvalidOperationException, written?.ToString());
        Assert.True(replayed is null or InsufficientExecutionStackException, replayed?.ToString());
    }
}
