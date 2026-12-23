// A page written as large design systems write theirs: thousands of custom properties on the root, many of them aliases, a universal
// rule with a few custom properties (some registered), components that declare their own from the root's, var() in ordinary
// properties, and a caller that parses font-family for every element. Generated; nothing is loaded from anywhere.
//
// Usage: dotnet run -c Release --project bench/CustomProperties -- [cards] [rounds]
using System;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

int cards = args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 500;
int rounds = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 5;

string html = Page(cards);
Document doc = Document.Parse(html);
int elements = 0;
foreach (Node _ in doc.Root.DescendantElements)
{
    elements++;
}

Console.WriteLine($"elements {elements}, html {html.Length} chars");
for (int round = 0; round < rounds; round++)
{
    long bytes = GC.GetAllocatedBytesForCurrentThread();
    var watch = Stopwatch.StartNew();
    DocumentStyles styles = DocumentStyles.Create(doc);
    double createMs = watch.Elapsed.TotalMilliseconds;
    long createBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;

    bytes += createBytes;
    watch.Restart();
    foreach (Node e in doc.Root.DescendantElements)
    {
        styles.GetStyle(e);
    }

    double styleMs = watch.Elapsed.TotalMilliseconds;
    long styleBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;

    bytes += styleBytes;
    watch.Restart();
    int families = 0;
    foreach (Node e in doc.Root.DescendantElements)
    {
        if (TypedProperties.TryParseFontFamily(styles.GetStyle(e).GetValue("font-family")!.Tokens, out FontFamilyValue? f))
        {
            families += f!.Names.Count;
        }
    }

    double fontMs = watch.Elapsed.TotalMilliseconds;
    long fontBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"round {round}: create {createMs:F0} ms {createBytes / 1048576.0:F1} MiB | styles {styleMs:F0} ms {styleBytes / 1048576.0:F1} MiB | font-family {fontMs:F0} ms {fontBytes / 1048576.0:F1} MiB ({families})"));
    if (round == rounds - 1)
    {
        Console.WriteLine("computed values " + Digest(doc, styles));
    }
}

// Equal digests from two builds mean equal computed values.
static string Digest(Document doc, DocumentStyles styles)
{
    var sb = new StringBuilder();
    foreach (Node e in doc.Root.DescendantElements)
    {
        ComputedStyle s = styles.GetStyle(e);
        foreach (string p in new[] { "display", "color", "background-color", "padding-left", "padding-top", "border-radius", "height", "font-family", "box-shadow", "translate" })
        {
            sb.Append(s.GetPropertyValue(p)).Append(';');
        }

        foreach (string p in new[] { "--btn-bg", "--btn-size", "--tw-x", "--tw-y", "--tw-ratio", "--tw-shadow", "--fg-7", "--alias-99" })
        {
            sb.Append(s.GetPropertyValue(p)).Append(';');
        }

        sb.Append('\n');
    }

    return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
}

static string Page(int cards)
{
    var css = new StringBuilder();
    css.Append("@property --tw-x { syntax: '<length>'; inherits: false; initial-value: 0px }\n");
    css.Append("@property --tw-y { syntax: '<length>'; inherits: false; initial-value: 0px }\n");
    css.Append("@property --tw-ratio { syntax: '<number>'; inherits: false; initial-value: 1 }\n");
    css.Append(":root{");
    for (int i = 0; i < 400; i++)
    {
        css.Append(CultureInfo.InvariantCulture, $"--fg-{i}:#{(i * 2654435761u) & 0xffffff:x6};--space-{i}:{i % 24}px;--size-{i}:{1 + i % 4}rem;");
        css.Append(CultureInfo.InvariantCulture, $"--alias-{i}:var(--fg-{i});--shadow-{i}:0 {i % 3}px {i % 7}px var(--fg-{i});");
    }

    css.Append("--font-sans:-apple-system,BlinkMacSystemFont,\"Segoe UI\",\"Noto Sans\",Helvetica,Arial,sans-serif,\"Apple Color Emoji\";--font-mono:ui-monospace,SFMono-Regular,\"SF Mono\",Menlo,monospace}\n");
    css.Append("*,::before,::after{--tw-x:0px;--tw-y:0px;--tw-ratio:1;--tw-shadow:0 0 #0000}\n");
    css.Append("body{font-family:var(--font-sans);color:var(--fg-1)} code{font-family:var(--font-mono)}\n");
    for (int i = 0; i < 12; i++)
    {
        css.Append(CultureInfo.InvariantCulture, $".btn-{i}{{--btn-bg:var(--alias-{i});--btn-size:var(--size-{i});--tw-x:{i}px;background-color:var(--btn-bg);height:var(--btn-size);padding:var(--space-{i}) var(--space-{i + 3});color:var(--fg-{i + 5});border-radius:var(--space-4,6px);box-shadow:var(--shadow-{i}),var(--tw-shadow);translate:var(--tw-x) var(--tw-y)}}\n");
        css.Append(CultureInfo.InvariantCulture, $".row-{i}{{--space-1:{i}px;padding-left:var(--space-1);color:var(--alias-{i + 20},black)}}\n");
    }

    var sb = new StringBuilder("<!doctype html><html><head><style>").Append(css).Append("</style></head><body>");
    for (int i = 0; i < cards; i++)
    {
        sb.Append(CultureInfo.InvariantCulture, $"<div class=\"row-{i % 12}\" style=\"order:{i}\"><h3>title {i}</h3><p><span>a</span> <code>b</code> <a href=\"#\" class=\"btn-{i % 12}\">open</a></p><ul><li><i class=\"btn-{(i + 5) % 12}\">x</i></li></ul></div>");
    }

    return sb.Append("</body></html>").ToString();
}
