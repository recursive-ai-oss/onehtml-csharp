# Custom elements

The custom element machinery of the HTML Standard (4.13) as C# DOM features of the mutable layer (`RecursiveAI.OneHtml.Mutation`, see `mutable-document.md`). The library holds the registry, the element states, the upgrade and reaction machinery, the form-associated bookkeeping and `ElementInternals`. **The host** (a script runtime, or C# code) supplies what the library cannot know: the constructors, the lifecycle callbacks, promises (`whenDefined`), events and form submission.

Spec references: HTML Standard 4.13 "Custom elements" (4.13.3 "Core concepts", 4.13.4 "The CustomElementRegistry interface", 4.13.5 "Upgrades", 4.13.6 "Custom element reactions", 4.13.7 "Element internals"), 3.2.8.1 "HTML element constructors", 13.2.6.1 "Creating and inserting nodes"; DOM Standard 4.5 "Interface Document" (create an element), 4.2.3 "Mutation algorithms" (insert, remove, adopt, clone), 4.9 `attachShadow`.

## 1. The pieces

| Type | What it is |
|---|---|
| `MutableDocument.CustomElements` | The document's `CustomElementRegistry`, created on first read. |
| `CustomElementRegistry` | `Define`, `Get`, `GetName`, `Upgrade`, element states, the reactions stack, `ConstructHtmlElement`, `CreateElementForToken`, `AttachInternals`, form hooks. |
| `CustomElementDefinition` | Abstract. The host derives one per class: name, `extends`, observed attributes, the callbacks it has, `disabledFeatures`, `formAssociated`, the constructor identity, `Construct`, and one virtual method per lifecycle callback. |
| `CustomElementState` | `Undefined`, `Failed`, `Uncustomized`, `Precustomized`, `Custom` (4.13.3). |
| `ElementInternals`, `CustomStateSet`, `ValidationProblems` | 4.13.7. |
| `MutableDocument.CreateElement(name, ns, isValue)` | DOM "create an element" with the synchronous custom elements flag set. |

The registry is a separate object, owned by the document today. Every lookup goes through one function that takes the element's registry; a registry per shadow root (scoped registries) changes that function and `CustomElementRegistry.Document`, nothing else.

## 2. Define (4.13.4)

`registry.Define(definition)` runs the specification's checks in its order and throws `DomException`:

1. the name is not a valid custom element name: `SyntaxError`. The production is `PotentialCustomElementName` of 4.13.3 minus the eight reserved names; `a-` is valid;
2. the definition is already defined, the name is taken, or the constructor identity (`CustomElementDefinition.ConstructorIdentity`, the definition itself by default) is taken: `NotSupportedError`;
3. `extends` is a valid custom element name, or not the name of an HTML element that has an interface of its own (a fixed list of the HTML Standard's element names, including the obsolete ones that have interfaces): `NotSupportedError`;
4. `registry.DefinitionRunning` is set: `NotSupportedError`. The host sets it while it reads the class's properties for the definition (the "element definition is running" flag); `Define` sets it while it reads the definition's own data.

The definition's data (`ObservedAttributes`, `Callbacks`, `DisableInternals`, `DisableShadow`, `FormAssociated`, `ConstructorIdentity`) is read once, at the end of step 4. Then an upgrade reaction is queued for every element of the document, in shadow-including tree order, whose namespace is HTML and local name is the definition's local name (for a customized built-in, whose `is` value is also the definition's name). `registry.Defined` is called last: the host resolves its `whenDefined` promise there. `Get(name)` and `GetName(constructorIdentity)` are plain lookups. `Upgrade(root)` queues an upgrade reaction for every element in the shadow-including inclusive subtree of `root` that has a definition (detached trees included).

## 3. Element states and `:defined`

An element's state is stored only when it differs from its default, so a document with no custom elements stores nothing:

- default: `Undefined` for an HTML element with a valid custom element name, `Uncustomized` for every other element;
- an element created with an `is` value, or parsed with an `is` attribute, is `Undefined` whatever its name; the **`is` value is stored when the element is created and is not the attribute** (DOM "is value"). Elements that already existed when the registry was first read take it from their `is` attribute;
- `registry.GetState`, `GetDefinition`, `GetIsValue`, `IsDefined` (`:defined`: `Uncustomized` or `Custom`; every non-HTML element is defined).

Snapshots carry the states: a snapshot taken from a mutable document whose registry holds any custom element data answers `:defined` and `:state(name)` from them. A parsed `Document` has no registry: `:defined` is false for an element with a valid custom element name or an `is` attribute, and `:state()` never matches. A change of state (an upgrade finishing, a state added to a `CustomStateSet`) marks the document changed, so the next `Commit` produces a new version and snapshot; it does not appear in the change set's node lists, so a restyle driven only by those lists does not see it. Rebase after such a commit with a full restyle when rules use `:defined` or `:state()`.

`registry.HasCustomState(node, name)` and `registry.IsDefined(node)` are the reads for a matcher that runs on the live tree.

## 4. Creating elements

`MutableDocument.CreateElement(name, ns)` and `CreateElement(name, ns, isValue)` are DOM "create an element" with the synchronous custom elements flag set (`createElement`):

| Lookup result | What happens |
|---|---|
| no definition | a plain element; `Undefined` when it has a valid custom name or an `isValue` |
| a customized built-in definition (name and `is` match, local name matches) | the element is made `Undefined` with its `is` value, and an upgrade reaction is queued |
| an autonomous definition | `definition.Construct(document)` runs now. The result is checked: it must be an element of this document, an HTML element with the right local name, with no attributes, no children and no parent: `NotSupportedError`/`TypeError` otherwise. A constructor exception or a failed check makes the **result a new element in state `Failed`**, reports the exception (`registry.ExceptionReporter`, or rethrows when none is set) and goes on |

Fragment parsing (`SetInnerHtml`, `InsertAdjacentHtml`, `ParseFragment`), `Import` and `CloneNode` create elements with the flag unset: the element is `Undefined`, and an upgrade reaction is queued if a definition applies. Elements parsed for a `template` element's content or inside template content are never upgraded (the content belongs to an inert document with no registry).

### The HTML element constructor

The host's class constructor reaches `registry.ConstructHtmlElement(definition)` (HTML 3.2.8.1) in place of the base `HTMLElement` constructor:

- construction stack empty (a direct `new C()`): a new element in state `Custom` for the definition;
- construction stack non-empty (an upgrade is running): the element being upgraded, and the stack entry becomes the **already constructed marker**;
- the marker is the last entry: `DomException` with kind `TypeError`;
- a definition that belongs to another registry: `TypeError`.

Prototype setting is the host's. An upgrade then checks that `Construct` returned that same element (otherwise `TypeError`).

### The parser

`registry.CreateElementForToken(localName, ns, attributes, forFragment)` is "create an element for a token" (13.2.6.1) for a parser that builds nodes in this document. With a definition and `forFragment` false ("will execute script"): it raises `registry.ThrowOnDynamicMarkupInsertionCounter`, calls `registry.PerformMicrotaskCheckpoint` (the host does the checkpoint only when its script stack is empty), pushes an element queue, creates the element with the synchronous flag, appends the token's attributes **after** construction (so the constructor sees none; observed attributes queue `attributeChanged`), then pops and invokes the queue and lowers the counter. The `is` value is the token's `is` attribute. It returns the detached element; the parser inserts it with the ordinary mutation methods, which queue the connected reaction. **For the incremental parser** the call is:

```csharp
MutableNode CustomElementRegistry.CreateElementForToken(string localName, ElementNamespace ns,
    IReadOnlyList<MutableAttr> attributes, bool forFragment = false)
```

The parser must push an element queue around its insertion of each element when it is not a fragment parse, as 13.2.6.1 "insert an element at the adjusted insertion location" says (`PushElementQueue`, insert, `PopElementQueueAndInvokeReactions`), and it must not hold the registry's stack across `ScriptReady`.

## 5. Upgrades (4.13.5)

An upgrade reaction runs "upgrade an element": nothing happens unless the state is `Undefined` or `Uncustomized`. Otherwise the element gets the definition and state `Failed`; every attribute is queued as `attributeChanged` (observed names only), a connected element queues `connected`; the element goes on the definition's construction stack; a definition that disables shadow roots fails the upgrade if the element already has one (`NotSupportedError`); the state becomes `Precustomized`; `Construct` runs; its result must be the element. Any exception sets the state to `Failed`, clears the definition and the element's reaction queue, pops the stack and is reported. On success a form-associated element resets its form owner (queueing `formAssociated` for a non-null owner) and queues `formDisabled(true)` when disabled, and the state becomes `Custom`.

## 6. Reactions (4.13.6)

- **Element queues.** `PushElementQueue()` and `PopElementQueueAndInvokeReactions()` (or `using (registry.EnterReactionsScope())`) are the host's `[CEReactions]` bracket: push before the operation, pop and invoke after. Reactions run in queue order; an exception from a constructor or callback goes to `ExceptionReporter`, or, when none is set, is rethrown after every reaction ran (several as an `AggregateException`). Reactions queued while reactions run go to the enclosing queue.
- **Automatic scopes.** A public mutating method (`AppendChild`, `InsertBefore`, `ReplaceChild`, `RemoveChild`, `Remove`, `ReplaceChildren`, `SetTextContent`, `SetInnerHtml`, `InsertAdjacentHtml`, `SetAttribute`, `RemoveAttribute`, `ToggleAttribute`, `AddClass`, `RemoveClass`, `ToggleClass`, `SetStyleProperty`, `RemoveStyleProperty`, `Normalize`, `CloneNode`, `Import`, `CreateElement`, `Define`, `Upgrade`) called with **no queue pushed** pushes its own and runs the reactions before it returns, so C# code needs no bracket. A host that pushes its own queue is not affected: a method called inside a pushed queue never opens another. `registry.AutomaticReactionScopes = false` gives the specification's behaviour for calls made with no queue: the element goes on the backup queue. A document with no definitions never opens one.
- **Backup element queue.** The first element put on it calls `registry.BackupQueueMicrotaskRequested`; the host calls `registry.ProcessBackupElementQueue()` from a microtask (the call also lowers the "processing" flag, so a later enqueue asks again). `HasPendingBackupQueue` says whether elements wait.
- **Where reactions come from.** The mutation hooks (`mutation-hooks.md`), in the order of the DOM insert, remove and clone algorithms: insertion steps queue `connected` for a connected custom element and an upgrade attempt for any other element; removing steps queue `disconnected` for each custom element of a subtree whose parent was connected, in shadow-including tree order (the shadow root's tree comes before the host's children); attribute change steps queue `attributeChanged` for a custom element's observed attributes (added, changed even to the same value, removed; the namespace is passed); cloning steps replay `is` and look up a definition for the copy. The hooks are registered on the first `Define`; before that nothing is hooked.
- **Adopted.** The adopting step queues `adopted(oldDocument, newDocument)` for custom elements. The library cannot adopt between documents yet (`MutationHooks.AdoptingSteps` is reserved), so `adoptedCallback` is never called today.
- **connectedMoveCallback.** `moveBefore` does not exist in the library, so there is no `connectedMoveCallback`. When it is added, a move queues `connectedMove` where the definition has it and `disconnected` followed by `connected` where it does not.
- **Limit.** `MutableDocumentOptions.MaxCustomElementNesting` (default 256) bounds the element queue stack and the nesting of constructors (a constructor that creates its own element); exceeding it throws `DomException` with kind `LimitExceeded` before the work.

## 7. Form-associated custom elements

A definition with `FormAssociated` makes its elements form-associated once they are `Custom`. The library tracks, for each such element, the **form owner** (4.10.18.3: the `form` attribute names a `form` element with that id in the same tree, else the nearest `form` ancestor) and the **disabled** state (its `disabled` attribute, or a disabled `fieldset` ancestor unless the element is inside that fieldset's first `legend`). It re-reads both after structural edits that touch a form-related element (a form-associated element, `form`, `fieldset`, `legend`, `datalist`) and after changes to the `disabled`, `form`, `readonly` and `id` attributes, and queues `formAssociated(form or null)` when the owner changed and `formDisabled(bool)` when disabled changed. The first call after an upgrade queues `formAssociated` only for a non-null owner.

For the host's own form code: `EnqueueFormAssociated`, `EnqueueFormReset`, `ResetForm(form)` (queues `formReset` for every form-associated element owned by the form, in tree order), `EnqueueFormStateRestore(element, state, mode)` and `RefreshFormAssociations()`. All but the last throw `NotSupportedError` for an element that is not a form-associated custom element.

## 8. ElementInternals (4.13.7)

`registry.AttachInternals(element)`: `NotSupportedError` when the element has an `is` value, is not `Precustomized` or `Custom`, its definition disables internals, or internals were attached before. `ElementInternals` holds:

- `States` (`CustomStateSet`, a set of strings in insertion order; `:state(name)` matches it, in snapshots and through `HasCustomState`);
- `FormValue`/`FormState` and `SetFormValue(value, state, stateGiven)` (opaque to the library);
- `Validity` (`ValidationProblems` flags), `ValidationMessage`, `ValidationAnchor`, `IsValid`, `SetValidity(flags, message, anchor)`: a flag with an empty message is `TypeError`; an anchor that is not an HTML element is `TypeError`, one outside the element's shadow-including subtree is `NotFoundError`; line breaks of the message are normalized to U+000A; no flags clears all three;
- `WillValidate` (a form-associated element that is not disabled, has no `readonly` attribute and has no `datalist` ancestor) and `Form`;
- `AriaDefaults` (`SetAriaDefault`): the `role` and `aria-*` defaults the class sets. They are stored only; the accessibility tree does not read them yet;
- everything not form-associated throws `NotSupportedError` from the form members.

The host owns `checkValidity`/`reportValidity` events, `labels`, focusing of anchors, submission, and `shadowRoot` of the internals.

## 9. Shadow roots

`MutableNode.AttachShadow` and the declarative path refuse a host whose definition disables shadow roots: `CustomElementDisablesShadow` of the document (a function of the local name) is still honoured for hosts the registry does not know, and the registry's own check (`CheckAttachShadow`, called by `AttachShadow`) looks the element up by local name and `is` value, so customized built-ins are covered too. The check applies when the element's name is a valid custom element name or it has an `is` value; a refused host with a root or without one both throw `NotSupportedError`. An upgrade of an element that already has a root fails if the definition disables shadow roots.

## 10. Test coverage

`tests/OneHtml.Tests/Mutation/CustomElementTests.cs` translates the DOM-level assertions of web-platform-tests `custom-elements/` at commit `ffc4686d117de150daf1287809302e3edea82dc6` into C#. A test is named for the behaviour and comments the WPT file it comes from; files are grouped, not translated line for line.

Covered: `CustomElementRegistry.html`, `CustomElementRegistry-getName.html`, `registries/valid-custom-element-names.html`, `registries/define-customized-builtins.html` (define checks, `extends`); `Document-createElement*.html`, `createElement-reentrant-construction.window.js`; `upgrading.html`, `upgrading/*` (define-time upgrade order, `upgrade(root)`, clone, import, failed upgrades, parser-created elements by fragment); `attribute-changed-callback.html`, `connected-callbacks*.html`, `disconnected-callbacks.html`, `custom-element-reaction-queue.html`, `reaction-timing.html`, `enqueue-custom-element-callback-reactions-inside-another-callback.html`, `shadow-descendant-lifecycle-order.html`, `reactions/Node.html`, `ChildNode.html`, `ParentNode.html`, `Element.html`, `HTMLElement.html` (the methods the library has: insert, replace, remove, `innerHTML`, `insertAdjacentHTML`, `textContent`, attributes, `classList`, style, `cloneNode`), `reactions/with-exceptions.html`; `pseudo-class-defined*.html`, `state/*.html`; `HTMLElement-attachInternals.html`; `form-associated/` (`form-associated-callback`, `form-disabled-callback`, `form-disabled-legend`, `form-reset-callback`, `ElementInternals-form`, `-setFormValue`, `-validation`, `-NotSupportedError`, `-setValidity-normalize-newlines`, `fieldset-elements*` as far as ownership goes); `parser/parser-constructs-custom-elements*.html`, `parser-sets-attributes-after-*-constructor.html` through `CreateElementForToken`; and from `shadow-dom/`: `Element-interface-attachShadow-custom-element.html`, `slotchange-customelements.html`.

Not translated, with the reason:

- **JavaScript-language behaviour:** `HTMLElement-constructor*.html`, `htmlconstructor/*`, `builtin-coverage.html`, `overwritten-customElements-global.html`, `prevent-extensions-crash.html`, `cross-realm-callback-report-exception.html`, `CustomElementRegistry-constructor-and-callbacks-are-held-strongly.html`, `customized-built-in-constructor-exceptions.html`, `historical.html`, the Proxy and `prototype` traps of `CustomElementRegistry.html`, and `ElementInternals-target-element-is-held-strongly.html` (GC). They test classes, prototypes, `new.target` and realms.
- **Web IDL reflection and other interfaces:** the IDL attribute and method halves of `reactions/*` (`HTMLAnchorElement`, `HTMLOptionElement`, `HTMLSelectElement`, `HTMLTable*`, `customized-builtins/*`, `Attr`, `NamedNodeMap`, `DOMStringMap`, `DOMTokenList`, `CSSStyleDeclaration`, `Animation`, `Range`, `Selection`, `AriaMixin-*`, `ElementContentEditable`): the library has no such interfaces; the attribute change they cause is what the tests above check.
- **Cross-document:** `adopted-callback.html` and the adopt halves of `reactions/*` need an iframe or `createHTMLDocument` page whose script runs the callback; the DOM-level part is tested in `WptDomAdoptTests` (`adoptedCallback` after `disconnectedCallback` and before `connectedCallback`; a document that takes in a custom element gets a registry).
- **Needs the incremental parser or a script runtime:** `parser/parser-constructs-custom-element-in-document-write.html`, `parser-constructs-custom-element-synchronously.html`, `microtasks-and-constructors.html`, `perform-microtask-checkpoint-before-construction*.html`, `throw-on-dynamic-markup-insertion-counter-*.html` (the counter and the checkpoint hook are there; the pieces that run scripts are the host's), `parser/parser-uses-registry-of-owner-document.html`, and the XML parser files.
- **Scoped registries:** the `registries/` files other than the two named above, `Element.customElementRegistry`, `ShadowRoot-init-customElementRegistry`.
- **Host UI, events, focus and rendering:** `form-associated/focusability.html`, `disabled-delegatesFocus.html`, `label-delegatesFocus.html`, `ElementInternals-reportValidity-*`, `ElementInternals-submit-behavior*`, `ElementInternals-labels.html`, `form-elements-namedItem.html`, `pseudo-class-defined-print*.html`, the accessibility reflection files `ElementInternals-accessibility*.html`, `element-internals-aria-element-reflection*.html`, `ElementInternals-role.html`, `element-internals-behaviors.tentative.html`, and `element-internals-shadowroot.html`.

The 28 `css/css-shadow/part/` files that the shadow-dom inventory tags `custom-elements` use `customElements.define` only to make a shadow host; what they test is the `::part()` cascade, which belongs to the scoped cascade. Defining a class and attaching a root in its constructor, which they rely on, is covered above. `shadow-dom/reference-target/tentative/gethtml-serialization.html` is tagged for the `shadowrootcustomelementregistry` attribute it mentions; it tests the order of the tentative `shadowrootreferencetarget` attribute in `getHTML` output, which the library does not have.
