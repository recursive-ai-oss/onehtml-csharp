using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>Random form state for a document: checkedness, selectedness, disabled state and values on the controls it has.</summary>
internal static class RandomFormState
{
    private static readonly string[] s_values = ["", "a", "12", "-3", "0.5", "x@y.example", "  spaced  ", "#ff0000", "2020-01-01", "http://a.example/", "line\nbreak", "99999"];

    /// <summary>Forms and pages that hold every kind of control the state reaches.</summary>
    public static readonly (string Name, string Html)[] Pages =
    [
        ("controls", "<form><fieldset id=fs><legend>Group</legend><label>Name <input id=n name=n value=Bob placeholder=Name required></label>" +
            "<label>Mail <input type=email id=m required></label><label><input type=checkbox id=c checked> Agree</label>" +
            "<input type=radio name=g id=r1 checked aria-label=One><input type=radio name=g id=r2 required aria-label=Two>" +
            "<label for=sel>Pick</label><select id=sel required><option value=''>Choose<option value=a>A<option value=b selected>B</select>" +
            "<select id=ms multiple aria-label=Many><optgroup label=G id=og><option>x<option selected>y</optgroup><option>z</select>" +
            "<textarea id=ta aria-label=Notes placeholder=Notes>hello</textarea><input type=number id=num min=1 max=5 value=3 aria-label=Num>" +
            "<input type=range id=rg min=0 max=10 aria-label=Range><input type=color id=col value=#00ff00 aria-label=Color><input type=date id=dt aria-label=Date>" +
            "<button id=b>Go</button></fieldset></form><label id=lab>Summary of <span id=lbl>sel</span></label><div role=group aria-labelledby=sel id=gl>g</div>" +
            "<div aria-label=wrap><input id=w aria-labelledby=lab value=seed></div>"),
        ("table", "<table><tr><td><input id=a1 type=checkbox required aria-label=A><td><select id=a2 aria-label=S><option>1<option>2</select><tr><td><input id=a3 aria-label=T value=3></table>"),
    ];

    /// <summary>The overrides with a few random changes made to <paramref name="current"/>; null for a document with no controls.</summary>
    public static FormStateOverrides Next(Document doc, FormStateOverrides current, Random rng)
    {
        List<Node> controls = doc.Root.DescendantElements.Where(e => e.Namespace == ElementNamespace.Html && e.LocalName is "input" or "select" or "option" or "optgroup" or "textarea" or "fieldset" or "button").ToList();
        if (controls.Count == 0)
        {
            return current;
        }

        var changes = new List<FormStateChange>();
        int n = 1 + rng.Next(4);
        for (int i = 0; i < n; i++)
        {
            Node e = controls[rng.Next(controls.Count)];
            bool? flag = rng.Next(4) == 0 ? null : rng.Next(2) == 0;
            switch (rng.Next(3))
            {
                case 0 when e.LocalName is "input" or "option":
                    changes.Add(FormStateChange.Checked(e, flag));
                    break;
                case 1:
                    changes.Add(FormStateChange.Disabled(e, flag));
                    break;
                case 2 when e.LocalName is "input" or "textarea":
                    changes.Add(FormStateChange.InputValue(e, rng.Next(5) == 0 ? null : s_values[rng.Next(s_values.Length)]));
                    break;
                default:
                    changes.Add(FormStateChange.Indeterminate(e, flag));
                    break;
            }
        }

        return current.With(changes.ToArray());
    }
}
