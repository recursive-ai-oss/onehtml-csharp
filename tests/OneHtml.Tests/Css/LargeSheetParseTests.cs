using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Encodings;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>A large sheet is parsed in rented arrays, and plain UTF-8 is decoded without the decoder's maps: neither may show in the result.</summary>
public class LargeSheetParseTests
{
    private static string Sheet(int rules, string mark)
    {
        var css = new StringBuilder();
        for (int i = 0; i < rules; i++)
        {
            // unicode-range is tokenized a second time, after the sheet's own tokens.
            css.Append("@font-face { unicode-range: U+4??; src: url(").Append(mark).Append(i).Append(") } .").Append(mark).Append(i)
                .Append(" > a[href] { margin: ").Append(i).Append("px; /* ").Append(mark).Append(" */ }\n");
        }

        return css.ToString();
    }

    [Fact]
    public void Sheets_parsed_side_by_side_keep_their_own_text_and_rules()
    {
        string[] sheets = Enumerable.Range(0, 8).Select(k => Sheet(100 + (k * 130), "s" + k + "-")).ToArray();
        string[] expected = sheets.Select(s => Stylesheet.Parse(s).Serialize()).ToArray();
        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            int k = i % sheets.Length;
            Stylesheet parsed = Stylesheet.Parse(sheets[k]);
            Assert.Equal(sheets[k], parsed.ToSourceText());
            Assert.Equal(expected[k], parsed.Serialize());
        });
    }

    [Theory]
    [InlineData("61 7B 7D")]
    [InlineData("EF BB BF 61 7B 7D")]
    [InlineData("EF BB BF EF BB BF 61")]
    [InlineData("FF FE 61 00 7B 00 7D 00")]
    [InlineData("FE FF 00 61")]
    [InlineData("61 0D 0A 62 0D 63 0A")]
    [InlineData("61 C3 A9 00 F0 9F 98 80")]
    [InlineData("61 80 ED A0 80 C3")]
    [InlineData("")]
    public void The_text_is_the_decoders(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex.Replace(" ", "", StringComparison.Ordinal));
        string decoded = SourceText.Decode(bytes, WhatwgEncoding.Utf8, EncodingConfidence.Certain).Text;
        Assert.Equal(decoded, WhatwgCssEncodingProvider.Instance.Decode(bytes, "utf-8"));
    }
}
