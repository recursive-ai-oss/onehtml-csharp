using System;
using System.Collections.Generic;
using System.Globalization;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Single-element attribute and class edits on a page full of form controls, whose sheet reads form state, language and direction: the styles that
/// the restyle of a commit gives must equal the styles of a fresh document, and an edit that no state pseudo-class reads must restyle only its element.
/// </summary>
public class RestyleReachTests
{
    private const string Sheet = @"
:disabled{color:red} :enabled{color:blue} :checked{background-color:green} :required{opacity:.5} :optional{font-size:20px}
:read-write{margin:3px} :read-only{padding:2px} :valid{outline-style:solid} :invalid{display:inline-block} :placeholder-shown{visibility:hidden}
:indeterminate{border:1px solid red} :default{width:7px} :in-range{height:9px} :out-of-range{line-height:2}
:lang(en){font-weight:bold} :dir(rtl){text-align:right} fieldset:disabled input{color:green} form:valid{background-color:red} fieldset:invalid{color:blue}
details[open]{display:block} option:checked{color:red} [data-x]{letter-spacing:1px} [aria-label]{word-spacing:2px} .a{color:green}";

    private const string Body = @"<!DOCTYPE html><html><head><style>" + Sheet + @"</style></head><body>
<form id=f><fieldset id=fs><legend>L</legend>
<input id=t1 type=text required placeholder=p><input id=t2 type=text value=v><input id=c1 type=checkbox checked><input id=r1 type=radio name=g checked><input id=r2 type=radio name=g>
<input id=n1 type=number min=1 max=5 value=3><input id=n2 type=number min=1 max=5 value=9>
<select id=s1><option id=o1>a</option><option id=o2 selected>b</option></select><textarea id=ta required></textarea><button id=b1>go</button>
</fieldset><fieldset id=fs2 disabled><input id=d1 type=text><input id=d2 type=checkbox></fieldset></form>
<div id=ce contenteditable=true lang=en><p id=p1>x</p><span id=sp dir=rtl>y</span></div><details id=dt><summary>s</summary><p id=p2>z</p></details>
<ul><li id=l1 class=a>1</li><li id=l2 data-x=1>2</li></ul></body></html>";

    private static readonly string[] Names =
    [
        "style", "data-x", "aria-label", "title", "role", "disabled", "checked", "required", "readonly", "contenteditable", "lang", "dir", "value", "min", "max",
        "type", "name", "form", "selected", "placeholder", "open", "hidden", "class", "id", "multiple", "tabindex", "href", "pattern", "maxlength",
    ];

    [Fact]
    public void Random_single_element_edits_restyle_to_what_a_fresh_document_gets()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var r = new Random(seed);
            MutableDocument doc = MutableDocument.Parse(Body);
            WorkingSnapshot snap = doc.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(snap.Document);
            styles.ComputeAll();
            for (int step = 0; step < 40; step++)
            {
                var elements = new List<MutableNode>();
                Collect(doc.DocumentElement, elements);
                MutableNode n = elements[r.Next(elements.Count)];
                string name = Names[r.Next(Names.Length)];
                string what;
                if (r.Next(4) == 0 && n.HasAttribute(name))
                {
                    n.RemoveAttribute(name);
                    what = "remove " + name;
                }
                else
                {
                    string v = name switch
                    {
                        "style" => "color:" + (r.Next(2) == 0 ? "red" : "blue"),
                        "class" => r.Next(2) == 0 ? "a" : "b",
                        "id" => "x" + r.Next(5),
                        "lang" => r.Next(2) == 0 ? "en" : "fr",
                        "dir" => r.Next(2) == 0 ? "rtl" : "ltr",
                        "type" => r.Next(3) == 0 ? "checkbox" : r.Next(2) == 0 ? "number" : "text",
                        "value" or "min" or "max" => r.Next(12).ToString(CultureInfo.InvariantCulture),
                        _ => r.Next(3) == 0 ? "" : "1",
                    };
                    n.SetAttribute(name, v);
                    what = "set " + name + "=" + v;
                }

                DocumentCommit commit = doc.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                _ = commit.Snapshot;
                RestyleResult rr = styles.Restyle(commit);
                DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
                foreach (Node e in commit.Snapshot.Document.Root.DescendantElements)
                {
                    string? diff = rr.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e));
                    Assert.True(diff is null, $"seed {seed} step {step} {what} on <{n.LocalName}>: <{e.LocalName}> #{e.Index} differs in {diff}");
                }

                styles = rr.Styles;
                snap = commit.Snapshot;
            }
        }
    }

    [Theory]
    [InlineData("style", "color:red")]
    [InlineData("data-x", "2")]
    [InlineData("aria-label", "n")]
    public void An_attribute_no_state_pseudo_class_reads_restyles_only_its_element(string name, string value)
    {
        MutableDocument doc = MutableDocument.Parse(Body);
        WorkingSnapshot snap = doc.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(snap.Document);
        styles.ComputeAll();
        MutableNode li = doc.GetElementById("l2");
        li.SetAttribute(name, value);
        DocumentCommit commit = doc.Commit();
        _ = commit.Snapshot;
        RestyleResult rr = styles.Restyle(commit);
        Assert.False(rr.FullRecompute);
        Assert.True(rr.RestyledElements.Count <= 1, "restyled " + rr.RestyledElements.Count);
        GC.KeepAlive(snap);
    }

    private static void Collect(MutableNode parent, List<MutableNode> into)
    {
        for (MutableNode c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element)
            {
                into.Add(c);
                Collect(c, into);
            }
        }
    }
}
