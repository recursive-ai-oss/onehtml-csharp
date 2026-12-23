// A script-heavy page: change one thing in the DOM, then read a computed style, many times. The page and its style sheet are
// generated (a few thousand elements and rules, mostly class selectors, with some :has(), :nth-child(), sibling, attribute and
// form-state rules and universal custom properties, as utility frameworks write them).
//
// Usage: dotnet run -c Release --project bench/RestyleCycle -- [cycles] [cards] [kind]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

int cycles = args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 200;
int cards = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 300;
string only = args.Length > 2 ? args[2] : string.Empty;

string html = Page(cards);
Console.WriteLine($"cards {cards}, html {html.Length} chars, cycles {cycles}");
Console.WriteLine($"{"kind",-12} {"restyle ms",11} {"restyle KB",11} {"commit ms",10} {"commit KB",10} {"restyled",9}");

foreach (string kind in new[] { "class", "body-class", "attribute", "text", "checked", "child" })
{
    if (only.Length > 0 && only != kind)
    {
        continue;
    }

    // One pass to warm the code up, one to measure.
    Run(kind, Math.Min(cycles, 40), false);
    Run(kind, cycles, true);
}

void Run(string kind, int count, bool report)
{
    MutableDocument doc = MutableDocument.Parse(html);
    WorkingSnapshot snapshot = doc.Snapshot();
    var watch = Stopwatch.StartNew();
    DocumentStyles styles = DocumentStyles.Create(snapshot.Document);
    styles.ComputeAll();
    double full = watch.Elapsed.TotalMilliseconds;

    var cardList = new List<MutableNode>();
    for (int i = 0; i < cards; i++)
    {
        cardList.Add(doc.DocumentElement.GetElementById("c" + i.ToString(CultureInfo.InvariantCulture)));
    }

    MutableNode body = doc.DocumentElement.LastChild;
    var random = new Random(1);
    long restyleTicks = 0, restyleBytes = 0, commitTicks = 0, commitBytes = 0, restyled = 0;
    for (int i = 0; i < count; i++)
    {
        MutableNode card = cardList[random.Next(cards)];
        MutableNode target = card;
        switch (kind)
        {
            case "class":
                card.ClassList.Toggle("is-active");
                break;
            case "body-class":
                body.ClassList.Toggle("modal-open");
                target = body;
                break;
            case "attribute":
                // Never the value it already has: that would make an empty commit, which has nothing to restyle.
                string state = "x" + random.Next(50).ToString(CultureInfo.InvariantCulture);
                card.SetAttribute("data-state", card.GetAttribute("data-state") == state ? state + "b" : state);
                break;
            case "text":
                target = card.FirstChild.NextSibling;
                target.FirstChild.Remove();
                target.AppendChild(doc.CreateTextNode("Item " + i.ToString(CultureInfo.InvariantCulture)));
                break;
            case "checked":
                target = card.LastChild.PreviousSibling;
                if (target.HasAttribute("checked"))
                {
                    target.RemoveAttribute("checked");
                }
                else
                {
                    target.SetAttribute("checked", "");
                }

                break;
            default:
                target = card.FirstChild.NextSibling.NextSibling.NextSibling;
                if (target.LastChild.LocalName == "li" && target.LastChild.HasAttribute("data-added"))
                {
                    target.LastChild.Remove();
                }
                else
                {
                    MutableNode li = doc.CreateElement("li");
                    li.SetAttribute("class", "tag tag--new");
                    li.SetAttribute("data-added", "");
                    target.AppendChild(li);
                }

                break;
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        DocumentCommit commit = doc.Commit();
        _ = commit.Snapshot;
        long mid = Stopwatch.GetTimestamp();
        long midBytes = GC.GetAllocatedBytesForCurrentThread();
        RestyleResult result = styles.Restyle(commit);
        styles = result.Styles;
        _ = styles.GetStyle(commit.Snapshot.ToNode(target));
        restyleTicks += Stopwatch.GetTimestamp() - mid;
        restyleBytes += GC.GetAllocatedBytesForCurrentThread() - midBytes;
        commitTicks += mid - start;
        commitBytes += midBytes - bytes;
        restyled += result.RestyledElements.Count;
    }

    if (report)
    {
        double ms = 1000.0 / Stopwatch.Frequency / count;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{kind,-12} {restyleTicks * ms,11:F3} {restyleBytes / 1024.0 / count,11:F1} {commitTicks * ms,10:F3} {commitBytes / 1024.0 / count,10:F1} {(double)restyled / count,9:F1}  (full style {full:F0} ms)"));
    }
}

static string Page(int cards)
{
    var css = new StringBuilder();
    css.Append("*,::before,::after{");
    for (int i = 0; i < 24; i++)
    {
        css.Append("--tw-v").Append(i).Append(":0;");
    }

    css.Append("box-sizing:border-box}body{font:14px sans-serif;margin:0}.card{display:block;padding:4px}.card__title{font-weight:bold}.btn{display:inline-block}");
    css.Append(".card.is-active .card__title{color:red}.card.is-active + .card{border-top:1px solid}body.modal-open .overlay{display:block}body.modal-open{overflow:hidden}");
    css.Append(".card:has(> .toggle:checked) .tags{display:none}.toggle:checked + .btn{color:green}a:link{color:blue}.btn:disabled{opacity:.5}.tags:empty{display:none}");
    for (int i = 0; i < 500; i++)
    {
        css.Append(CultureInfo.InvariantCulture, $".u-m{i}{{margin-top:{i % 32}px}}.u-c{i}{{color:rgb({i % 256},0,0)}}");
        css.Append(CultureInfo.InvariantCulture, $".card--v{i % 200} .card__title{{letter-spacing:{i % 5}px}}.theme-{i} .btn{{color:blue}}");
        css.Append(CultureInfo.InvariantCulture, $".panel-{i} > .item-{i % 40} span{{padding:1px}}");
    }

    for (int i = 0; i < 60; i++)
    {
        css.Append(CultureInfo.InvariantCulture, $"[data-state=\"x{i}\"] .tag{{color:red}}.tag:nth-child(3n+{i % 3}).k{i}{{color:blue}}");
        css.Append(CultureInfo.InvariantCulture, $".card:has(> img.ok{i}) .card__text{{color:gray}}.list-{i}:has(.is-selected{i}) > li{{color:red}}");
        css.Append(CultureInfo.InvariantCulture, $".is-active .flag-{i}{{display:none}}.menu-{i}.open > li{{display:block}}.a{i} ~ .b{i}{{color:red}}");
        css.Append(CultureInfo.InvariantCulture, $".dropdown-{i}:not(.disabled):hover .menu{{display:block}}[aria-expanded=\"true\"] + .drop-{i}{{display:block}}");
    }

    var page = new StringBuilder("<!DOCTYPE html><html lang=en><head><title>Restyle cycle</title><style>").Append(css).Append("</style></head><body class=\"page theme-3\">");
    page.Append("<header class=\"site-header\"><nav class=\"nav\"><ul class=\"menu-1\">");
    for (int i = 0; i < 40; i++)
    {
        page.Append(CultureInfo.InvariantCulture, $"<li class=\"nav__item u-m{i}\"><a class=\"nav__link\" href=\"/c/{i}\">Section {i}</a></li>");
    }

    page.Append("</ul></nav></header><div class=\"overlay\"></div><main class=\"grid\">");
    for (int i = 0; i < cards; i++)
    {
        page.Append(CultureInfo.InvariantCulture, $"<div id=\"c{i}\" class=\"card card--v{i % 200} u-m{i % 32} u-c{i % 500} flex items-center justify-between\" data-state=\"x{i % 50}\">");
        page.Append(CultureInfo.InvariantCulture, $"<img class=\"card__image ok{i % 60}\" alt=\"\" src=\"/i/{i}.jpg\"><h3 class=\"card__title text-lg font-bold\">Item {i}</h3>");
        page.Append(CultureInfo.InvariantCulture, $"<p class=\"card__text u-c{i % 90}\">Some words about <a href=\"/p/{i}\">this item</a>.</p>");
        page.Append(CultureInfo.InvariantCulture, $"<ul class=\"tags list-{i % 60}\"><li class=\"tag k{i % 60}\">a</li><li class=\"tag flag-{i % 60}\">b</li><li class=\"tag\">c</li></ul>");
        page.Append("<input type=\"checkbox\" class=\"toggle\"><button class=\"btn btn--primary rounded px-4 py-2\">Add</button></div>");
    }

    return page.Append("</main></body></html>").ToString();
}
