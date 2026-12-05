using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Form control state kept on the node (HTML 4.10.5.4, 4.10.7), activation of disabled controls, the submit, label and focus hooks, and the host-fed state.</summary>
public class FormStateTests
{
    private sealed class Host : EventHostHooks
    {
        public List<string> Log { get; } = [];

        public bool AllowSubmit { get; set; } = true;

        public override bool BeforeSubmit(MutableNode form, MutableNode submitter)
        {
            Log.Add("before-submit");
            return AllowSubmit;
        }

        public override void SubmitForm(MutableNode form, MutableNode submitter) => Log.Add("submit");

        public override void ResetForm(MutableNode form) => Log.Add("reset");

        public override void FocusLabeledControl(MutableNode label, MutableNode control) => Log.Add("label-focus:" + control.GetAttribute("id"));

        public override void FocusChanged(MutableNode oldFocus, MutableNode newFocus) => Log.Add("focus:" + (newFocus.IsNull ? "none" : newFocus.GetAttribute("id")));
    }

    private static void Click(MutableDocument d, string id) =>
        EV.In(d, id).DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true));

    [Fact] // HTML 4.10.5.4: the attribute drives checkedness until the dirty flag is set
    public void Checked_attribute_drives_checkedness_until_dirty()
    {
        MutableDocument d = EV.Doc("<input id=c type=checkbox>");
        MutableNode c = EV.In(d, "c");
        Assert.False(c.Checked);
        c.SetAttribute("checked", "");
        Assert.True(c.Checked);
        Assert.True(c.Matches(":checked"));
        c.RemoveAttribute("checked");
        Assert.False(c.Checked);

        c.Checked = true;
        Assert.True(c.CheckednessIsDirty);
        Assert.False(c.HasAttribute("checked"));
        Assert.True(c.Matches(":checked"));
        c.SetAttribute("checked", "");
        c.RemoveAttribute("checked");
        Assert.True(c.Checked);

        c.ResetFormState();
        Assert.False(c.CheckednessIsDirty);
        Assert.False(c.Checked);
        c.SetAttribute("checked", "");
        Assert.True(c.Checked);
    }

    [Fact] // HTML 4.10.5.1.16: checking a radio unchecks the group, also when the checked attribute is added
    public void Radio_group_gives_way()
    {
        MutableDocument d = EV.Doc("<form><input id=a type=radio name=g checked><input id=b type=radio name=g><input id=o type=radio name=other checked></form>");
        MutableNode a = EV.In(d, "a");
        MutableNode b = EV.In(d, "b");
        MutableNode o = EV.In(d, "o");
        b.Checked = true;
        Assert.False(a.Checked);
        Assert.True(b.Checked);
        Assert.True(o.Checked);
        Assert.False(a.CheckednessIsDirty);

        // a is not dirty, so the attribute still counts when it is added again.
        a.RemoveAttribute("checked");
        Assert.False(a.Checked);
        a.SetAttribute("checked", "");
        Assert.True(a.Checked);
        Assert.False(b.Checked);
    }

    [Fact] // HTML 4.10.7: selectedness, and a single-choice select keeps one
    public void Option_selectedness_is_kept_apart_from_the_attribute()
    {
        MutableDocument d = EV.Doc("<select id=s><option id=o1 selected>1<option id=o2>2</select><select id=m multiple><option id=m1 selected>1<option id=m2>2</select>");
        MutableNode o1 = EV.In(d, "o1");
        MutableNode o2 = EV.In(d, "o2");
        Assert.True(o1.Checked);
        o2.Checked = true;
        Assert.False(o1.Checked);
        Assert.True(o2.Matches(":checked"));
        Assert.False(o1.Matches(":checked"));
        Assert.True(o1.HasAttribute("selected"));

        MutableNode m1 = EV.In(d, "m1");
        MutableNode m2 = EV.In(d, "m2");
        m2.Checked = true;
        Assert.True(m1.Checked);
        Assert.True(m2.Checked);
    }

    [Fact] // HTML 4.10.18.5: a disabled control has no activation behaviour
    public void Disabled_controls_do_not_toggle_or_forward()
    {
        MutableDocument d = EV.Doc("<input id=c type=checkbox disabled><label id=l for=c>x</label><fieldset disabled><input id=f type=checkbox></fieldset><input id=e type=checkbox>");
        var log = new List<string>();
        foreach (string id in new[] { "c", "f", "e" })
        {
            MutableNode n = EV.In(d, id);
            n.AddEventListener("click", _ => log.Add("click:" + id));
            n.AddEventListener("change", _ => log.Add("change:" + id));
        }

        Click(d, "c");
        Click(d, "f");
        Click(d, "l");
        Assert.False(EV.In(d, "c").Checked);
        Assert.False(EV.In(d, "f").Checked);
        Assert.DoesNotContain("change:c", log);
        Assert.DoesNotContain("change:f", log);

        // The label forwarded nothing: the only click events are the two dispatched directly.
        Assert.Equal(2, log.FindAll(x => x.StartsWith("click:", System.StringComparison.Ordinal)).Count);

        // Enabling the control (an override, as the host's DOM property would) makes the label work.
        d.SetDisabledOverride(EV.In(d, "c"), false);
        log.Clear();
        Click(d, "l");
        Assert.True(EV.In(d, "c").Checked);
        Assert.Contains("change:c", log);

        // A fieldset override disables its controls.
        MutableNode e = EV.In(d, "e");
        d.SetDisabledOverride(e, true);
        Click(d, "e");
        Assert.False(e.Checked);
    }

    [Fact] // activation toggles checkedness and sets the dirty flag without touching the markup
    public void Click_toggles_checkedness_not_the_attribute()
    {
        MutableDocument d = EV.Doc("<input id=c type=checkbox checked>");
        MutableNode c = EV.In(d, "c");
        Click(d, "c");
        Assert.False(c.Checked);
        Assert.True(c.HasAttribute("checked"));
        Assert.True(c.CheckednessIsDirty);
        Assert.False(c.Matches(":checked"));
    }

    [Fact] // a canceled click puts back the dirty flag too
    public void Canceled_click_restores_the_dirty_flag()
    {
        MutableDocument d = EV.Doc("<input id=c type=checkbox>");
        MutableNode c = EV.In(d, "c");
        c.AddEventListener("click", e => e.PreventDefault());
        Click(d, "c");
        Assert.False(c.Checked);
        Assert.False(c.CheckednessIsDirty);
    }

    [Fact]
    public void Label_focus_hook_runs_before_the_forwarded_click()
    {
        var h = new Host();
        MutableDocument d = EV.Doc("<label id=l>t<input id=c type=checkbox></label>");
        d.EventHooks = h;
        EV.In(d, "c").AddEventListener("click", _ => h.Log.Add("click"));
        Click(d, "l");
        Assert.Equal(["label-focus:c", "click"], h.Log);
        Assert.True(EV.In(d, "c").Checked);
    }

    [Fact]
    public void BeforeSubmit_can_stop_the_submission()
    {
        var h = new Host();
        MutableDocument d = EV.Doc("<form id=f><button id=s>go</button></form>");
        d.EventHooks = h;
        var events = new List<string>();
        EV.In(d, "f").AddEventListener("submit", _ => events.Add("submit-event"));
        h.AllowSubmit = false;
        Click(d, "s");
        Assert.Equal(["before-submit"], h.Log);
        Assert.Empty(events);
        h.AllowSubmit = true;
        h.Log.Clear();
        Click(d, "s");
        Assert.Equal(["before-submit", "submit"], h.Log);
        Assert.Single(events);
    }

    [Fact]
    public void Reset_button_clears_dirty_state_before_the_host_hears_of_it()
    {
        var h = new Host();
        MutableDocument d = EV.Doc("<form id=f><input id=c type=checkbox checked><input id=r type=reset></form>");
        d.EventHooks = h;
        MutableNode c = EV.In(d, "c");
        c.Checked = false;
        d.SetFormState(c, FormStateKind.UserInteracted, true);
        Click(d, "r");
        Assert.Equal(["reset"], h.Log);
        Assert.True(c.Checked);
        Assert.False(c.CheckednessIsDirty);
        Assert.Null(d.GetFormState(c, FormStateKind.UserInteracted));
    }

    private static string Color(LiveDocumentStyles live, MutableDocument d, WorkingSnapshot s, string id) =>
        live.GetStyle(s.ToNode(EV.In(d, id))).GetPropertyValue("color");

    [Fact] // the cascade reads checkedness, and the narrow restyle equals a fresh computation
    public void Cascade_reads_checkedness_and_restyles_narrowly()
    {
        MutableDocument d = EV.Doc("<style>input:checked{color:red} input[type=text]:valid{color:green} input:user-invalid{color:blue} [popover]{color:black} div:popover-open{color:orange}</style>" +
            "<input id=a type=checkbox checked><input id=b type=checkbox><input id=t type=text required><div id=p popover>x</div>");
        WorkingSnapshot s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        Assert.Equal("red", Color(live, d, s0, "a"));
        Assert.NotEqual("red", Color(live, d, s0, "b"));

        EV.In(d, "a").Checked = false;
        EV.In(d, "b").Checked = true;
        var changes = new List<FormStateChange>();
        Assert.True(d.TakeFormStateChanges(s0, changes) > 0);
        live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(changes));
        Assert.NotEqual("red", Color(live, d, s0, "a"));
        Assert.Equal("red", Color(live, d, s0, "b"));

        DocumentStyles fresh = DocumentStyles.Create(s0.Document, new StyleContext { FormState = d.GetFormStateOverrides(s0) });
        foreach (string id in new[] { "a", "b", "t", "p" })
        {
            Node n = s0.ToNode(EV.In(d, id));
            Assert.Equal(fresh.GetStyle(n).GetPropertyValue("color"), live.GetStyle(n).GetPropertyValue("color"));
        }

        // Nothing changed since: nothing to take.
        changes.Clear();
        Assert.Equal(0, d.TakeFormStateChanges(s0, changes));
    }

    [Fact] // validity and the user-interacted flag are fed by the host
    public void User_valid_and_user_invalid_follow_the_host()
    {
        MutableDocument d = EV.Doc("<input id=t type=text required><input id=u type=text>");
        MutableNode t = EV.In(d, "t");
        Assert.True(t.Matches(":invalid"));
        Assert.False(t.Matches(":user-invalid"));
        d.SetFormState(t, FormStateKind.UserInteracted, true);
        Assert.True(t.Matches(":user-invalid"));
        Assert.False(t.Matches(":user-valid"));
        d.SetFormState(t, FormStateKind.Valid, true);
        Assert.True(t.Matches(":valid"));
        Assert.True(t.Matches(":user-valid"));
        Assert.False(t.Matches(":user-invalid"));

        MutableNode u = EV.In(d, "u");
        d.SetFormState(u, FormStateKind.Valid, false);
        Assert.True(u.Matches(":invalid"));
        Assert.False(u.Matches(":user-invalid"));
    }

    [Fact] // a form is :valid when none of its controls is invalid, with the host's validity
    public void Form_validity_follows_its_controls()
    {
        MutableDocument d = EV.Doc("<form id=f><input id=i type=text></form>");
        MutableNode f = EV.In(d, "f");
        Assert.True(f.Matches(":valid"));
        d.SetFormState(EV.In(d, "i"), FormStateKind.Valid, false);
        Assert.True(f.Matches(":invalid"));
    }

    [Fact] // the UA sheet hides a popover until the host says it is open
    public void Popover_and_modal_are_host_fed()
    {
        MutableDocument d = EV.Doc("<div id=p popover>x</div><dialog id=m>y</dialog>");
        WorkingSnapshot s = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s.Document));
        Node p = s.ToNode(EV.In(d, "p"));
        Assert.Equal("none", live.GetStyle(p).GetPropertyValue("display"));
        Assert.False(EV.In(d, "p").Matches(":popover-open"));

        d.SetFormState(EV.In(d, "p"), FormStateKind.PopoverOpen, true);
        d.SetFormState(EV.In(d, "m"), FormStateKind.Modal, true);
        Assert.True(EV.In(d, "p").Matches(":popover-open"));
        Assert.True(EV.In(d, "m").Matches(":modal"));
        var changes = new List<FormStateChange>();
        d.TakeFormStateChanges(s, changes);
        live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(changes));
        Assert.NotEqual("none", live.GetStyle(p).GetPropertyValue("display"));
        Assert.True(live.ChangedElementCount > 0);

        d.SetFormState(EV.In(d, "p"), FormStateKind.PopoverOpen, null);
        Assert.False(EV.In(d, "p").Matches(":popover-open"));
    }

    [Fact] // focus moved through Focus.Update reaches the styles with its source
    public void Focus_state_flows_to_the_styles()
    {
        var h = new Host();
        MutableDocument d = EV.Doc("<style>button:focus-visible{color:red} button:focus{background-color:blue} div:focus-within{color:green}</style><div id=w><button id=b>b</button></div>");
        d.EventHooks = h;
        WorkingSnapshot s = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s.Document));
        MutableNode b = EV.In(d, "b");

        Assert.True(Focus.FocusElementWithSource(b, FocusSource.Keyboard));
        Assert.Contains("focus:b", h.Log);
        live.ApplyState(d.GetElementStateChange(s));
        Node bn = s.ToNode(b);
        Assert.Equal("red", live.GetStyle(bn).GetPropertyValue("color"));
        Assert.Equal("green", live.GetStyle(s.ToNode(EV.In(d, "w"))).GetPropertyValue("color"));
        Assert.True(b.Matches(":focus-visible"));

        // Pointer focus on a button: :focus matches, :focus-visible does not.
        Focus.Unfocus(b);
        Assert.True(Focus.FocusElementWithSource(b, FocusSource.PointingDevice, FocusTrigger.Click));
        live.ApplyState(d.GetElementStateChange(s));
        Assert.NotEqual("red", live.GetStyle(bn).GetPropertyValue("color"));
        Assert.False(b.Matches(":focus-visible"));
        Assert.True(b.Matches(":focus"));
    }

    [Fact] // :target is host-fed like :popover-open: the host names the element, a narrow restyle follows
    public void Target_is_host_fed_and_restyles_narrowly()
    {
        MutableDocument d = EV.Doc("<style>:target{color:red} div:target-within{background-color:blue}</style><div id=w><p id=t>x</p></div><p id=o>y</p>");
        WorkingSnapshot s = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s.Document));
        MutableNode t = EV.In(d, "t");
        Assert.False(t.Matches(":target"));
        d.TargetElement = t;
        Assert.True(t.Matches(":target"));
        Assert.True(EV.In(d, "w").Matches(":target-within"));
        live.ApplyState(d.GetElementStateChange(s));
        Assert.Equal("red", live.GetStyle(s.ToNode(t)).GetPropertyValue("color"));
        Assert.Equal("blue", live.GetStyle(s.ToNode(EV.In(d, "w"))).GetPropertyValue("background-color"));
        Assert.NotEqual("red", live.GetStyle(s.ToNode(EV.In(d, "o"))).GetPropertyValue("color"));

        d.TargetElement = default;
        live.ApplyState(d.GetElementStateChange(s));
        Assert.NotEqual("red", live.GetStyle(s.ToNode(t)).GetPropertyValue("color"));
        Assert.False(t.Matches(":target"));
    }
}
