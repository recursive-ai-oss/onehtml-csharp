using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>A selector list too long to scan is looked up by the element's id, classes and name, and matches what scanning it matches.</summary>
public sealed class LongListTests
{
    [Theory]
    [InlineData("<!DOCTYPE html>")]
    [InlineData("")]
    public void A_long_list_matches_what_its_items_match(string doctype)
    {
        string[] names = ["div", "p", "span", "DIV", "foreignObject", "g"];
        string[] words = ["a", "b", "B", "c", "d", "e"];
        var random = new Random(5);
        T Pick<T>(T[] from) => from[random.Next(from.Length)];
        string Compound() => random.Next(7) switch
        {
            0 => Pick(names),
            1 => "." + Pick(words),
            2 => "#" + Pick(words) + random.Next(3),
            3 => Pick(names) + "." + Pick(words),
            4 => "[data-x='" + Pick(words) + "']",
            5 => ":is(." + Pick(words) + "," + Pick(names) + ")",
            _ => "." + Pick(words) + "." + Pick(words) + ":first-child",
        };
        string Item() => random.Next(3) == 0 ? Compound() + Pick<string>([" ", " > ", " + ", " ~ "]) + Compound() : Compound();

        string Element(int depth) => random.Next(3) == 0 ? "<svg><g class=a><foreignObject id=b1></foreignObject></g></svg>" :
            $"<{Pick<string>(["div", "p", "span"])} id={Pick(words)}{random.Next(3)} class='{Pick(words)} {Pick(words)}{(random.Next(9) == 0 ? string.Concat(Enumerable.Repeat(" a", 50)) : "")}' data-x={Pick(words)}>"
            + (depth < 4 ? Element(depth + 1) + Element(depth + 1) : "") + "</div>";

        Document doc = Document.Parse(doctype + Element(0) + Element(0));
        Node[] elements = [.. doc.DocumentElement.QuerySelectorAll("*")];
        for (int round = 0; round < 40; round++)
        {
            // Few enough kinds in a round that the list as a whole leaves elements out.
            string[] items = [.. Enumerable.Range(0, SubjectIndex.Above + 1 + random.Next(20)).Select(_ => Item()).Select(i => round % 2 == 0 ? "#e2 " + i : i)];
            string list = string.Join(",", items);
            SelectorList whole = SelectorList.Parse(list);
            SelectorList[] each = [.. items.Select(i => SelectorList.Parse(i))];
            SelectorList wrapped = SelectorList.Parse(":is(" + list + ", ::nope)");
            foreach (Node e in elements)
            {
                bool expected = each.Any(s => e.Matches(s));
                Assert.True(expected == e.Matches(whole), $"{list} on element {e.Index}");
                Assert.True(expected == e.Matches(wrapped), $":is({list}) on element {e.Index}");
            }
        }
    }
}
