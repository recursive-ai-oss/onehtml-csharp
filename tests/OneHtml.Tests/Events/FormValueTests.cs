using System.Collections.Generic;
using System.Runtime.InteropServices;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>The value of an input or textarea kept on the node (HTML 4.10.5.4 value modes and the dirty value flag), and how the cascade reads it.</summary>
public class FormValueTests
{
    [Fact] // 4.10.5.4 "value" mode: the attribute drives the value until a user or script sets it
    public void Value_mode_follows_the_attribute_until_dirty()
    {
        MutableDocument d = EV.Doc("<input id=t value='a\nb'>");
        MutableNode t = EV.In(d, "t");
        Assert.Equal("ab", t.Value); // the value sanitization algorithm drops newlines
        Assert.False(t.ValueIsDirty);
        t.SetAttribute("value", "x");
        Assert.Equal("x", t.Value);

        t.Value = "typed";
        Assert.True(t.ValueIsDirty);
        Assert.Equal("typed", t.Value);
        Assert.Equal("x", t.GetAttribute("value"));
        t.SetAttribute("value", "y");
        Assert.Equal("typed", t.Value);

        t.ResetFormState();
        Assert.False(t.ValueIsDirty);
        Assert.Equal("y", t.Value);
    }

    [Fact] // the other value modes
    public void Default_default_on_and_filename_modes()
    {
        MutableDocument d = EV.Doc("<input id=h type=hidden><input id=c type=checkbox><input id=f type=file><input id=s type=submit value=Go>");
        MutableNode h = EV.In(d, "h");
        Assert.Equal(string.Empty, h.Value);
        h.Value = "k";
        Assert.Equal("k", h.GetAttribute("value"));
        Assert.False(h.ValueIsDirty);

        MutableNode c = EV.In(d, "c");
        Assert.Equal("on", c.Value);
        c.Value = "yes";
        Assert.Equal("yes", c.GetAttribute("value"));

        MutableNode f = EV.In(d, "f");
        f.Value = string.Empty;
        Assert.Throws<DomException>(() => f.Value = "x");
        Assert.Equal("Go", EV.In(d, "s").Value);
    }

    [Theory] // 4.10.5.1: the sanitization of what is set
    [InlineData("<input id=i type=url>", " http://a.example/ \n", "http://a.example/")]
    [InlineData("<input id=i type=email multiple>", " a@b.example , c@d.example ", "a@b.example,c@d.example")]
    [InlineData("<input id=i type=number>", "abc", "")]
    [InlineData("<input id=i type=number>", "12.5", "12.5")]
    [InlineData("<input id=i type=color>", "#AbCdEf", "#abcdef")]
    [InlineData("<input id=i type=color>", "red", "#000000")]
    [InlineData("<input id=i type=date>", "2020-02-30", "")]
    [InlineData("<input id=i type=date>", "2020-02-29", "2020-02-29")]
    [InlineData("<input id=i type=datetime-local>", "2020-02-29 10:30:00", "2020-02-29T10:30")]
    [InlineData("<input id=i type=range min=0 max=10 step=2>", "7", "8")]
    [InlineData("<input id=i type=range min=0 max=10 step=2>", "99", "10")]
    [InlineData("<input id=i type=range min=0 max=10>", "x", "5")]
    public void Setting_a_value_sanitizes_it(string html, string set, string expected)
    {
        MutableDocument d = EV.Doc(html);
        MutableNode i = EV.In(d, "i");
        i.Value = set;
        Assert.Equal(expected, i.Value);
        Assert.True(i.ValueIsDirty);
    }

    [Fact] // 4.10.11: a textarea's value is its text until set; newlines are normalized
    public void Textarea_value()
    {
        MutableDocument d = EV.Doc("<textarea id=t>one</textarea>");
        MutableNode t = EV.In(d, "t");
        Assert.Equal("one", t.Value);
        t.Value = "a\r\nb\rc";
        Assert.Equal("a\nb\nc", t.Value);
        Assert.True(t.ValueIsDirty);
        t.ResetFormState();
        Assert.Equal("one", t.Value);
        Assert.Throws<System.ArgumentException>(() => EV.Doc("<p id=p></p>").Root.QuerySelector("#p").Value = "x");
    }

    [Fact] // the selectors read the value a script set
    public void Placeholder_shown_and_range_read_the_value()
    {
        MutableDocument d = EV.Doc("<input id=t placeholder=p><textarea id=a placeholder=q></textarea><input id=n type=number min=1 max=5 value=3>");
        MutableNode t = EV.In(d, "t");
        MutableNode a = EV.In(d, "a");
        MutableNode n = EV.In(d, "n");
        Assert.True(t.Matches(":placeholder-shown"));
        Assert.True(a.Matches(":placeholder-shown"));
        t.Value = "x";
        a.Value = "y";
        Assert.False(t.Matches(":placeholder-shown"));
        Assert.False(a.Matches(":placeholder-shown"));
        t.Value = string.Empty;
        Assert.True(t.Matches(":placeholder-shown"));

        Assert.True(n.Matches(":in-range"));
        n.Value = "9";
        Assert.True(n.Matches(":out-of-range"));
        Assert.False(n.Matches(":in-range"));
        n.ResetFormState();
        Assert.True(n.Matches(":in-range"));
    }

    [Fact] // a required control is invalid while its value is empty
    public void Validity_reads_the_value_and_checkedness()
    {
        MutableDocument d = EV.Doc("<input id=t required><input id=c type=checkbox required><input id=n type=number max=5 value=1>");
        MutableNode t = EV.In(d, "t");
        MutableNode c = EV.In(d, "c");
        Assert.True(t.Matches(":invalid"));
        t.Value = "ok";
        Assert.True(t.Matches(":valid"));
        Assert.True(c.Matches(":invalid"));
        c.Checked = true;
        Assert.True(c.Matches(":valid"));
        EV.In(d, "n").Value = "7";
        Assert.True(EV.In(d, "n").Matches(":invalid"));
    }

    [Fact] // snapshot path: the overrides carry the value; the live restyle equals a fresh one
    public void Cascade_reads_the_value_and_restyles_narrowly()
    {
        MutableDocument d = EV.Doc("<style>input:placeholder-shown{color:red} input:out-of-range{color:blue} form:invalid{color:green}</style>" +
            "<form id=f><input id=t placeholder=p><input id=n type=number max=5 value=1></form>");
        WorkingSnapshot s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        string Color(string id) => live.GetStyle(s0.ToNode(EV.In(d, id))).GetPropertyValue("color");
        Assert.Equal("red", Color("t"));
        Assert.NotEqual("blue", Color("n"));

        EV.In(d, "t").Value = "typed";
        EV.In(d, "n").Value = "9";
        var changes = new List<FormStateChange>();
        Assert.True(d.TakeFormStateChanges(s0, changes) > 0);
        Assert.Contains(changes, c => c.Kind == FormStateKind.Value && c.Text == "typed");
        live.ApplyFormState(CollectionsMarshal.AsSpan(changes));
        Assert.NotEqual("red", Color("t"));
        Assert.Equal("blue", Color("n"));
        Assert.Equal("green", Color("f")); // the form is invalid: its number is out of range

        FormStateOverrides form = d.GetFormStateOverrides(s0);
        Assert.Equal("typed", form.GetValue(s0.ToNode(EV.In(d, "t"))));
        DocumentStyles fresh = DocumentStyles.Create(s0.Document, new StyleContext { FormState = form });
        foreach (string id in new[] { "f", "t", "n" })
        {
            Node node = s0.ToNode(EV.In(d, id));
            Assert.Equal(fresh.GetStyle(node).GetPropertyValue("color"), live.GetStyle(node).GetPropertyValue("color"));
        }

        // Clearing it hands the element back to its attributes.
        EV.In(d, "t").ResetFormState();
        changes.Clear();
        d.TakeFormStateChanges(s0, changes);
        live.ApplyFormState(CollectionsMarshal.AsSpan(changes));
        Assert.Equal("red", Color("t"));
        Assert.Null(live.GetContext().FormState.GetValue(s0.ToNode(EV.In(d, "t"))));
    }

    [Fact] // the overrides are values: equal content is equal, and they report what differs
    public void Overrides_compare_and_diff_values()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b><textarea id=c></textarea>");
        WorkingSnapshot s = d.Snapshot();
        Node a = s.ToNode(EV.In(d, "a"));
        Node b = s.ToNode(EV.In(d, "b"));
        Node c = s.ToNode(EV.In(d, "c"));
        FormStateOverrides x = FormStateOverrides.Empty.WithValue(a, "1").WithChecked(b, true);
        FormStateOverrides y = FormStateOverrides.Empty.WithValue(a, "1").WithChecked(b, true);
        Assert.Equal(x, y);
        Assert.Equal("1", x.GetValue(a));
        Assert.Null(x.GetValue(b));
        FormStateOverrides z = y.WithValue(a, "2").WithValue(c, "t");
        Assert.NotEqual(x, z);
        Assert.Equal(new[] { a, c }, x.GetDifferences(z));
        Assert.Equal(new[] { a, b, c }, FormStateOverrides.Empty.GetDifferences(z.WithChecked(b, true)));
        Assert.Equal(x, x.WithValue(c, "q").WithValue(c, null));
        Assert.Throws<System.ArgumentException>(() => new FormStateChange(a, FormStateKind.Value, true));
    }
}
