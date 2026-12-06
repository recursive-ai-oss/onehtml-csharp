using System;
using System.Collections.Generic;
using System.Text;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>The HTML fragment serialization algorithm (HTML 13.3), written without recursion.</summary>
internal static class HtmlSerializer
{
    // A serialization writes into one builder and keeps one work list, and neither is needed again once the string is made. They are kept per
    // thread between calls (a call takes them out, so a nested call would simply make its own), which makes serializing a small subtree
    // allocate little more than the result. A builder that grew past the cap is dropped instead of kept.
    private const int KeepChars = 1 << 16;

    [ThreadStatic]
    private static StringBuilder? t_builder;

    [ThreadStatic]
    private static List<int>? t_stack;

    public static StringBuilder RentBuilder()
    {
        StringBuilder sb = t_builder ?? new StringBuilder();
        t_builder = null;
        return sb.Clear();
    }

    public static string ReturnBuilder(StringBuilder sb)
    {
        string result = sb.ToString();
        if (sb.Capacity <= KeepChars)
        {
            t_builder = sb;
        }

        return result;
    }

    public static void WriteChildren(Document doc, int node, bool scripting, StringBuilder sb, SerializeOptions? options = null)
    {
        Arena a = doc.Arena;
        if (IsVoid(doc, node))
        {
            return;
        }

        Walk(doc, a, ChildrenHolder(a, node), scripting, sb, options);
    }

    public static void WriteNode(Document doc, int node, bool scripting, StringBuilder sb, SerializeOptions? options = null)
    {
        Arena a = doc.Arena;
        switch ((NodeKind)a.Kind[node])
        {
            case NodeKind.Document:
            case NodeKind.DocumentFragment:
                Walk(doc, a, node, scripting, sb, options);
                break;
            case NodeKind.Element:
                WriteOpen(doc, a, node, sb);
                if (!IsVoid(doc, node))
                {
                    Walk(doc, a, ChildrenHolder(a, node), scripting, sb, options);
                    WriteClose(doc, a, node, sb);
                }

                break;
            default:
                WriteLeaf(doc, a, node, scripting, sb);
                break;
        }
    }

    // A template serializes its content; everything else its own children.
    private static int ChildrenHolder(Arena a, int node) =>
        a.Kind[node] == (byte)NodeKind.Element && a.Ns[node] == (byte)ElementNamespace.Html && a.Name[node] == N.Template && a.Aux[node] >= 0
            ? a.Aux[node]
            : node;

    // HTML 13.3: a host's shadow root is written first, as a template, when the options ask for it. Returns the root or -1.
    private static int RootToWrite(Arena a, int holder, SerializeOptions? options)
    {
        if (options is null || (!options.SerializableShadowRoots && options.ShadowRoots is null) || a.Kind[holder] != (byte)NodeKind.Element)
        {
            return -1;
        }

        int root = a.Aux[holder];
        if (root < 0 || a.Kind[root] != (byte)NodeKind.ShadowRoot)
        {
            return -1;
        }

        if (options.SerializableShadowRoots && (a.DataOff[root] & ShadowBits.Serializable) != 0)
        {
            return root;
        }

        if (options.ShadowRoots is { } list)
        {
            foreach (Node n in list)
            {
                if (n.Index == root && !n.IsNull && ReferenceEquals(n.Document!.Arena, a))
                {
                    return root;
                }
            }
        }

        return -1;
    }

    private static void WriteRootOpen(Document doc, Arena a, int root, StringBuilder sb)
    {
        int bits = a.DataOff[root];
        sb.Append("<template shadowrootmode=\"").Append((bits & ShadowBits.Closed) != 0 ? "closed" : "open").Append('"');
        if ((bits & ShadowBits.DelegatesFocus) != 0)
        {
            sb.Append(" shadowrootdelegatesfocus=\"\"");
        }

        if ((bits & ShadowBits.Serializable) != 0)
        {
            sb.Append(" shadowrootserializable=\"\"");
        }

        if ((bits & ShadowBits.Manual) != 0)
        {
            sb.Append(" shadowrootslotassignment=\"manual\"");
        }

        if ((bits & ShadowBits.Clonable) != 0)
        {
            sb.Append(" shadowrootclonable=\"\"");
        }

        if (doc.CustomFacts?.EmitsRegistryAttribute(root) == true)
        {
            sb.Append(" shadowrootcustomelementregistry=\"\"");
        }

        // DOM serialize a shadow root: shadowrootreferencetarget follows shadowrootclonable; present-but-empty is written as an empty value.
        if (a.RefTargetOf(root) is { } referenceTarget)
        {
            sb.Append(" shadowrootreferencetarget=\"");
            Escape(referenceTarget, attributeMode: true, sb);
            sb.Append('"');
        }

        // The authored shadowrootadoptedstylesheets value is written back as given; script-adopted sheets have no specifier and are not written.
        if (a.AdoptedSpecsOf(root) is { } adoptedSpecs)
        {
            sb.Append(" shadowrootadoptedstylesheets=\"");
            Escape(adoptedSpecs, attributeMode: true, sb);
            sb.Append('"');
        }

        sb.Append('>');
    }

    // The frames are element nodes, or the complement of a host (~host) while its shadow root template is being written.
    private static void Walk(Document doc, Arena a, int holder, bool scripting, StringBuilder sb, SerializeOptions? options)
    {
        List<int> stack = t_stack ?? [];
        t_stack = null;
        stack.Clear();
        WalkCore(doc, a, holder, scripting, sb, options, stack);
        t_stack = stack;
    }

    private static void WalkCore(Document doc, Arena a, int holder, bool scripting, StringBuilder sb, SerializeOptions? options, List<int> stack)
    {
        int cur;
        int firstRoot = RootToWrite(a, holder, options);
        if (firstRoot >= 0)
        {
            WriteRootOpen(doc, a, firstRoot, sb);
            stack.Add(~holder);
            cur = a.First[firstRoot];
        }
        else
        {
            cur = a.First[holder];
        }

        while (true)
        {
            if (cur >= 0)
            {
                if (a.Kind[cur] == (byte)NodeKind.Element)
                {
                    WriteOpen(doc, a, cur, sb);
                    if (!IsVoid(doc, cur))
                    {
                        stack.Add(cur);
                        int h = ChildrenHolder(a, cur);
                        int root = RootToWrite(a, h, options);
                        if (root >= 0)
                        {
                            WriteRootOpen(doc, a, root, sb);
                            stack.Add(~h);
                            cur = a.First[root];
                        }
                        else
                        {
                            cur = a.First[h];
                        }

                        continue;
                    }
                }
                else
                {
                    WriteLeaf(doc, a, cur, scripting, sb);
                }

                cur = a.Next[cur];
            }
            else
            {
                if (stack.Count == 0)
                {
                    return;
                }

                int top = stack[^1];
                stack.RemoveAt(stack.Count - 1);
                if (top < 0)
                {
                    // The shadow root template ends; the host's own children follow.
                    sb.Append("</template>");
                    cur = a.First[~top];
                    continue;
                }

                WriteClose(doc, a, top, sb);
                cur = a.Next[top];
            }
        }
    }

    private static void WriteOpen(Document doc, Arena a, int e, StringBuilder sb)
    {
        sb.Append('<');
        AppendElementName(doc, a, e, sb);
        if (doc.CustomFacts is { } facts)
        {
            // HTML 13.3: the is value of an element created with one, and the boundary of a null or scoped custom element registry.
            if (facts.IsValueOf(e) is { } isValue)
            {
                sb.Append(" is=\"");
                Escape(isValue, attributeMode: true, sb);
                sb.Append('"');
            }

            if (facts.EmitsRegistryAttribute(e))
            {
                sb.Append(" customelementregistry=\"\"");
            }
        }

        int start = a.AttrStart[e];
        for (int i = 0; i < a.AttrCount[e]; i++)
        {
            int at = start + i;
            sb.Append(' ');
            int nsBits = (a.AFlags[at] & AF.NsMask) >> AF.NsShift;
            string local = doc.Names.NameOf(a.AName[at]);
            if ((a.AFlags[at] & AF.Ext) != 0)
            {
                // HTML 13.3: an attribute in any other namespace is written with its qualified name.
                nsBits = 0;
                int pfx = a.AttrPrefix![at];
                if (pfx != 0)
                {
                    sb.Append(doc.Names.NameOf(pfx - 1)).Append(':');
                }
            }

            switch ((AttributeNamespace)nsBits)
            {
                case AttributeNamespace.XLink:
                    sb.Append("xlink:");
                    break;
                case AttributeNamespace.Xml:
                    sb.Append("xml:");
                    break;
                case AttributeNamespace.Xmlns:
                    if (local != "xmlns")
                    {
                        sb.Append("xmlns:");
                    }

                    break;
                default:
                    break;
            }

            sb.Append(local).Append("=\"");
            ReadOnlySpan<char> value = (a.AFlags[at] & AF.ValueSide) != 0
                ? a.Side.AsSpan(a.AValOff[at], a.AValLen[at])
                : doc.Source.Text.AsSpan(a.AValOff[at], a.AValLen[at]);
            Escape(value, attributeMode: true, sb);
            sb.Append('"');
        }

        sb.Append('>');
    }

    private static void WriteClose(Document doc, Arena a, int e, StringBuilder sb)
    {
        sb.Append("</");
        AppendElementName(doc, a, e, sb);
        sb.Append('>');
    }

    // HTML 13.3 step "If current node is an element in the HTML namespace, the MathML namespace, or the SVG namespace, then let tagname be
    // current node's local name. Otherwise, let tagname be current node's qualified name."
    private static void AppendElementName(Document doc, Arena a, int e, StringBuilder sb)
    {
        if (a.Ns[e] == (byte)ElementNamespace.Other && a.NodePrefix is { } pf && pf[e] != 0)
        {
            sb.Append(doc.Names.NameOf(pf[e] - 1)).Append(':');
        }

        sb.Append(doc.Names.NameOf(a.Name[e]));
    }

    private static void WriteLeaf(Document doc, Arena a, int n, bool scripting, StringBuilder sb)
    {
        ReadOnlySpan<char> data = (a.Flags[n] & F.DataSide) != 0
            ? a.Side.AsSpan(a.DataOff[n], a.DataLen[n])
            : doc.Source.Text.AsSpan(a.DataOff[n], a.DataLen[n]);
        switch ((NodeKind)a.Kind[n])
        {
            case NodeKind.Text:
                if (ParentIsRawText(a, n, scripting))
                {
                    sb.Append(data);
                }
                else
                {
                    Escape(data, attributeMode: false, sb);
                }

                break;
            case NodeKind.Comment:
                sb.Append("<!--").Append(data).Append("-->");
                break;
            case NodeKind.ProcessingInstruction:
                sb.Append("<?").Append(doc.Names.NameOf(a.Name[n])).Append(' ').Append(data).Append("?>");
                break;
            case NodeKind.DocumentType:
                sb.Append("<!DOCTYPE ").Append(doc.Names.NameOf(a.Name[n])).Append('>');
                break;
            default:
                break;
        }
    }

    private static bool ParentIsRawText(Arena a, int text, bool scripting)
    {
        int p = a.Parent[text];
        if (p < 0 || a.Kind[p] != (byte)NodeKind.Element || a.Ns[p] != (byte)ElementNamespace.Html)
        {
            return false;
        }

        int name = a.Name[p];
        return name is N.Style or N.Script or N.Xmp or N.Iframe or N.Noembed or N.Noframes or N.Plaintext
            || (name == N.Noscript && scripting);
    }

    private static bool IsVoid(Document doc, int node)
    {
        Arena a = doc.Arena;
        if (a.Kind[node] != (byte)NodeKind.Element || a.Ns[node] != (byte)ElementNamespace.Html)
        {
            return false;
        }

        return a.Name[node] is N.Area or N.Base or N.Basefont or N.Bgsound or N.Br or N.Col or N.Embed or N.Frame or N.Hr
            or N.Img or N.Input or N.Keygen or N.Link or N.Meta or N.Param or N.Source or N.Track or N.Wbr;
    }

    private static void Escape(ReadOnlySpan<char> s, bool attributeMode, StringBuilder sb)
    {
        int from = 0;
        for (int i = 0; i < s.Length; i++)
        {
            string? rep = s[i] switch
            {
                '&' => "&amp;",
                '\u00A0' => "&nbsp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' when attributeMode => "&quot;",
                _ => null,
            };
            if (rep is not null)
            {
                sb.Append(s[from..i]).Append(rep);
                from = i + 1;
            }
        }

        sb.Append(s[from..]);
    }
}
