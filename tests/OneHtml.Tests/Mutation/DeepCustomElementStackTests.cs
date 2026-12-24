using System;
using System.Threading;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

// An overflowing stack ends the test process, so a failure here is a crashed run rather than a failed assertion.
public sealed class DeepCustomElementStackTests
{
    private sealed class Nesting(bool inConstructor) : CustomElementDefinition("x-a")
    {
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.Connected;

        public MutableDocument Document { get; init; } = null!;

        public override MutableNode Construct(MutableDocument document)
        {
            if (inConstructor)
            {
                document.CreateElement("x-a");
            }

            return document.CreateElement("x-a");
        }

        public override void Connected(MutableNode element) => element.AppendChild(Document.CreateElement("x-a"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Elements_that_nest_their_own_creation_end_in_the_limit_on_a_small_stack(bool inConstructor)
    {
        MutableDocument document = MutableDocument.Parse("<!doctype html><body>");
        document.CustomElements.Define(new Nesting(inConstructor) { Document = document });
        Exception? failure = null;
        var thread = new Thread(
            () => failure = Record.Exception(() => document.DocumentElement.QuerySelector("body").AppendChild(document.CreateElement("x-a"))),
            160 * 1024);
        thread.Start();
        thread.Join();

        DomException limit = Assert.IsType<DomException>(failure);
        Assert.Equal(DomExceptionKind.LimitExceeded, limit.Kind);
    }
}
