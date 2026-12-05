using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Scoped custom element registries across documents, translated from <c>custom-elements/registries/adoption.window.js</c> and
/// <c>Document-importNode-cross-document.window.js</c> (pin ffc4686d), the halves whose target document has a global registry. The iframe's document
/// is a second <see cref="MutableDocument"/>. The halves whose target document has a null registry or a scoped registry of its own need a document-level
/// registry the library does not have (every document has a global one); the ledger lists them.
/// </summary>
public class ScopedRegistryAdoptionTests
{
    private static MutableDocument Doc() => MutableDocument.Parse("<!doctype html><html><head></head><body></body></html>");

    private static MutableNode Body(MutableDocument d) => d.DocumentElement.LastChild;

    private static ShadowRootInit Closed(CustomElementRegistry? registry, bool set) =>
        new(ShadowRootMode.Closed) { CustomElementRegistry = registry, CustomElementRegistryIsSet = set };

    private static ShadowRootInit ClonableOpen(CustomElementRegistry? registry, bool set) =>
        new(ShadowRootMode.Open) { Clonable = true, CustomElementRegistry = registry, CustomElementRegistryIsSet = set };

    public enum Kind { Global, ExplicitGlobal, Scoped }

    private static MutableNode Make(MutableDocument d, Kind kind, out CustomElementRegistry? scoped)
    {
        scoped = kind == Kind.Scoped ? d.CreateScopedCustomElementRegistry() : null;
        return kind switch
        {
            Kind.Global => d.CreateElement("div"),
            Kind.ExplicitGlobal => d.CreateElement("div", ElementNamespace.Html, null, d.CustomElements),
            _ => d.CreateElement("div", ElementNamespace.Html, null, scoped),
        };
    }

    // adoption.window.js: "Adoption with ... registry" and "... into a scoped registry".
    [Theory]
    [InlineData(Kind.Global, false)]
    [InlineData(Kind.ExplicitGlobal, false)]
    [InlineData(Kind.Scoped, false)]
    [InlineData(Kind.Global, true)]
    [InlineData(Kind.ExplicitGlobal, true)]
    [InlineData(Kind.Scoped, true)]
    public void An_element_appended_into_another_document_keeps_a_scoped_registry_and_takes_the_global_one(Kind kind, bool intoScoped)
    {
        MutableDocument main = Doc();
        MutableDocument content = Doc();
        MutableNode element = Make(main, kind, out CustomElementRegistry? scoped);
        Assert.Same(kind == Kind.Scoped ? scoped : main.CustomElements, element.CustomElementRegistry);

        MutableNode parent = Body(content);
        CustomElementRegistry? parentScoped = null;
        if (intoScoped)
        {
            parentScoped = content.CreateScopedCustomElementRegistry();
            parent = Body(content).AppendChild(content.CreateElement("div", ElementNamespace.Html, null, parentScoped));
            Assert.Same(parentScoped, parent.CustomElementRegistry);
        }

        element = parent.AppendChild(element);
        Assert.Same(content, element.Document);
        Assert.Same(kind == Kind.Scoped ? scoped : content.CustomElements, element.CustomElementRegistry);
    }

    // adoption.window.js: "Adoption including shadow root with ... registry".
    [Theory]
    [InlineData(Kind.Global, false)]
    [InlineData(Kind.ExplicitGlobal, false)]
    [InlineData(Kind.Scoped, false)]
    [InlineData(Kind.Global, true)]
    [InlineData(Kind.ExplicitGlobal, true)]
    [InlineData(Kind.Scoped, true)]
    public void A_shadow_root_goes_with_its_host_and_follows_the_same_rule(Kind kind, bool intoScoped)
    {
        MutableDocument main = Doc();
        MutableDocument content = Doc();
        MutableNode element = main.CreateElement("div");
        CustomElementRegistry? scoped = kind == Kind.Scoped ? main.CreateScopedCustomElementRegistry() : null;
        MutableNode shadow = element.AttachShadow(kind switch
        {
            Kind.Global => Closed(null, false),
            Kind.ExplicitGlobal => Closed(main.CustomElements, true),
            _ => Closed(scoped, true),
        });
        Assert.Same(kind == Kind.Scoped ? scoped : main.CustomElements, shadow.CustomElementRegistry);

        MutableNode parent = Body(content);
        if (intoScoped)
        {
            parent = parent.AppendChild(content.CreateElement("div", ElementNamespace.Html, null, content.CreateScopedCustomElementRegistry()));
        }

        element = parent.AppendChild(element);
        shadow = element.ShadowRoot;
        Assert.False(shadow.IsNull);
        Assert.Same(kind == Kind.Scoped ? scoped : content.CustomElements, shadow.CustomElementRegistry);
    }

    // Document-importNode-cross-document.window.js, global registry target.
    [Theory]
    [InlineData(Kind.Global)]
    [InlineData(Kind.ExplicitGlobal)]
    [InlineData(Kind.Scoped)]
    public void Importing_an_element_from_another_document_keeps_a_scoped_registry(Kind kind)
    {
        MutableDocument main = Doc();
        MutableDocument content = Doc();
        MutableNode element = Make(main, kind, out CustomElementRegistry? scoped);
        MutableNode clone = content.ImportNode(element);
        Assert.Same(content, clone.Document);
        Assert.Same(kind == Kind.Scoped ? scoped : content.CustomElements, clone.CustomElementRegistry);
        Assert.Same(kind == Kind.Scoped ? scoped : main.CustomElements, element.CustomElementRegistry); // the original is untouched
    }

    [Theory]
    [InlineData(Kind.Global)]
    [InlineData(Kind.ExplicitGlobal)]
    [InlineData(Kind.Scoped)]
    public void Importing_a_clonable_shadow_tree_from_another_document_keeps_a_scoped_registry(Kind kind)
    {
        MutableDocument main = Doc();
        MutableDocument content = Doc();
        MutableNode element = main.CreateElement("div");
        CustomElementRegistry? scoped = kind == Kind.Scoped ? main.CreateScopedCustomElementRegistry() : null;
        element.AttachShadow(kind switch
        {
            Kind.Global => ClonableOpen(null, false),
            Kind.ExplicitGlobal => ClonableOpen(main.CustomElements, true),
            _ => ClonableOpen(scoped, true),
        });
        MutableNode clone = content.ImportNode(element);
        Assert.False(clone.ShadowRoot.IsNull);
        Assert.Same(kind == Kind.Scoped ? scoped : content.CustomElements, clone.ShadowRoot.CustomElementRegistry);
    }

    // ---- scoped-registry-effective-global-registry.html ----

    public enum Parent { ElementNull, ElementGlobal, ElementScoped, DeclarativePlain, DeclarativeNull, DeclarativeGlobal, DeclarativeScoped, ImperativeNull, ImperativeGlobal, ImperativeScoped }

    private static MutableNode BuildParent(MutableDocument d, Parent kind, CustomElementRegistry scoped)
    {
        MutableNode host = d.CreateElement("div");
        switch (kind)
        {
            case Parent.ElementNull or Parent.ElementGlobal or Parent.ElementScoped:
                host.AppendChild(d.CreateElement("div", ElementNamespace.Html, null, kind switch
                {
                    Parent.ElementNull => null,
                    Parent.ElementGlobal => d.CustomElements,
                    _ => scoped,
                }));
                break;
            case Parent.DeclarativePlain or Parent.DeclarativeNull or Parent.DeclarativeGlobal or Parent.DeclarativeScoped:
                MutableNode holder = d.CreateElement("div");
                Body(d).AppendChild(holder);
                holder.SetHtmlUnsafe("<div id=h><template shadowrootmode=open shadowrootclonable" +
                    (kind == Parent.DeclarativePlain ? "" : " shadowrootcustomelementregistry") + "></template></div>");
                host = holder.FirstChild;
                if (kind == Parent.DeclarativeGlobal)
                {
                    d.CustomElements.Initialize(host.ShadowRoot);
                }
                else if (kind == Parent.DeclarativeScoped)
                {
                    scoped.Initialize(host.ShadowRoot);
                }

                break;
            default:
                host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)
                {
                    CustomElementRegistryIsSet = true,
                    CustomElementRegistry = kind switch { Parent.ImperativeNull => null, Parent.ImperativeGlobal => d.CustomElements, _ => scoped },
                });
                break;
        }

        return host;
    }

    private static MutableNode ChildSlot(MutableNode host) => host.ShadowRoot.IsNull ? host.FirstChild : host.ShadowRoot;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Effective_global_registry_after_adoption_follows_the_parent(bool adoptNode)
    {
        foreach (Kind child in new[] { Kind.Global, Kind.ExplicitGlobal, Kind.Scoped })
        {
            foreach (Parent parent in System.Enum.GetValues<Parent>())
            {
                MutableDocument main = Doc();
                MutableDocument content = Doc();
                CustomElementRegistry scoped = main.CreateScopedCustomElementRegistry();
                MutableNode host = BuildParent(main, parent, scoped);
                // The child: "Global" stands for a null-registry child here, "ExplicitGlobal" for a global one (as the file's addNull/addGlobal/addScoped helpers).
                MutableNode a = main.CreateElement("a-b", ElementNamespace.Html, null, child switch
                {
                    Kind.Global => null,
                    Kind.ExplicitGlobal => main.CustomElements,
                    _ => scoped,
                });
                ChildSlot(host).AppendChild(a);
                host = adoptNode ? content.AdoptNode(host) : Body(content).AppendChild(host);
                Assert.Same(content, host.Document);

                MutableNode inner = ChildSlot(host);
                MutableNode moved = inner.FirstChild;
                bool parentIsScoped = parent is Parent.ElementScoped or Parent.DeclarativeScoped or Parent.ImperativeScoped;
                bool parentIsNull = parent == Parent.DeclarativeNull;
                string label = child + " child, " + parent + (adoptNode ? " adopted" : " appended");
                CustomElementRegistry? expectedChild = child switch
                {
                    Kind.ExplicitGlobal => content.CustomElements,
                    Kind.Scoped => scoped,
                    _ => parentIsScoped || parentIsNull ? null : content.CustomElements,
                };
                CustomElementRegistry? expectedParent = parentIsScoped ? scoped : parentIsNull ? null : content.CustomElements;
                Assert.True(ReferenceEquals(expectedChild, moved.CustomElementRegistry), label + ": child");
                Assert.True(ReferenceEquals(expectedParent, inner.CustomElementRegistry), label + ": parent");
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_child_of_an_exclusive_fragment_uses_the_new_documents_registry_directly(bool adoptNode)
    {
        foreach (Kind child in new[] { Kind.Global, Kind.ExplicitGlobal, Kind.Scoped })
        {
            MutableDocument main = Doc();
            MutableDocument content = Doc();
            CustomElementRegistry scoped = main.CreateScopedCustomElementRegistry();
            MutableNode fragment = main.CreateDocumentFragment();
            fragment.AppendChild(main.CreateElement("a-b", ElementNamespace.Html, null, child switch
            {
                Kind.Global => null,
                Kind.ExplicitGlobal => main.CustomElements,
                _ => scoped,
            }));
            MutableNode moved;
            if (adoptNode)
            {
                moved = content.AdoptNode(fragment).FirstChild;
            }
            else
            {
                Body(content).AppendChild(fragment);
                moved = Body(content).FirstChild;
            }

            Assert.Same(child == Kind.Scoped ? scoped : content.CustomElements, moved.CustomElementRegistry);
        }
    }

    [Fact]
    public void A_foreign_scoped_registry_does_not_construct_elements_of_this_document()
    {
        MutableDocument main = Doc();
        MutableDocument content = Doc();
        CustomElementRegistry scoped = main.CreateScopedCustomElementRegistry();
        MutableNode element = main.CreateElement("a-b", ElementNamespace.Html, null, scoped);
        MutableNode moved = Body(content).AppendChild(element);
        Assert.Same(scoped, moved.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, content.CustomElements.GetState(moved));
    }
}
