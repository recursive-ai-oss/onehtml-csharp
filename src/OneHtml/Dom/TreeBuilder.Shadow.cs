using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Dom;

internal sealed partial class TreeBuilder
{
    // Template elements whose content is a shadow root, to the root. Such a template is never inserted into the tree
    // (HTML 13.2.6.4.4 "in head", template start tag); it stays on the stack of open elements, and what is inserted
    // "inside" it goes to the root.
    private Dictionary<int, int>? _shadowTemplates;
    private bool _sawShadowRoot;

    /// <summary>
    /// HTML 13.2.6.4.4 "in head", a start tag whose tag name is "template", the <c>shadowrootmode</c> steps: when the
    /// parser allows declarative shadow roots, the current node can take a shadow root and has none, a shadow root is
    /// attached to it and becomes the template's content. Otherwise (and when attaching throws) the template is an
    /// ordinary template element. Returns false for the ordinary case, with nothing done.
    /// </summary>
    private bool TryAttachDeclarativeShadowRoot(ref Tok t)
    {
        // The current node, not the adjusted current node: in the fragment case a top-level template never attaches to
        // the fragment's context element. hostIsRoot is true when the host is the topmost element on the stack.
        if (!_options.DeclarativeShadowRoots || t.NoAttrs || _sp <= 1)
        {
            return false;
        }

        AttributeViewList attrs = _tz.Attributes;
        if (!attrs.TryGet("shadowrootmode", out AttributeView modeAttr))
        {
            return false;
        }

        // The attribute is an enumerated attribute: "open" and "closed", ASCII case-insensitively; anything else is the none state.
        bool closed;
        if (Quirks.AsciiEquals(modeAttr.Value, "open"))
        {
            closed = false;
        }
        else if (Quirks.AsciiEquals(modeAttr.Value, "closed"))
        {
            closed = true;
        }
        else
        {
            return false;
        }

        // DOM 4.2.14 "attach a shadow root": the host must be an HTML element with a valid shadow host name that has no shadow root yet.
        int host = Cur;
        if (_a.Kind[host] != (byte)NodeKind.Element || _a.Ns[host] != Html || _a.Aux[host] >= 0 || !CanHostShadowRoot(_a.Name[host]))
        {
            return false;
        }

        if ((_doc?.CustomElementDisablesShadow ?? _options.CustomElementDisablesShadow) is { } disables && _names.NameOf(_a.Name[host]).Contains('-', StringComparison.Ordinal) && disables(_names.NameOf(_a.Name[host])))
        {
            return false;
        }

        // The live host may have a shadow root the parser's own arena doesn't know of (a script attached one earlier in this parse).
        if (_doc is not null && DocOf(host).ParserShadowBlocked(RealOf(host)))
        {
            return false;
        }

        int template = CreateElement(ref t, Html, t.Name, Adjust.None);

        // The content fragment CreateElement made for the template becomes the shadow root.
        int root = _a.Aux[template];
        _a.Kind[root] = (byte)NodeKind.ShadowRoot;
        _a.Aux[template] = -1;
        _a.Aux[root] = host;
        _a.Aux[host] = root;
        int bits = ShadowBits.Declarative | ShadowBits.AvailableToInternals;
        if (closed)
        {
            bits |= ShadowBits.Closed;
        }

        if (attrs.TryGet("shadowrootdelegatesfocus", out _))
        {
            bits |= ShadowBits.DelegatesFocus;
        }

        if (attrs.TryGet("shadowrootserializable", out _))
        {
            bits |= ShadowBits.Serializable;
        }

        if (attrs.TryGet("shadowrootclonable", out _))
        {
            bits |= ShadowBits.Clonable;
        }

        if (attrs.TryGet("shadowrootcustomelementregistry", out _))
        {
            bits |= ShadowBits.NullRegistry;
        }

        if (attrs.TryGet("shadowrootslotassignment", out AttributeView slotMode) && Quirks.AsciiEquals(slotMode.Value, "manual"))
        {
            bits |= ShadowBits.Manual;
        }

        _a.DataOff[root] = bits;

        // HTML 13.2.6.4.4 (shadowrootreferencetarget): kept as given, empty included; an absent attribute is null.
        string? refTarget = attrs.TryGet("shadowrootreferencetarget", out AttributeView referenceTarget) ? referenceTarget.Value.ToString() : null;
        if (refTarget is not null)
        {
            _a.SetRefTarget(root, refTarget);
        }

        // HTML (declarative shadow root adopted style sheets): the raw value, empty included; the host resolves the specifiers.
        string? adoptedSpecs = attrs.TryGet("shadowrootadoptedstylesheets", out AttributeView adopted) ? adopted.Value.ToString() : null;
        if (adoptedSpecs is not null)
        {
            _a.SetAdoptedSpecs(root, adoptedSpecs);
        }

        if (_doc is not null)
        {
            AttachShadowLive(host, root, bits, refTarget, adoptedSpecs);
        }

        // The root takes the template's tags as its source: its children are the bytes between them.
        _a.SrcStart[root] = _a.SrcStart[template];
        _a.SrcEnd[root] = _a.SrcEnd[template];
        (_shadowTemplates ??= [])[template] = root;
        _sawShadowRoot = true;
        Push(template);
        return true;
    }

    // A name is judged once, however many template tags ask: judging reads all of it, and a name can be as long as the input.
    private Dictionary<int, bool>? _hostNames;

    private bool CanHostShadowRoot(int atom)
    {
        _hostNames ??= [];
        if (!_hostNames.TryGetValue(atom, out bool can))
        {
            string name = _names.NameOf(atom);
            _hostNameChars += name.Length;
            _hostNames[atom] = can = CanHostShadowRoot(name);
        }

        return can;
    }

    /// <summary>DOM 4.2.14: a valid custom element name, or one of the listed HTML element names.</summary>
    private static bool CanHostShadowRoot(string name)
    {
        switch (name)
        {
            case "article" or "aside" or "blockquote" or "body" or "div" or "footer" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6"
                or "header" or "main" or "nav" or "p" or "section" or "span":
                return true;
            default:
                return IsValidCustomElementName(name);
        }
    }

    /// <summary>HTML 4.13.3 "valid custom element name": the PotentialCustomElementName production, minus the reserved names.</summary>
    internal static bool IsValidCustomElementName(string s)
    {
        if (s.Length < 2 || s[0] is not (>= 'a' and <= 'z') || s.IndexOf('-', StringComparison.Ordinal) < 0)
        {
            return false;
        }

        foreach (char ch in s)
        {
            bool ok = ch is '-' or '.' or '_' or (>= '0' and <= '9') or (>= 'a' and <= 'z') or '\u00B7'
                or (>= '\u00C0' and <= '\u00D6') or (>= '\u00D8' and <= '\u00F6') or (>= '\u00F8' and <= '\u037D')
                or (>= '\u037F' and <= '\u1FFF') or (>= '\u200C' and <= '\u200D') or (>= '\u203F' and <= '\u2040')
                or (>= '\u2070' and <= '\u218F') or (>= '\u2C00' and <= '\u2FEF') or (>= '\u3001' and <= '\uD7FF')
                or (>= '\uF900' and <= '\uFDCF') or (>= '\uFDF0' and <= '\uFFFD');
            ok |= char.IsSurrogate(ch);
            if (!ok)
            {
                return false;
            }
        }

        return s is not ("annotation-xml" or "color-profile" or "font-face" or "font-face-src" or "font-face-uri" or "font-face-format" or "font-face-name" or "missing-glyph");
    }

    // The end tag of a shadow template is the end of its root's bytes.
    private void MarkShadowEnd(int template)
    {
        if (_shadowTemplates is not null && _shadowTemplates.TryGetValue(template, out int root))
        {
            _a.EndStart[root] = _a.EndStart[template];
            _a.EndEnd[root] = _a.EndEnd[template];
        }
    }
}
