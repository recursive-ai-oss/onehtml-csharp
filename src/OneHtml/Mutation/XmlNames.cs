using System;

namespace RecursiveAI.OneHtml.Mutation;

// The namespace URIs the DOM Standard names, and its name validation (DOM 1.4).
internal static class XmlNames
{
    public const string Html = "http://www.w3.org/1999/xhtml";
    public const string MathMl = "http://www.w3.org/1998/Math/MathML";
    public const string Svg = "http://www.w3.org/2000/svg";
    public const string XLink = "http://www.w3.org/1999/xlink";
    public const string Xml = "http://www.w3.org/XML/1998/namespace";
    public const string Xmlns = "http://www.w3.org/2000/xmlns/";

    // XML 1.0 (Fifth Edition) NameStartChar.
    public static bool IsNameStart(int c) =>
        c is ':' or '_' or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z')
        || (c >= 0xC0 && c <= 0xD6) || (c >= 0xD8 && c <= 0xF6) || (c >= 0xF8 && c <= 0x2FF)
        || (c >= 0x370 && c <= 0x37D) || (c >= 0x37F && c <= 0x1FFF) || (c >= 0x200C && c <= 0x200D)
        || (c >= 0x2070 && c <= 0x218F) || (c >= 0x2C00 && c <= 0x2FEF) || (c >= 0x3001 && c <= 0xD7FF)
        || (c >= 0xF900 && c <= 0xFDCF) || (c >= 0xFDF0 && c <= 0xFFFD) || (c >= 0x10000 && c <= 0xEFFFF);

    // XML 1.0 (Fifth Edition) NameChar.
    public static bool IsNameChar(int c) =>
        IsNameStart(c) || c is '-' or '.' or (>= '0' and <= '9') or 0xB7
        || (c >= 0x300 && c <= 0x36F) || (c >= 0x203F && c <= 0x2040);

    /// <summary>The XML <c>Name</c> production, over code points (a lone surrogate matches nothing). Used where the DOM still requires it: a processing instruction's target.</summary>
    public static bool IsName(ReadOnlySpan<char> s)
    {
        if (s.IsEmpty)
        {
            return false;
        }

        int i = 0;
        bool first = true;
        while (i < s.Length)
        {
            int cp = s[i];
            int width = 1;
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                cp = char.ConvertToUtf32(s[i], s[i + 1]);
                width = 2;
            }

            if (first ? !IsNameStart(cp) : !IsNameChar(cp))
            {
                return false;
            }

            first = false;
            i += width;
        }

        return true;
    }

    /// <summary>What a qualified name names; it decides which local-name validation "validate and extract" applies.</summary>
    public enum Context
    {
        Element,
        Attribute,
    }

    private static bool IsAsciiSpace(char c) => c is '\t' or '\n' or '\f' or '\r' or ' ';

    /// <summary>DOM 1.4: a valid namespace prefix is not empty and has no ASCII whitespace, U+0000, <c>/</c> or <c>&gt;</c>.</summary>
    public static bool IsValidPrefix(string s)
    {
        if (s.Length == 0)
        {
            return false;
        }

        foreach (char c in s)
        {
            if (IsAsciiSpace(c) || c is '\0' or '/' or '>')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>DOM 1.4: a valid attribute local name is not empty and has no ASCII whitespace, U+0000, <c>/</c>, <c>=</c> or <c>&gt;</c>.</summary>
    public static bool IsValidAttributeLocalName(string s)
    {
        if (s.Length == 0)
        {
            return false;
        }

        foreach (char c in s)
        {
            if (IsAsciiSpace(c) || c is '\0' or '/' or '=' or '>')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// DOM 1.4: a valid element local name starts with an ASCII letter and then has no ASCII whitespace, U+0000, <c>/</c> or <c>&gt;</c>; or starts with
    /// <c>:</c>, <c>_</c> or a non-ASCII character and continues with ASCII letters and digits, <c>-</c>, <c>.</c>, <c>:</c>, <c>_</c> or non-ASCII characters.
    /// </summary>
    public static bool IsValidElementLocalName(string s)
    {
        if (s.Length == 0)
        {
            return false;
        }

        if (s[0] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z'))
        {
            foreach (char c in s)
            {
                if (IsAsciiSpace(c) || c is '\0' or '/' or '>')
                {
                    return false;
                }
            }

            return true;
        }

        if (!(s[0] is ':' or '_' || s[0] >= '\u0080'))
        {
            return false;
        }

        for (int i = 1; i < s.Length; i++)
        {
            char c = s[i];
            if (!(c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '.' or ':' or '_' || c >= '\u0080'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>DOM 1.4: a valid doctype name has no ASCII whitespace, U+0000 or <c>&gt;</c>; the empty string is valid.</summary>
    public static bool IsValidDoctypeName(string s)
    {
        foreach (char c in s)
        {
            if (IsAsciiSpace(c) || c is '\0' or '>')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>DOM 1.4 "validate and extract": the namespace (null for none), the prefix (null for none) and the local name of a qualified name.</summary>
    public static (string? Uri, string? Prefix, string Local) ValidateAndExtract(string? ns, string qualifiedName, Context context)
    {
        string? uri = string.IsNullOrEmpty(ns) ? null : ns;
        string? prefix = null;
        string local = qualifiedName;
        int colon = qualifiedName.IndexOf(':');
        if (colon >= 0)
        {
            prefix = qualifiedName[..colon];
            local = qualifiedName[(colon + 1)..];
            if (!IsValidPrefix(prefix))
            {
                throw new DomException(DomExceptionKind.InvalidCharacterError, "The prefix is not a valid namespace prefix.");
            }
        }

        if (context == Context.Attribute ? !IsValidAttributeLocalName(local) : !IsValidElementLocalName(local))
        {
            throw new DomException(DomExceptionKind.InvalidCharacterError, "The local name is not valid.");
        }

        if (prefix is not null && uri is null)
        {
            throw new DomException(DomExceptionKind.NamespaceError, "A prefix needs a namespace.");
        }

        if (prefix == "xml" && uri != Xml)
        {
            throw new DomException(DomExceptionKind.NamespaceError, "The xml prefix belongs to the XML namespace.");
        }

        if ((qualifiedName == "xmlns" || prefix == "xmlns") && uri != Xmlns)
        {
            throw new DomException(DomExceptionKind.NamespaceError, "xmlns names belong to the XMLNS namespace.");
        }

        if (uri == Xmlns && qualifiedName != "xmlns" && prefix != "xmlns")
        {
            throw new DomException(DomExceptionKind.NamespaceError, "The XMLNS namespace is for xmlns names only.");
        }

        return (uri, prefix, local);
    }

    // The canonical enum for a namespace URI of an element.
    public static ElementNamespace ElementNamespaceOf(string? uri) => uri switch
    {
        Html => ElementNamespace.Html,
        MathMl => ElementNamespace.MathMl,
        Svg => ElementNamespace.Svg,
        _ => ElementNamespace.Other,
    };
}
