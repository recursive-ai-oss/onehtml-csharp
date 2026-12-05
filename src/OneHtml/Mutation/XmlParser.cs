using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>Where and why XML text was not well-formed (XML 1.0 and Namespaces in XML 1.0).</summary>
/// <param name="Message">A short description of the first error.</param>
/// <param name="Line">The 1-based line of the error, counting line feeds after line-end normalization.</param>
/// <param name="Column">The 1-based column in UTF-16 code units.</param>
/// <param name="Offset">The 0-based offset in the normalized input (CR LF and lone CR read as one line feed; lone surrogates as U+FFFD).</param>
public sealed record XmlParseError(string Message, int Line, int Column, int Offset);

// An XML 1.0 (Fifth Edition) parser with Namespaces in XML 1.0, written for the HTML Standard's "Parsing XML documents" (HTML 14.2): it builds the
// DOM of a MutableDocument as it reads. It is not validating and never reads anything outside the text it is given: an external subset or an
// external entity is not loaded (HTML 14.2 lets the eleven XHTML public identifiers name the HTML named character references instead).
// Nothing recurses on the input: open elements, entity replacement text and the namespace scope are explicit stacks, and every size is
// bounded by MutableDocumentOptions before the work it guards. A well-formedness error is a private exception caught by the caller, which
// builds the error document.
internal sealed class XmlParser
{
    private sealed class Failure(string message, int offset) : Exception(message)
    {
        public int Offset { get; } = offset;
    }

    private struct Open
    {
        public MutableNode Node;
        public MutableNode Target;
        public string QName;
        public int BindMark;
    }

    private struct Binding
    {
        public string Prefix;
        public string Uri;
        public int Prev;
    }

    private struct Saved
    {
        public string Text;
        public int Pos;
        public int Depth;
        public string? Name;
    }

    private static readonly string[] s_htmlDtdIds =
    [
        "-//W3C//DTD XHTML 1.0 Transitional//EN",
        "-//W3C//DTD XHTML 1.1//EN",
        "-//W3C//DTD XHTML 1.0 Strict//EN",
        "-//W3C//DTD XHTML 1.0 Frameset//EN",
        "-//W3C//DTD XHTML Basic 1.0//EN",
        "-//W3C//DTD XHTML 1.1 plus MathML 2.0//EN",
        "-//W3C//DTD XHTML 1.1 plus MathML 2.0 plus SVG 1.1//EN",
        "-//W3C//DTD MathML 2.0//EN",
        "-//WAPFORUM//DTD XHTML Mobile 1.0//EN",
        "-//WAPFORUM//DTD XHTML Mobile 1.1//EN",
        "-//WAPFORUM//DTD XHTML Mobile 1.2//EN",
    ];

    private readonly MutableDocument _d;
    private readonly MutableDocumentOptions _opt;
    private readonly string _input;

    // The text being read: the input, or the replacement text of the entity reference being expanded.
    private string _t;
    private int _p;
    private int _curDepth;
    private string? _curName;
    private int _outerOffset;
    private readonly List<Saved> _frames = [];
    private readonly HashSet<string> _active = new(StringComparer.Ordinal);
    private long _expanded;

    private readonly List<Open> _open = [];
    private readonly List<Binding> _bind = [];
    private readonly Dictionary<string, int> _bindHead = new(StringComparer.Ordinal);
    private readonly StringBuilder _text = new();
    private readonly StringBuilder _scratch = new();
    private readonly List<(string Name, string Value)> _attrs = [];
    private readonly HashSet<string> _attrNames = new(StringComparer.Ordinal);

    private Dictionary<string, string?>? _entities;
    private int _dtd; // 0 none or internal subset only, 1 an XHTML public identifier, 2 another external subset
    private bool _standalone;
    private readonly MutableNode _fragmentContext;
    private readonly bool _fragment;

    private XmlParser(MutableDocument document, string normalized, MutableNode fragmentContext, bool fragment)
    {
        _d = document;
        _opt = document.Options;
        _input = normalized;
        _t = normalized;
        _fragmentContext = fragmentContext;
        _fragment = fragment;
    }

    /// <summary>
    /// HTML 14.2: reads <paramref name="text"/> into the empty XML document <paramref name="document"/>. Returns null when it is well-formed
    /// (HTML 14.2 and XML 1.0 §2.1 with Namespaces in XML), otherwise the first error; the document is then partly built and must be discarded.
    /// </summary>
    public static XmlParseError? Parse(MutableDocument document, string text)
    {
        string normalized = Normalize(text);
        var p = new XmlParser(document, normalized, default, false);
        try
        {
            p.ParseDocument();
            return null;
        }
        catch (Failure f)
        {
            return p.ErrorAt(f.Message, f.Offset);
        }
    }

    /// <summary>
    /// HTML 14.4 "XML fragment parsing": parses <paramref name="text"/> as the content of the element <paramref name="context"/> into
    /// <paramref name="fragment"/>, declaring the namespace prefixes in scope on the context. Returns null when it is well-formed.
    /// </summary>
    public static XmlParseError? ParseFragment(MutableDocument document, MutableNode context, MutableNode fragment, string text)
    {
        string normalized = Normalize(text);
        var p = new XmlParser(document, normalized, context, true);
        try
        {
            p.ParseFragmentContent(fragment);
            return null;
        }
        catch (Failure f)
        {
            return p.ErrorAt(f.Message, f.Offset);
        }
    }

    private XmlParseError ErrorAt(string message, int offset)
    {
        offset = Math.Clamp(offset, 0, _input.Length);
        int line = 1;
        int lastBreak = -1;
        for (int i = 0; i < offset; i++)
        {
            if (_input[i] == '\n')
            {
                line++;
                lastBreak = i;
            }
        }

        return new XmlParseError(message, line, offset - lastBreak, offset);
    }

    // XML 1.0 2.11 line-end normalization (CR LF and a lone CR become LF), and a lone surrogate, which no XML Char can be, reads as U+FFFD the
    // way text that reached a parser as UTF-8 would.
    internal static string Normalize(string s)
    {
        bool need = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\r' || (char.IsSurrogate(c) && !(char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) && !(char.IsLowSurrogate(c) && i > 0 && char.IsHighSurrogate(s[i - 1]))))
            {
                need = true;
                break;
            }
        }

        if (!need)
        {
            return s;
        }

        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\r')
            {
                sb.Append('\n');
                if (i + 1 < s.Length && s[i + 1] == '\n')
                {
                    i++;
                }
            }
            else if (char.IsHighSurrogate(c))
            {
                if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    sb.Append(c).Append(s[i + 1]);
                    i++;
                }
                else
                {
                    sb.Append('\uFFFD');
                }
            }
            else
            {
                sb.Append(char.IsLowSurrogate(c) ? '\uFFFD' : c);
            }
        }

        return sb.ToString();
    }

    // ---- errors and primitives ----

    private int Where => _frames.Count == 0 ? _p : _outerOffset;

    private Failure Fail(string message) => new(message, Where);

    private static DomException Limit(string what) => new(DomExceptionKind.LimitExceeded, what + " would be exceeded.");

    private static bool IsS(char c) => c is ' ' or '\t' or '\n';

    private static bool IsXmlChar(char c) => c >= 0x20 ? (c <= 0xD7FF || (c >= 0xE000 && c <= 0xFFFD) || char.IsSurrogate(c)) : c is '\t' or '\n';

    private bool StartsWith(string literal) => string.CompareOrdinal(_t, _p, literal, 0, literal.Length) == 0;

    private bool SkipS()
    {
        int start = _p;
        while (_p < _t.Length && IsS(_t[_p]))
        {
            _p++;
        }

        return _p > start;
    }

    private void CheckChars(ReadOnlySpan<char> s, int offsetInText)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (!IsXmlChar(s[i]))
            {
                throw new Failure("PCDATA invalid Char value " + (int)s[i], _frames.Count == 0 ? offsetInText + i : _outerOffset);
            }
        }
    }

    private void Expect(char c, string message)
    {
        if (_p >= _t.Length || _t[_p] != c)
        {
            throw Fail(message);
        }

        _p++;
    }

    // XML 1.0 Name; Namespaces in XML splits it into NCNames later.
    private string ReadName()
    {
        int start = _p;
        int i = _p;
        while (i < _t.Length)
        {
            char c = _t[i];
            int cp = c;
            int w = 1;
            if (char.IsHighSurrogate(c) && i + 1 < _t.Length && char.IsLowSurrogate(_t[i + 1]))
            {
                cp = char.ConvertToUtf32(c, _t[i + 1]);
                w = 2;
            }

            if (i == start ? !XmlNames.IsNameStart(cp) : !XmlNames.IsNameChar(cp))
            {
                break;
            }

            i += w;
        }

        if (i == start)
        {
            throw Fail(i < _t.Length ? "StartTag: invalid element name" : "Premature end of data");
        }

        _p = i;
        return _t.Substring(start, i - start);
    }

    private static bool IsNcName(string s)
    {
        return s.Length > 0 && s.IndexOf(':', StringComparison.Ordinal) < 0 && XmlNames.IsName(s);
    }

    // Namespaces in XML 3: QName ::= (Prefix ':')? LocalPart, both NCNames.
    private void SplitQName(string qname, out string? prefix, out string local)
    {
        int c = qname.IndexOf(':', StringComparison.Ordinal);
        if (c < 0)
        {
            prefix = null;
            local = qname;
            return;
        }

        prefix = qname[..c];
        local = qname[(c + 1)..];
        if (!IsNcName(prefix) || !IsNcName(local))
        {
            throw Fail("Failed to parse QName '" + qname + "'");
        }
    }

    // ---- the document ----

    private void ParseDocument()
    {
        if (_p < _t.Length && _t[_p] == '\uFEFF')
        {
            _p++;
        }

        ParseXmlDecl();
        MutableNode root = _d.Root;
        bool doctype = false;
        while (true)
        {
            SkipS();
            if (_p >= _t.Length)
            {
                throw Fail(root.FirstChild.IsNull ? "Document is empty" : "Start tag expected, '<' not found");
            }

            if (_t[_p] != '<')
            {
                throw Fail("Start tag expected, '<' not found");
            }

            if (StartsWith("<!--"))
            {
                ParseComment(root);
            }
            else if (StartsWith("<?"))
            {
                ParsePi(root);
            }
            else if (StartsWith("<!DOCTYPE"))
            {
                if (doctype)
                {
                    throw Fail("Extra content at the end of the document");
                }

                doctype = true;
                ParseDoctype(root);
            }
            else if (_p + 1 < _t.Length && _t[_p + 1] != '!' && _t[_p + 1] != '/')
            {
                break;
            }
            else
            {
                throw Fail("StartTag: invalid element name");
            }
        }

        ParseStartTag();
        if (_open.Count > 0)
        {
            ParseContent();
        }

        while (true)
        {
            SkipS();
            if (_p >= _t.Length)
            {
                return;
            }

            if (StartsWith("<!--"))
            {
                ParseComment(root);
            }
            else if (StartsWith("<?"))
            {
                ParsePi(root);
            }
            else
            {
                throw Fail("Extra content at the end of the document");
            }
        }
    }

    // HTML 14.4: the context's start tag is fed first, declaring the prefixes in scope on it, so the fragment resolves them; the result is
    // the content of that element.
    private void ParseFragmentContent(MutableNode fragment)
    {
        if (_fragmentContext.Kind == NodeKind.Element)
        {
            // Every prefix in scope on the context, nearest declaration first (LookupNamespaceURI semantics).
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (MutableNode n = _fragmentContext; !n.IsNull && n.Kind == NodeKind.Element; n = n.Parent)
            {
                foreach (MutableAttr a in n.Attributes)
                {
                    if (a.Namespace == AttributeNamespace.Xmlns)
                    {
                        string p = a.Prefix is null ? string.Empty : a.LocalName;
                        if (seen.Add(p))
                        {
                            Bind(p, a.Value);
                        }
                    }
                }

                if (n.Prefix is not null && seen.Add(n.Prefix) && n.NamespaceUri is { } u)
                {
                    Bind(n.Prefix, u);
                }
                else if (n.Prefix is null && seen.Add(string.Empty))
                {
                    Bind(string.Empty, n.NamespaceUri ?? string.Empty);
                }
            }
        }

        _open.Add(new Open { Node = _fragmentContext, Target = fragment, QName = "#fragment", BindMark = 0 });
        _curDepth = 1;
        ParseContent();
    }

    // XML 1.0 2.8 XMLDecl, which only the very start of the text may hold. It makes no node; the encoding is moot for text that is already decoded.
    private void ParseXmlDecl()
    {
        if (!(StartsWith("<?xml") && _p + 5 < _t.Length && IsS(_t[_p + 5])))
        {
            return;
        }

        _p += 5;
        SkipS();
        if (!StartsWith("version"))
        {
            throw Fail("Malformed declaration expecting version");
        }

        _p += 7;
        string version = ReadPseudoValue();
        if (version.Length < 3 || version[0] != '1' || version[1] != '.')
        {
            throw Fail("Unsupported version '" + version + "'");
        }

        for (int i = 2; i < version.Length; i++)
        {
            if (version[i] is < '0' or > '9')
            {
                throw Fail("Unsupported version '" + version + "'");
            }
        }

        bool s = SkipS();
        if (s && StartsWith("encoding"))
        {
            _p += 8;
            string enc = ReadPseudoValue();
            bool ok = enc.Length > 0 && enc[0] is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');
            foreach (char c in enc)
            {
                ok &= c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-';
            }

            if (!ok)
            {
                throw Fail("Invalid encoding name");
            }

            s = SkipS();
        }

        if (s && StartsWith("standalone"))
        {
            _p += 10;
            string v = ReadPseudoValue();
            if (v is not ("yes" or "no"))
            {
                throw Fail("standalone accepts only 'yes' or 'no'");
            }

            _standalone = v == "yes";
            SkipS();
        }

        if (!StartsWith("?>"))
        {
            throw Fail("parsing XML declaration: '?>' expected");
        }

        _p += 2;
    }

    private string ReadPseudoValue()
    {
        SkipS();
        Expect('=', "Malformed declaration: '=' expected");
        SkipS();
        if (_p >= _t.Length || _t[_p] is not ('"' or '\''))
        {
            throw Fail("String not started: \" or ' expected");
        }

        char q = _t[_p++];
        int end = _t.IndexOf(q, _p);
        if (end < 0)
        {
            throw Fail("String not closed");
        }

        string v = _t[_p..end];
        _p = end + 1;
        return v;
    }

    // ---- misc constructs ----

    private MutableNode Parent => _open.Count > 0 ? _open[^1].Target : _d.Root;

    private void ParseComment(MutableNode parent)
    {
        int start = _p + 4;
        int idx = _t.IndexOf("--", start, StringComparison.Ordinal);
        if (idx < 0)
        {
            _p = _t.Length;
            throw Fail("Comment not terminated");
        }

        if (idx + 2 >= _t.Length || _t[idx + 2] != '>')
        {
            _p = idx;
            throw Fail("Double hyphen within comment");
        }

        CheckChars(_t.AsSpan(start, idx - start), start);
        FlushText();
        parent.AppendChild(_d.CreateComment(_t.Substring(start, idx - start)));
        _p = idx + 3;
    }

    private void ParsePi(MutableNode parent)
    {
        _p += 2;
        string target = ReadName();
        if (target.Length == 3 && string.Equals(target, "xml", StringComparison.OrdinalIgnoreCase))
        {
            throw Fail(target == "xml" ? "XML declaration allowed only at the start of the document" : "XML declaration allowed only at the start of the document (reserved name)");
        }

        if (target.Contains(':', StringComparison.Ordinal))
        {
            throw Fail("colons are forbidden from PI names '" + target + "'");
        }

        string data;
        if (StartsWith("?>"))
        {
            data = string.Empty;
            _p += 2;
        }
        else
        {
            if (!SkipS())
            {
                throw Fail("ParsePI: PI " + target + " space expected");
            }

            int end = _t.IndexOf("?>", _p, StringComparison.Ordinal);
            if (end < 0)
            {
                _p = _t.Length;
                throw Fail("PI " + target + " never end");
            }

            CheckChars(_t.AsSpan(_p, end - _p), _p);
            data = _t.Substring(_p, end - _p);
            _p = end + 2;
        }

        FlushText();
        parent.AppendChild(_d.CreateProcessingInstruction(target, data));
    }

    // XML 1.0 2.8: doctypedecl. The internal subset is read for its general entities; element, attribute-list and notation declarations are
    // skipped, and a parameter entity is not expanded (so a document that uses one cannot count on any entity being undeclared).
    private void ParseDoctype(MutableNode parent)
    {
        _p += 9;
        if (!SkipS())
        {
            throw Fail("Space required after 'DOCTYPE'");
        }

        string name = ReadName();
        string pub = string.Empty;
        string sys = string.Empty;
        bool external = false;
        bool hadS = SkipS();
        if (hadS && (StartsWith("SYSTEM") || StartsWith("PUBLIC")))
        {
            external = true;
            bool isPublic = _t[_p] == 'P';
            _p += 6;
            if (!SkipS())
            {
                throw Fail("Space required after '" + (isPublic ? "PUBLIC" : "SYSTEM") + "'");
            }

            if (isPublic)
            {
                pub = ReadLiteral(true);
                if (!SkipS())
                {
                    throw Fail("Space required after the Public Identifier");
                }
            }

            if (_p >= _t.Length || _t[_p] is not ('"' or '\''))
            {
                throw Fail("SystemLiteral \" or ' expected");
            }

            sys = ReadLiteral(false);
            SkipS();
        }

        if (_p < _t.Length && _t[_p] == '[')
        {
            _p++;
            ParseInternalSubset();
            SkipS();
        }

        if (_p >= _t.Length || _t[_p] != '>')
        {
            throw Fail("DOCTYPE improperly terminated");
        }

        _p++;
        if (external)
        {
            _dtd = Array.IndexOf(s_htmlDtdIds, CollapseSpace(pub)) >= 0 ? 1 : 2;
        }

        parent.AppendChild(_d.CreateDocumentType(name, pub, sys));
    }

    private static string CollapseSpace(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool pending = false;
        foreach (char c in s)
        {
            if (IsS(c))
            {
                pending = sb.Length > 0;
            }
            else
            {
                if (pending)
                {
                    sb.Append(' ');
                    pending = false;
                }

                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    private static bool IsPubidChar(char c) => c is ' ' or '\n' or '\r' or (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') || "-'()+,./:=?;!*#@$_%".Contains(c, StringComparison.Ordinal);

    // SystemLiteral or PubidLiteral at the current quote.
    private string ReadLiteral(bool pubid)
    {
        if (_p >= _t.Length || _t[_p] is not ('"' or '\''))
        {
            throw Fail((pubid ? "PubidLiteral" : "SystemLiteral") + " \" or ' expected");
        }

        char q = _t[_p++];
        int end = _t.IndexOf(q, _p);
        if (end < 0)
        {
            throw Fail("Unfinished " + (pubid ? "PubidLiteral" : "SystemLiteral"));
        }

        ReadOnlySpan<char> lit = _t.AsSpan(_p, end - _p);
        if (pubid)
        {
            foreach (char c in lit)
            {
                if (!IsPubidChar(c) || c == q)
                {
                    throw Fail("Unsafe public identifier '" + c + "'");
                }
            }
        }
        else
        {
            CheckChars(lit, _p);
        }

        string v = lit.ToString();
        _p = end + 1;
        return v;
    }

    private void ParseInternalSubset()
    {
        while (true)
        {
            SkipS();
            if (_p >= _t.Length)
            {
                throw Fail("Internal subset not terminated");
            }

            char c = _t[_p];
            if (c == ']')
            {
                _p++;
                return;
            }

            if (c == '%')
            {
                // A parameter-entity reference between declarations. It is not expanded, so what it would declare is unknown.
                _p++;
                ReadName();
                Expect(';', "ParsePEReference: expecting ';'");
                _dtd = 2;
                continue;
            }

            if (StartsWith("<!--"))
            {
                int idx = _t.IndexOf("--", _p + 4, StringComparison.Ordinal);
                if (idx < 0 || idx + 2 >= _t.Length || _t[idx + 2] != '>')
                {
                    throw Fail("Comment not terminated");
                }

                _p = idx + 3;
            }
            else if (StartsWith("<?"))
            {
                int end = _t.IndexOf("?>", _p, StringComparison.Ordinal);
                if (end < 0)
                {
                    throw Fail("PI never end");
                }

                _p = end + 2;
            }
            else if (StartsWith("<!ENTITY"))
            {
                ParseEntityDecl();
            }
            else if (StartsWith("<!ELEMENT") || StartsWith("<!ATTLIST") || StartsWith("<!NOTATION"))
            {
                SkipDeclaration();
            }
            else
            {
                throw Fail("xmlParseInternalSubset: error detected in Markup declaration");
            }
        }
    }

    // Skips to the '>' that ends a markup declaration, passing over quoted literals.
    private void SkipDeclaration()
    {
        while (_p < _t.Length)
        {
            char c = _t[_p];
            if (c == '>')
            {
                _p++;
                return;
            }

            if (c is '"' or '\'')
            {
                int end = _t.IndexOf(c, _p + 1);
                if (end < 0)
                {
                    break;
                }

                _p = end + 1;
            }
            else
            {
                _p++;
            }
        }

        throw Fail("Markup declaration not terminated");
    }

    private void ParseEntityDecl()
    {
        _p += 8;
        if (!SkipS())
        {
            throw Fail("Space required after '<!ENTITY'");
        }

        if (_p < _t.Length && _t[_p] == '%')
        {
            SkipDeclaration();
            return;
        }

        string name = ReadName();
        if (!SkipS())
        {
            throw Fail("Space required after the entity name");
        }

        _entities ??= new Dictionary<string, string?>(StringComparer.Ordinal);
        if (_p < _t.Length && _t[_p] is '"' or '\'')
        {
            string value = ReadEntityValue();
            SkipS();
            Expect('>', "EntityDecl: '>' expected");
            _entities.TryAdd(name, value);
            return;
        }

        // An external entity is recorded as declared and never read.
        SkipDeclaration();
        _entities.TryAdd(name, null);
    }

    // XML 1.0 4.5: character references are replaced when the declaration is read, general entity references are kept for when the entity is used.
    private string ReadEntityValue()
    {
        char q = _t[_p++];
        _scratch.Clear();
        while (true)
        {
            if (_p >= _t.Length)
            {
                throw Fail("EntityValue: \" expected");
            }

            char c = _t[_p];
            if (c == q)
            {
                _p++;
                break;
            }

            if (c == '%')
            {
                throw Fail("PEReferences forbidden in internal subset");
            }

            if (c == '&')
            {
                if (_p + 1 < _t.Length && _t[_p + 1] == '#')
                {
                    ReadCharRef(_scratch);
                    continue;
                }

                int start = _p;
                _p++;
                ReadName();
                Expect(';', "EntityValue: '&' forbidden except for entities references");
                _scratch.Append(_t, start, _p - start);
                continue;
            }

            if (!IsXmlChar(c))
            {
                throw Fail("Char 0x" + ((int)c).ToString("X", System.Globalization.CultureInfo.InvariantCulture) + " out of allowed range");
            }

            _scratch.Append(c);
            _p++;
            if (_scratch.Length > _opt.MaxValueLength)
            {
                throw Limit("MaxValueLength (" + _opt.MaxValueLength + ")");
            }
        }

        return _scratch.ToString();
    }

    // &#N; and &#xH; at the '&'; appends the character.
    private void ReadCharRef(StringBuilder into)
    {
        _p += 2;
        bool hex = _p < _t.Length && _t[_p] == 'x';
        if (hex)
        {
            _p++;
        }

        long v = 0;
        int digits = 0;
        while (_p < _t.Length && _t[_p] != ';')
        {
            char c = _t[_p];
            int dv = c is >= '0' and <= '9' ? c - '0' : hex && c is >= 'a' and <= 'f' ? c - 'a' + 10 : hex && c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
            if (dv < 0)
            {
                throw Fail("xmlParseCharRef: invalid decimal value");
            }

            v = Math.Min(v * (hex ? 16 : 10) + dv, 0x110000);
            digits++;
            _p++;
        }

        if (_p >= _t.Length || digits == 0)
        {
            throw Fail("xmlParseCharRef: invalid value");
        }

        _p++;
        bool valid = v is 9 or 10 or 13 || (v >= 0x20 && v <= 0xD7FF) || (v >= 0xE000 && v <= 0xFFFD) || (v >= 0x10000 && v <= 0x10FFFF);
        if (!valid)
        {
            throw Fail("xmlParseCharRef: invalid xmlChar value " + v);
        }

        if (v >= 0x10000)
        {
            into.Append(char.ConvertFromUtf32((int)v));
        }
        else
        {
            into.Append((char)v);
        }
    }

    // ---- elements ----

    private void Bind(string prefix, string uri)
    {
        int prev = _bindHead.TryGetValue(prefix, out int h) ? h : -1;
        _bind.Add(new Binding { Prefix = prefix, Uri = uri, Prev = prev });
        _bindHead[prefix] = _bind.Count - 1;
    }

    private void Unbind(int mark)
    {
        for (int i = _bind.Count - 1; i >= mark; i--)
        {
            Binding b = _bind[i];
            if (b.Prev < 0)
            {
                _bindHead.Remove(b.Prefix);
            }
            else
            {
                _bindHead[b.Prefix] = b.Prev;
            }
        }

        _bind.RemoveRange(mark, _bind.Count - mark);
    }

    private string? Resolve(string? prefix)
    {
        if (prefix == "xml")
        {
            return XmlNames.Xml;
        }

        if (_bindHead.TryGetValue(prefix ?? string.Empty, out int i))
        {
            string u = _bind[i].Uri;
            return u.Length == 0 ? null : u;
        }

        return null;
    }

    private void ParseStartTag()
    {
        _p++;
        string qname = ReadName();
        _attrs.Clear();
        _attrNames.Clear();
        bool empty = false;
        while (true)
        {
            bool space = SkipS();
            if (_p >= _t.Length)
            {
                throw Fail("Couldn't find end of Start Tag " + qname);
            }

            char c = _t[_p];
            if (c == '>')
            {
                _p++;
                break;
            }

            if (c == '/')
            {
                if (_p + 1 < _t.Length && _t[_p + 1] == '>')
                {
                    _p += 2;
                    empty = true;
                    break;
                }

                throw Fail("Couldn't find end of Start Tag " + qname);
            }

            if (!space)
            {
                throw Fail("attributes construct error");
            }

            string an = ReadName();
            SkipS();
            if (_p >= _t.Length || _t[_p] != '=')
            {
                throw Fail("Specification mandates value for attribute " + an);
            }

            _p++;
            SkipS();
            if (_p >= _t.Length || _t[_p] is not ('"' or '\''))
            {
                throw Fail("AttValue: \" or ' expected");
            }

            string value = ReadAttValue(_t[_p++]);
            if (!_attrNames.Add(an))
            {
                throw Fail("Attribute " + an + " redefined");
            }

            if (_attrs.Count >= _opt.MaxAttributesPerElement)
            {
                throw Limit("MaxAttributesPerElement (" + _opt.MaxAttributesPerElement + ")");
            }

            _attrs.Add((an, value));
        }

        if (_open.Count >= _opt.MaxDepth)
        {
            throw Limit("MaxDepth (" + _opt.MaxDepth + ")");
        }

        int mark = _bind.Count;
        foreach ((string name, string value) in _attrs)
        {
            if (name == "xmlns")
            {
                CheckDeclaration(string.Empty, value);
                Bind(string.Empty, value);
            }
            else if (name.StartsWith("xmlns:", StringComparison.Ordinal))
            {
                string p = name[6..];
                if (!IsNcName(p))
                {
                    throw Fail("Failed to parse QName '" + name + "'");
                }

                CheckDeclaration(p, value);
                if (value.Length == 0)
                {
                    throw Fail("xmlns:" + p + ": Empty XML namespace is not allowed");
                }

                Bind(p, value);
            }
        }

        SplitQName(qname, out string? prefix, out string local);
        if (prefix == "xmlns")
        {
            throw Fail("Failed to parse QName '" + qname + "'");
        }

        string? uri = Resolve(prefix);
        if (prefix is not null && uri is null)
        {
            throw Fail("Namespace prefix " + prefix + " on " + local + " is not defined");
        }

        MutableNode el = _d.XmlNewElement(uri, prefix, local);
        _attrNames.Clear();
        foreach ((string name, string value) in _attrs)
        {
            if (name == "xmlns" || name.StartsWith("xmlns:", StringComparison.Ordinal))
            {
                el.SetAttributeNS(XmlNames.Xmlns, name, value);
                continue;
            }

            SplitQName(name, out string? ap, out string alocal);
            if (ap is null)
            {
                el.SetAttributeNS(null, name, value);
                continue;
            }

            string? auri = Resolve(ap);
            if (auri is null)
            {
                throw Fail("Namespace prefix " + ap + " for " + alocal + " on " + local + " is not defined");
            }

            if (!_attrNames.Add(auri + "\u0001" + alocal))
            {
                throw Fail("Namespaced Attribute " + alocal + " in '" + auri + "' redefined");
            }

            el.SetAttributeNS(auri, name, value);
        }

        FlushText();
        _d.CeXmlElementCreated(el, Parent);
        Parent.AppendChild(el);
        if (empty)
        {
            Unbind(mark);
            return;
        }

        MutableNode target = uri == XmlNames.Html && local == "template" ? el.TemplateContent : el;
        _open.Add(new Open { Node = el, Target = target.IsNull ? el : target, QName = qname, BindMark = mark });
    }

    // Namespaces in XML 6.1/6.2: what a declaration may bind.
    private void CheckDeclaration(string prefix, string value)
    {
        if (prefix == "xmlns")
        {
            throw Fail("xmlns: redefinition of the xmlns prefix is forbidden");
        }

        if (prefix == "xml")
        {
            if (value != XmlNames.Xml)
            {
                throw Fail("xml namespace prefix mapped to wrong URI");
            }

            return;
        }

        if (value == XmlNames.Xml)
        {
            throw Fail("xml namespace URI cannot be the default namespace");
        }

        if (value == XmlNames.Xmlns)
        {
            throw Fail("reuse of the xmlns namespace name is forbidden");
        }
    }

    private string ReadAttValue(char quote)
    {
        int baseFrames = _frames.Count;
        _scratch.Clear();
        while (true)
        {
            if (_p >= _t.Length)
            {
                if (_frames.Count > baseFrames)
                {
                    PopFrame();
                    continue;
                }

                throw Fail("AttValue: ' expected");
            }

            char c = _t[_p];
            if (c == quote && _frames.Count == baseFrames)
            {
                _p++;
                break;
            }

            if (c == '<')
            {
                throw Fail("Unescaped '<' not allowed in attributes values");
            }

            if (c == '&')
            {
                ParseReference(_scratch, true);
                continue;
            }

            if (!IsXmlChar(c))
            {
                throw Fail("Char 0x" + ((int)c).ToString("X", System.Globalization.CultureInfo.InvariantCulture) + " out of allowed range");
            }

            // XML 1.0 3.3.3: a literal white space character reads as a space.
            _scratch.Append(c == '\n' || c == '\t' ? ' ' : c);
            _p++;
            if (_scratch.Length > _opt.MaxValueLength)
            {
                throw Limit("MaxValueLength (" + _opt.MaxValueLength + ")");
            }
        }

        return _scratch.ToString();
    }

    // ---- references and entity expansion ----

    // At an '&'. Appends the replacement of a character reference or a predefined or HTML entity to the buffer; for a declared general
    // entity it makes the replacement text the text being read, so what it holds is parsed in place.
    private void ParseReference(StringBuilder into, bool inAttribute)
    {
        if (_p + 1 < _t.Length && _t[_p + 1] == '#')
        {
            ReadCharRef(into);
            return;
        }

        int refStart = _p;
        _p++;
        string name = ReadName();
        if (_p >= _t.Length || _t[_p] != ';')
        {
            throw Fail("EntityRef: expecting ';'");
        }

        _p++;
        switch (name)
        {
            case "lt":
                into.Append('<');
                return;
            case "gt":
                into.Append('>');
                return;
            case "amp":
                into.Append('&');
                return;
            case "quot":
                into.Append('"');
                return;
            case "apos":
                into.Append('\'');
                return;
        }

        if (_entities is not null && _entities.TryGetValue(name, out string? replacement))
        {
            if (replacement is null)
            {
                if (inAttribute)
                {
                    throw Fail("Attribute references external entity '" + name + "'");
                }

                return;
            }

            PushFrame(name, replacement, refStart);
            return;
        }

        if (_dtd == 1 && NamedCharacterReferences.TryMatch((name + ";").AsSpan(), out int len, out ReadOnlySpan<char> value) && len == name.Length + 1)
        {
            into.Append(value);
            return;
        }

        if (_dtd == 2 && !_standalone)
        {
            // The declaration may be in the external subset, which is not read: the reference stands for nothing (XML 1.0 4.4.3, 4.1).
            return;
        }

        throw Fail("Entity '" + name + "' not defined");
    }

    private void PushFrame(string name, string replacement, int refStart)
    {
        if (_frames.Count >= _opt.MaxEntityNesting)
        {
            throw Limit("MaxEntityNesting (" + _opt.MaxEntityNesting + ")");
        }

        if (!_active.Add(name))
        {
            throw Fail("Detected an entity reference loop");
        }

        _expanded += replacement.Length;
        if (_expanded > _opt.MaxEntityExpansionChars)
        {
            throw Limit("MaxEntityExpansionChars (" + _opt.MaxEntityExpansionChars + ")");
        }

        if (_frames.Count == 0)
        {
            _outerOffset = refStart;
        }

        _frames.Add(new Saved { Text = _t, Pos = _p, Depth = _curDepth, Name = _curName });
        _t = replacement;
        _p = 0;
        _curDepth = _open.Count;
        _curName = name;
    }

    // The replacement text must hold balanced markup (XML 1.0 4.3.2 "Well-Formed Parsed Entities").
    private void PopFrame()
    {
        if (_open.Count != _curDepth)
        {
            throw Fail("Entity '" + _curName + "' is not well-formed: its elements are not balanced");
        }

        _active.Remove(_curName!);
        Saved s = _frames[^1];
        _frames.RemoveAt(_frames.Count - 1);
        _t = s.Text;
        _p = s.Pos;
        _curDepth = s.Depth;
        _curName = s.Name;
    }

    private bool More()
    {
        while (_p >= _t.Length)
        {
            if (_frames.Count == 0)
            {
                return false;
            }

            PopFrame();
        }

        return true;
    }

    // ---- content ----

    private void FlushText()
    {
        if (_text.Length == 0)
        {
            return;
        }

        string s = _text.ToString();
        _text.Clear();
        Parent.AppendChild(_d.CreateTextNode(s));
    }

    private void AppendText(ReadOnlySpan<char> s)
    {
        if ((long)_text.Length + s.Length > _opt.MaxValueLength)
        {
            throw Limit("MaxValueLength (" + _opt.MaxValueLength + ")");
        }

        _text.Append(s);
    }

    private void ParseContent()
    {
        while (true)
        {
            if (!More())
            {
                if (_fragment && _open.Count == 1)
                {
                    FlushText();
                    return;
                }

                throw Fail("Premature end of data in tag " + _open[^1].QName);
            }

            char c = _t[_p];
            if (c == '<')
            {
                if (_p + 1 >= _t.Length)
                {
                    throw Fail("StartTag: invalid element name");
                }

                char n = _t[_p + 1];
                if (n == '/')
                {
                    ParseEndTag();
                    if (!_fragment && _open.Count == 0)
                    {
                        return;
                    }
                }
                else if (n == '!')
                {
                    if (StartsWith("<!--"))
                    {
                        ParseComment(Parent);
                    }
                    else if (StartsWith("<![CDATA["))
                    {
                        ParseCData();
                    }
                    else
                    {
                        throw Fail("Comment or CDATA section expected");
                    }
                }
                else if (n == '?')
                {
                    ParsePi(Parent);
                }
                else
                {
                    ParseStartTag();
                }
            }
            else if (c == '&')
            {
                ParseReference(_text, false);
                if (_text.Length > _opt.MaxValueLength)
                {
                    throw Limit("MaxValueLength (" + _opt.MaxValueLength + ")");
                }
            }
            else
            {
                int rel = _t.AsSpan(_p).IndexOfAny('<', '&');
                int end = rel < 0 ? _t.Length : _p + rel;
                ReadOnlySpan<char> run = _t.AsSpan(_p, end - _p);
                int bad = run.IndexOf("]]>", StringComparison.Ordinal);
                if (bad >= 0)
                {
                    _p += bad;
                    throw Fail("Sequence ']]>' not allowed in content");
                }

                CheckChars(run, _p);
                AppendText(run);
                _p = end;
            }
        }
    }

    private void ParseEndTag()
    {
        _p += 2;
        string name = ReadName();
        SkipS();
        if (_p >= _t.Length || _t[_p] != '>')
        {
            throw Fail("expected '>'");
        }

        if (_open.Count <= _curDepth)
        {
            throw Fail("Opening and ending tag mismatch: " + name);
        }

        Open top = _open[^1];
        if (name != top.QName)
        {
            throw Fail("Opening and ending tag mismatch: " + top.QName + " and " + name);
        }

        _p++;
        FlushText();
        _open.RemoveAt(_open.Count - 1);
        Unbind(top.BindMark);
    }

    private void ParseCData()
    {
        int start = _p + 9;
        int end = _t.IndexOf("]]>", start, StringComparison.Ordinal);
        if (end < 0)
        {
            _p = _t.Length;
            throw Fail("CData section not finished");
        }

        CheckChars(_t.AsSpan(start, end - start), start);
        FlushText();
        MutableNode n = _d.CreateCDataSection(_t.Substring(start, end - start));
        Parent.AppendChild(n);
        _p = end + 3;
    }
}
