// What one innerHTML write costs: rewriting a list that already holds the same number of rows.
//   InnerHtml <rows> <none|hooks|declared|observer|released|parse> <writes> [types]
// Prints bytes allocated per write; instructions per write come from count.sh. "types" adds the allocations by type, from the
// runtime's sampled allocation events.
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

int rows = int.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
string watch = args[1];
int writes = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);

string markup = rows == 0 ? "<strong>3</strong> items left" : Rows(rows);
// Removed nodes stay in the document until released, so a new document is made before the limits or the growth of the store matter.
int perDocument = rows == 0 ? 2000 : Math.Max(2, 20_000 / rows);

MutableNode list = default;
MutableDocument document = null!;
var old = new System.Collections.Generic.List<MutableNode>(4096);
void Make()
{
    document = MutableDocument.Parse("<!doctype html><section class=todoapp><ul id=u class=todo-list></ul></section>");
    if (watch == "hooks")
    {
        // As a script runtime registers them: two for every element and several for one local name, all asking for every step.
        document.AddMutationHooks(new Hooks());
        document.AddMutationHooks(new Hooks());
        foreach (string name in (string[])["script", "img", "source", "style", "link", "form", "iframe", "object", "embed"])
        {
            document.AddMutationHooks(new Hooks(), name);
        }
    }

    if (watch == "declared")
    {
        // The same registrations, each asking only for the steps it has something to do in.
        const MutationSteps Tree = MutationSteps.Insertion | MutationSteps.Removing;
        document.AddMutationHooks(new Declared(Tree | MutationSteps.Adopting));
        document.AddMutationHooks(new Declared(Tree | MutationSteps.Cloning | MutationSteps.AttributeChange));
        foreach (string name in (string[])["script", "img", "source", "style", "link", "form", "iframe", "object", "embed"])
        {
            document.AddMutationHooks(new Declared(MutationSteps.All), name);
        }
    }

    list = document.Root.QuerySelector("#u");
    if (watch == "observer")
    {
        new MutationObserver((_, _) => { }).Observe(list, new MutationObserverInit { ChildList = true, Subtree = true });
    }

    list.SetInnerHtml(markup);
}

var context = new FragmentContext(ElementNamespace.Html, "ul", false, false, QuirksMode.NoQuirks);

void Run(int count)
{
    for (int i = 0; i < count; i++)
    {
        if (i % perDocument == 0)
        {
            Make();
        }

        if (watch == "released")
        {
            old.Clear();
            for (MutableNode c = list.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                old.Add(c);
            }
        }

        // "parse" is the parse alone, into a snapshot document: the floor of a write.
        if (watch == "parse")
        {
            Document.ParseFragment(markup, context);
            continue;
        }

        list.SetInnerHtml(markup);
        foreach (MutableNode c in old)
        {
            document.Release(c);
        }

        old.Clear();
        if (watch == "observer" && i % 16 == 15)
        {
            document.NotifyMutationObservers();
        }
    }
}

// count.sh subtracts two runs, so the warm-up is the same in both.
Run(rows == 0 ? 4000 : Math.Max(4, 20_000 / rows));
using Types? types = args.Length > 3 ? new Types() : null;
long before = GC.GetAllocatedBytesForCurrentThread();
long start = Stopwatch.GetTimestamp();
Run(writes);
double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds / writes;
long bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / writes;
Console.WriteLine($"rows={rows} {watch}: {bytes} B/write, {ms:0.0000} ms/write (indicative), check {document.SerializeChildren(list).Length}");
types?.Print(writes);

static string Rows(int n)
{
    var s = new StringBuilder();
    for (int i = 0; i < n; i++)
    {
        s.Append($"<li class=\"\" data-id=\"id{i}\" data-priority=\"{4 - i % 5}\"><div class=\"view\"><input class=\"toggle\" type=\"checkbox\"><label>Something to do {i}</label><button class=\"destroy\"></button></div><input class=\"edit\" value=\"Something to do {i}\"></li>");
    }

    return s.ToString();
}

internal sealed class Hooks : MutationHooks
{
}

internal sealed class Declared(MutationSteps steps) : MutationHooks
{
    public override MutationSteps Steps => steps;
}

internal sealed class Types : EventListener
{
    private readonly ConcurrentDictionary<string, long> _bytes = new();

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
        {
            EnableEvents(eventSource, EventLevel.Informational, (EventKeywords)0x80000000000L);
        }
    }

    // A sample stands for about 100 KB of allocations.
    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        if (eventData.EventName is not "AllocationSampled" || eventData.PayloadNames is null)
        {
            return;
        }

        string type = (string)eventData.Payload![eventData.PayloadNames.IndexOf("TypeName")]!;
        long size = Convert.ToInt64(eventData.Payload[eventData.PayloadNames.IndexOf("ObjectSize")], System.Globalization.CultureInfo.InvariantCulture);
        long offset = Convert.ToInt64(eventData.Payload[eventData.PayloadNames.IndexOf("SampledByteOffset")], System.Globalization.CultureInfo.InvariantCulture);
        // The estimate of https://learn.microsoft.com/dotnet/core/diagnostics/runtime-provider-events for one sample.
        double p = 1.0 / 102400;
        double estimate = size / (1 - Math.Pow(1 - p, size));
        _ = offset;
        _bytes.AddOrUpdate(type, (long)estimate, (_, v) => v + (long)estimate);
    }

    public void Print(int writes)
    {
        Thread.Sleep(500);
        foreach (var p in _bytes.OrderByDescending(p => p.Value).Take(25))
        {
            Console.WriteLine($"{p.Value / writes,10} B/write  {p.Key}");
        }
    }
}
