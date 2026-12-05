using System;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Fuzz;

/// <summary>
/// Fuzz target for registered custom properties and value-definition matching. The first byte picks the flags (bit 0:
/// inherits; bit 1: UTF-16 text) and a property of the table; the text is split into lines: the syntax string, the initial value,
/// the value of a declaration, and a value for the picked property. The registration is made through the API and again through an
/// <c>@property</c> rule, a page uses both with a declaration that does not match, one that does, and a <c>var()</c> chain, and the
/// value is checked against the picked property's grammar with <see cref="DeclarationSupport.IsSupported"/>. Only the library's
/// typed exceptions may escape.
/// </summary>
internal static class RegisteredTarget
{
    private static readonly CssParseOptions Options = new() { MaxInputLength = 1 << 16, MaxTokens = 1 << 16, MaxNestingDepth = 64 };

    private static readonly ParseLimits Limits = new() { MaxInputLength = 1 << 16, MaxAttributesPerTag = 16, MaxNodes = 1 << 10, MaxOpenElements = 64 };

    public static void Run(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2 || data.Length > (1 << 14))
        {
            return;
        }

        int flags = data[0];
        string text = (flags & 2) != 0 ? Utf16(data[1..]) : Encoding.UTF8.GetString(data[1..]);
        string[] lines = text.Split('\n');
        string Line(int i) => i < lines.Length ? lines[i] : string.Empty;
        bool inherits = (flags & 1) != 0;
        try
        {
            // The grammar matcher through the declaration check, for a property chosen from the whole table.
            string property = PropertyTable.All[(flags >> 2) * 7 % PropertyTable.Count].Name;
            foreach (string value in new[] { Line(2), Line(3), Line(1) })
            {
                _ = DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value, Options).Values);
            }

            RegisteredProperty? api = null;
            if (RegisteredProperty.TryCreate("--x", Line(0), inherits, flags >= 128 ? null : Line(1), out RegisteredProperty? made, out string? error))
            {
                api = made;
                if (made is null || error is not null || made.Syntax != Line(0))
                {
                    throw new InvalidOperationException("TryCreate succeeded with inconsistent output");
                }
            }
            else if (made is not null || error is null)
            {
                throw new InvalidOperationException("TryCreate failed with inconsistent output");
            }

            string css = "@property --y{syntax:\"" + Escape(Line(0)) + "\";inherits:" + (inherits ? "true" : "false") + ";initial-value:" + Line(1).Replace('}', ' ') + "}"
                + "#p{--x:" + Line(2).Replace('}', ' ') + ";--y:" + Line(3).Replace('}', ' ') + ";--z:var(--x) var(--y,1px)}#c{--x:var(--z,2em);--w:var(--x)}";
            Document doc = Document.Parse("<style>" + css + "</style><div id=p style=\"font-size:10px\"><div id=c></div></div>", new ParseOptions { Limits = Limits });
            StyleContext context = api is null ? StyleContext.Default : StyleContext.Default.WithRegisteredProperties([("--x", Line(0), inherits, flags >= 128 ? null : Line(1))]);
            DocumentStyles styles = DocumentStyles.Create(doc, context);
            foreach (Node e in doc.Root.DescendantElements)
            {
                ComputedStyle s = styles.GetStyle(e);
                _ = s.GetPropertyValue("--x");
                _ = s.GetPropertyValue("--y");
                _ = s.GetPropertyValue("--z");
                _ = s.GetPropertyValue("--w");
            }
        }
        catch (CssLimitExceededException)
        {
        }
        catch (HtmlLimitExceededException)
        {
        }
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string Utf16(ReadOnlySpan<byte> body)
    {
        var chars = new char[body.Length / 2];
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = (char)(body[2 * i] | (body[(2 * i) + 1] << 8));
        }

        return new string(chars);
    }
}
