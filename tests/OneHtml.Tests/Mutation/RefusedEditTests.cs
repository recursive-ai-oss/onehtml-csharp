using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

public sealed class RefusedEditTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_node_in_the_slot_of_one_whose_edit_was_refused_is_still_reported_when_inserted(bool text)
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body></body>"), new MutableDocumentOptions { MaxValueStoreChars = 64 });
        MutableNode refused = text ? d.CreateTextNode("a") : d.CreateElement("div");
        d.Commit();
        string tooLong = new('x', 100);
        Assert.Throws<DomException>(() =>
        {
            if (text)
            {
                refused.SetData(tooLong);
            }
            else
            {
                refused.SetAttribute("title", tooLong);
            }
        });
        d.Release(refused);
        d.Commit();

        MutableNode next = d.CreateElement("p");
        Assert.Equal((uint)refused.Key, (uint)next.Key);
        d.Root.QuerySelector("body").AppendChild(next);

        Assert.Equal(next, Assert.Single(d.Commit().Changes.Inserted).Node);
    }
}
