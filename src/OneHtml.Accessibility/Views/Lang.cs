using System.Collections.Generic;
using RecursiveAI.OneHtml.Accessibility.Tree;

namespace RecursiveAI.OneHtml.Accessibility.Views;

/// <summary>The language in effect at a node.</summary>
internal static class Lang
{
    /// <summary>The node the language is inherited from: the parent, or the host for a node at the top of a shadow tree (HTML section 3.2.6.2 "language of a node"). Slotted nodes keep their light tree ancestors.</summary>
    internal static Node LangParent(Node n)
    {
        Node p = n.Parent;
        return p.IsShadowRoot ? p.Host : p;
    }

    /// <summary>
    /// The language in effect at the node, trimmed: the rule of <see cref="Node.Language"/> (an XML-namespace <c>lang</c> before <c>lang</c>,
    /// then the ancestors, then the <c>content-language</c> pragma and the transport language, HTML section 3.2.6.2). <see langword="null"/>
    /// when it is unknown, which is also what an empty <c>lang</c> declares.
    /// </summary>
    public static string? Of(Node dom)
    {
        string t = TreeText.Trim(dom.Language);
        return t.Length == 0 ? null : t;
    }

    private static bool DeclaresLanguage(Node el) =>
        el.HasAttribute("lang") || el.HasAttribute("xml:lang") || el.HasAttribute(AttributeNamespace.Xml, "lang");

    /// <summary>
    /// Answers <see cref="Of"/> for many nodes of one document. Each element's answer is kept, so a page of nested elements
    /// costs one step per element instead of a walk up to the root for each.
    /// </summary>
    public sealed class Cache
    {
        private readonly Dictionary<int, string?> _byElement = [];
        private readonly List<int> _path = [];

        /// <summary>The same value as <see cref="Lang.Of"/>.</summary>
        public string? Of(Node dom)
        {
            Node cur = dom.Kind == NodeKind.Element ? dom : LangParent(dom);
            _path.Clear();
            string? result = null;
            bool resolved = false;
            while (!cur.IsNull && cur.IsElement)
            {
                if (_byElement.TryGetValue(cur.Index, out string? known))
                {
                    result = known;
                    resolved = true;
                    break;
                }

                _path.Add(cur.Index);
                if (DeclaresLanguage(cur))
                {
                    result = Lang.Of(cur);
                    resolved = true;
                    break;
                }

                cur = LangParent(cur);
            }

            if (!resolved)
            {
                // No element declares a language: the document's default applies to all of them.
                result = Lang.Of(dom);
            }

            foreach (int i in _path)
            {
                _byElement[i] = result;
            }

            return result;
        }
    }
}
