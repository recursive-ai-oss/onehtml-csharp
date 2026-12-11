// Retained heap of the style layers on a generated list page, per element, one stage at a time: the parsed document, the computed
// styles of every element, then the style of every kind of generated box of every element (what a renderer asks while it builds boxes),
// for the static view and for the live view. A forced full collection brackets each stage, so the numbers are what stays reachable.
// Usage: dotnet run -c Release -- [rows ...]   (default 5000 20000)
using System;
using System.Globalization;
using System.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

int[] sizes = args.Length > 0 ? Array.ConvertAll(args, a => int.Parse(a, CultureInfo.InvariantCulture)) : [5000, 20000];
PseudoElementKind[] kinds = Enum.GetValues<PseudoElementKind>();

foreach (int rows in sizes)
{
    string html = Page(rows);
    long baseline = Settled();
    Document doc = Document.Parse(html);
    long afterParse = Settled();
    int elements = 0;
    foreach (Node unused in doc.Root.DescendantElements)
    {
        elements++;
    }

    DocumentStyles styles = DocumentStyles.Create(doc);
    styles.ComputeAll();
    long afterStyles = Settled();
    foreach (Node e in doc.Root.DescendantElements)
    {
        foreach (PseudoElementKind kind in kinds)
        {
            styles.GetPseudoStyle(e, kind);
        }
    }

    long afterPseudo = Settled();
    LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
    long afterLive = Settled();
    foreach (Node e in doc.Root.DescendantElements)
    {
        foreach (PseudoElementKind kind in kinds)
        {
            live.GetPseudoStyle(e, kind);
        }
    }

    long afterLivePseudo = Settled();
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"rows {rows}, elements {elements}, kinds {kinds.Length}"));
    Row("document", afterParse - baseline, elements);
    Row("styles of every element", afterStyles - afterParse, elements);
    Row("static view, every pseudo kind asked", afterPseudo - afterStyles, elements);
    Row("live view created", afterLive - afterPseudo, elements);
    Row("live view, every pseudo kind asked", afterLivePseudo - afterLive, elements);
    GC.KeepAlive(live);
    GC.KeepAlive(styles);
    GC.KeepAlive(doc);
}

static long Settled()
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    return GC.GetTotalMemory(true);
}

static void Row(string what, long bytes, int elements) =>
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {what,-40} {bytes / 1024.0 / 1024.0,8:F2} MB  {(double)bytes / elements,8:F1} B/element"));

static string Page(int rows)
{
    var sb = new StringBuilder("<style>.row{display:flex;padding:4px} .title{font-weight:600} .meta{color:#666} button:hover{background:#eee} .row:hover{background:#f6f6f6} .title::after{content:''}</style><ul>");
    for (int i = 0; i < rows; i++)
    {
        sb.Append("<li class=row id=r").Append(i).Append("><span class=title>Row ").Append(i).Append("</span><span class=meta>meta</span><input type=checkbox><button>Open</button></li>");
    }

    return sb.Append("</ul>").ToString();
}
