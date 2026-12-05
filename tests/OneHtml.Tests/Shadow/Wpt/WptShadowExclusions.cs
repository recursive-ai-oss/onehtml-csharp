using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>
/// Pages of the dom-model, declarative, serialization and mutation areas that are not translated here, each with the reason. Every one belongs
/// to JavaScript-language behaviour, to a host or XML feature outside the tree, or to a feature another unit builds; those units take the page
/// into their own translation lists. The ledger test fails when a page is neither translated nor listed.
/// </summary>
internal static class WptShadowExclusions
{
    public static readonly Dictionary<string, string> Reasons = new()
    {
        ["shadow-dom/untriaged/events/event-dispatch/test-002.html"] = "Event dispatch, retargeting and slotchange events belong to the DOM events unit (the general EventTarget and §2.9 dispatcher), which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/event-retargeting/test-001.html"] = "Event dispatch, retargeting and slotchange events belong to the DOM events unit (the general EventTarget and §2.9 dispatcher), which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/event-retargeting/test-003.html"] = "Event dispatch, retargeting and slotchange events belong to the DOM events unit (the general EventTarget and §2.9 dispatcher), which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/retargeting-focus-events/test-001.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/retargeting-focus-events/test-002.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/retargeting-focus-events/test-003.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/retargeting-relatedtarget/test-001.html"] = "Event dispatch, retargeting and slotchange events belong to the DOM events unit (the general EventTarget and §2.9 dispatcher), which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/retargeting-relatedtarget/test-002.html"] = "Event dispatch, retargeting and slotchange events belong to the DOM events unit (the general EventTarget and §2.9 dispatcher), which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/retargeting-relatedtarget/test-003.html"] = "Event dispatch, retargeting and slotchange events belong to the DOM events unit (the general EventTarget and §2.9 dispatcher), which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/events/test-001.html"] = "Event dispatch, retargeting and slotchange events belong to the DOM events unit (the general EventTarget and §2.9 dispatcher), which is being built; its translation list takes this page.",
        ["shadow-dom/accesskey.tentative.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/crashtests/css-focus-recalc.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/user-interaction/active-element/test-001.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/user-interaction/active-element/test-002.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/activeElement-confirm-return-null.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-007.html"] = "Focus, activeElement and focus navigation belong to the DOM events and focus unit, which is being built; its translation list takes this page.",
        ["shadow-dom/Document-prototype-currentScript.html"] = "JavaScript language behaviour (prototype and property checks, script execution state), not DOM tree behaviour.",
        ["shadow-dom/historical.html"] = "JavaScript language behaviour (prototype and property checks, script execution state), not DOM tree behaviour.",
        ["shadow-dom/host-with-namespace.xhtml"] = "XML parsing (an XHTML page) is outside the HTML parser this library implements.",
        ["shadow-dom/innerHTML-setter.xhtml"] = "XML parsing (an XHTML page) is outside the HTML parser this library implements.",
        ["shadow-dom/input-element-list.html"] = "The page reads the input.list IDL property, which is form-control state on the node; the form-control state work for the mutable layer is queued and takes this page. The tree-scoped form-owner and radio-group rules the other two form pages test are covered in WptShadowDomModelTests.",
        ["shadow-dom/untriaged/html-elements-in-shadow-trees/html-forms/test-003.html"] = "Form submission and navigation are host callbacks (the activation split with the renderer); the events unit takes this page.",
        ["shadow-dom/untriaged/html-elements-in-shadow-trees/inert-html-elements/test-001.html"] = "Clicking a link navigates an iframe; navigation is a host callback and activation belongs to the events unit.",
        ["shadow-dom/declarative/declarative-after-attachshadow.html"] = "The page runs a script between the template's start and end tags (a MutationObserver or innerHTML call while the parser is paused), which needs the pausing incremental parser being built; the final-state behaviour is covered by other tests in this class.",
        ["shadow-dom/declarative/move-template-before-closing-tag.html"] = "The page runs a script between the template's start and end tags (a MutationObserver or innerHTML call while the parser is paused), which needs the pausing incremental parser being built; the final-state behaviour is covered by other tests in this class.",
        ["shadow-dom/declarative/script-access.html"] = "The page runs a script between the template's start and end tags (a MutationObserver or innerHTML call while the parser is paused), which needs the pausing incremental parser being built; the final-state behaviour is covered by other tests in this class.",
        ["shadow-dom/declarative/declarative-shadow-dom-opt-in.html"] = "The page drives DOMParser, XMLHttpRequest, iframes and document.open/write, which are host and script entry points, not the DOM tree; the parse option they set is tested with the parser. document.open/write belong to the incremental parser unit.",
        ["shadow-dom/declarative/declarative-shadow-dom-write-to-iframe.html"] = "The page drives DOMParser, XMLHttpRequest, iframes and document.open/write, which are host and script entry points, not the DOM tree; the parse option they set is tested with the parser. document.open/write belong to the incremental parser unit.",
        ["shadow-dom/declarative/declarative-shadow-dom-available-to-element-internals.html"] = "Custom elements belong to the custom-elements unit, which is being built; its translation list takes this page.",
        ["shadow-dom/declarative/declarative-with-disabled-shadow.html"] = "Custom elements belong to the custom-elements unit, which is being built; its translation list takes this page.",
        ["shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-clonenode-async-fetch.html"] = "Adopted stylesheets (shadowrootadoptedstylesheets, a tentative feature that fetches or imports sheets by specifier) belong to the scoped-cascade unit, which is being built.",
        ["shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-clonenode.html"] = "Adopted stylesheets (shadowrootadoptedstylesheets, a tentative feature that fetches or imports sheets by specifier) belong to the scoped-cascade unit, which is being built.",
        ["shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-serialization.html"] = "Adopted stylesheets (shadowrootadoptedstylesheets, a tentative feature that fetches or imports sheets by specifier) belong to the scoped-cascade unit, which is being built.",
        ["shadow-dom/Document-prototype-adoptNode.html"] = "Adopting into another document needs the adopt/import work (several documents), which is queued.",
        ["shadow-dom/Document-prototype-importNode.html"] = "Importing into another document needs the adopt/import work (several documents), which is queued. Cloning a root is covered in the cloneNode translation.",
        ["shadow-dom/crashtests/move-to-new-tree-1343016.html"] = "The page moves a video element into a popup window's document (window.open), which is a browser-host operation with no counterpart in a single-document tree.",
    };
}
