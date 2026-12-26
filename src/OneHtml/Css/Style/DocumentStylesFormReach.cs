using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

// Which elements' own form state (HTML 4.16.3) a form control that came, went, moved or changed can change. A control reaches the forms and
// fieldsets that hold it (validity), its radio group, its select, the default button of its form and, as a first legend, the rest of its
// fieldset: never the other controls of the page.
public sealed partial class DocumentStyles
{
    // The elements with a form attribute, which can have an owner anywhere in the document. Found once by a walk, then carried from view to view.
    private HashSet<int>? _formAttributed;

    private HashSet<int> FormAttributed()
    {
        if (_formAttributed is { } known)
        {
            return known;
        }

        var found = new HashSet<int>();
        foreach (Node e in AllElements(_doc))
        {
            if (e.HasAttribute("form"))
            {
                found.Add(e.Index);
            }
        }

        return _formAttributed = found;
    }

    // Takes what is known about form attributes over to the view of the next document.
    private void CarryFormAttributed(DocumentStyles view, StyleChange change)
    {
        if (view._formAttributed is not null || _formAttributed is not { } known || change.Seed is not { } seed)
        {
            return;
        }

        var next = new HashSet<int>();
        foreach (int old in known)
        {
            int to = change.OldToNew is null ? old : change.OldToNew[old];
            if (to >= 0 && view._doc.GetNode(to).HasAttribute("form"))
            {
                next.Add(to);
            }
        }

        foreach (int root in seed.Inserted)
        {
            foreach (int i in Subtree(view._doc, root))
            {
                if (view._doc.GetNode(i).HasAttribute("form"))
                {
                    next.Add(i);
                }
            }
        }

        foreach (ElementChange ch in change.Elements)
        {
            if (ch.NodeIndex >= 0 && ch.NodeIndex < view._doc.NodeCount && ch.AttributeNames is not { Count: 0 }
                && view._doc.Arena.Kind[ch.NodeIndex] == (byte)NodeKind.Element && view._doc.GetNode(ch.NodeIndex).HasAttribute("form"))
            {
                next.Add(ch.NodeIndex);
            }
        }

        view._formAttributed = next;
    }

    // The elements of a subtree, its shadow trees included.
    private static IEnumerable<int> Subtree(Document doc, int root)
    {
        Arena a = doc.Arena;
        var stack = new Stack<int>();
        stack.Push(root);
        while (stack.TryPop(out int n))
        {
            if (a.Kind[n] == (byte)NodeKind.Element)
            {
                yield return n;
                int shadow = a.Aux[n];
                if (shadow >= 0 && a.Kind[shadow] == (byte)NodeKind.ShadowRoot)
                {
                    stack.Push(shadow);
                }
            }

            for (int c = a.First[n]; c >= 0; c = a.Next[c])
            {
                stack.Push(c);
            }
        }
    }

    // Collects what form controls reach, in the old document and the new one, and adds it to a plan.
    private sealed class FormReach(DocumentStyles old, DocumentStyles view, StyleChange? change, int[]? newToOld, IReadOnlyList<Invalidation> state, InvalidationPlan plan, bool pseudo)
    {
        private readonly int[]? _oldToNew = change?.OldToNew is { } map ? map as int[] ?? [.. map] : null;

        private readonly IReadOnlyList<Invalidation> _validity = old._engine.Db.Invalidation.Get(FeatureKind.State, InvalidationMap.Validity, pseudo);
        // :default reads attributes and the tree, so a change of state alone leaves it.
        private readonly bool _defaults = change is not null && old._engine.Db.Invalidation.Get(FeatureKind.State, InvalidationMap.Default, pseudo).Count > 0;

        // Forms and fieldsets (indices in the new document) a control below or of theirs changed in.
        private readonly HashSet<int> _holders = [];
        private readonly HashSet<int> _submitForms = [];
        private readonly HashSet<int> _selects = [];
        private readonly HashSet<int> _fieldsets = [];
        private readonly HashSet<(bool, int)> _groups = [];

        // A form is :valid while nothing in it is invalid: its answer can move only when a control looked at here is invalid before or after.
        private bool _invalid;

        private void Note(int oldIndex, int newIndex) =>
            _invalid = _invalid || (_validity.Count > 0 && (Invalid(old, oldIndex) || Invalid(view, newIndex)));

        private static bool Invalid(DocumentStyles styles, int index)
        {
            if (index < 0)
            {
                return false;
            }

            Node e = styles._doc.GetNode(index);
            return !ElementState.IsHtml(e, "form") && !ElementState.IsHtml(e, "fieldset") && ElementState.IsValidMatch(e, false, styles._match.State?.FormState);
        }

        private int New(int i) => _oldToNew is null ? i : _oldToNew[i];

        private int Old(int i) => OldIndex(newToOld, i);

        // An element whose own state pseudo-classes may answer otherwise (an index of the new document).
        public void Add(int index)
        {
            Note(Old(index), index);
            plan.Add(state, index);
        }

        // A form control that came (no old index), went (no new one), moved or changed.
        public void Touch(int oldIndex, int newIndex)
        {
            Note(oldIndex, newIndex);
            if (newIndex >= 0 && oldIndex >= 0)
            {
                plan.Add(state, newIndex);
            }

            if (oldIndex >= 0)
            {
                Around(old._doc, oldIndex, isOld: true);
            }

            if (newIndex >= 0)
            {
                Around(view._doc, newIndex, isOld: false);
            }
        }

        private void AddFrom(int index, bool isOld)
        {
            int now = isOld ? New(index) : index;
            if (now >= 0)
            {
                Add(now);
            }
            else if (isOld)
            {
                Note(index, -1);
            }
        }

        private void Holder(int index, bool isOld)
        {
            int now = isOld ? New(index) : index;
            if (now >= 0)
            {
                _holders.Add(now);
            }
        }

        // What depends on the control at its place in one of the two documents.
        public void Around(Document doc, int index, bool isOld)
        {
            Arena a = doc.Arena;
            Node e = doc.GetNode(index);
            bool html = e.Namespace == ElementNamespace.Html;
            for (int p = a.Parent[index]; p >= 0 && a.Kind[p] == (byte)NodeKind.Element; p = a.Parent[p])
            {
                Node above = doc.GetNode(p);
                if (ElementState.IsHtml(above, "form") || ElementState.IsHtml(above, "fieldset"))
                {
                    Holder(p, isOld);
                }
                else if (ElementState.IsHtml(above, "select"))
                {
                    Select(doc, p, isOld);
                }
            }

            int owner = ElementState.FormOwner(e);
            if (owner >= 0)
            {
                Holder(owner, isOld);
                if (_defaults && ElementState.IsSubmitButton(e))
                {
                    int now = isOld ? New(owner) : owner;
                    if (now >= 0)
                    {
                        _submitForms.Add(now);
                    }
                }
            }

            if (!html)
            {
                return;
            }

            if (e.LocalName == "select")
            {
                Select(doc, index, isOld);
            }
            else if (e.LocalName == "legend")
            {
                Node fieldset = e.ParentElement;
                int now = fieldset.IsNull ? -1 : isOld ? New(fieldset.Index) : fieldset.Index;
                if (now >= 0 && ElementState.IsHtml(fieldset, "fieldset") && _fieldsets.Add(now))
                {
                    // Which legend is the first decides what a disabled fieldset disables.
                    foreach (int i in Subtree(view._doc, now))
                    {
                        Add(i);
                    }
                }
            }
            else if (ElementState.GetInputType(e) == InputType.Radio && doc.Index.Forms is { } forms
                && forms.RadioGroupOf.TryGetValue(index, out int group) && _groups.Add((isOld, group)))
            {
                foreach (int member in forms.RadioGroupMembers[group])
                {
                    AddFrom(member, isOld);
                    Holder(member, isOld);
                }
            }
        }

        private void Select(Document doc, int select, bool isOld)
        {
            int now = isOld ? New(select) : select;
            if (now >= 0 && _selects.Add(now))
            {
                foreach (int i in Subtree(view._doc, now))
                {
                    Add(i);
                }
            }
        }

        // Adds what the collected forms and fieldsets came to. Their validity is compared first: a selector leads from a form to all it holds.
        public void Finish()
        {
            Arena a = view._doc.Arena;
            if (_invalid)
            {
                foreach (int holder in _holders)
                {
                    Node now = view._doc.GetNode(holder);
                    int was = Old(holder);
                    if ((ElementState.IsHtml(now, "form") || ElementState.IsHtml(now, "fieldset")) && was >= 0
                        && ElementState.IsValidMatch(old._doc.GetNode(was), true, old._match.State?.FormState) != ElementState.IsValidMatch(now, true, view._match.State?.FormState))
                    {
                        plan.Add(_validity, holder);
                    }
                }
            }

            foreach (int form in _submitForms)
            {
                int was = Old(form);
                if (was >= 0)
                {
                    AddDefaultButton(old, was, isOld: true);
                }

                AddDefaultButton(view, form, isOld: false);
            }
        }

        private void AddDefaultButton(DocumentStyles styles, int form, bool isOld)
        {
            Document doc = styles._doc;
            int attributed = old.FormAttributed().Count;
            old.CarryFormAttributed(view, change!);
            if (attributed == 0 && view.FormAttributed().Count == 0)
            {
                Arena a = doc.Arena;
                for (int i = Node.NextPreorder(a, form, form); i >= 0; i = Node.NextPreorder(a, i, form))
                {
                    if (a.Kind[i] == (byte)NodeKind.Element && ElementState.IsSubmitButton(doc.GetNode(i)) && ElementState.FormOwner(doc.GetNode(i)) == form)
                    {
                        AddFrom(i, isOld);
                        return;
                    }
                }

                return;
            }

            foreach (int button in doc.Index.Forms.DefaultButtons)
            {
                if (ElementState.FormOwner(doc.GetNode(button)) == form)
                {
                    AddFrom(button, isOld);
                }
            }
        }
    }

    // The controls that came, went or moved (the caller knows which), and those a form attribute ties to an id that did.
    private void AddControlReach(FormReach reach, DocumentStyles view, StyleChange change, ShapeSeed seed, int[] newToOld)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        HashSet<int> attributed = FormAttributed();
        void Take(Document doc, int root, bool isOld, bool moved)
        {
            foreach (int i in Subtree(doc, root))
            {
                Node e = doc.GetNode(i);
                if (attributed.Count > 0 && e.GetAttribute("id") is { Length: > 0 } id)
                {
                    ids.Add(id);
                }

                if (!IsControl(e))
                {
                    continue;
                }

                if (moved)
                {
                    reach.Touch(OldIndex(newToOld, i), i);
                }
                else if (isOld)
                {
                    reach.Touch(i, -1);
                }
                else
                {
                    reach.Touch(-1, i);
                }
            }
        }

        foreach (int root in seed.Removed)
        {
            Take(_doc, root, isOld: true, moved: false);
        }

        foreach (int root in seed.Inserted)
        {
            Take(view._doc, root, isOld: false, moved: false);
        }

        foreach (int root in seed.Moved)
        {
            Take(view._doc, root, isOld: false, moved: true);
        }

        if (ids.Count == 0)
        {
            return;
        }

        foreach (int i in attributed)
        {
            Node e = _doc.GetNode(i);
            if (IsControl(e) && e.GetAttribute("form") is { } form && ids.Contains(form))
            {
                reach.Touch(i, change.OldToNew is null ? i : change.OldToNew[i]);
            }
        }
    }

    // A change of the form state overrides alone (a box checked, a value typed, a control disabled by a script): matches can differ only where
    // the changed elements reach, so those are followed and not every element compared. False when the change is of another kind.
    private bool TryFormStateAffected(DocumentStyles view, HashSet<int> affected, CancellationToken cancellationToken)
    {
        FormStateOverrides from = _context.FormState;
        FormStateOverrides to = view._context.FormState;
        if (from.Equals(to) || !SameInteraction(_context, view._context with { FormState = from }) || _engine.Db.DynamicIndex.Count == 0)
        {
            return false;
        }

        var changed = new List<(int Index, uint Bits)>();
        foreach ((int i, uint flags) in from.Entries())
        {
            uint now = to.Get(i);
            if (now != flags || !string.Equals(from.TextOf(i), to.TextOf(i), StringComparison.Ordinal))
            {
                changed.Add((i, flags ^ now));
            }
        }

        foreach ((int i, uint flags) in to.Entries())
        {
            if (from.Get(i) == 0)
            {
                changed.Add((i, flags));
            }
        }

        var plan = new InvalidationPlan();
        var reach = new FormReach(this, view, null, null, _engine.Db.Invalidation.Get(FeatureKind.State, string.Empty, false), plan, pseudo: false);
        var dependents = new List<int>();
        foreach ((int index, uint bits) in changed)
        {
            // A box entering or leaving the top layer ends or starts the chains of :hover and :active: every element is compared.
            if (FormStateOverrides.ChangesTopLayer(bits))
            {
                return false;
            }

            dependents.Clear();
            dependents.Add(index);
            if (FormStateOverrides.ChangesDisabled(bits))
            {
                FormDependents.Add(_doc.GetNode(index), FormStateKind.Disabled, dependents);
            }

            foreach (int i in dependents)
            {
                reach.Touch(i, i);
            }
        }

        reach.Finish();
        CompareMatches(view, plan, null, affected, TurnCause.Feature, pseudo: false, cancellationToken);
        return true;
    }
}
