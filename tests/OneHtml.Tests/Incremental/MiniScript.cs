using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>A construct the script subset does not cover; the test using it is listed with this as its reason.</summary>
internal sealed class UnsupportedScriptException(string reason) : Exception(reason)
{
}

/// <summary>A script error or a failed assertion, the way a script engine would report one.</summary>
internal sealed class ScriptFailureException(string message) : Exception(message)
{
}

/// <summary>
/// A very small interpreter for the scripts of the document.write tests: statements made of <c>document.write</c>, assertions and
/// <c>test(function () { ... })</c> wrappers, over string, number and node expressions. It stands in for a script engine, whose language is not the
/// subject here; anything else is reported as <see cref="UnsupportedScriptException"/>.
/// </summary>
internal sealed class MiniScript(IncrementalParser parser, Func<string, ParserResult> write, Func<MutableDocument>? open = null, Action? close = null)
{
    private readonly IncrementalParser _parser = parser;
    private readonly Func<string, ParserResult> _write = write;
    private readonly Func<MutableDocument>? _open = open;
    private readonly Action? _close = close;

    private readonly Dictionary<string, object?> _vars = [];

    public int Assertions { get; private set; }

    public void Run(string source)
    {
        foreach (string statement in Split(source))
        {
            Statement(statement.Trim());
        }
    }

    private static List<string> Split(string s)
    {
        var parts = new List<string>();
        int depth = 0;
        int start = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c is '"' or '\'')
            {
                i = SkipString(s, i);
            }
            else if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                while (i < s.Length && s[i] != '\n')
                {
                    i++;
                }
            }
            else if (c is '(' or '{' or '[')
            {
                depth++;
            }
            else if (c is ')' or '}' or ']')
            {
                depth--;
            }
            else if (c == ';' && depth == 0)
            {
                parts.Add(s[start..i]);
                start = i + 1;
            }
            else if (c == (char)10 && depth == 0 && EndsStatement(s, start, i))
            {
                parts.Add(s[start..i]);
                start = i + 1;
            }
        }

        if (start < s.Length)
        {
            parts.Add(s[start..]);
        }

        return parts;
    }

    // Automatic semicolon insertion, in the simple case the tests use: the line is complete and the next one starts a statement.
    private static bool EndsStatement(string s, int start, int newline)
    {
        string line = s[start..newline].TrimEnd();
        if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) || "+,([{=.&|?:".Contains(line[^1], StringComparison.Ordinal))
        {
            return false;
        }

        int next = newline + 1;
        while (next < s.Length && char.IsWhiteSpace(s[next]))
        {
            next++;
        }

        return next < s.Length && (char.IsLetter(s[next]) || s[next] == '}') && !line.EndsWith("function()", StringComparison.Ordinal) && !s[next..].StartsWith("function", StringComparison.Ordinal);
    }

    private static int SkipString(string s, int i)
    {
        char q = s[i];
        for (i++; i < s.Length && s[i] != q; i++)
        {
            if (s[i] == '\\')
            {
                i++;
            }
        }

        return i;
    }

    private void Statement(string st)
    {
        if (st.Length == 0 || st.StartsWith("//", StringComparison.Ordinal))
        {
            int nl = st.IndexOf('\n', StringComparison.Ordinal);
            if (nl < 0)
            {
                return;
            }

            st = st[nl..].Trim();
            if (st.Length == 0)
            {
                return;
            }
        }

        if (st.StartsWith("var t = test(", StringComparison.Ordinal))
        {
            st = st["var t = ".Length..];
        }

        if (st.StartsWith("for", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.Match(st, @"^for\s*\(\s*var\s+(\w+)\s*=\s*(\d+)\s*;\s*\1\s*<\s*([^;]+);\s*\1\+\+\s*\)\s*\{") is { Success: true } loop)
        {
            string v = loop.Groups[1].Value;
            int open = st.IndexOf('{', loop.Index + loop.Length - 1);
            string body = st.Substring(open + 1, Matching(st, open) - open - 1);
            _vars[v] = double.Parse(loop.Groups[2].Value, CultureInfo.InvariantCulture);
            while (true)
            {
                var cond = new Parser(this, loop.Groups[3].Value, 0);
                if (!((double)_vars[v]! < (double)cond.Expression()!))
                {
                    break;
                }

                Run(body);
                _vars[v] = (double)_vars[v]! + 1;
            }

            return;
        }

        if (System.Text.RegularExpressions.Regex.Match(st, @"^(?:var\s+)?(\w+)\s*(\+?=)\s*(?!=)") is { Success: true } assign && assign.Groups[1].Value != "t" && !st.StartsWith("onload", StringComparison.Ordinal))
        {
            string name = assign.Groups[1].Value;
            object? value = new Parser(this, st, assign.Length).Expression();
            _vars[name] = assign.Groups[2].Value == "+=" ? ToText(_vars.GetValueOrDefault(name)) + ToText(value) : value;
            return;
        }

        if (st == "document.close()" && _close is not null)
        {
            _close();
            return;
        }

        if (st.StartsWith("var t = async_test(", StringComparison.Ordinal) || st is "t.done()" or "var t = async_test()")
        {
            return;
        }

        foreach (string wrapper in new[] { "test(", "t.step(" })
        {
            if (st.StartsWith(wrapper, StringComparison.Ordinal) && st.Contains("function", StringComparison.Ordinal))
            {
                int open = st.IndexOf('{', StringComparison.Ordinal);
                int close = Matching(st, open);
                Run(st.Substring(open + 1, close - open - 1));
                return;
            }
        }

        if (st.StartsWith("document.write", StringComparison.Ordinal))
        {
            bool newline = st.StartsWith("document.writeln(", StringComparison.Ordinal);
            int open = st.IndexOf('(', StringComparison.Ordinal);
            var p = new Parser(this, st, open + 1);
            string text = ToText(p.Expression());
            p.Expect(')');
            ParserResult r = _write(newline ? text + "\n" : text);
            _ = r;
            return;
        }

        if (st.StartsWith("assert_equals(", StringComparison.Ordinal))
        {
            var p = new Parser(this, st, "assert_equals(".Length);
            object? a = p.Expression();
            p.Expect(',');
            object? b = p.Expression();
            Assertions++;
            if (!Same(a, b))
            {
                throw new ScriptFailureException($"assert_equals: {Show(a)} != {Show(b)} in `{st}`");
            }

            return;
        }

        throw new UnsupportedScriptException("statement `" + (st.Length > 50 ? st[..50] : st).Replace('\n', ' ') + "`");
    }

    private static int Matching(string s, int open)
    {
        int depth = 0;
        for (int i = open; i < s.Length; i++)
        {
            char c = s[i];
            if (c is '"' or '\'')
            {
                i = SkipString(s, i);
            }
            else if (c == '{')
            {
                depth++;
            }
            else if (c == '}' && --depth == 0)
            {
                return i;
            }
        }

        throw new UnsupportedScriptException("unbalanced braces");
    }

    private static bool Same(object? a, object? b)
    {
        if (a is double x && b is double y)
        {
            return x == y;
        }

        if (a is MutableNode { IsNull: true })
        {
            a = null;
        }

        if (b is MutableNode { IsNull: true })
        {
            b = null;
        }

        if (a is MutableNode m && b is MutableNode n)
        {
            return m.Equals(n);
        }

        return Equals(a, b);
    }

    private static string Show(object? o) => o switch { null => "null", string s => "\"" + s + "\"", MutableNode n => n.IsNull ? "null" : n.Kind + ":" + (n.Kind == NodeKind.Element ? n.LocalName : n.Data), _ => Convert.ToString(o, CultureInfo.InvariantCulture) ?? string.Empty };

    private static string ToText(object? o) => o switch { string s => s, double d => d.ToString(CultureInfo.InvariantCulture), null => "null", _ => throw new UnsupportedScriptException("writing a non-string") };

    private sealed class Parser(MiniScript host, string s, int pos)
    {
        private int _i = pos;

        public void Expect(char c)
        {
            Skip();
            if (_i >= s.Length || s[_i] != c)
            {
                throw new UnsupportedScriptException("expected " + c + " in `" + s + "`");
            }

            _i++;
        }

        private void Skip()
        {
            while (_i < s.Length && char.IsWhiteSpace(s[_i]))
            {
                _i++;
            }
        }

        public object? Expression()
        {
            object? left = Postfix();
            while (true)
            {
                Skip();
                if (_i < s.Length && s[_i] == '+')
                {
                    _i++;
                    object? right = Postfix();
                    left = left is string || right is string ? ToText(left) + ToText(right) : (object)((double)left! + (double)right!);
                }
                else
                {
                    return left;
                }
            }
        }

        private object? Postfix()
        {
            Skip();
            object? v = Primary();
            while (true)
            {
                Skip();
                if (_i >= s.Length)
                {
                    return v;
                }

                if (s[_i] == '.')
                {
                    _i++;
                    string name = Ident();
                    Skip();
                    if (_i < s.Length && s[_i] == '(')
                    {
                        _i++;
                        var args = new List<object?>();
                        Skip();
                        if (s[_i] != ')')
                        {
                            args.Add(Expression());
                            Skip();
                            while (s[_i] == ',')
                            {
                                _i++;
                                args.Add(Expression());
                                Skip();
                            }
                        }

                        Expect(')');
                        v = host.Call(v, name, args);
                    }
                    else
                    {
                        v = host.Get(v, name);
                    }
                }
                else if (s[_i] == '[')
                {
                    _i++;
                    object? index = Expression();
                    Expect(']');
                    v = MiniScript.Index(v, index);
                }
                else
                {
                    return v;
                }
            }
        }

        private string Ident()
        {
            Skip();
            int start = _i;
            while (_i < s.Length && (char.IsLetterOrDigit(s[_i]) || s[_i] is '_' or '$'))
            {
                _i++;
            }

            if (start == _i)
            {
                throw new UnsupportedScriptException("expression `" + s + "`");
            }

            return s[start.._i];
        }

        private object? Primary()
        {
            if (_i >= s.Length)
            {
                throw new UnsupportedScriptException("expression `" + s + "`");
            }

            char c = s[_i];
            if (c is '"' or '\'')
            {
                int end = SkipString(s, _i);
                string lit = Unescape(s.Substring(_i + 1, end - _i - 1));
                _i = end + 1;
                return lit;
            }

            if (char.IsDigit(c))
            {
                int start = _i;
                while (_i < s.Length && char.IsDigit(s[_i]))
                {
                    _i++;
                }

                return double.Parse(s[start.._i], CultureInfo.InvariantCulture);
            }

            string id = Ident();
            return id switch
            {
                "document" => host._parser.Document,
                "null" => null,
                "true" => true,
                "false" => false,
                _ => host._vars.TryGetValue(id, out object? known) ? known : throw new UnsupportedScriptException("identifier " + id),
            };
        }
    }

    private static string Unescape(string s)
    {
        if (!s.Contains('\\', StringComparison.Ordinal))
        {
            return s;
        }

        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length)
            {
                sb.Append(s[i]);
                continue;
            }

            char n = s[++i];
            switch (n)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case '0': sb.Append('\0'); break;
                case 'u': sb.Append((char)int.Parse(s.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;
                default: sb.Append(n); break;
            }
        }

        return sb.ToString();
    }

    private object? Get(object? target, string name)
    {
        if (target is MutableDocument doc)
        {
            MutableNode documentElement = doc.DocumentElement;
            switch (name)
            {
                case "documentElement": return documentElement;
                case "body": return ChildNamed(documentElement, "body", "frameset");
                case "head": return ChildNamed(documentElement, "head", null);
                case "ELEMENT_NODE": return 1d;
                case "TEXT_NODE": return 3d;
                case "COMMENT_NODE": return 8d;
                default: return Get(doc.Root, name);
            }
        }

        if (target is string str && name == "length")
        {
            return (double)str.Length;
        }

        if (target is List<MutableNode> list && name == "length")
        {
            return (double)list.Count;
        }

        if (target is MutableNode n)
        {
            if (n.IsNull)
            {
                throw new ScriptFailureException("TypeError: reading " + name + " of null");
            }

            switch (name)
            {
                case "localName": return n.Kind == NodeKind.Element ? n.LocalName : null;
                case "namespaceURI": return n.Kind == NodeKind.Element ? (n.Namespace switch { ElementNamespace.Svg => "http://www.w3.org/2000/svg", ElementNamespace.MathMl => "http://www.w3.org/1998/Math/MathML", _ => "http://www.w3.org/1999/xhtml" }) : null;
                case "nodeName": return n.Kind switch { NodeKind.Element => n.Namespace == ElementNamespace.Html ? n.LocalName.ToUpperInvariant() : n.LocalName, NodeKind.Text => "#text", NodeKind.Comment => "#comment", NodeKind.Document => "#document", _ => "#other" };
                case "nodeType": return n.Kind switch { NodeKind.Element => 1d, NodeKind.Text => 3d, NodeKind.Comment => 8d, NodeKind.Document => 9d, NodeKind.DocumentType => 10d, NodeKind.ProcessingInstruction => 7d, _ => 11d };
                case "textContent": return n.TextContent;
                case "data": case "nodeValue": return n.Data;
                case "firstChild": return Nullable(n.FirstChild);
                case "lastChild": return Nullable(n.LastChild);
                case "nextSibling": return Nullable(n.NextSibling);
                case "previousSibling": return Nullable(n.PreviousSibling);
                case "parentNode": return Nullable(n.Parent);
                case "id": return n.GetAttribute("id") ?? string.Empty;
                case "childNodes":
                {
                    var l = new List<MutableNode>();
                    foreach (MutableNode c in n.Children)
                    {
                        l.Add(c);
                    }

                    return l;
                }

                case "innerHTML": return _parser.Document.SerializeChildren(n);
                default: throw new UnsupportedScriptException("property " + name);
            }
        }

        throw new UnsupportedScriptException("property " + name + " of a non-node");
    }

    private static MutableNode Nullable(MutableNode n) => n;

    private static MutableNode ChildNamed(MutableNode parent, string a, string? b)
    {
        if (parent.IsNull)
        {
            return default;
        }

        foreach (MutableNode c in parent.Children)
        {
            if (c.Kind == NodeKind.Element && (c.LocalName == a || c.LocalName == b))
            {
                return c;
            }
        }

        return default;
    }

    private object? Call(object? target, string name, List<object?> args)
    {
        if (target is MutableDocument && name == "open" && _open is not null)
        {
            return _open();
        }

        if (target is string text && name == "slice")
        {
            int from = (int)(double)args[0]!;
            int to = args.Count > 1 ? (int)(double)args[1]! : text.Length;
            return text[Math.Min(from, text.Length)..Math.Min(Math.Max(to, from), text.Length)];
        }

        MutableNode n = target is MutableDocument d ? d.Root : target is MutableNode m ? m : throw new UnsupportedScriptException("method " + name);
        switch (name)
        {
            case "getAttribute": return n.GetAttribute((string)args[0]!);
            case "hasChildNodes": return !n.FirstChild.IsNull;
            case "getElementById": return Descendants(n).Find(e => e.Kind == NodeKind.Element && e.GetAttribute("id") == (string)args[0]!);
            case "getElementsByTagName":
            {
                // DOM 4.2.6.2: in an HTML document an HTML element matches the lower-cased name, any other element the name as given.
                string wanted = (string)args[0]!;
                string lower = wanted.ToLowerInvariant();
                return Descendants(n).FindAll(e => e.Kind == NodeKind.Element && (wanted == "*" || (e.Namespace == ElementNamespace.Html ? e.LocalName == lower : e.LocalName == wanted)));
            }
            default: throw new UnsupportedScriptException("method " + name);
        }
    }

    private static object? Index(object? target, object? index)
    {
        if (target is string text && index is double c)
        {
            return c < text.Length ? text[(int)c].ToString() : null;
        }

        if (target is List<MutableNode> list && index is double i)
        {
            return i < list.Count ? list[(int)i] : null;
        }

        throw new UnsupportedScriptException("indexing");
    }

    private static List<MutableNode> Descendants(MutableNode root)
    {
        var result = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            result.Add(n);
            var kids = new List<MutableNode>();
            foreach (MutableNode c in n.Children)
            {
                kids.Add(c);
            }

            for (int k = kids.Count - 1; k >= 0; k--)
            {
                stack.Push(kids[k]);
            }
        }

        return result;
    }
}
