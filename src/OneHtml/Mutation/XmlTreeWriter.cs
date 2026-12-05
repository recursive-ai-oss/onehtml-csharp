using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// DOM Parsing and Serialization 5.2.1 "XML serialization", over the mutable tree. The namespace prefix map is one table whose additions are
// undone when an element is left, which is what copying the map for every element comes to, without the copies. Elements are walked with an
// explicit stack, so the depth of the tree is not the depth of the call stack.
internal sealed class XmlTreeWriter
{
    private struct Frame
    {
        public MutableNode Cursor;
        public string? QualifiedName; // null for a document or a fragment, which have no end tag
        public string? InheritedNs;
        public int Mark;
    }

    private static readonly string[] s_voidNames =
    [
        "area", "base", "basefont", "bgsound", "br", "col", "embed", "frame", "hr", "img", "input", "keygen", "link", "menuitem", "meta", "param", "source", "track", "wbr",
    ];

    private readonly bool _wf;
    private readonly StringBuilder _sb = new();
    private readonly Dictionary<string, List<string>> _map = new(StringComparer.Ordinal);
    private readonly List<(string Ns, bool Created)> _log = [];
    private readonly List<Frame> _stack = [];
    private int _prefixIndex = 1;

    private XmlTreeWriter(bool requireWellFormed)
    {
        _wf = requireWellFormed;
        AddPrefix(XmlNames.Xml, "xml");
    }

    /// <summary>"Produce an XML serialization" of <paramref name="node"/> (the node itself).</summary>
    public static string Serialize(MutableNode node, bool requireWellFormed)
    {
        var w = new XmlTreeWriter(requireWellFormed);
        w.Run(node, false);
        return w._sb.ToString();
    }

    /// <summary>The XML serialization of the children of <paramref name="node"/>, in the context of the namespace the node is in (HTML 14.3).</summary>
    public static string SerializeChildren(MutableNode node, bool requireWellFormed)
    {
        var w = new XmlTreeWriter(requireWellFormed);
        w.Run(node, true);
        return w._sb.ToString();
    }

    private static DomException Invalid(string why) => new(DomExceptionKind.InvalidStateError, "The tree cannot be serialized as well-formed XML: " + why);

    private static string Key(string? ns) => ns ?? string.Empty;

    private void AddPrefix(string? ns, string prefix)
    {
        string k = Key(ns);
        if (_map.TryGetValue(k, out List<string>? list))
        {
            list.Add(prefix);
            _log.Add((k, false));
        }
        else
        {
            _map[k] = [prefix];
            _log.Add((k, true));
        }
    }

    private void Undo(int mark)
    {
        for (int i = _log.Count - 1; i >= mark; i--)
        {
            (string ns, bool created) = _log[i];
            List<string> list = _map[ns];
            if (created)
            {
                _map.Remove(ns);
            }
            else
            {
                list.RemoveAt(list.Count - 1);
            }
        }

        _log.RemoveRange(mark, _log.Count - mark);
    }

    private string? Preferred(string? preferred, string? ns)
    {
        if (!_map.TryGetValue(Key(ns), out List<string>? candidates))
        {
            return null;
        }

        if (preferred is not null && candidates.Contains(preferred))
        {
            return preferred;
        }

        return candidates[^1];
    }

    private bool PrefixFound(string prefix, string? ns) => _map.TryGetValue(Key(ns), out List<string>? c) && c.Contains(prefix);

    private string GeneratePrefix(string? ns)
    {
        string p = "ns" + _prefixIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _prefixIndex++;
        AddPrefix(ns, p);
        return p;
    }

    private void Run(MutableNode root, bool childrenOnly)
    {
        if (childrenOnly)
        {
            MutableNode source = ChildSource(root);
            _stack.Add(new Frame { Cursor = source.IsNull ? default : source.FirstChild, QualifiedName = null, InheritedNs = null, Mark = _log.Count });
        }
        else
        {
            Visit(root, null);
        }

        while (_stack.Count > 0)
        {
            int top = _stack.Count - 1;
            Frame f = _stack[top];
            if (f.Cursor.IsNull)
            {
                if (f.QualifiedName is not null)
                {
                    _sb.Append("</").Append(f.QualifiedName).Append('>');
                }

                Undo(f.Mark);
                _stack.RemoveAt(top);
                continue;
            }

            MutableNode n = f.Cursor;
            f.Cursor = n.NextSibling;
            _stack[top] = f;
            Visit(n, f.InheritedNs);
        }
    }

    // The children of a template element are the children of its template contents (HTML 14.3).
    private static MutableNode ChildSource(MutableNode n)
    {
        if (n.Kind == NodeKind.Element && n.Namespace == ElementNamespace.Html && n.LocalName == "template" && !n.TemplateContent.IsNull)
        {
            return n.TemplateContent;
        }

        return n;
    }

    private void Visit(MutableNode node, string? ns)
    {
        switch (node.Kind)
        {
            case NodeKind.Element:
                StartElement(node, ns);
                break;
            case NodeKind.Document:
                if (_wf && node.Document!.DocumentElement.IsNull)
                {
                    throw Invalid("the document has no document element");
                }

                _stack.Add(new Frame { Cursor = node.FirstChild, InheritedNs = ns, Mark = _log.Count });
                break;
            case NodeKind.DocumentFragment:
            case NodeKind.ShadowRoot:
                _stack.Add(new Frame { Cursor = node.FirstChild, InheritedNs = ns, Mark = _log.Count });
                break;
            case NodeKind.Comment:
                string cd = node.Data;
                if (_wf && (!AllXmlChars(cd) || cd.Contains("--", StringComparison.Ordinal) || cd.EndsWith('-')))
                {
                    throw Invalid("a comment is not well-formed");
                }

                _sb.Append("<!--").Append(cd).Append("-->");
                break;
            case NodeKind.Text:
                string td = node.Data;
                if (node.IsCDataSection)
                {
                    if (_wf && (!AllXmlChars(td) || td.Contains("]]>", StringComparison.Ordinal)))
                    {
                        throw Invalid("a CDATA section is not well-formed");
                    }

                    _sb.Append("<![CDATA[").Append(td).Append("]]>");
                    break;
                }

                if (_wf && !AllXmlChars(td))
                {
                    throw Invalid("text has a character XML cannot hold");
                }

                EscapeText(td);
                break;
            case NodeKind.DocumentType:
                WriteDoctype(node);
                break;
            case NodeKind.ProcessingInstruction:
                string target = node.NodeName;
                string data = node.Data;
                if (_wf && (target.Contains(':', StringComparison.Ordinal) || string.Equals(target, "xml", StringComparison.OrdinalIgnoreCase)))
                {
                    throw Invalid("a processing instruction target is not allowed");
                }

                if (_wf && (!AllXmlChars(data) || data.Contains("?>", StringComparison.Ordinal)))
                {
                    throw Invalid("processing instruction data is not well-formed");
                }

                _sb.Append("<?").Append(target).Append(' ').Append(data).Append("?>");
                break;
        }
    }

    private static bool AllXmlChars(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c >= 0x20)
            {
                if (c is '\uFFFE' or '\uFFFF')
                {
                    return false;
                }

                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    i++;
                }
                else if (char.IsSurrogate(c))
                {
                    return false;
                }
            }
            else if (c is not ('\t' or '\n' or '\r'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AllPubidChars(string s)
    {
        foreach (char c in s)
        {
            bool ok = c is ' ' or '\n' or '\r' or (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') || "-'()+,./:=?;!*#@$_%".Contains(c, StringComparison.Ordinal);
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    private void EscapeText(string s)
    {
        foreach (char c in s)
        {
            switch (c)
            {
                case '&':
                    _sb.Append("&amp;");
                    break;
                case '<':
                    _sb.Append("&lt;");
                    break;
                case '>':
                    _sb.Append("&gt;");
                    break;
                default:
                    _sb.Append(c);
                    break;
            }
        }
    }

    // "Serializing an attribute value" (5.2.1.1.3), with the tab, line feed and carriage return written as references so that they read back.
    private void AppendAttrValue(string? value)
    {
        if (value is null)
        {
            return;
        }

        if (_wf && !AllXmlChars(value))
        {
            throw Invalid("an attribute value has a character XML cannot hold");
        }

        foreach (char c in value)
        {
            switch (c)
            {
                case '&':
                    _sb.Append("&amp;");
                    break;
                case '"':
                    _sb.Append("&quot;");
                    break;
                case '<':
                    _sb.Append("&lt;");
                    break;
                case '>':
                    _sb.Append("&gt;");
                    break;
                case '\t':
                    _sb.Append("&#9;");
                    break;
                case '\n':
                    _sb.Append("&#xA;");
                    break;
                case '\r':
                    _sb.Append("&#xD;");
                    break;
                default:
                    _sb.Append(c);
                    break;
            }
        }
    }

    private void WriteDoctype(MutableNode node)
    {
        string pub = node.PublicId;
        string sys = node.SystemId;
        if (_wf && (!AllPubidChars(pub) || !AllXmlChars(sys) || (sys.Contains('"', StringComparison.Ordinal) && sys.Contains('\'', StringComparison.Ordinal))))
        {
            throw Invalid("a doctype identifier is not well-formed");
        }

        _sb.Append("<!DOCTYPE ").Append(node.NodeName);
        if (pub.Length > 0)
        {
            _sb.Append(" PUBLIC ");
            AppendId(pub);
        }

        if (sys.Length > 0)
        {
            if (pub.Length == 0)
            {
                _sb.Append(" SYSTEM");
            }

            _sb.Append(' ');
            AppendId(sys);
        }

        _sb.Append('>');
    }

    private void AppendId(string id)
    {
        // Browsers always write double quotes, even around an identifier that holds one, and the WPT serialization tests expect that. A
        // serialization that must be well-formed switches to single quotes there, which is what DOM Parsing asks and reads back.
        char q = _wf && id.Contains('"', StringComparison.Ordinal) ? '\'' : '"';
        _sb.Append(q).Append(id).Append(q);
    }

    // ---- elements ----

    private void StartElement(MutableNode node, string? inherited)
    {
        string local = node.LocalName;
        if (_wf && (local.Contains(':', StringComparison.Ordinal) || !XmlNames.IsName(local)))
        {
            throw Invalid("an element name is not an XML name");
        }

        int mark = _log.Count;
        _sb.Append('<');
        string qname;
        bool ignoreDefaultDeclaration = false;
        var localPrefixes = new Dictionary<string, string>(StringComparer.Ordinal);
        string? localDefault = RecordNamespaces(node, localPrefixes);
        string? ns = node.NamespaceUri;
        string? inheritedForChildren = inherited;
        if (string.Equals(inherited, ns, StringComparison.Ordinal))
        {
            // A default declaration is redundant here, except where a prefix is bound to the empty namespace: browsers keep
            // xmlns="" beside such a declaration, and the specification does not say.
            if (localDefault is not null && !(ns is null && _map.ContainsKey(string.Empty)))
            {
                ignoreDefaultDeclaration = true;
            }

            qname = ns == XmlNames.Xml ? "xml:" + local : local;
            _sb.Append(qname);
        }
        else
        {
            string? prefix = node.Prefix;
            string? candidate = Preferred(prefix, ns);
            if (prefix == "xmlns")
            {
                if (_wf)
                {
                    throw Invalid("an element has the prefix xmlns");
                }

                candidate = prefix;
            }

            if (candidate is not null)
            {
                qname = candidate + ":" + local;
                if (localDefault is not null && localDefault != XmlNames.Xml)
                {
                    inheritedForChildren = localDefault.Length == 0 ? null : localDefault;
                }

                _sb.Append(qname);
            }
            else if (prefix is not null)
            {
                if (localPrefixes.ContainsKey(prefix))
                {
                    prefix = GeneratePrefix(ns);
                }

                AddPrefix(ns, prefix);
                qname = prefix + ":" + local;
                _sb.Append(qname).Append(" xmlns:").Append(prefix).Append("=\"");
                AppendAttrValue(ns);
                _sb.Append('"');
                if (localDefault is not null)
                {
                    inheritedForChildren = localDefault.Length == 0 ? null : localDefault;
                }
            }
            else if (localDefault is null || localDefault != Key(ns))
            {
                ignoreDefaultDeclaration = true;
                qname = local;
                inheritedForChildren = ns;
                _sb.Append(qname).Append(" xmlns=\"");
                AppendAttrValue(ns);
                _sb.Append('"');
            }
            else
            {
                qname = local;
                inheritedForChildren = ns;
                _sb.Append(qname);
            }
        }

        WriteAttributes(node, localPrefixes, ignoreDefaultDeclaration);
        bool htmlNs = ns == XmlNames.Html;
        MutableNode source = ChildSource(node);
        bool noChildren = node.FirstChild.IsNull;
        if (htmlNs && noChildren && Array.IndexOf(s_voidNames, local) >= 0)
        {
            _sb.Append(" />");
            Undo(mark);
            return;
        }

        if (!htmlNs && noChildren)
        {
            _sb.Append("/>");
            Undo(mark);
            return;
        }

        _sb.Append('>');
        _stack.Add(new Frame { Cursor = source.FirstChild, QualifiedName = qname, InheritedNs = inheritedForChildren, Mark = mark });
    }

    // 5.2.1.1.1 "Recording the namespace information".
    private string? RecordNamespaces(MutableNode node, Dictionary<string, string> localPrefixes)
    {
        string? defaultValue = null;
        foreach (MutableAttr a in node.Attributes)
        {
            if (a.NamespaceUri != XmlNames.Xmlns)
            {
                continue;
            }

            if (a.Prefix is null)
            {
                defaultValue = a.Value;
                continue;
            }

            string? definition = a.Value;
            if (definition == XmlNames.Xml)
            {
                continue;
            }

            if (definition.Length == 0)
            {
                definition = null;
            }

            if (PrefixFound(a.LocalName, definition))
            {
                continue;
            }

            AddPrefix(definition, a.LocalName);
            localPrefixes[a.LocalName] = definition ?? string.Empty;
        }

        return defaultValue;
    }

    // 5.2.1.1.3 "Serializing an Element's attributes".
    private void WriteAttributes(MutableNode node, Dictionary<string, string> localPrefixes, bool ignoreDefaultDeclaration)
    {
        HashSet<(string?, string)>? seen = _wf ? new() : null;
        foreach (MutableAttr a in node.Attributes)
        {
            string? attrNs = a.NamespaceUri;
            if (attrNs is null && a.LocalName == "xmlns")
            {
                // An attribute named xmlns in no namespace is not a declaration; written, it would read back as one that may disagree with the
                // element's namespace, so it is left out (and is an error when the output must be well-formed).
                if (_wf)
                {
                    throw Invalid("an attribute is named xmlns but is not in the XMLNS namespace");
                }

                continue;
            }

            if (seen is not null && !seen.Add((attrNs, a.LocalName)))
            {
                throw Invalid("an element has two attributes with the same name and namespace");
            }

            string? candidate = null;
            if (attrNs is not null)
            {
                string? prefix = a.Prefix;
                candidate = Preferred(prefix, attrNs);
                if (attrNs == XmlNames.Xmlns)
                {
                    if (a.Value == XmlNames.Xml)
                    {
                        continue;
                    }

                    if (prefix is null && ignoreDefaultDeclaration)
                    {
                        continue;
                    }

                    if (prefix is not null && (!localPrefixes.TryGetValue(a.LocalName, out string? lp) || lp != a.Value) && PrefixFound(a.LocalName, a.Value))
                    {
                        continue;
                    }

                    if (_wf && a.Value == XmlNames.Xmlns)
                    {
                        throw Invalid("an attribute declares the XMLNS namespace");
                    }

                    if (_wf && a.Value.Length == 0 && prefix is not null)
                    {
                        throw Invalid("a prefix declaration is empty");
                    }

                    if (prefix == "xmlns")
                    {
                        candidate = "xmlns";
                    }
                }
                else if (candidate is null)
                {
                    // An attribute's own prefix is kept only where no prefix but xml is in scope; any declaration in scope could clash with it,
                    // so a fresh one is made, which is what the WPT serialization tests expect.
                    if (prefix is not null && !localPrefixes.ContainsKey(prefix) && _map.Count == 1)
                    {
                        candidate = prefix;
                    }
                    else
                    {
                        candidate = GeneratePrefix(attrNs);
                    }

                    AddPrefix(attrNs, candidate);
                    localPrefixes[candidate] = attrNs;
                    _sb.Append(" xmlns:").Append(candidate).Append("=\"");
                    AppendAttrValue(attrNs);
                    _sb.Append('"');
                }
            }

            _sb.Append(' ');
            if (candidate is not null)
            {
                _sb.Append(candidate).Append(':');
            }

            if (_wf && (a.LocalName.Contains(':', StringComparison.Ordinal) || !XmlNames.IsName(a.LocalName) || (a.LocalName == "xmlns" && attrNs is null)))
            {
                throw Invalid("an attribute name is not well-formed");
            }

            _sb.Append(a.LocalName).Append("=\"");
            AppendAttrValue(a.Value);
            _sb.Append('"');
        }
    }
}
