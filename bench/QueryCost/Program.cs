// What selector lookups and edits cost on a large live document: a list of 100 items after 8,000 other elements.
//
//   dotnet run -c Release                       time per lookup, and time and bytes per edit
//   dotnet run -c Release -- <case> <count>     runs one case <count> times, for an instruction counter
//
// Each edit case runs on a document that was never searched ("cold") and on one whose lookups have been made ("searched").
using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Mutation;

string page = Page(8000);

(string Name, Func<bool, Action<int>> Make)[] cases =
[
    ("set-class", s => { var (d, items) = Open(s); return i => items[i % 100].SetAttribute("class", (i & 1) == 0 ? "a completed" : "a"); }),
    ("set-attr", s => { var (d, items) = Open(s); return i => items[i % 100].SetAttribute("data-id", (i & 1) == 0 ? "x" : "y"); }),
    ("insert-remove", s =>
    {
        var (d, items) = Open(s);
        MutableNode list = d.GetElementById("list");
        MutableNode item = items[0].CloneNode(true);
        return i =>
        {
            list.AppendChild(item);
            item.Remove();
        };
    }),
    ("create", s =>
    {
        var (d, items) = Open(s);
        MutableNode list = d.GetElementById("list");
        return i =>
        {
            MutableNode li = d.CreateElement("li");
            li.SetAttribute("class", "a todo");
            li.SetAttribute("data-id", "n");
            list.AppendChild(li);
            li.Remove();
            d.Release(li);
        };
    }),
    ("parse", s => i => MutableDocument.Parse(page)),
];

if (args.Length >= 2)
{
    bool searched = args.Length > 2;
    int count = int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
    Action<int> op = cases.First(c => c.Name == args[0]).Make(searched);
    for (int i = 0; i < count; i++)
    {
        op(i);
    }

    return;
}

foreach (int filler in new[] { 300, 8000 })
{
    page = Page(filler);
    var (doc, items) = Open(false);
    MutableNode list = doc.GetElementById("list");
    (string, Func<int, object?>)[] lookups =
    [
        ("[data-id=..]", i => doc.Root.QuerySelector(Ids[i % 100])),
        (".todo-list", i => doc.Root.QuerySelector(".todo-list")),
        ("#list", i => doc.Root.QuerySelector("#list")),
        ("getElementById", i => doc.GetElementById("list")),
        ("all .toggle", i => doc.Root.QuerySelectorAll(".toggle")),
        ("all ul li", i => doc.Root.QuerySelectorAll("ul li")),
        ("item label", i => items[i % 100].QuerySelector("label")),
        ("byClass[0]", i => doc.Root.GetElementsByClassName("toggle").GetItem(0)),
    ];
    Console.WriteLine($"filler {filler}");
    foreach ((string name, Func<int, object?> f) in lookups)
    {
        Action<int> op = i =>
        {
            // An attribute changes before each lookup, so that no result can be reused.
            list.SetAttribute("data-tick", (i & 1) == 0 ? "a" : "b");
            f(i);
        };
        Measure(name, op, 2000);
    }
}

// What the tables cost to build: the second search of a large tree builds the one table it asks of.
page = Page(100_000);
foreach (string selector in new[] { ".toggle", "li", "[data-id=\"i7\"]" })
{
    var (doc, _) = Open(false);
    Console.WriteLine($"100,000 elements, {selector}");
    for (int i = 1; i <= 3; i++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        doc.Root.QuerySelector(selector);
        Console.WriteLine($"  search {i} {Stopwatch.GetElapsedTime(start).TotalMicroseconds,10:F0} us {GC.GetAllocatedBytesForCurrentThread() - before,10} B");
    }
}

page = Page(8000);
foreach ((string name, Func<bool, Action<int>> make) in cases)
{
    foreach (bool searched in new[] { false, true })
    {
        Measure(name + (searched ? " searched" : " cold"), make(searched), name == "parse" ? 100 : 100_000);
    }
}

static void Measure(string name, Action<int> op, int count)
{
    for (int i = 0; i < count; i++)
    {
        op(i);
    }

    double best = double.MaxValue;
    long bytes = long.MaxValue;
    for (int round = 0; round < 5; round++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
        {
            op(i);
        }

        best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMilliseconds / count);
        bytes = Math.Min(bytes, (GC.GetAllocatedBytesForCurrentThread() - before) / count);
    }

    Console.WriteLine($"  {name,-24} {best * 1000,10:F3} us {bytes,10} B");
}

(MutableDocument, MutableNode[]) Open(bool searched)
{
    MutableDocument d = MutableDocument.Parse(page);
    // Found without a search, so that a document that was never searched stays so.
        var found = new System.Collections.Generic.List<MutableNode>();
        for (MutableNode n = d.GetElementById("list").FirstChild; !n.IsNull; n = n.NextSibling)
        {
            found.Add(n);
        }

        MutableNode[] items = found.ToArray();
    if (searched)
    {
        for (int i = 0; i < 3; i++)
        {
            d.Root.QuerySelector("[data-id=\"i7\"]");
            d.Root.QuerySelector(".todo-list");
            d.Root.QuerySelectorAll("li");
            d.Root.GetElementById("list");
        }
    }

    return (d, items);
}

static string Page(int filler)
{
    var b = new StringBuilder("<!DOCTYPE html><meta charset=utf-8><body><div id=side>");
    for (int i = 0; i < filler; i += 4)
    {
        b.Append("<div class=\"a b\" data-x=\"1\"><span class=c>t</span><span class=d>u</span><i></i></div>");
    }

    b.Append("</div><ul id=list class=todo-list>");
    for (int i = 0; i < 100; i++)
    {
        b.Append("<li data-id=\"i").Append(i).Append("\"><div class=\"view\"><input class=\"toggle\" type=\"checkbox\"><label>item</label></div></li>");
    }

    return b.Append("</ul>").ToString();
}

internal static partial class Program
{
    private static readonly string[] Ids = Enumerable.Range(0, 100).Select(i => "[data-id=\"i" + i + "\"]").ToArray();
}
