using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

// A sheet that changed by a few style rules (InsertRule, DeleteRule, ReplaceRule), or was given again as it was: the rules that stayed
// are the objects the earlier gather made, so a change costs what the changed rules cost and not what the sheet holds. Such a rule goes on
// naming the version of the sheet it was read from, whose tree holds its nodes.
internal sealed partial class RuleGatherer
{
    private bool TrySplice(Stack<Frame> frames, SegmentKey key, Node owner, int place)
    {
        GatherSegment old = _before!.Segments[place];
        if (_userAgentOnly || key.Origin == StyleOrigin.UserAgent || !old.Reusable || old.Sheets.Count != 1 || old.Imports.Count > 0
            || old.Key != key with { Sheet = old.Key.Sheet } || (old.Owner.Document is { } d && _stale?.Contains(d) == true))
        {
            return false;
        }

        Stylesheet was = old.Key.Sheet, now = key.Sheet;
        List<Stylesheet.RuleChange>? changes = now.ReadsAs(was) ? [] : now.StyleRuleChangesSince(was);
        if (changes is null)
        {
            return false;
        }

        int added = 0;
        foreach (Stylesheet.RuleChange change in changes)
        {
            added += change.Added is null ? 0 : 1;
        }

        // Selectors of a sheet with namespaces mean what those declare, which is read by flattening.
        if ((added > 0 && (old.Versions >= MaxSheetVersions || now.NamespaceKey.Length > 0))
            || !CanReplay(old, key.Layer, old.Rules.Length + added) || Plan(old, changes, added) is not { } plan)
        {
            return false;
        }

        var segment = new GatherSegment
        {
            Key = key,
            Owner = old.Owner,
            Slot = old.Slot,
            LayerPath = old.LayerPath,
            Versions = old.Versions + (added > 0 ? 1 : 0),
            NestedLength = old.NestedLength,
            HasContainerRules = old.HasContainerRules,
            HasContainerCustomReaders = old.HasContainerCustomReaders,
        };
        segment.Layers.AddRange(old.Layers);
        segment.Diagnostics.AddRange(old.Diagnostics);
        segment.Keyframes.AddRange(old.Keyframes);
        segment.CounterStyles.AddRange(old.CounterStyles);
        segment.Properties.AddRange(old.Properties);
        segment.Unlisted.AddRange(old.Unlisted);
        segment.Queries.AddRange(old.Queries);
        string? url = old.Sheets[0].Url;
        segment.Sheets.Add((now, url, false));

        _lastReused = place;
        _db.Layers.Replay(segment.Layers);
        _db.Sheets.Add(new StyleSheetInfo(now, key.Origin, owner, url, false));
        _cssLength += now.Measure().Length;
        Replay(segment, owner);
        CopyTaken();
        int start = RulesSoFar;
        _db.Rules.EnsureCapacity(start + old.Rules.Length + added);
        var removed = new List<StyleRule>();
        var made = new List<StyleRule>();
        var sheet = new SheetCtx { Origin = key.Origin, Sheet = now, Owner = old.Owner, Url = url, Constructed = _constructed };
        _predecessor = -1;
        int next = 0;
        foreach (SpliceStep step in plan.Steps)
        {
            _db.Rules.AddRange(old.Rules.AsSpan(next, step.At - next));
            next = step.At;
            if (step.Added is not { } node)
            {
                removed.Add(old.Rules[next++]);
                continue;
            }

            _segment = segment;
            _segmentStart = start;
            Frame frame = TakeFrame();
            frame.Kind = FrameKind.Sheet;
            frame.Sheet = sheet;
            frame.Layer = key.Layer;
            StyleRuleNode(frames, frame, node);
            Drain(frames);
            frame.Clear();
            _spareFrames.Push(frame);
            _segment = null;
            StyleRule rule = _db.Rules[^1];
            rule.Order = step.Order;
            rule.Apart = true;
            made.Add(rule);
        }

        _db.Rules.AddRange(old.Rules.AsSpan(next));
        segment.Rules = CollectionsMarshal.AsSpan(_db.Rules)[start..].ToArray();
        segment.RuleAt = plan.RuleAt;
        var successor = new Successor(old, removed, [.. made], []) { Shared = true };
        _successors.Add(_db.Segments.Count, successor);
        segment.DeriveInvalidation(successor, _db);
        _reusedFrom.Add(place);
        AddSegment(segment);
        return true;
    }

    // One step of putting a changed sheet together: at the earlier rule <c>At</c>, a new rule put before it, with its place in the
    // segment's order, or (no node) that rule taken out.
    private readonly record struct SpliceStep(int At, CssNode? Added, int Order);

    private sealed record SplicePlan(List<SpliceStep> Steps, int[] RuleAt);

    // Where every rule goes, decided before anything is written: null when the changes cannot be made in place.
    private SplicePlan? Plan(GatherSegment old, List<Stylesheet.RuleChange> changes, int added)
    {
        StyleRule[] rules = old.Rules;
        int[]? at = old.RuleAt ?? Places(old);
        if (at is null)
        {
            return null;
        }

        var steps = new List<SpliceStep>(changes.Count + added);
        var places = new int[rules.Length + added];
        int next = 0, filled = 0, shift = 0;
        foreach (Stylesheet.RuleChange change in changes)
        {
            while (next < rules.Length && at[next] < change.At)
            {
                places[filled++] = at[next++] + shift;
            }

            if (change.Removed is not null)
            {
                // A rule that gave no style rule of its own (dropped, or without declarations) has diagnostics or notes to take back.
                if (next >= rules.Length || at[next] != change.At || (next + 1 < rules.Length && at[next + 1] == change.At))
                {
                    return null;
                }

                steps.Add(new SpliceStep(next++, null, 0));
                shift--;
            }

            if (change.Added is { } node)
            {
                if (!HasDeclaration(node) || !Parses(node))
                {
                    return null;
                }

                steps.Add(new SpliceStep(next, node, 0));
                places[filled++] = change.At + shift + (change.Removed is null ? 0 : 1);
                shift++;
            }
        }

        while (next < rules.Length)
        {
            places[filled++] = at[next++] + shift;
        }

        if (!Number(rules, steps))
        {
            return null;
        }

        return new SplicePlan(steps, filled == places.Length ? places : places[..filled]);

        static bool Parses(CssNode node)
        {
            try
            {
                ComponentValueList prelude = node.Prelude.Trimmed();
                _ = Selectors.SelectorList.Parse(prelude, null);
                return prelude.Raw.IndexOf('&') < 0;
            }
            catch (Selectors.SelectorSyntaxException)
            {
                return false;
            }
        }
    }

    // Gives each new rule a number between those of the rules that stay around it; false when there is no room left.
    private bool Number(StyleRule[] rules, List<SpliceStep> steps)
    {
        for (int i = 0; i < steps.Count;)
        {
            if (steps[i].Added is null)
            {
                i++;
                continue;
            }

            // The run of new rules with no rule that stays between them, and the rules taken out at the same place.
            int before = steps[i].At - 1;
            while (before >= 0 && IsTaken(steps, i, before))
            {
                before--;
            }

            int count = 0, end = i, after = steps[i].At;
            for (; end < steps.Count && steps[end].At == after; end++)
            {
                if (steps[end].Added is null)
                {
                    after++;
                }
                else
                {
                    count++;
                }
            }

            long gap = StepOfOrder, first = before >= 0 ? rules[before].Order + gap : 0;
            if (after < rules.Length)
            {
                if (before < 0)
                {
                    first = rules[after].Order - (gap * count);
                }
                else
                {
                    gap = ((long)rules[after].Order - rules[before].Order) / (count + 1);
                    first = rules[before].Order + gap;
                    if (gap < 1)
                    {
                        return false;
                    }
                }
            }

            if (first < int.MinValue / 2 || first + (gap * count) > int.MaxValue / 2)
            {
                return false;
            }

            for (; i < end; i++)
            {
                if (steps[i].Added is not null)
                {
                    steps[i] = steps[i] with { Order = (int)first };
                    first += gap;
                }
            }
        }

        return true;

        // Whether a step before the one at "upTo" takes this rule out.
        static bool IsTaken(List<SpliceStep> steps, int upTo, int rule)
        {
            for (int k = upTo - 1; k >= 0 && steps[k].At >= rule; k--)
            {
                if (steps[k].Added is null && steps[k].At == rule)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // Which rule of its sheet's own list each rule of a flattened segment came from.
    private static int[]? Places(GatherSegment segment)
    {
        StyleRule[] rules = segment.Rules;
        var at = new int[rules.Length];
        int next = 0, place = 0;
        foreach (CssNode node in segment.Key.Sheet.Rules)
        {
            if (!Stylesheet.IsListed(node))
            {
                continue;
            }

            CssRange range = node.Range;
            while (next < rules.Length && ReferenceEquals(rules[next].RuleNode.Tree, node.Tree)
                && rules[next].RuleNode.Range is var inner && inner.Start >= range.Start && inner.End <= range.End)
            {
                at[next++] = place;
            }

            place++;
        }

        return next == rules.Length ? at : null;
    }
}
