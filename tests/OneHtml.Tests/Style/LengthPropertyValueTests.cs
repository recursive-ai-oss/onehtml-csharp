using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Sizes, margins, border widths, <c>text-indent</c>, <c>vertical-align</c> and <c>mask-position</c> are judged against their full grammar when a
/// declaration is parsed, so that a length written without its unit is invalid. These tests hold that the grammar loses no value: none that Chrome
/// takes, none that the web-platform-tests call valid, and none of the user-agent sheets.
/// </summary>
public class LengthPropertyValueTests
{
    private static readonly HashSet<string> Judged = new(StringComparer.Ordinal)
    {
        "width", "height", "min-width", "min-height", "max-width", "max-height", "margin-top", "margin-right", "margin-bottom", "margin-left",
        "border-top-width", "border-right-width", "border-bottom-width", "border-left-width", "text-indent", "vertical-align", "mask-position",
        "-webkit-mask-position",
    };

    private static ComponentValueList Parse(string value) => CssTree.ParseComponentValueList(value).Values;

    private static bool Kept(string property, string value) => ParsedDeclaration.IsValidLonghand(property, Parse(value));

    [Fact]
    public void Every_value_Chrome_takes_is_kept()
    {
        var lost = new List<string>();
        var stricter = new List<string>();
        int taken = 0;
        foreach (string line in File.ReadAllLines(Path.Combine(TestPaths.TestData, "css", "length-property-values.tsv")).Where(l => l.Length > 0 && l[0] != '#'))
        {
            string[] f = line.Split('\t');
            if (f[2] == "yes")
            {
                taken++;
                if (!Kept(f[0], f[1]) || !DeclarationSupport.IsSupported(f[0], Parse(f[1])))
                {
                    lost.Add(f[0] + ": " + f[1]);
                }
            }
            else if (!Kept(f[0], f[1]))
            {
                stricter.Add(f[0] + ": " + f[1]);
            }
        }

        // For the record: what is dropped as Chrome drops it.
        Console.WriteLine("dropped with Chrome:\n" + string.Join("\n", stricter));
        Assert.True(taken > 500, "too few values: " + taken.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(lost.Count == 0, "Chrome takes, the library drops:\n" + string.Join("\n", lost));
    }

    [Fact]
    public void Every_value_the_web_platform_tests_call_valid_is_kept()
    {
        var call = new Regex("test_(?:valid|computed)_value\\(\\s*(?<q>[\"'])(?<p>[-a-z]+)\\k<q>\\s*,\\s*(?<r>[\"'])(?<v>(?:(?!\\k<r>).)*)\\k<r>", RegexOptions.CultureInvariant);
        var lost = new List<string>();
        int seen = 0;
        foreach (string path in Directory.EnumerateFiles(Path.Combine(TestPaths.TestData, "wpt"), "*.html", SearchOption.AllDirectories))
        {
            // The pages keep withdrawn values as comments.
            string page = string.Join('\n', File.ReadLines(path).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
            foreach (Match m in call.Matches(page))
            {
                string property = m.Groups["p"].Value;
                string value = m.Groups["v"].Value;
                // A literal with an escape or a template hole is not the value as the page passes it.
                if (!Judged.Contains(property) || value.Contains('\\') || value.Contains("${", StringComparison.Ordinal))
                {
                    continue;
                }

                seen++;
                if (!Kept(property, value))
                {
                    lost.Add(Path.GetFileName(path) + ": " + property + ": " + value);
                }
            }
        }

        Assert.True(seen > 100, "too few values: " + seen.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(lost.Count == 0, string.Join("\n", lost));
    }

    // The number of declarations in a style sheet, all of which must reach the cascade, read as a rule of the given origin reads them.
    private static int CheckSheet(string css, StyleOrigin origin, List<string> lost)
    {
        int seen = 0;
        var rules = new Stack<CssNode>();
        foreach (CssNode n in Stylesheet.Parse(css).Rules)
        {
            rules.Push(n);
        }

        while (rules.Count > 0)
        {
            CssNode node = rules.Pop();
            foreach (CssNode child in node.Children)
            {
                if (child.Kind != CssNodeKind.Declaration)
                {
                    rules.Push(child);
                }
                // A name the property table lacks never reaches the cascade, whatever its value.
                else if (PropertyTable.TryGet(child.Name, out _))
                {
                    seen++;
                    var rule = new StyleRule { Origin = origin };
                    if (ParsedDeclaration.Create(child, rule, 0) is null)
                    {
                        lost.Add(child.Name + ": " + child.Value.Raw.ToString());
                    }
                }
            }
        }

        return seen;
    }

    [Fact]
    public void The_librarys_user_agent_sheets_keep_their_declarations()
    {
        var lost = new List<string>();
        int seen = 0;
        foreach (Type type in new[] { typeof(UserAgentStylesheetData), typeof(UserAgentSheets) })
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsLiteral && field.GetRawConstantValue() is string css && css.Contains('{', StringComparison.Ordinal))
                {
                    seen += CheckSheet(css, StyleOrigin.UserAgent, lost);
                }
            }
        }

        Assert.True(seen > 300, "too few declarations: " + seen.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(lost.Count == 0, string.Join("\n", lost));
    }

    // A renderer's additions to the user-agent rules: form controls, ruby and a few elements.
    private const string HostSheet = """
        body { margin: 8px; }
        sub, sup { line-height: inherit; }
        marquee { width: stretch; }
        rp { display: none; }
        rbc { display: ruby-base-container; }
        rtc { display: ruby-text-container; }
        rb { display: ruby-base; white-space: nowrap; }
        ruby, rb, rt, rbc, rtc { unicode-bidi: isolate; }
        rtc, rt { font-variant-east-asian: ruby; text-emphasis: none; white-space: nowrap; line-height: 1; }
        rtc, :not(rtc) > rt { font-size: 50%; }
        input,textarea,select,button{font:13.3333px Arial;margin:0;}
        input,textarea{cursor:text;}
        input:disabled,textarea:disabled,label{cursor:default;}
        textarea{resize:both;}
        center,caption{text-align:-webkit-center;}
        th{text-align:-internal-center;}
        button{align-content:normal;}
        input,textarea,select{color:FieldText;}
        button,input:is([type=button i],[type=submit i],[type=reset i]){color:ButtonText;}
        textarea{font-family:monospace;}
        textarea,select{display:inline-block;}
        input,textarea{box-sizing:content-box;}
        input:is([type=radio i],[type=checkbox i],[type=reset i],[type=button i],[type=submit i],[type=color i],[type=search i]),select,button{box-sizing:border-box;}
        input{padding-block:1px;padding-inline:2px;border:2px inset;border-color:light-dark(#767676,#858585);background-color:Field;}
        input:is([type=checkbox i],[type=radio i]){padding:0;border:0 none;background-color:transparent;margin:3px 3px 3px 4px;}
        input[type=radio i]{margin:3px 3px 0 5px;}
        input[type=range i]{padding:0;border:0 none;background-color:Field;color:#9d968e;margin:2px;}
        input:is([type=image i],[type=file i]){padding:0;border:0 none;background-color:transparent;}
        input:is([type=button i],[type=submit i],[type=reset i]),button{padding-block:1px;padding-inline:6px;border:2px outset;border-color:ButtonBorder;background-color:ButtonFace;text-align:center;}
        textarea{padding:2px;border:1px solid;border-color:light-dark(#767676,#858585);background-color:Field;overflow:auto;white-space:pre-wrap;}
        textarea[wrap=off i]{white-space:pre;}
        select{padding:0;border:1px solid;border-color:light-dark(#767676,#858585);background-color:ButtonFace;white-space:pre;text-align:start;overflow:clip;}
        select:is([multiple]:not([size="1"]),[size]:not([size="0"],[size="1"])){background-color:Field;vertical-align:text-bottom;white-space:nowrap;overflow:hidden;}
        select{border-radius:0;min-height:0;min-block-size:0;min-inline-size:auto;gap:0;block-size:auto;}
        select:enabled:hover,select:enabled:active{background-color:ButtonFace;}
        select:is([multiple]:not([size="1"]),[size]:not([size="0"],[size="1"])):enabled:hover{background-color:Field;}
        option{display:block;padding:0 2px 1px;white-space:nowrap;min-width:0;min-height:1.2em;align-items:normal;gap:0;}
        option:enabled:hover,option:enabled:active{background-color:transparent;}
        optgroup{display:block;font-weight:bold;}
        optgroup>option{font-weight:normal;}
        select:is([multiple]:not([size="1"]),[size]:not([size="0"],[size="1"])) optgroup::before{content:attr(label);display:block;padding:0 2px 1px;min-height:1.2em;}
        select:is([multiple]:not([size="1"]),[size]:not([size="0"],[size="1"])) optgroup>option{padding-left:20px;}
        button,select,summary,progress,meter,input:is([type=button i],[type=submit i],[type=reset i],[type=checkbox i],[type=radio i],[type=range i],[type=image i],[type=file i]){cursor:default;}
        progress{display:inline-block;box-sizing:border-box;inline-size:10em;block-size:1em;vertical-align:-0.2em;}
        meter{display:inline-block;box-sizing:border-box;inline-size:5em;block-size:1em;vertical-align:-0.2em;}
        fieldset{border-color:light-dark(#efefef,#bfbfbf);}
        fieldset>legend{width:fit-content;}
        :focus-visible{outline:auto 1px light-dark(#101010,#eeeeee);}
        input:is([type=checkbox i],[type=radio i]):focus-visible{outline-offset:2px;}
        button:enabled:hover,input:is([type=button i],[type=submit i],[type=reset i]):enabled:hover{background-color:light-dark(#e5e5e5,#6b6b6b);border-color:light-dark(#4f4f4f,#6b6b6b);}
        button:enabled:active,input:is([type=button i],[type=submit i],[type=reset i]):enabled:active{background-color:light-dark(#f5f5f5,#616161);border-color:light-dark(#464646,#616161);}
        input:disabled,textarea:disabled,select:disabled{color:light-dark(#545454,#aaa);}
        input:disabled:not([type=checkbox i],[type=radio i],[type=range i],[type=button i],[type=submit i],[type=reset i]),textarea:disabled{background-color:light-dark(rgba(239,239,239,.3),#3b3b3b);border-color:light-dark(rgba(118,118,118,.3),#626262);}
        button:disabled,input:is([type=button i],[type=submit i],[type=reset i]):disabled{color:light-dark(rgba(16,16,16,.35),rgba(255,255,255,.3));background-color:light-dark(#eee,#363636);border-color:light-dark(rgba(118,118,118,.3),#363636);}
        select:disabled{color:light-dark(rgba(16,16,16,.38),rgba(255,255,255,.38));background-color:light-dark(rgba(239,239,239,.3),#2e2e2e);border-color:light-dark(rgba(118,118,118,.3),#4a4a4a);}
        select:is([multiple]:not([size="1"]),[size]:not([size="0"],[size="1"])):disabled{background-color:light-dark(#fff,#2e2e2e);border-color:light-dark(#e2e2e2,#3b3b3b);}
        area, base, basefont, datalist, head, link, meta, noembed, noframes, param, rp, script, style, template, title { display: none }
        """;

    [Fact]
    public void A_hosts_additions_to_the_user_agent_rules_keep_their_declarations()
    {
        var lost = new List<string>();
        // A host hands such a sheet over as a user sheet.
        Assert.True(CheckSheet(HostSheet, StyleOrigin.User, lost) > 100);
        Assert.True(lost.Count == 0, string.Join("\n", lost));
    }
}
