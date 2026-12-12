using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

// What one small edit costs at each stage of the flush a layout engine runs, on a list page of a given size:
// commit, snapshot, restyle, then the accessibility tree update with and without change records.
// Usage: AxEditCost [elements ...]   (default 1000 20000 100000)
int[] sizes = args.Length > 0 ? args.Select(int.Parse).ToArray() : [1000, 20000, 100000];
string[] kinds = ["type", "append", "remove", "move", "attribute", "class", "name", "labeltext", "target", "style", "cell", "rowclass", "checked", "disabled", "details", "hide", "option", "ownedtext", "rowadd", "rowremove", "rowmove", "celladd", "rowtext"];
if (Environment.GetEnvironmentVariable("KINDS") is { Length: > 0 } only)
{
    kinds = kinds.Where(k => only.Split(',').Contains(k)).ToArray();
}

Console.WriteLine("elements kind   commit snapshot restyle axUpdate(ms, median of 15)  recomputed/reused patched");
foreach (int elements in sizes)
{
    foreach (string kind in kinds)
    {
        Run(elements, kind);
    }
}

static void Run(int elements, string kind)
{
    int rows = Math.Max(1, (elements - 10) / 2);
    var sb = new StringBuilder("<!DOCTYPE html><html><head><title>Bench</title><style>.item{display:block;margin:2px}.hide{display:none}.sel{font-weight:bold}</style></head><body>");
    sb.Append("<div id=\"ed\" contenteditable=\"true\">hello</div><label id=\"lab\" for=\"inp\">Name</label><input id=\"inp\" type=\"text\"><span id=\"tg\">Target</span><button aria-labelledby=\"tg lab\">Go</button><fieldset id=\"fs\"><legend>Options</legend><input id=\"cb\" type=\"checkbox\"><label for=\"cb\">Check</label><button id=\"bt\">Go</button><select id=\"sel\"><option id=\"o1\">One</option><option id=\"o2\">Two</option></select></fieldset><details id=\"dt\"><summary>More</summary><p id=\"dp\">Body <b>text</b></p></details>");
    if (kind == "ownedtext")
    {
        sb.Append("<div id=\"own\" aria-owns=\"owned\"><span>Owner</span></div><div id=\"pool\"><p id=\"owned\">Owned text</p></div>");
    }

    sb.Append("<table id=\"tb\"><tbody>");
    int tableRows = Math.Max(1, elements / 20);
    for (int i = 0; i < tableRows; i++)
    {
        sb.Append("<tr><td>r").Append(i).Append("</td><td>b</td><td>c</td></tr>");
    }

    sb.Append("</tbody></table><ul id=\"list\">");
    for (int i = 0; i < rows; i++)
    {
        sb.Append("<li class=\"item\" id=\"r").Append(i).Append("\"><a href=\"/p/").Append(i).Append("\">Entry ").Append(i).Append("</a></li>");
    }

    sb.Append("</ul></body></html>");
    MutableDocument doc = MutableDocument.Parse(sb.ToString());
    WorkingSnapshot snap = doc.Snapshot();
    DocumentStyles styles = DocumentStyles.Create(snap.Document);
    LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
    AccessibilityTree tree = AccessibilityTree.Build(snap.Document, styles);
    MutableNode list = doc.DocumentElement.LastChild.LastChild;
    MutableNode ed = doc.DocumentElement.LastChild.FirstChild;
    MutableNode lab = ed.NextSibling;
    MutableNode tg = lab.NextSibling.NextSibling;
    var rowList = new List<MutableNode>();
    for (MutableNode li = list.FirstChild; !li.IsNull; li = li.NextSibling)
    {
        rowList.Add(li);
    }

    int mid = rows / 2;
    var t = new double[8][];
    for (int i = 0; i < 8; i++)
    {
        t[i] = new double[15];
    }

    long recomputed = 0, reused = 0;
    bool incremental = false;
    for (int rep = -2; rep < 15; rep++)
    {
        switch (kind)
        {
            case "type":
                ed.FirstChild.SetData("hello" + new string('x', rep + 3));
                break;
            case "append":
            {
                MutableNode li = doc.CreateElement("li");
                li.SetAttribute("class", "item");
                MutableNode a = doc.CreateElement("a");
                a.SetAttribute("href", "/p/n" + rep);
                a.AppendChild(doc.CreateTextNode("Entry new"));
                li.AppendChild(a);
                list.InsertBefore(li, rowList[mid]);
                rowList.Add(li);
                break;
            }

            case "move":
                list.InsertBefore(rowList[mid + 1 + (rep & 1)], rowList[mid - 5 - rep]);
                break;
            case "labeltext":
                lab.FirstChild.SetData("Name" + rep);
                break;
            case "target":
                tg.FirstChild.SetData("Target" + rep);
                break;
            case "remove":
                rowList[mid + rep + 2].Remove();
                break;
            case "attribute":
                rowList[mid].SetAttribute("data-x", rep.ToString());
                break;
            case "class":
                rowList[mid].ToggleClass("sel");
                break;
            case "cell":
                Nth(doc.GetElementById("tb").FirstChild, tableRows / 2).FirstChild.FirstChild.SetData("c" + rep);
                break;
            case "rowclass":
                Nth(doc.GetElementById("tb").FirstChild, tableRows / 2).ToggleClass("sel");
                break;
            case "checked":
                if ((rep & 1) == 0)
                {
                    doc.GetElementById("cb").SetAttribute("checked", string.Empty);
                }
                else
                {
                    doc.GetElementById("cb").RemoveAttribute("checked");
                }

                break;
            case "disabled":
                if ((rep & 1) == 0)
                {
                    doc.GetElementById("bt").SetAttribute("disabled", string.Empty);
                }
                else
                {
                    doc.GetElementById("bt").RemoveAttribute("disabled");
                }

                break;
            case "details":
                if ((rep & 1) == 0)
                {
                    doc.GetElementById("dt").SetAttribute("open", string.Empty);
                }
                else
                {
                    doc.GetElementById("dt").RemoveAttribute("open");
                }

                break;
            case "hide":
                rowList[mid].ToggleClass("hide");
                break;
            case "option":
                doc.GetElementById("o2").ToggleClass("sel");
                break;
            case "ownedtext":
                doc.GetElementById("owned").FirstChild.SetData("owned" + rep);
                break;
            case "rowadd":
            {
                MutableNode tbody = doc.GetElementById("tb").FirstChild;
                MutableNode tr = doc.CreateElement("tr");
                for (int k = 0; k < 3; k++)
                {
                    MutableNode td = doc.CreateElement("td");
                    td.AppendChild(doc.CreateTextNode("n" + rep));
                    tr.AppendChild(td);
                }

                tbody.InsertBefore(tr, Nth(tbody, tableRows / 2));
                tableRows++;
                break;
            }

            case "rowremove":
                Nth(doc.GetElementById("tb").FirstChild, tableRows / 2).Remove();
                tableRows--;
                break;
            case "rowmove":
            {
                MutableNode tbody = doc.GetElementById("tb").FirstChild;
                tbody.InsertBefore(Nth(tbody, tableRows / 2 + 3), Nth(tbody, tableRows / 2 - 3));
                break;
            }

            case "celladd":
            {
                MutableNode td = doc.CreateElement("td");
                td.AppendChild(doc.CreateTextNode("x" + rep));
                Nth(doc.GetElementById("tb").FirstChild, tableRows / 2).AppendChild(td);
                break;
            }

            case "rowtext":
                rowList[mid].FirstChild.FirstChild.SetData("Entry " + rep);
                break;
            case "style":
                rowList[mid].SetAttribute("style", "height:" + (20 + rep) + "px");
                break;
            default:
                rowList[mid].FirstChild.SetAttribute("aria-label", "n" + rep);
                break;
        }

        var sw = Stopwatch.StartNew();
        DocumentCommit commit = doc.Commit();
        double c = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        _ = commit.Snapshot;
        double s = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        RestyleResult rr = styles.Restyle(commit);
        double r = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, snap, commit.Snapshot);
        double rbMs = sw.Elapsed.TotalMilliseconds;
        live = rb.Styles;
        sw.Restart();
        _ = commit.Changes.ToChangeSet(snap, commit.Snapshot);
        double cs = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        AxUpdate u = tree.UpdateWithChanges(commit, rr);
        double a2 = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        AxNode probe = u.Changes.Added.Count > 0 ? u.Changes.Added[^1] : u.Changes.Changed.Count > 0 ? u.Changes.Changed[^1].After : u.Tree.Root;
        _ = probe.Id;
        _ = probe.Focus;
        _ = probe.States.PosInSet;
        _ = probe.States.RowIndex;
        double fr = sw.Elapsed.TotalMilliseconds;
        // The first read of a position after the edit: the row after the change, in its list or table.
        sw.Restart();
        MutableNode watched = kind.StartsWith("row", StringComparison.Ordinal) && kind != "rowtext" ? Nth(doc.GetElementById("tb").FirstChild, tableRows / 2 + 1) : rowList[mid - 10];
        if (u.Tree.Find(commit.Snapshot.ToNode(watched)) is { } wn)
        {
            _ = wn.States.PosInSet;
            _ = wn.States.RowIndex;
        }

        double posRead = sw.Elapsed.TotalMilliseconds;
        styles = rr.Styles;
        tree = u.Tree;
        snap = commit.Snapshot;
        if (rep >= 0)
        {
            t[0][rep] = c;
            t[1][rep] = s;
            t[2][rep] = r;
            t[3][rep] = a2;
            t[4][rep] = cs;
            t[5][rep] = rbMs;
            t[6][rep] = fr;
            t[7][rep] = posRead;
            recomputed = tree.UpdateInfo?.NamesRecomputed ?? -1;
            reused = tree.UpdateInfo?.NamesReused ?? -1;
            incremental = tree.UpdateInfo?.Patched ?? false;
        }
    }

    Console.WriteLine($"{elements,8} {kind,-9} {Med(t[0]),7:F2} {Med(t[1]),7:F2} {Med(t[2]),7:F2} {Med(t[3]),9:F2} (change set {Med(t[4]),6:F2}, rebase {Med(t[5]),6:F2}, first read {Med(t[6]),6:F2}, position read {Med(t[7]),6:F2})   {recomputed}/{reused} {incremental}");
}

static MutableNode Nth(MutableNode parent, int n)
{
    MutableNode c = parent.FirstChild;
    for (int i = 0; i < n; i++)
    {
        c = c.NextSibling;
    }

    return c;
}

static double Med(double[] v)
{
    double[] s = [.. v];
    Array.Sort(s);
    return s[s.Length / 2];
}
