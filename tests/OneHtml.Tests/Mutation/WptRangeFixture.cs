using System;
using System.Collections.Generic;
using System.Globalization;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// The nodes of web-platform-tests <c>dom/common.js</c> <c>setupRangeTests()</c> that one document can hold, and an evaluator for
/// the small JavaScript expressions the Range tests name them with (<c>paras[0].firstChild</c>, <c>testDiv.childNodes.length - 2</c>).
/// </summary>
/// <remarks>
/// The page also builds a second HTML document and an XML document. A <see cref="MutableDocument"/> is one document, so those
/// <c>foreign*</c> and <c>xml*</c> nodes are stand-ins here: nodes of the same kinds in separate trees of the one document. Rows that
/// need a Document node other than the root (<c>foreignDoc</c>, <c>xmlDoc</c>) are skipped by the callers.
/// </remarks>
internal sealed class WptRangeFixture
{
    public readonly MutableDocument D;
    public readonly Dictionary<string, MutableNode> Names = new();
    public readonly List<MutableNode> Paras = [];

    public WptRangeFixture()
    {
        D = MutableDocument.Parse("<!doctype html><html><head></head><body></body></html>");
        MutableNode doc = D.Root;
        MutableNode body = default;
        foreach (MutableNode c in doc.Children)
        {
            if (c.Kind == NodeKind.Element)
            {
                foreach (MutableNode b in c.Children)
                {
                    if (b.Kind == NodeKind.Element && b.LocalName == "body")
                    {
                        body = b;
                    }
                }
            }
        }

        Names["document"] = doc;
        MutableNode testDiv = D.CreateElement("div");
        testDiv.SetAttribute("id", "test");
        body.InsertBefore(testDiv, body.FirstChild);
        Names["testDiv"] = testDiv;

        string[] texts = ["A\u0308b\u0308c\u0308d\u0308e\u0308f\u0308g\u0308h\u0308\n", "Ijklmnop\n", "Qrstuvwx", "Yzabcdef", "Ghijklmn"];
        foreach (string t in texts)
        {
            MutableNode p = D.CreateElement("p");
            p.SetTextContent(t);
            testDiv.AppendChild(p);
            Paras.Add(p);
        }

        // paras[5] holds three text nodes (the page makes two CDATA sections and a text node).
        MutableNode p5 = D.CreateElement("p");
        p5.AppendChild(D.CreateTextNode("1234"));
        p5.AppendChild(D.CreateTextNode("5678"));
        p5.AppendChild(D.CreateTextNode("9012"));
        testDiv.AppendChild(p5);
        Paras.Add(p5);

        MutableNode detachedDiv = D.CreateElement("div");
        MutableNode dp1 = D.CreateElement("p");
        dp1.AppendChild(D.CreateTextNode("Opqrstuv"));
        MutableNode dp2 = D.CreateElement("p");
        dp2.AppendChild(D.CreateTextNode("Wxyzabcd"));
        detachedDiv.AppendChild(dp1);
        detachedDiv.AppendChild(dp2);
        Names["detachedDiv"] = detachedDiv;
        Names["detachedPara1"] = dp1;
        Names["detachedPara2"] = dp2;

        // Stand-ins for the nodes of the page's second HTML document and XML document.
        MutableNode foreignRoot = D.CreateElement("body");
        MutableNode fp1 = D.CreateElement("p");
        fp1.AppendChild(D.CreateTextNode("Efghijkl"));
        MutableNode fp2 = D.CreateElement("p");
        fp2.AppendChild(D.CreateTextNode("Mnopqrst"));
        foreignRoot.AppendChild(fp1);
        foreignRoot.AppendChild(fp2);
        MutableNode foreignText = D.CreateTextNode("I admit that I harbor doubts about whether we really need so many things to test, but it's too late to stop now.");
        foreignRoot.AppendChild(foreignText);
        Names["foreignPara1"] = fp1;
        Names["foreignPara2"] = fp2;
        Names["foreignTextNode"] = foreignText;
        Names["foreignComment"] = D.CreateComment("\"Commenter\" and \"commentator\" mean different things.  I've seen non-native speakers trip up on this.");
        foreignRoot.AppendChild(Names["foreignComment"]);

        MutableNode xmlRoot = D.CreateElement("holder");
        MutableNode xmlElement = D.CreateElement("igiveuponcreativenames");
        MutableNode xmlText = D.CreateTextNode("do re mi fa so la ti");
        xmlElement.AppendChild(xmlText);
        xmlRoot.AppendChild(xmlElement);
        MutableNode xmlComment = D.CreateComment("I maliciously created a comment that will break incautious XML serializers, but Firefox threw an exception, so all I got was this lousy T-shirt");
        xmlRoot.AppendChild(xmlComment);
        Names["xmlElement"] = xmlElement;
        Names["xmlTextNode"] = xmlText;
        Names["xmlComment"] = xmlComment;

        Names["detachedXmlElement"] = D.CreateElement("everyone-hates-hyphenated-element-names");
        Names["detachedTextNode"] = D.CreateTextNode("Uvwxyzab");
        Names["detachedForeignTextNode"] = D.CreateTextNode("Cdefghij");
        Names["detachedXmlTextNode"] = D.CreateTextNode("Klmnopqr");
        Names["detachedComment"] = D.CreateComment("Stuvwxyz");
        Names["detachedForeignComment"] = D.CreateComment("אריה יהודה");
        Names["detachedXmlComment"] = D.CreateComment("בן חיים אליעזר");
        Names["docfrag"] = D.CreateDocumentFragment();
        Names["foreignDocfrag"] = D.CreateDocumentFragment();
        Names["xmlDocfrag"] = D.CreateDocumentFragment();
        Names["comment"] = D.CreateComment("Alphabet soup?");
        testDiv.AppendChild(Names["comment"]);
        foreach (MutableNode c in doc.Children)
        {
            if (c.Kind == NodeKind.DocumentType)
            {
                Names["doctype"] = c;
            }
        }
    }

    public MutableNode Node(string name) => Names[name];

    /// <summary>Evaluates a test expression: a node (the null node for <c>null</c>) or an int.</summary>
    public object Eval(string expr)
    {
        string e = expr.Trim();
        int plus = LastTopLevel(e, '+');
        int minus = LastTopLevel(e, '-');
        int op = Math.Max(plus, minus);
        if (op > 0)
        {
            int left = (int)Eval(e[..op]);
            int right = (int)Eval(e[(op + 1)..]);
            return e[op] == '+' ? left + right : left - right;
        }

        if (int.TryParse(e, NumberStyles.None, CultureInfo.InvariantCulture, out int n))
        {
            return n;
        }

        if (e == "null")
        {
            return default(MutableNode);
        }

        // identifier, then .member and [index] steps
        int i = 0;
        while (i < e.Length && (char.IsLetterOrDigit(e[i]) || e[i] == '_'))
        {
            i++;
        }

        string id = e[..i];
        object cur;
        if (id == "paras")
        {
            cur = Paras;
        }
        else if (Names.TryGetValue(id, out MutableNode named))
        {
            cur = named;
        }
        else
        {
            throw new ArgumentException("unknown name " + id + " in " + expr);
        }

        while (i < e.Length)
        {
            if (e[i] == '[')
            {
                int close = e.IndexOf(']', i);
                int idx = int.Parse(e[(i + 1)..close], CultureInfo.InvariantCulture);
                cur = ((List<MutableNode>)cur)[idx];
                i = close + 1;
            }
            else if (e[i] == '.')
            {
                int j = i + 1;
                while (j < e.Length && char.IsLetterOrDigit(e[j]))
                {
                    j++;
                }

                string m = e[(i + 1)..j];
                var node = (MutableNode)cur;
                switch (m)
                {
                    case "firstChild": cur = node.FirstChild; break;
                    case "lastChild": cur = node.LastChild; break;
                    case "parentNode": cur = node.Parent; break;
                    case "length": cur = LengthOf(node); break;
                    case "doctype": cur = Names.TryGetValue("doctype", out MutableNode dt) ? dt : default; break;
                    case "childNodes":
                        // only ".childNodes.length" is used
                        if (!e[j..].StartsWith(".length", StringComparison.Ordinal))
                        {
                            throw new ArgumentException("unsupported childNodes use in " + expr);
                        }

                        int c = 0;
                        foreach (MutableNode _ in node.Children)
                        {
                            c++;
                        }

                        cur = c;
                        j += ".length".Length;
                        break;
                    default: throw new ArgumentException("unsupported member " + m + " in " + expr);
                }

                i = j;
            }
            else
            {
                throw new ArgumentException("cannot parse " + expr);
            }
        }

        return cur;
    }

    public MutableNode Nd(string expr) => (MutableNode)Eval(expr);

    public int Num(object v) => v is int i ? i : (int)Eval((string)v);

    public static int LengthOf(MutableNode n)
    {
        if (n.Kind is NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction)
        {
            return n.Data.Length;
        }

        if (n.Kind == NodeKind.DocumentType)
        {
            return 0;
        }

        int c = 0;
        foreach (MutableNode _ in n.Children)
        {
            c++;
        }

        return c;
    }

    private static int LastTopLevel(string e, char op)
    {
        // an operator between two operands, not inside brackets
        int depth = 0;
        for (int i = e.Length - 1; i > 0; i--)
        {
            if (e[i] == ']')
            {
                depth++;
            }
            else if (e[i] == '[')
            {
                depth--;
            }
            else if (e[i] == op && depth == 0 && e[i - 1] == ' ')
            {
                return i;
            }
        }

        return -1;
    }

    public static int IndexOf(MutableNode n)
    {
        int i = 0;
        for (MutableNode p = n.PreviousSibling; !p.IsNull; p = p.PreviousSibling)
        {
            i++;
        }

        return i;
    }

    public static bool IsDescendant(MutableNode x, MutableNode ancestor)
    {
        for (MutableNode p = x.Parent; !p.IsNull; p = p.Parent)
        {
            if (p == ancestor)
            {
                return true;
            }
        }

        return false;
    }
}
