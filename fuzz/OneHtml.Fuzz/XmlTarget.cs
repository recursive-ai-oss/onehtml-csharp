using System;
using System.Text;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Fuzz;

/// <summary>
/// Fuzz target for the XML parser and serializer. The input is UTF-8 text. Checks: parsing either returns a document (the error document
/// for text that is not well-formed) or throws <see cref="DomException"/> for a limit; what parses well-formed serializes with the
/// require-well-formed flag, and that output parses again and serializes to itself. Limits are small so the limit paths are reached quickly.
/// </summary>
internal static class XmlTarget
{
    private static readonly MutableDocumentOptions Options = new()
    {
        MaxXmlInputLength = 1 << 16,
        MaxNodes = 1 << 12,
        MaxDepth = 64,
        MaxAttributesPerElement = 32,
        MaxEntityExpansionChars = 1 << 14,
        MaxEntityNesting = 8,
        MaxValueLength = 1 << 12,
    };

    public static void Run(ReadOnlySpan<byte> input)
    {
        string text = Encoding.UTF8.GetString(input);
        MutableDocument d;
        try
        {
            d = MutableDocument.ParseXml(text, "application/xml", Options);
        }
        catch (DomException e) when (e.Kind == DomExceptionKind.LimitExceeded)
        {
            return;
        }

        if (d.XmlError is not null)
        {
            if (d.DocumentElement.LocalName != "parsererror")
            {
                throw new InvalidOperationException("error document without parsererror");
            }

            return;
        }

        string once;
        try
        {
            once = d.Root.SerializeToXml(true);
        }
        catch (DomException e) when (e.Kind == DomExceptionKind.InvalidStateError)
        {
            // A parsed tree can hold what XML cannot write back (a character reference to a code point the serializer's Char check refuses).
            return;
        }

        if (once.Contains('\r', StringComparison.Ordinal))
        {
            // DOM Parsing writes a carriage return in text as it is, and the parser reads it back as a line feed (XML 1.0 2.11), so the text changes once.
            return;
        }

        if (!d.Doctype.IsNull && d.Doctype.PublicId.Length > 0 && d.Doctype.SystemId.Length == 0)
        {
            // DOM Parsing leaves out an empty system identifier, and XML requires one after a public identifier, so this output does not parse.
            return;
        }

        MutableDocument again;
        try
        {
            again = MutableDocument.ParseXml(once, "application/xml", Options);
        }
        catch (DomException e) when (e.Kind == DomExceptionKind.LimitExceeded)
        {
            return;
        }

        if (again.XmlError is not null)
        {
            throw new InvalidOperationException("serialization does not parse: " + again.XmlError.Message + " in " + once);
        }

        string twice = again.Root.SerializeToXml(true);
        if (!string.Equals(once, twice, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("serialization is not stable: " + once + " then " + twice);
        }
    }
}
