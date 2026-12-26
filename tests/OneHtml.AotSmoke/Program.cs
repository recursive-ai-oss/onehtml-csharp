using System.Linq;
using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Parsing;

// Calls into each package so the NativeAOT publish has to trim and compile all three.
Console.WriteLine(RecursiveAI.OneHtml.PackageInfo.Name);
Console.WriteLine(RecursiveAI.OneHtml.Accessibility.PackageInfo.Name);
Console.WriteLine(RecursiveAI.OneHtml.Accessibility.Validation.PackageInfo.Name);

// Sniff, decode and tokenize a small page in a legacy encoding, then map a token back to bytes.
byte[] page = Encoding.Latin1.GetBytes("<!DOCTYPE html><meta charset=\"iso-8859-2\"><p class=a>caf\u00E9 &amp; <b>bar</b></p><!-- c -->");
SourceText text = SourceText.Decode(page);
var tokenizer = new HtmlTokenizer(text, new HtmlTokenizerOptions { RecordErrors = true });
int tags = 0;
int characters = 0;
int lastByte = 0;
HtmlTokenKind kind;
while ((kind = tokenizer.Next()) != HtmlTokenKind.EndOfFile)
{
    tags += kind is HtmlTokenKind.StartTag or HtmlTokenKind.EndTag ? 1 : 0;
    characters += kind == HtmlTokenKind.Character ? tokenizer.Data.Length : 0;
    lastByte = text.ToByteOffset(tokenizer.End);
}

Console.WriteLine($"{text.Encoding.Name} {text.Confidence} tags={tags} chars={characters} lastByte={lastByte}/{page.Length} errors={tokenizer.Errors?.Count}");
bool htmlOk = tags == 5 && lastByte == page.Length;

// CSS: parse a stylesheet and walk the result.
var sheet = RecursiveAI.OneHtml.Css.Stylesheet.Parse("@media screen { a { color: red !important } } b { c: d(e) }");
int rules = 0;
foreach (var rule in sheet.Rules)
{
    rules++;
    foreach (var child in rule.Children)
    {
        rules += child.Kind == RecursiveAI.OneHtml.Css.CssNodeKind.Declaration ? 1 : 0;
    }
}

Console.WriteLine(rules + " " + sheet.Serialize().Length + " " + sheet.ToSourceText().Length);
bool cssOk = rules == 3 && sheet.ToSourceText() == sheet.Text;

// Parse a page into a document, read it back, serialize it, and write it out byte for byte.
string html = "<!DOCTYPE html><title>t</title><table><tr><td>x<b>y<p>z</b>w</table><select><button><selectedcontent></button><option>o</select><svg viewbox='0 0 1 1'><circle/></svg>";
byte[] source = Encoding.UTF8.GetBytes(html);
RecursiveAI.OneHtml.Document doc = RecursiveAI.OneHtml.Document.Parse(source);
int elements = 0;
RecursiveAI.OneHtml.Node titleNode = default;
var pending = new System.Collections.Generic.Stack<RecursiveAI.OneHtml.Node>();
pending.Push(doc.Root);
while (pending.Count > 0)
{
    RecursiveAI.OneHtml.Node node = pending.Pop();
    elements += node.IsElement ? 1 : 0;
    if (node.IsElement && node.LocalName == "title" && titleNode.Document is null)
    {
        titleNode = node;
    }
    foreach (RecursiveAI.OneHtml.Node child in node.ChildNodes)
    {
        pending.Push(child);
    }
}

RecursiveAI.OneHtml.Document fragment = RecursiveAI.OneHtml.Document.ParseFragment("<li>a<li>b", new RecursiveAI.OneHtml.FragmentContext(RecursiveAI.OneHtml.ElementNamespace.Html, "ul"));
bool lossless = doc.ToLosslessBytes().AsSpan().SequenceEqual(source);
Console.WriteLine($"nodes={doc.NodeCount} elements={elements} lossless={lossless} mode={doc.Mode} fragment={fragment.SerializeChildren(fragment.Root)}");

// CSS values: property table, colours, math, var(), shorthands, media queries, @supports, stylesheet bytes.
bool valuesOk = PropertyTable.TryGet("margin", out PropertyInfo? margin) && margin.IsShorthand && PropertyTable.Count > 500;
bool colorOk = CssColor.TryParse("color-mix(in oklch, hsl(120 30% 50%), rgb(from red r g b / 50%))", out CssColor mixed) && mixed.ToCss().Length > 0
    && CssColor.TryParse("#336699", out CssColor hex) && hex.ToCss() == "rgb(51, 102, 153)"
    && CssColor.TryParse("color-mix(in srgb, currentColor calc(25% + 25%), red)", out CssColor currentMix, new ColorParseOptions { CurrentColor = CssColor.FromRgb(0, 0, 255) }) && currentMix.ToCss() == "color(srgb 0.5 0 0.5)"
    && TypedProperties.TryParsePointerEvents(CssTree.ParseComponentValueList("bounding-box").Values, out PointerEventsValue boundingBox) && boundingBox == PointerEventsValue.BoundingBox
    && ColorSpaces.CarryMissingComponents(ColorSpace.Oklch, 1, ColorSpace.Lab) == 1
    && CssColor.TryParse("color-mix(in srgb, currentcolor, red)", out CssColor deferred) && deferred.DependsOnCurrentColor && deferred.Kind == ColorKind.CurrentColorFunction
    && deferred.Resolve(CssColor.FromRgb(0, 0, 255)).ToCss() == "color(srgb 0.5 0 0.5)"
    && CssColor.TryParse("contrast-color(color(display-p3-linear 1 1 1))", out CssColor contrast) && contrast.ToCss() == "rgb(0, 0, 0)"
    && CssColor.TryParse("color(display-p3-linear 1 0 0)", out CssColor p3) && p3.Space == ColorSpace.DisplayP3Linear
    && CssColor.TryParse("oklch(none 0.1 30)", out CssColor noneL) && (noneL.ConvertTo(ColorSpace.Oklab).MissingMask & 1) == 1;
bool calcOk = CssQuantity.TryParse(CssTree.ParseComponentValueList("clamp(1px, 2em + 10%, 100px)").Values, QuantityKinds.LengthPercentage, out CssQuantity length)
    && length.Resolve(LengthContext.Default, 200) == 52;
var custom = new System.Collections.Generic.Dictionary<string, ComponentValueList> { ["--a"] = CssTree.ParseComponentValueList("1px var(--b, 2px)").Values };
SubstitutionResult substituted = VarSubstitution.Substitute(CssTree.ParseComponentValueList("var(--a) var(--missing, 3em)").Values, VarSubstitution.ResolveCustomProperties(custom));
bool varOk = substituted.IsValid && substituted.Text == "1px 2px 3em" && VarSubstitution.IsValidSyntax(CssTree.ParseComponentValueList("var({--x}, 1px)").Values);
ShorthandExpansion expansion = Shorthands.Expand("margin", CssTree.ParseComponentValueList("1px 2px").Values);
bool shorthandOk = expansion.Status == ShorthandStatus.Expanded && expansion.Longhands.Count == 4;
MediaQueryList media = MediaQueryList.Parse("screen and (min-width: 600px) and (prefers-color-scheme: light), print");
bool mediaOk = media.Matches(StyleContext.Default.Media) && !MediaQueryList.Parse("(prefers-color-scheme: dark)").Matches(StyleContext.Default);
bool supportsOk = SupportsCondition.Parse("(display: grid) and (not (foo: bar))").Evaluate();
var sheetBytes = Encoding.Latin1.GetBytes("@charset \"iso-8859-2\"; a { content: \"\u00E9\" }");
int byteRules = 0;
foreach (CssNode unused in Stylesheet.Parse(sheetBytes, WhatwgCssEncodingProvider.Instance).Rules)
{
    byteRules++;
}

bool bytesOk = byteRules == 2; // the @charset rule and the style rule
ExpandedLonghand[] laneLonghands = [.. Shorthands.Expand("grid-lanes", CssTree.ParseComponentValueList("\"a b\" 10px 20px row fill-reverse").Values).Longhands];
bool gridLanesOk = DisplayValue.TryParse(CssTree.ParseComponentValueList("inline grid-lanes").Values, out DisplayValue laneDisplay)
    && laneDisplay.Inside == DisplayInside.GridLanes && laneDisplay.ToCss() == "inline grid-lanes"
    && TypedProperties.TrySerialize("grid-lanes-direction", CssTree.ParseComponentValueList("column track-reverse").Values, out string laneDirection) && laneDirection == "column track-reverse"
    && laneLonghands.Length == 4 && SupportsCondition.Parse("(fit-tolerance: 1em)").Evaluate();
EnvironmentValues envValues = EnvironmentValues.Default.With("safe-area-inset-top", "24px");
LiveDocumentStyles envLive = LiveDocumentStyles.Create(DocumentStyles.Create(RecursiveAI.OneHtml.Document.Parse("<div id=e style='padding-top:env(safe-area-inset-top, 1px)'>x</div>")));
envLive.ApplyEnvironment(envValues);
bool envOk = envLive.GetStyle(envLive.Document.GetElementById("e")).GetComputedValue("padding-top") == "24px" && envLive.ChangedElementCount == 1;
Console.WriteLine($"env={envOk}");
Console.WriteLine($"var: {substituted.Status} [{substituted.Text}] bytes: {byteRules}");
Console.WriteLine($"values: table={valuesOk} color={colorOk} calc={calcOk} var={varOk} shorthand={shorthandOk} media={mediaOk} supports={supportsOk} bytes={bytesOk} gridLanes={gridLanesOk}");
bool valueApiOk = valuesOk && colorOk && calcOk && varOk && shorthandOk && mediaOk && supportsOk && bytesOk && gridLanesOk;

// Selectors and locators: query, match, validity with a pattern, then a locator verified against its target.
RecursiveAI.OneHtml.Document qdoc = RecursiveAI.OneHtml.Document.Parse(Encoding.UTF8.GetBytes("<ul><li>a<li class=x>b<li><a href=/x>c</a></ul><form><input pattern='[a-z]+' value='abc'><input pattern='[a-z]+' value='123'></form>"));
var found = qdoc.Root.QuerySelectorAll("li:not(.x) > a[href], li.x:nth-child(2), input:invalid, :is(ul, ol):has(> li.x)");
RecursiveAI.OneHtml.Node target = qdoc.Root.QuerySelector("li.x");
var generator = new RecursiveAI.OneHtml.Locators.LocatorGenerator(qdoc);
string locator = generator.Generate(target);
var fingerprint = RecursiveAI.OneHtml.Locators.ElementFingerprint.Create(target);
bool queryOk = found.Count == 4 && qdoc.Root.QuerySelector(locator).Equals(target) && fingerprint.TextHash.StartsWith("sha256:", StringComparison.Ordinal);
Console.WriteLine($"query={found.Count} locator={locator} queryOk={queryOk}");
// Validation catalogue: embedded reference data and profile selection.
var contrastCriterion = RecursiveAI.OneHtml.Accessibility.Validation.Catalogue.WcagCriteria.Get("1.4.3");
bool catalogueOk = RecursiveAI.OneHtml.Accessibility.Validation.Catalogue.ValidationProfile.Wcag20AA.Includes(contrastCriterion)
    && !RecursiveAI.OneHtml.Accessibility.Validation.Catalogue.ValidationProfile.Wcag22AA.Includes(RecursiveAI.OneHtml.Accessibility.Validation.Catalogue.WcagCriteria.Get("4.1.1"))
    && RecursiveAI.OneHtml.Accessibility.Validation.Catalogue.AxeRules.Find("image-alt") is not null
    && RecursiveAI.OneHtml.Accessibility.Validation.Catalogue.ActRules.All.Count > 90;
Console.WriteLine($"catalogue: {catalogueOk} {contrastCriterion}");

// Edit: set an attribute and append markup, then check the result and that the old snapshot is untouched.
RecursiveAI.OneHtml.Editing.EditResult edit = RecursiveAI.OneHtml.DocumentEditing.Apply(doc, new[]
{
    RecursiveAI.OneHtml.Editing.Edit.SetAttribute(titleNode, "id", "t\u00E9"),
    RecursiveAI.OneHtml.Editing.Edit.Append(titleNode, "<!--x-->"),
});
string edited = edit.Succeeded ? Encoding.Latin1.GetString(edit.Document!.ToLosslessBytes()) : "";
Console.WriteLine($"edit={edit.Succeeded} added={edit.Changes?.Added.Count} ranges={edit.Changes?.Ranges.Count} {edited.Length}");
// The page has no charset, so it is windows-1252: the edit keeps the bytes, quotes in the page's style, and escapes text in <title>.
bool editOk = edit.Succeeded && edited.StartsWith("<!DOCTYPE html><title id='t\u00E9'>t&lt;!--x--&gt;</title>", StringComparison.Ordinal)
    && doc.ToLosslessBytes().AsSpan().SequenceEqual(source);

// Accessibility roles: the embedded WAI-ARIA data, then roles, conflict resolution and diagnostics for a small page.
RecursiveAI.OneHtml.Document rdoc = RecursiveAI.OneHtml.Document.Parse("<header><ul role=none><li>a</ul><h1 role=none tabindex=0>t</h1><div role=checkbox aria-labelledby=gone>x</div><button><span id=in>y</span></button></header>");
var roleMap = RecursiveAI.OneHtml.Accessibility.Aria.RoleComputer.Compute(rdoc);
bool rolesOk = roleMap[rdoc.Root.QuerySelector("ul")].ComputedRole == "none"
    && roleMap[rdoc.Root.QuerySelector("li")].Origin == RecursiveAI.OneHtml.Accessibility.Aria.RoleOrigin.InheritedPresentational
    && roleMap[rdoc.Root.QuerySelector("h1")].ComputedRole == "heading"
    && roleMap[rdoc.Root.QuerySelector("#in")].Origin == RecursiveAI.OneHtml.Accessibility.Aria.RoleOrigin.ChildrenPresentational
    && roleMap[rdoc.Root.QuerySelector("header")].ComputedRole == "banner"
    && roleMap[rdoc.Root.QuerySelector("[role=checkbox]")].Diagnostics.Length == 2
    && RecursiveAI.OneHtml.Accessibility.Aria.AriaTaxonomy.Roles.Count > 100
    && RecursiveAI.OneHtml.Accessibility.Aria.HtmlAam.Elements.Count > 100;
Console.WriteLine($"roles: {rolesOk}");


// Cascade: UA sheet, author rules, layers, inheritance, a focus overlay and a restyle.
RecursiveAI.OneHtml.Document sdoc = RecursiveAI.OneHtml.Document.Parse("<style>@layer a,b; @layer b{p{color:red}} @layer a{p{color:blue}} .k{--w:2px; margin-left:var(--w)} a:focus{color:green} p.q{color:orange}</style><div class=k><p id=p>x<a id=l href=/x>y</a></p></div>");
DocumentStyles styles = DocumentStyles.Create(sdoc);
RecursiveAI.OneHtml.Node sp = sdoc.GetElementById("p");
RecursiveAI.OneHtml.Node sl = sdoc.GetElementById("l");
DocumentStyles focused = styles.WithContext(StyleContext.Default.WithFocus(sl));
RecursiveAI.OneHtml.Document sdoc2 = RecursiveAI.OneHtml.Document.Parse("<style>@layer a,b; @layer b{p{color:red}} @layer a{p{color:blue}} .k{--w:2px; margin-left:var(--w)} a:focus{color:green} p.q{color:orange}</style><div class=k><p id=p class=q>x<a id=l href=/x>y</a></p></div>");
RestyleResult restyled = styles.Restyle(sdoc2, new StyleChange { Elements = [new ElementChange(sdoc2.GetElementById("p").Index, ["class"])] });
bool styleOk = styles.GetStyle(sp).GetPropertyValue("color") == "red" && styles.GetStyle(sl).GetComputedValue("color") == "rgb(0, 0, 238)" && styles.GetStyle(sp).GetPropertyValue("margin-left") == "0"
    && styles.GetStyle(sdoc.Root.QuerySelector(".k")).GetPropertyValue("margin-left") == "2px" && focused.GetStyle(sl).GetComputedValue("color") == "rgb(0, 128, 0)"
    && styles.GetStyle(sp).Display.ToCss() == "block" && restyled.Styles.GetStyle(sdoc2.GetElementById("p")).GetComputedValue("color") == "rgb(255, 165, 0)" && !restyled.FullRecompute;
LiveDocumentStyles liveStyles = LiveDocumentStyles.Create(styles);
liveStyles.ApplyState(ElementStateChange.Focus(sl).WithHover(sp));
bool liveOk = liveStyles.GetValue(sl.Index, PropertyTable.IdOf("color"))!.Text == "green" && liveStyles.ChangedElementCount > 0 && liveStyles.ChangedElementIndices[0] == sl.Index
    && liveStyles.ToSnapshot().GetStyle(sl).GetComputedValue("color") == "rgb(0, 128, 0)" && styles.GetStyle(sl).GetComputedValue("color") == "rgb(0, 0, 238)";
Console.WriteLine($"live={liveOk}");
Console.WriteLine($"style={styleOk} sheets={styles.Sheets.Count} rules={styles.RuleCount} restyled={restyled.RestyledElements.Count}");

// A limit on the work of matching: both behaviours.
DocumentStyles stopped = DocumentStyles.Create(sdoc, null, new StyleSourceOptions { MaxMatchSteps = 100, MatchLimitBehavior = MatchLimitBehavior.StopRules, MaxImportedLength = 1000 });
stopped.ComputeAll();
bool threw = false;
try
{
    DocumentStyles.Create(sdoc, null, new StyleSourceOptions { MaxMatchSteps = 100 }).ComputeAll();
}
catch (CssLimitExceededException e)
{
    threw = e.Limit == CssLimit.MatchSteps;
}

bool limitOk = stopped.MatchLimitExceeded && stopped.Diagnostics.Count == 1 && threw;
Console.WriteLine($"limit={limitOk}");

// An edit followed by a restyle through the one call: a class change on the document and a linked sheet edit.
RecursiveAI.OneHtml.Editing.LinkedStylesheet linkedSheet = RecursiveAI.OneHtml.Editing.LinkedStylesheet.Create("https://t.test/a.css", Encoding.UTF8.GetBytes("p { color: red }\n.q { color: orange }\n"));
RecursiveAI.OneHtml.Document editedPage = RecursiveAI.OneHtml.Document.Parse("<link rel=stylesheet href=a.css><div><p id=p>x</p><p id=r>y</p></div>");
DocumentStyles pageStyles = DocumentStyles.Create(editedPage, null, new StyleSourceOptions { BaseUrl = "https://t.test/", Resolver = _ => new StylesheetResource(Encoding.UTF8.GetBytes("p { color: red }\n.q { color: orange }\n")) });
RecursiveAI.OneHtml.Editing.EditResult pageEdit = RecursiveAI.OneHtml.DocumentEditing.Apply(editedPage, new[] { RecursiveAI.OneHtml.Editing.Edit.SetAttribute(editedPage.GetElementById("p"), "class", "q") });
RestyleResult pageRestyle = pageStyles.Restyle(pageEdit);
RecursiveAI.OneHtml.Css.CssNode firstRule = default;
foreach (RecursiveAI.OneHtml.Css.CssNode rule in linkedSheet.Sheet.Rules)
{
    firstRule = rule;
    break;
}

RecursiveAI.OneHtml.Editing.BatchResult sheetBatch = new RecursiveAI.OneHtml.Editing.EditBatch(null, null, new[] { RecursiveAI.OneHtml.Editing.SheetEdit.SetDeclaration(linkedSheet.Sheet, firstRule, "color", "blue") }, new[] { linkedSheet }).Apply();
RestyleResult sheetRestyle = pageRestyle.Styles.Restyle(sheetBatch);
bool restyleEditOk = pageEdit.Succeeded && !pageRestyle.FullRecompute && pageRestyle.Styles.GetStyle(pageRestyle.Styles.Document.GetElementById("p")).GetPropertyValue("color") == "orange"
    && sheetBatch.Succeeded && !sheetRestyle.FullRecompute && sheetRestyle.Styles.GetStyle(sheetRestyle.Styles.Document.GetElementById("r")).GetPropertyValue("color") == "blue";
Console.WriteLine($"edit+restyle={restyleEditOk} restyled={pageRestyle.RestyledElements.Count}/{sheetRestyle.RestyledElements.Count} customOnly={pageRestyle.CustomPropertiesOnly.Count} reason={sheetRestyle.Reason}");

// Saved edits: describe an element edit and a stylesheet edit, write the envelope, read it back, replay it on a fresh parse.
string savedPage = "<!DOCTYPE html><html><head><style>\n.a { color: red }\n.b { margin: 0 }\n</style></head><body><nav id=main-nav><a href=/x>X</a></nav></body></html>";
RecursiveAI.OneHtml.Document savedDoc = RecursiveAI.OneHtml.Document.Parse(Encoding.UTF8.GetBytes(savedPage));
RecursiveAI.OneHtml.Editing.InlineStylesheet inline = RecursiveAI.OneHtml.Editing.InlineStylesheets.Of(savedDoc)[0];
RecursiveAI.OneHtml.Css.CssNode secondRule = default;
int ruleNumber = 0;
foreach (RecursiveAI.OneHtml.Css.CssNode rule in inline.Sheet.Rules)
{
    if (ruleNumber++ == 1)
    {
        secondRule = rule;
    }
}

RecursiveAI.OneHtml.Editing.EditEnvelope envelope = RecursiveAI.OneHtml.Editing.EditJson.Create(
    savedDoc,
    new[] { RecursiveAI.OneHtml.Editing.Edit.SetAttribute(savedDoc.Root.QuerySelector("nav"), "title", "Main") },
    new[] { RecursiveAI.OneHtml.Editing.SheetEdit.SetDeclaration(inline.Sheet, secondRule, "padding", "1px") });
string envelopeJson = RecursiveAI.OneHtml.Editing.EditJson.ToJson(envelope);
RecursiveAI.OneHtml.Editing.EditEnvelope readBack = RecursiveAI.OneHtml.Editing.EditJson.Parse(envelopeJson);
RecursiveAI.OneHtml.Editing.ReplayResult replay = RecursiveAI.OneHtml.Editing.EditReplay.Replay(readBack, RecursiveAI.OneHtml.Document.Parse(Encoding.UTF8.GetBytes(savedPage)));
string replayed = replay.Succeeded ? replay.Batch!.Document!.Source.Text : "";
bool replayOk = replay.Succeeded && readBack.ToJson() == envelopeJson
    && replayed.Contains("<nav id=main-nav title=", StringComparison.Ordinal) && replayed.Contains("margin: 0; padding: 1px", StringComparison.Ordinal);
Console.WriteLine($"replay={replay.Succeeded} json={envelopeJson.Length} ok={replayOk}");

// Accessibility tree: names, hidden status, aria-owns, states, focus and the Chrome-shaped export.
RecursiveAI.OneHtml.Document tdoc = RecursiveAI.OneHtml.Document.Parse("<style>.g::before{content:'[' attr(data-k) ']'; counter-increment:c} </style><main><h1 id=h>Title <em>here</em></h1><button id=b class=g data-k=k aria-describedby=d>Go</button><span id=d>help</span><div id=o aria-owns=x></div><ul><li id=x>one</li></ul><div hidden id=hid>no</div><a href=/y tabindex=1>link</a></main>");
RecursiveAI.OneHtml.Accessibility.AccessibilityTree tree = RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(tdoc, DocumentStyles.Create(tdoc));
RecursiveAI.OneHtml.Accessibility.AxNode tb = tree.Find(tdoc.GetElementById("b"))!;
string json = tree.ToChromeJson();
bool treeOk = tree.Find(tdoc.GetElementById("h"))!.Name.Value == "Title here" && tb.Name.Value == "[k]Go" && tb.Description.Value == "help"
    && tree.Find(tdoc.GetElementById("x"))!.Parent!.DomNode.Id == "o" && tree.Find(tdoc.GetElementById("hid")) is null
    && tree.GetHidden(tdoc.GetElementById("hid")).Reasons == RecursiveAI.OneHtml.Accessibility.HiddenReasons.HiddenAttribute
    && tree.FocusOrder[0].DomNode.LocalName == "a" && json.Contains("\"nodes\"", StringComparison.Ordinal);
Console.WriteLine($"tree={treeOk} nodes={tree.Nodes.Count} json={json.Length}");

// A tree built lazily says what an eager one does: roles, names, set and table positions, found out when read.
RecursiveAI.OneHtml.Document ldoc = RecursiveAI.OneHtml.Document.Parse("<ul><li>a<li>b</ul><table><tr><td>1<td colspan=2>2<tr><td>3</table><label>L <input type=checkbox></label>");
DocumentStyles lstyles = DocumentStyles.Create(ldoc);
RecursiveAI.OneHtml.Accessibility.AccessibilityTree lazyTree = RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(ldoc, lstyles, null, new RecursiveAI.OneHtml.Accessibility.AccessibilityOptions { LazyBuildThreshold = 0 });
RecursiveAI.OneHtml.Accessibility.AccessibilityTree eagerTree = RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(ldoc, lstyles, null, new RecursiveAI.OneHtml.Accessibility.AccessibilityOptions { LazyBuildThreshold = int.MaxValue });
bool lazyOk = lazyTree.ToChromeJson() == eagerTree.ToChromeJson() && lazyTree.Find(ldoc.Root.QuerySelectorAll("li")[1])!.States.PosInSet == 2 && lazyTree.Find(ldoc.Root.QuerySelector("table"))!.States.ColCount == 3;
Console.WriteLine($"lazyTree={lazyOk}");

// Rendered facts: a small DOMSnapshot.captureSnapshot result mapped onto the document it describes, then refused for another.
const string snapshotJson = """
{"documents":[{"documentURL":9,"nodes":{"nodeType":[9,1,1,1,1,3],"parentIndex":[-1,0,1,1,3,4],"nodeName":[0,1,2,3,4,5],"nodeValue":[-1,-1,-1,-1,-1,6],
"attributes":[[],[],[],[],[7,8],[]],"backendNodeId":[1,2,3,4,5,6]},
"layout":{"nodeIndex":[4,5],"bounds":[[8,8,100,18],[8,8,12,18]],"styles":[[10],[10]],"text":[-1,6],"paintOrders":[1,1],"stackingContexts":{"index":[0]}},
"textBoxes":{"layoutIndex":[1],"bounds":[[8,8,12,18]],"start":[0],"length":[2]}}],
"strings":["#document","HTML","HEAD","BODY","P","#text","hi","id","a","http://x.invalid/","block"]}
""";
var snapshot = RecursiveAI.OneHtml.Accessibility.Rendered.DomSnapshot.Parse(System.Text.Encoding.UTF8.GetBytes(snapshotJson), ["display"]);
RecursiveAI.OneHtml.Document factsDoc = RecursiveAI.OneHtml.Document.Parse("<p id=a>hi</p>");
var mapped = RecursiveAI.OneHtml.Accessibility.Rendered.DomSnapshotAdapter.Map(snapshot, factsDoc);
var refused = RecursiveAI.OneHtml.Accessibility.Rendered.DomSnapshotAdapter.Map(snapshot, RecursiveAI.OneHtml.Document.Parse("<p id=a>hi</p><p>more</p>"));
bool factsOk = mapped.Succeeded && mapped.Accounting!.IsComplete
    && mapped.Facts![factsDoc.Root.QuerySelector("p")].Layout.BorderBox.Width == 100
    && mapped.Facts[factsDoc.Root.QuerySelector("p")].GetStyle("display") == "block"
    && mapped.Facts[factsDoc.Root.QuerySelector("p").FirstChild].Layout.TextBoxes.Length == 1
    && !mapped.Facts[factsDoc.Root.QuerySelector("head")].HasLayout
    && !refused.Succeeded && refused.Refusal!.Reason == RecursiveAI.OneHtml.Accessibility.Rendered.RefusalReason.NodeCountMismatch;
Console.WriteLine($"rendered facts: {factsOk}");


// Validation: run the ARIA rules, read both exports, apply a suggested edit and check again.
RecursiveAI.OneHtml.Document vdoc = RecursiveAI.OneHtml.Document.Parse("<body><div role=lnik id=a>x</div><p aria-foo=1 id=p>y</p><ul role=list><span role=link>z</span></ul><button aria-hidden=true>h</button></body>");
RecursiveAI.OneHtml.Accessibility.Validation.CheckReport vreport = new RecursiveAI.OneHtml.Accessibility.Validation.Checker().Check(vdoc);
string nativeJson = RecursiveAI.OneHtml.Accessibility.Validation.ResultsExport.ToNativeJson(vreport);
string axeJson = RecursiveAI.OneHtml.Accessibility.Validation.ResultsExport.ToAxeJson(vreport);
string sarifJson = RecursiveAI.OneHtml.Accessibility.Validation.SarifExport.ToSarifJson(vreport);
RecursiveAI.OneHtml.Editing.EditResult fixedResult = RecursiveAI.OneHtml.DocumentEditing.Apply(vdoc, vreport.SuggestedEditList());
RecursiveAI.OneHtml.Accessibility.Validation.CheckReport vafter = new RecursiveAI.OneHtml.Accessibility.Validation.Checker().Check(fixedResult.Document!);
bool validationOk = vreport.Count(RecursiveAI.OneHtml.Accessibility.Validation.Outcome.Failed) >= 3
    && nativeJson.Contains("\"onehtml-results\"", StringComparison.Ordinal) && axeJson.Contains("\"violations\"", StringComparison.Ordinal)
    && sarifJson.Contains("\"version\":\"2.1.0\"", StringComparison.Ordinal) && sarifJson.Contains("\"fixes\"", StringComparison.Ordinal) && sarifJson.Contains("\"byteOffset\"", StringComparison.Ordinal)
    && fixedResult.Succeeded && vafter.Count(RecursiveAI.OneHtml.Accessibility.Validation.Outcome.Failed) == vreport.Count(RecursiveAI.OneHtml.Accessibility.Validation.Outcome.Failed) - 1;
Console.WriteLine($"validation={validationOk} results={vreport.Results.Count} native={nativeJson.Length} axe={axeJson.Length} sarif={sarifJson.Length}");

// Edit -> restyle -> tree update -> diff, reading view and navigation lists.
DocumentStyles tstyles = DocumentStyles.Create(tdoc);
RecursiveAI.OneHtml.Accessibility.AccessibilityTree tree0 = RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(tdoc, tstyles);
RecursiveAI.OneHtml.Editing.EditResult treeEdit = RecursiveAI.OneHtml.DocumentEditing.Apply(tdoc, new[] { RecursiveAI.OneHtml.Editing.Edit.SetAttribute(tdoc.GetElementById("b"), "aria-label", "Start") });
RestyleResult treeRestyle = tstyles.Restyle(treeEdit);
RecursiveAI.OneHtml.Accessibility.AccessibilityTree tree1 = tree0.Update(treeEdit, treeRestyle);
RecursiveAI.OneHtml.Accessibility.TreeDiff treeDiff = tree0.Diff(tree1, treeEdit.Changes);
RecursiveAI.OneHtml.Accessibility.ReadingView reading = tree1.CreateReadingView();
RecursiveAI.OneHtml.Accessibility.NavigationLists nav = tree1.CreateNavigationLists();
bool updateOk = tree1.UpdateInfo is { Incremental: true } && tree1.ToChromeJson() == RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(treeEdit.Document!, DocumentStyles.Create(treeEdit.Document!)).ToChromeJson()
    && treeDiff.Changed.Count == 1 && treeDiff.Changed[0].Properties.Any(p => p.Property == "name" && p.NewValue == "Start")
    && reading.Items.Any(i => i.Text == "button: Start") && nav.Headings.Count == 1 && nav.Links.Count == 1
    && tree0.CreateReadingView().Diff(reading, treeEdit.Changes).Changed.Count == 1;
RecursiveAI.OneHtml.Accessibility.PageOutline outline = RecursiveAI.OneHtml.Accessibility.PageOutline.Create(treeEdit.Document!, DocumentStyles.Create(treeEdit.Document!));
updateOk &= outline.Headings.Count == nav.Headings.Count && outline.Headings[0].Name == nav.Headings[0].Name && outline.Landmarks.Count == nav.Landmarks.Count;
Console.WriteLine($"update={updateOk} recomputed={tree1.UpdateInfo?.NamesRecomputed}/{tree1.UpdateInfo?.ElementNodes} reading={reading.Items.Count}");
// Incremental re-check: the same edit, tree update and a re-check that must equal a fresh check.
RecursiveAI.OneHtml.Accessibility.Validation.Checker recheckChecker = new();
RecursiveAI.OneHtml.Accessibility.Validation.CheckReport recheck0 = recheckChecker.Check(tree0);
RecursiveAI.OneHtml.Accessibility.Validation.CheckReport recheck1 = recheckChecker.Recheck(recheck0, treeEdit, treeRestyle, tree1);
RecursiveAI.OneHtml.Accessibility.Validation.CheckReport recheckFresh = recheckChecker.Check(tree1);
bool recheckOk = recheck1.Recheck is { Incremental: true, RulesRerunPartly: > 0 } && recheck1.Results.Count == recheckFresh.Results.Count
    && recheck1.Results.Zip(recheckFresh.Results).All(p => p.First.RuleId == p.Second.RuleId && p.First.Outcome == p.Second.Outcome && p.First.Target == p.Second.Target && p.First.Message == p.Second.Message && p.First.Locator == p.Second.Locator);
Console.WriteLine($"recheck={recheckOk} full={recheck1.Recheck?.RulesRerunInFull} partly={recheck1.Recheck?.RulesRerunPartly} carried={recheck1.Recheck?.RulesCarried}");
// Mutable working layer: edit, commit, snapshot, seeded restyle, live rebase, tree update.
RecursiveAI.OneHtml.Mutation.MutableDocument mdoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><html><head><style>li.x{color:red}li:hover{color:blue}</style></head><body><h1 id=h>T</h1><ul id=u><li>a</li><li>b</li></ul></body></html>");
RecursiveAI.OneHtml.Mutation.WorkingSnapshot msnap0 = mdoc.Snapshot();
DocumentStyles mstyles0 = DocumentStyles.Create(msnap0.Document);
LiveDocumentStyles mlive0 = LiveDocumentStyles.Create(mstyles0);
RecursiveAI.OneHtml.Accessibility.AccessibilityTree mtree0 = RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(msnap0.Document, mstyles0);
RecursiveAI.OneHtml.Mutation.MutableNode mlist = mdoc.DocumentElement.LastChild.LastChild;
mlive0.ApplyState(ElementStateChange.Hover(msnap0.ToNode(mlist.FirstChild)));
RecursiveAI.OneHtml.Mutation.MutableNode mitem = mdoc.CreateElement("li");
mitem.AddClass("x");
mitem.SetStyleProperty("opacity", "0.5");
mitem.SetAttribute("aria-label", "New");
mlist.AppendChild(mitem);
mlist.FirstChild.Remove();
RecursiveAI.OneHtml.Mutation.DocumentCommit mcommit = mdoc.Commit();
RestyleResult mrestyle = mstyles0.Restyle(mcommit);
RebaseResult mrebase = LiveDocumentStyles.Rebase(mlive0, mrestyle, msnap0, mcommit.Snapshot);
RecursiveAI.OneHtml.Accessibility.AccessibilityTree mtree1 = mtree0.Update(mcommit, mrestyle);
bool mutationOk = mcommit.Changes.Inserted.Count == 1 && mcommit.Changes.Removed.Count == 1 && mdoc.Commit().IsEmpty
    && mrebase.ClearedContexts == RecursiveAI.OneHtml.Mutation.InteractionContexts.Hover && mrebase.Styles.Document == mcommit.Snapshot.Document
    && mtree1.ToChromeJson() == RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(mcommit.Snapshot.Document, DocumentStyles.Create(mcommit.Snapshot.Document)).ToChromeJson()
    && mdoc.SerializeNode(mlist) == mcommit.Snapshot.Document.SerializeNode(mcommit.Snapshot.ToNode(mlist))
    && mcommit.Snapshot.Document.SerializeNode(mcommit.Snapshot.ToNode(mlist)).Contains("opacity", StringComparison.Ordinal);
// Mutation observers, hooks and counters.
var moLog = new List<string>();
var mo = new RecursiveAI.OneHtml.Mutation.MutationObserver((recs, _) => { foreach (var r in recs) { moLog.Add(r.TypeName + ":" + r.AddedNodes.Count + ":" + r.RemovedNodes.Count + ":" + r.AttributeName + ":" + r.OldValue); } });
mo.Observe(mlist, new RecursiveAI.OneHtml.Mutation.MutationObserverInit { ChildList = true, Attributes = true, AttributeOldValue = true, Subtree = true });
var hookLog = new List<string>();
using (mdoc.AddMutationHooks(new HookProbe(hookLog), "li"))
{
    long tv0 = mdoc.TreeVersion;
    RecursiveAI.OneHtml.Mutation.MutableNode extra = mdoc.CreateElement("li");
    mlist.AppendChild(extra);
    extra.SetAttribute("title", "t");
    extra.SetAttribute("title", "u");
    extra.Remove();
    mdoc.Release(extra);
    mdoc.NotifyMutationObservers();
    bool observerOk = moLog.SequenceEqual(["childList:1:0::", "attributes:0:0:title:", "attributes:0:0:title:t", "childList:0:1::"]);
    bool hooksOk = hookLog.SequenceEqual(["insert", "post", "attr", "attr", "remove"]) && mdoc.TreeVersion > tv0 && mdoc.GetAttributeVersion("title") == 2;
    bool kindOk = new RecursiveAI.OneHtml.Mutation.DomException[] { Capture(() => mlist.AppendChild(mlist)) }[0].Name == "HierarchyRequestError";
    RecursiveAI.OneHtml.Mutation.MutableNode copied = mdoc.CreateElement("li");
    copied.SetAttribute("title", "c");
    hookLog.Clear();
    mdoc.CloneNode(copied);
    hooksOk = hooksOk && hookLog.SequenceEqual(["copy"]) && !mdoc.IsCopying;
    Console.WriteLine($"observers={observerOk} hooks={hooksOk} kinds={kindOk}");
    mutationOk = mutationOk && observerOk && hooksOk && kindOk;
}

// Live ranges and node iterators: boundary points follow insertions, removals, data changes and splits.
{
    RecursiveAI.OneHtml.Mutation.MutableNode lrHost = mdoc.CreateElement("div");
    RecursiveAI.OneHtml.Mutation.MutableNode lrA = lrHost.AppendChild(mdoc.CreateElement("a"));
    RecursiveAI.OneHtml.Mutation.MutableNode lrText = lrHost.AppendChild(mdoc.CreateTextNode("hello"));
    RecursiveAI.OneHtml.Mutation.LiveRange lrRange = mdoc.LiveRanges.Register(
        new RecursiveAI.OneHtml.Mutation.BoundaryPoint(lrText, 4), new RecursiveAI.OneHtml.Mutation.BoundaryPoint(lrHost, 2));
    RecursiveAI.OneHtml.Mutation.LiveNodeIterator lrIter = mdoc.LiveRanges.RegisterIterator(lrHost, lrText, true);
    lrA.Remove();
    RecursiveAI.OneHtml.Mutation.MutableNode lrTail = lrText.SplitText(2);
    bool lrOk = lrRange.StartNode == lrTail && lrRange.StartOffset == 2 && lrRange.EndNode == lrHost && lrRange.EndOffset == 2;
    lrText.Remove();
    lrOk = lrOk && lrIter.Reference == lrTail && lrIter.PointerBeforeReference && lrRange.EndOffset == 1;
    lrRange.Unregister();
    lrIter.Unregister();
    lrOk = lrOk && mdoc.LiveRanges.RangeCount == 0 && mdoc.LiveRanges.IteratorCount == 0;
    Console.WriteLine($"liveRanges={lrOk}");
    mutationOk = mutationOk && lrOk;
}

static RecursiveAI.OneHtml.Mutation.DomException Capture(Action a)
{
    try { a(); }
    catch (RecursiveAI.OneHtml.Mutation.DomException e) { return e; }
    throw new InvalidOperationException("no exception");
}

// Custom elements: define, upgrade, reactions, internals and :state() over a snapshot.
var ceDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><body><x-smoke id=a title=t></x-smoke></body>");
var ceDef = new SmokeDefinition();
ceDoc.CustomElements.Define(ceDef);
RecursiveAI.OneHtml.Mutation.MutableNode ceA = ceDoc.DocumentElement.LastChild.FirstChild;
var ceInternals = ceDoc.CustomElements.AttachInternals(ceA);
ceInternals.States.Add("on");
ceA.SetAttribute("title", "u");
ceA.Remove();
ceDoc.Commit();
bool ceOk = ceDef.Log.SequenceEqual(["constructed", "attr:t", "connected", "attr:u", "disconnected"])
    && ceDoc.CustomElements.GetState(ceA) == RecursiveAI.OneHtml.Mutation.CustomElementState.Custom
    && ceDoc.CustomElements.HasCustomState(ceA, "on");
var stateLog = new List<string>();
var upgradeDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><x-smoke></x-smoke>");
using (upgradeDoc.AddMutationHooks(new HookProbe(stateLog)))
{
    upgradeDoc.CustomElements.Define(new SmokeDefinition());
}

ceOk = ceOk && stateLog.Contains("state:Custom");
var scoped = ceDoc.CreateScopedCustomElementRegistry();
scoped.Define(new SmokeDefinition());
var ceShadow = ceDoc.CreateElement("div").AttachShadow(new RecursiveAI.OneHtml.Mutation.ShadowRootInit(RecursiveAI.OneHtml.ShadowRootMode.Open) { CustomElementRegistry = scoped, CustomElementRegistryIsSet = true });
ceShadow.SetInnerHtml("<x-smoke></x-smoke>");
bool ceScopedOk = ReferenceEquals(ceShadow.CustomElementRegistry, scoped) && ReferenceEquals(ceShadow.FirstChild.CustomElementRegistry, scoped)
    && ceDoc.CustomElements.GetState(ceShadow.FirstChild) == RecursiveAI.OneHtml.Mutation.CustomElementState.Custom
    && ceDoc.CustomElements.ResolveConstructor(scoped.Get("x-smoke")!.ConstructorIdentity) is null;
var ceStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(RecursiveAI.OneHtml.Document.Parse("<p id=p>x</p><style>p::first-line{color:red}</style>"));
bool partOk = ceStyles.GetPseudoStyle(ceStyles.Document.GetElementById("p"), RecursiveAI.OneHtml.Css.PseudoElementKind.FirstLine)?.GetPropertyValue("color") == "red";
var langDoc = RecursiveAI.OneHtml.Document.Parse("<style>p::FIRST-LINE{color:inherit}</style><p id=p>x</p>", new RecursiveAI.OneHtml.ParseOptions { ContentLanguage = "fr" });
var langStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(langDoc);
bool langOk = langDoc.GetElementById("p").Language == "fr"
    && langStyles.GetPseudoStyle(langDoc.GetElementById("p"), RecursiveAI.OneHtml.Css.PseudoElementKind.FirstLine)!.IsExplicitInherit("color");
// The document-level registry: a document made without a browsing context has none, and gets one with Initialize(document); adoption into it
// makes a global registry null and keeps a scoped one.
var regDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.CreateHtmlDocument();
var regScoped = regDoc.CreateScopedCustomElementRegistry();
var regLoose = regDoc.CreateElement("x-loose");
var regInner = regDoc.DocumentElement.LastChild.AppendChild(regDoc.CreateElement("x-inner"));
bool docRegOk = regDoc.Root.CustomElementRegistry is null && regLoose.CustomElementRegistry is null
    && ceDoc.Root.CustomElementRegistry is not null;
regScoped.Initialize(regDoc.Root);
docRegOk = docRegOk && ReferenceEquals(regDoc.Root.CustomElementRegistry, regScoped) && ReferenceEquals(regInner.CustomElementRegistry, regScoped)
    && regLoose.CustomElementRegistry is null && ReferenceEquals(regDoc.CreateElement("p").CustomElementRegistry, regScoped);
var regMoved = regDoc.DocumentElement.LastChild.AppendChild(ceDoc.CreateElement("p"));
docRegOk = docRegOk && regMoved.CustomElementRegistry is null && ReferenceEquals(regDoc.ImportNode(ceDoc.CreateElement("p", RecursiveAI.OneHtml.ElementNamespace.Html, null, scoped)).CustomElementRegistry, scoped);
Console.WriteLine($"customElements={ceOk} scoped={ceScopedOk} firstLine={partOk} lang={langOk} documentRegistry={docRegOk}");
ceOk = ceOk && ceScopedOk && partOk && langOk && docRegOk;
mutationOk = mutationOk && ceOk;

// Script-runtime DOM: the synthetic pointer click and the XML routes (insertAdjacentHTML, createContextualFragment).
var rtDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.ParseXml("<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><div id=\"h\"/></body></html>", "application/xhtml+xml");
var rtHost = rtDoc.GetElementById("h");
rtHost.InsertAdjacentXml(RecursiveAI.OneHtml.Mutation.InsertPosition.BeforeEnd, "<i/>");
var rtFrag = rtDoc.CreateContextualFragment(rtHost, "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body/></html>");
int rtClickId = 0;
var rtButton = rtDoc.CreateElement("button");
RecursiveAI.OneHtml.Events.NodeEvents.AddEventListener(rtButton, "click", e => rtClickId = (e as RecursiveAI.OneHtml.Events.PointerEvent)?.PointerId ?? 0);
RecursiveAI.OneHtml.Events.NodeEvents.Click(rtButton);
bool rtOk = rtHost.FirstChild.LocalName == "i" && rtFrag.FirstChild.LocalName == "html" && rtClickId == -1;
Console.WriteLine($"scriptRuntimeDom={rtOk}");
mutationOk = mutationOk && rtOk;

// A style attribute the host refuses.
var siDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><body><p id=p style=color:red>x</p></body>");
DocumentStyles siStyles = DocumentStyles.Create(siDoc.Snapshot().Document);
RecursiveAI.OneHtml.Mutation.MutableNode siP = siDoc.Root.QuerySelector("#p");
siDoc.SetStyleAttributeIgnored(siP, true);
RecursiveAI.OneHtml.Mutation.DocumentCommit siCommit = siDoc.Commit();
RestyleResult siRestyle = siStyles.Restyle(siCommit);
bool siOk = siDoc.IsStyleAttributeIgnored(siP) && siCommit.Snapshot.ToNode(siP).IsStyleAttributeIgnored
    && siCommit.Changes.StyleAttributeIgnoredChanged.Count == 1
    && siRestyle.Styles.GetStyle(siCommit.Snapshot.ToNode(siP)).GetPropertyValue("color") != "red";
Console.WriteLine($"ignoredStyle={siOk}");
mutationOk = mutationOk && siOk;

Console.WriteLine($"mutation={mutationOk} version={mdoc.Version}");

// Shadow DOM: a declarative root, named slots, the flat tree and serialization with roots.
RecursiveAI.OneHtml.Document shadowDoc = RecursiveAI.OneHtml.Document.Parse("<my-card><template shadowrootmode=open shadowrootserializable><header><slot name=t>fb</slot></header><slot></slot></template><h2 slot=t>T</h2><p>body</p></my-card>");
RecursiveAI.OneHtml.Node shadowHost = shadowDoc.Root.QuerySelector("my-card");
int flatCount = 0;
int slotted = 0;
foreach (RecursiveAI.OneHtml.Node flat in shadowHost.FlatDescendants)
{
    flatCount++;
    if (flat.IsSlot)
    {
        foreach (RecursiveAI.OneHtml.Node assigned in flat.AssignedNodes(flatten: true))
        {
            slotted += assigned.AssignedSlot.IsNull ? 0 : 1;
        }
    }
}

string shadowHtml = shadowDoc.SerializeChildren(shadowHost, new RecursiveAI.OneHtml.SerializeOptions { SerializableShadowRoots = true });
bool shadowOk = shadowHost.IsShadowHost && shadowHost.ShadowRoot.Serializable && flatCount == 7 && slotted == 2
    && shadowHtml.StartsWith("<template shadowrootmode=\"open\" shadowrootserializable=\"\">", StringComparison.Ordinal)
    && shadowDoc.ToLosslessBytes().Length == shadowDoc.Source.Text.Length;
Console.WriteLine($"shadow={shadowOk} flat={flatCount} slotted={slotted}");
RecursiveAI.OneHtml.Document refDoc = RecursiveAI.OneHtml.Document.Parse("<label id=l for=h>Name</label><x-a id=h><template shadowrootmode=open shadowrootreferencetarget=in><input id=in></template></x-a>");
RecursiveAI.OneHtml.Node refInput = refDoc.GetElementById("h").ShadowRoot.GetElementById("in");
RecursiveAI.OneHtml.Accessibility.AccessibilityTree refTree = RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(refDoc, RecursiveAI.OneHtml.Css.DocumentStyles.Create(refDoc));
bool refOk = refDoc.GetElementById("l").Control.Index == refInput.Index && refInput.Labels.Count == 1 && refDoc.GetElementById("l").GetReferencedElement("h").Index == refInput.Index
    && refTree.Find(refInput)!.Name.Value == "Name" && refDoc.GetElementById("h").ShadowRoot.ReferenceTarget == "in";
Console.WriteLine($"referenceTarget={refOk}");
RecursiveAI.OneHtml.Document scopedDoc = RecursiveAI.OneHtml.Document.Parse("<!doctype html><style>x-a::part(p){color:green} x-a::slotted(b){color:red}</style><x-a id=h><template shadowrootmode=open><style>:host{display:block} ::slotted(b){color:blue}</style><span id=s part=p><slot></slot></span></template><b id=b>t</b></x-a>");
RecursiveAI.OneHtml.Node scopedRoot = scopedDoc.GetElementById("h").ShadowRoot;
var adopted = new Dictionary<RecursiveAI.OneHtml.Node, IReadOnlyList<RecursiveAI.OneHtml.Css.ConstructedStyleSheet>> { [scopedRoot] = [RecursiveAI.OneHtml.Css.ConstructedStyleSheet.Create("span{opacity:.5}")] };
RecursiveAI.OneHtml.Css.DocumentStyles scopedStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(scopedDoc, null, new RecursiveAI.OneHtml.Css.StyleSourceOptions { ShadowAdoptedStyleSheets = adopted });
bool scopedOk = scopedStyles.GetStyle(scopedRoot.GetElementById("s")).GetPropertyValue("color") == "green"
    && scopedStyles.GetStyle(scopedRoot.GetElementById("s")).GetPropertyValue("opacity") == ".5"
    && scopedStyles.GetStyle(scopedDoc.GetElementById("b")).GetPropertyValue("color") == "blue"
    && RecursiveAI.OneHtml.Selectors.SelectorList.Parse(":host(.a) ::slotted(p)").GetScope(0).HasSlotted;
Console.WriteLine($"scoped={scopedOk}");

// The incremental parser: bytes in pieces, a stop at a script, document.write, a nested script, a custom element hook.
var incr = new RecursiveAI.OneHtml.Parsing.IncrementalParser();
byte[] incrBytes = System.Text.Encoding.UTF8.GetBytes("<!DOCTYPE html><meta charset=utf-8><body><p>h\u00e9llo<script>A</script>tail<div><template shadowrootmode=open><slot></slot></template></div>");
int incrScripts = 0;
void IncrRun(RecursiveAI.OneHtml.Parsing.ParserResult r)
{
    while (r.Status is RecursiveAI.OneHtml.Parsing.ParserStatus.ScriptReady or RecursiveAI.OneHtml.Parsing.ParserStatus.Yielded)
    {
        if (r.Status == RecursiveAI.OneHtml.Parsing.ParserStatus.ScriptReady)
        {
            incrScripts++;
            if (r.Script.TextContent == "A")
            {
                IncrRun(incr.Write("<script>B</script><b>w</b>".AsSpan()));
            }
        }

        r = incr.Resume();
    }
}

for (int i = 0; i < incrBytes.Length; i += 7)
{
    IncrRun(incr.Feed(incrBytes.AsSpan(i, Math.Min(7, incrBytes.Length - i))));
}

IncrRun(incr.End());
incr.Document.Commit();
string incrHtml = incr.Document.SerializeChildren(incr.Document.DocumentElement.LastChild);
bool incrOk = incr.IsFinished && incrScripts == 2 && incr.ScriptNestingLevel == 0
    && incrHtml.StartsWith("<p>h\u00e9llo<script>A</script><script>B</script><b>w</b>tail</p><div>", StringComparison.Ordinal)
    && incr.Document.Snapshot().Document.GetElementById("x").IsNull;
Console.WriteLine($"incremental={incrOk} scripts={incrScripts}");

// document.open(), write and close on the finished document, and the selectedcontent steps they trigger.
var docInput = new RecursiveAI.OneHtml.Parsing.DocumentInput(incr);
bool docOpenOk = docInput.ActiveParser is null && docInput.Open() is { IsScriptCreated: true };
docInput.Write("<!doctype html><select><button><selectedcontent></button><option>A<option selected>B".AsSpan());
docInput.Writeln("</select>".AsSpan());
docInput.Close();
docOpenOk = docOpenOk && docInput.ActiveParser is null && !docInput.InsertionPointDefined
    && incr.Document.SerializeChildren(incr.Document.DocumentElement.LastChild).Contains("<selectedcontent>B</selectedcontent>", StringComparison.Ordinal);
Console.WriteLine($"documentOpen={docOpenOk}");


// DOM events: dispatch through a shadow root with retargeting, handlers, a host target, focus delegation and slotchange.
var evDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><html><body><div id=h><template shadowrootmode=closed shadowrootdelegatesfocus><input id=i><slot id=s></slot></template><b id=l></b></div></body></html>");
var evSnap = evDoc.Snapshot();
RecursiveAI.OneHtml.Mutation.MutableNode evHost = evSnap.ToMutable(evSnap.Document.GetElementById("h"));
RecursiveAI.OneHtml.Mutation.MutableNode evInput = evSnap.ToMutable(evSnap.Document.GetElementById("h").ShadowRoot.FirstChild);
var evLog = new List<string>();
var evWindow = new RecursiveAI.OneHtml.Events.HostEventTarget();
evDoc.EventWindow = evWindow;
evWindow.AddEventListener("ping", e => evLog.Add("window"));
evHost.AddEventListener("ping", e => evLog.Add(e.Target.Node == evHost ? "host" : "inner"));
evHost.SetEventHandler("ping", e => evLog.Add("handler"));
evInput.AddEventListener("ping", e => evLog.Add(e.ComposedPath().Length.ToString()));
var evEvent = new RecursiveAI.OneHtml.Events.MouseEvent("ping", bubbles: true, composed: true);
evInput.DispatchEvent(evEvent);
bool evFocus = RecursiveAI.OneHtml.Events.Focus.FocusElement(evHost) && RecursiveAI.OneHtml.Events.Focus.FocusedElement(evDoc) == evInput;
var evOrder = new List<RecursiveAI.OneHtml.Mutation.MutableNode>();
RecursiveAI.OneHtml.Events.Focus.SequentialOrder(evDoc.Root, evOrder);
bool eventsOk = string.Join(",", evLog) == "7,host,handler,window";
Console.WriteLine($"events={eventsOk} focus={evFocus} order={evOrder.Count} log={string.Join(",", evLog)}");

var evLoadTarget = default(RecursiveAI.OneHtml.Events.EventTargetRef);
evWindow.AddEventListener("load", e => evLoadTarget = e.Target);
RecursiveAI.OneHtml.Events.EventDispatcher.Dispatch(evWindow, new RecursiveAI.OneHtml.Events.DomEvent("load"), null, evDoc.Root);
Console.WriteLine($"loadTarget={evLoadTarget.Node == evDoc.Root}");

// StaticRange and InputEvent.GetTargetRanges.
var srText = evHost;
var srRange = new RecursiveAI.OneHtml.Mutation.StaticRange(new RecursiveAI.OneHtml.Mutation.StaticRangeInit(srText, 0, srText, 1));
var srEvent = new RecursiveAI.OneHtml.Events.InputEvent("beforeinput", bubbles: true, cancelable: true) { TargetRanges = [srRange] };
IReadOnlyList<RecursiveAI.OneHtml.Mutation.StaticRange>? srSeen = null;
evHost.AddEventListener("beforeinput", e => srSeen = ((RecursiveAI.OneHtml.Events.InputEvent)e).GetTargetRanges());
evHost.DispatchEvent(srEvent);
bool srDoctype = false;
try { _ = new RecursiveAI.OneHtml.Mutation.StaticRange(new RecursiveAI.OneHtml.Mutation.StaticRangeInit(evDoc.CreateDocumentType("html", "", ""), 0, srText, 0)); }
catch (RecursiveAI.OneHtml.Mutation.DomException ex) { srDoctype = ex.Name == "InvalidNodeTypeError"; }
bool srOk = srSeen is { Count: 1 } && srSeen[0] == srRange && !srRange.Collapsed && srDoctype
    && new RecursiveAI.OneHtml.Events.InputEvent("input") { TargetRanges = [srRange] }.GetTargetRanges().Count == 0;
Console.WriteLine($"staticRange={srOk}");

// Listeners a host object owns, moved with an adopted node and dropped by Release.
var ownHooks = new OwnerHooks();
var ownDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<p id=p></p>");
var ownTo = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<body></body>");
ownDoc.EventHooks = ownHooks;
ownTo.EventHooks = ownHooks;
RecursiveAI.OneHtml.Mutation.MutableNode ownNode = ownDoc.CreateElement("div");
int ownCalls = 0;
RecursiveAI.OneHtml.Events.NodeEvents.AddEventListener(ownNode, "ping", _ => ownCalls++);
RecursiveAI.OneHtml.Mutation.MutableNode ownMoved = ownTo.AdoptNode(ownNode);
RecursiveAI.OneHtml.Events.NodeEvents.DispatchEvent(ownMoved, new RecursiveAI.OneHtml.Events.DomEvent("ping"));
ownTo.Release(ownMoved);
bool ownOk = ownCalls == 1 && ownHooks.Owner.Listeners is not null && !RecursiveAI.OneHtml.Events.EventDispatcher.HasListeners(ownTo.Root, "ping");
Console.WriteLine($"listenerOwner={ownOk}");

// Shadow DOM in the mutable layer: attachShadow, named and manual slotting, assign, the slot signal list, serialization with roots, a scoped saved edit.
RecursiveAI.OneHtml.Mutation.MutableDocument msdoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><body><div id=host><b slot=x>one</b><i>two</i></div><div id=m><u>a</u><u>b</u></div>");
RecursiveAI.OneHtml.Mutation.MutableNode sbody = msdoc.DocumentElement.LastChild;
RecursiveAI.OneHtml.Mutation.MutableNode sHost = sbody.FirstChild;
RecursiveAI.OneHtml.Mutation.MutableNode sRoot = sHost.AttachShadow(new RecursiveAI.OneHtml.Mutation.ShadowRootInit(RecursiveAI.OneHtml.ShadowRootMode.Open) { Serializable = true });
RecursiveAI.OneHtml.Mutation.MutableNode sNamed = sRoot.AppendChild(msdoc.CreateElement("slot"));
sNamed.SetAttribute("name", "x");
RecursiveAI.OneHtml.Mutation.MutableNode sDefault = sRoot.AppendChild(msdoc.CreateElement("slot"));
RecursiveAI.OneHtml.Mutation.MutableNode sManualHost = sHost.NextSibling;
RecursiveAI.OneHtml.Mutation.MutableNode sManualRoot = sManualHost.AttachShadow(new RecursiveAI.OneHtml.Mutation.ShadowRootInit(RecursiveAI.OneHtml.ShadowRootMode.Closed) { SlotAssignment = RecursiveAI.OneHtml.SlotAssignmentMode.Manual });
RecursiveAI.OneHtml.Mutation.MutableNode sManualSlot = sManualRoot.AppendChild(msdoc.CreateElement("slot"));
sManualSlot.Assign(sManualHost.LastChild);
msdoc.TakeSlotChanges();
sNamed.SetAttribute("name", "y");
bool mutableShadowOk = sNamed.GetAssignedNodes().Count == 0 && sDefault.GetAssignedNodes().Count == 1 && msdoc.TakeSlotChanges().Count == 1
    && sManualSlot.GetAssignedNodes().Count == 1 && !sManualHost.LastChild.AssignedSlot.IsNull && sManualHost.LastChild.GetAssignedSlot(openOnly: true).IsNull
    && sHost.GetHtml(serializableShadowRoots: true).StartsWith("<template shadowrootmode=\"open\" shadowrootserializable=\"\"><slot name=\"y\">", StringComparison.Ordinal);
Console.WriteLine($"mutableShadow={mutableShadowOk}");

RecursiveAI.OneHtml.Document scopedEditDoc = RecursiveAI.OneHtml.Document.Parse("<body><div id=h><template shadowrootmode=open><p>one</p><p>two</p></template></div></body>");
RecursiveAI.OneHtml.Node scopedEditTarget = scopedEditDoc.GetElementById("h").ShadowRoot.LastChild;
string scopedEditJson = RecursiveAI.OneHtml.Editing.EditJson.Create(scopedEditDoc, [RecursiveAI.OneHtml.Editing.Edit.SetAttribute(scopedEditTarget, "title", "T")]).ToJson();
RecursiveAI.OneHtml.Editing.ReplayResult scopedEditReplay = RecursiveAI.OneHtml.Editing.EditJson.Parse(scopedEditJson).Replay(RecursiveAI.OneHtml.Document.Parse("<!-- m --><body><div id=h><template shadowrootmode=open><p>one</p><p>two</p></template></div></body>"));
bool scopedEditOk = scopedEditJson.Contains("\"scope\"", StringComparison.Ordinal) && scopedEditReplay.Succeeded;
Console.WriteLine($"scopedEdit={scopedEditOk}");

// XML documents: parse, namespaces, the error document, serialization with a generated prefix, and entity limits.
RecursiveAI.OneHtml.Mutation.MutableDocument xmlDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.ParseXml("<!DOCTYPE r [ <!ENTITY e 'v'> ]><r xmlns:p='urn:p'><p:a b='&e;'/><![CDATA[<x>]]></r>", "application/xml");
RecursiveAI.OneHtml.Mutation.MutableDocument xmlBad = RecursiveAI.OneHtml.Mutation.MutableDocument.ParseFromString("<a><b></a>", "text/xml");
xmlDoc.DocumentElement.FirstChild.SetAttributeNS("urn:q", "c", "1");
xmlDoc.Commit();
bool xmlLimit = false;
try { _ = RecursiveAI.OneHtml.Mutation.MutableDocument.ParseXml("<!DOCTYPE a [ <!ENTITY e 'xxxx'> ]><a>&e;&e;</a>", "text/xml", new RecursiveAI.OneHtml.Mutation.MutableDocumentOptions { MaxEntityExpansionChars = 5 }); }
catch (RecursiveAI.OneHtml.Mutation.DomException e) { xmlLimit = e.Kind == RecursiveAI.OneHtml.Mutation.DomExceptionKind.LimitExceeded; }
bool xmlOk = xmlDoc.XmlError is null && xmlDoc.DocumentElement.FirstChild.GetAttribute("b") == "v" && xmlBad.XmlError is not null && xmlBad.DocumentElement.LocalName == "parsererror"
    && xmlDoc.Root.SerializeToXml() == "<!DOCTYPE r><r xmlns:p=\"urn:p\"><p:a b=\"v\" xmlns:ns1=\"urn:q\" ns1:c=\"1\"/><![CDATA[<x>]]></r>" && xmlLimit && xmlDoc.Snapshot().Document.DocumentElement.QualifiedName == "r";
Console.WriteLine($"xml={xmlOk}");

// The node model of a script runtime: namespaces and prefixes, attribute nodes, adoption between documents, doctype and token lists.
RecursiveAI.OneHtml.Mutation.MutableDocument nmA = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><body><div id=src><p>one</p></div>");
RecursiveAI.OneHtml.Mutation.MutableDocument nmB = RecursiveAI.OneHtml.Mutation.MutableDocument.CreateHtmlDocument("t");
RecursiveAI.OneHtml.Mutation.MutableNode nmFoo = nmA.CreateElementNS("urn:foo", "f:bar");
nmFoo.SetAttributeNS("urn:foo", "f:attr", "v");
RecursiveAI.OneHtml.Mutation.MutableAttrNode nmAttr = nmFoo.GetAttributeNodeNS("urn:foo", "attr");
nmFoo.Part.Add("a", "b");
RecursiveAI.OneHtml.Mutation.MutableNode nmDiv = nmA.DocumentElement.LastChild.FirstChild;
nmDiv.AppendChild(nmFoo);
RecursiveAI.OneHtml.Mutation.MutableNode nmMoved = nmB.DocumentElement.LastChild.AppendChild(nmDiv);
nmB.Commit();
RecursiveAI.OneHtml.Node nmSnap = nmB.Snapshot().Document.DocumentElement.LastChild.FirstChild.LastChild;
RecursiveAI.OneHtml.Mutation.MutableDocument nmXml = RecursiveAI.OneHtml.Mutation.MutableDocument.ImplementationCreateDocument("urn:root", "r:root", nmB.CreateDocumentType("root", "p", "s"));
bool nodeModelOk = nmDiv.IsStale && nmMoved.Document == nmB && nmAttr.IsStale
    && nmMoved.LastChild.NamespaceUri == "urn:foo" && nmMoved.LastChild.Prefix == "f" && nmMoved.LastChild.GetAttributeNS("urn:foo", "attr") == "v"
    && nmSnap.NamespaceURI == "urn:foo" && nmSnap.QualifiedName == "f:bar" && nmB.SerializeNode(nmMoved).StartsWith("<div id=\"src\"><p>one</p><f:bar ", StringComparison.Ordinal)
    && nmMoved.LastChild.Part.Value == "a b" && nmXml.IsXmlDocument && nmXml.Doctype.PublicId == "p" && nmXml.DocumentElement.TagName == "r:root"
    && nmXml.Root.CompareDocumentPosition(nmMoved) != RecursiveAI.OneHtml.DocumentPosition.None && nmMoved.IsEqualNode(nmMoved.CloneNode(true)) && nmXml.Root.LookupNamespaceUri("r") == "urn:root";
Console.WriteLine($"nodeModel={nodeModelOk}");

// Live queries: a detached subtree, a shadow root, the id table and a live collection, with edits pending and nothing committed.
var lqDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><html><body><section id=host class=h></section></body></html>");
RecursiveAI.OneHtml.Mutation.MutableNode lqDiv = lqDoc.CreateElement("div");
RecursiveAI.OneHtml.Mutation.MutableNode lqP = lqDoc.CreateElement("p");
lqP.SetAttribute("class", "x");
lqDiv.AppendChild(lqP);
RecursiveAI.OneHtml.Mutation.MutableNode lqRoot = lqDoc.GetElementById("host").AttachShadow(new RecursiveAI.OneHtml.Mutation.ShadowRootInit(RecursiveAI.OneHtml.ShadowRootMode.Open));
RecursiveAI.OneHtml.Mutation.MutableNode lqIn = lqDoc.CreateElement("article");
lqIn.SetAttribute("id", "in");
lqRoot.AppendChild(lqIn);
RecursiveAI.OneHtml.Mutation.LiveElementCollection lqPs = lqDiv.GetElementsByTagName("p");
int lqBefore = lqPs.Count;
lqDiv.AppendChild(lqDoc.CreateElement("p"));
bool liveQueryOk = lqDiv.QuerySelector("div p.x") == lqP && lqP.Closest("div") == lqDiv && lqRoot.QuerySelector(":host(.h) > article") == lqIn
    && lqRoot.GetElementById("in") == lqIn && lqDoc.GetElementById("in").IsNull && lqBefore == 1 && lqPs.Count == 2 && lqDoc.HasPendingChanges;
Console.WriteLine($"liveQueries={liveQueryOk}");

// Form control state on the node: checkedness with its dirty flag, a disabled control that ignores a click, the submit hook, host-fed state and the narrow restyle.
var formDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<form><input id=c type=checkbox checked><input id=d type=checkbox disabled><div id=p popover>x</div><button id=s>go</button></form>");
var formHooks = new FormProbe();
formDoc.EventHooks = formHooks;
var formC = formDoc.Root.QuerySelector("#c");
formC.DispatchEvent(new RecursiveAI.OneHtml.Events.MouseEvent("click", bubbles: true, cancelable: true, composed: true));
var formD = formDoc.Root.QuerySelector("#d");
formD.DispatchEvent(new RecursiveAI.OneHtml.Events.MouseEvent("click", bubbles: true, cancelable: true, composed: true));
formDoc.Root.QuerySelector("#s").DispatchEvent(new RecursiveAI.OneHtml.Events.MouseEvent("click", bubbles: true, cancelable: true, composed: true));
formDoc.SetFormState(formDoc.Root.QuerySelector("#p"), RecursiveAI.OneHtml.Selectors.FormStateKind.PopoverOpen, true);
RecursiveAI.OneHtml.Mutation.WorkingSnapshot formSnap = formDoc.Snapshot();
var formChanges = new List<RecursiveAI.OneHtml.Selectors.FormStateChange>();
int formTaken = formDoc.TakeFormStateChanges(formSnap, formChanges);
var dataText = formDoc.CreateTextNode(" \n");
if (dataText.DataLength != 2 || !dataText.IsDataWhitespace || formSnap.Document.DocumentElement.DataLength != 0 || formSnap.Document.DocumentElement.IsDataWhitespace)
{
    throw new InvalidOperationException("DataLength/IsDataWhitespace");
}
var formStyles = RecursiveAI.OneHtml.Css.LiveDocumentStyles.Create(RecursiveAI.OneHtml.Css.DocumentStyles.Create(formSnap.Document, new RecursiveAI.OneHtml.Css.StyleContext { FormState = formDoc.GetFormStateOverrides(formSnap) }));
RecursiveAI.OneHtml.Events.Focus.FocusElementWithSource(formC, RecursiveAI.OneHtml.Css.FocusSource.Keyboard);
formStyles.ApplyState(formDoc.GetElementStateChange(formSnap));
bool formOk = !formC.Checked && formC.CheckednessIsDirty && formC.HasAttribute("checked") && !formD.Checked && formHooks.Log == "before-submit"
    && formTaken > 0 && formDoc.Root.QuerySelector("#p").Matches(":popover-open") && formStyles.GetStyle(formSnap.ToNode(formDoc.Root.QuerySelector("#p"))).GetPropertyValue("display") != "none"
    && formStyles.Focus.Equals(formSnap.ToNode(formC));
Console.WriteLine($"formState={formOk}");

// The fullscreen flag a host feeds: set through the document, matched, styled by the user-agent rules and ended by removal.
var fullDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<div id=v>x</div>");
var fullElement = fullDoc.Root.QuerySelector("#v");
fullDoc.SetFormState(fullElement, RecursiveAI.OneHtml.Selectors.FormStateKind.Fullscreen, true);
RecursiveAI.OneHtml.Mutation.WorkingSnapshot fullSnap = fullDoc.Snapshot();
var fullStyles = RecursiveAI.OneHtml.Css.LiveDocumentStyles.Create(RecursiveAI.OneHtml.Css.DocumentStyles.Create(fullSnap.Document, new RecursiveAI.OneHtml.Css.StyleContext { FormState = fullDoc.GetFormStateOverrides(fullSnap) }));
bool fullOn = fullElement.Matches(":fullscreen:-webkit-full-screen:modal") && fullStyles.GetStyle(fullSnap.ToNode(fullElement)).GetPropertyValue("position") == "fixed";
fullStyles.ApplyFormState([RecursiveAI.OneHtml.Selectors.FormStateChange.Fullscreen(fullSnap.ToNode(fullElement), null)]);
bool fullOff = fullStyles.GetStyle(fullSnap.ToNode(fullElement)).GetPropertyValue("position") == "static"
    && RecursiveAI.OneHtml.Selectors.FormStateOverrides.Empty.WithFullscreen(fullSnap.ToNode(fullElement), true).GetFullscreen(fullSnap.ToNode(fullElement)) is true;
var fullParent = fullElement.Parent;
fullElement.Remove();
fullParent.AppendChild(fullElement);
bool fullOk = fullOn && fullOff && fullDoc.GetFormState(fullElement, RecursiveAI.OneHtml.Selectors.FormStateKind.Fullscreen) is null;
Console.WriteLine($"fullscreen={fullOk}");

// Input values on the node (the dirty value flag), their form state channel, and a tree and a check that follow a form-state-only change.
var valueDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<input id=t placeholder=p aria-label=T required><select id=s required aria-label=S><option value=''>Choose<option id=o value=a>A</select>");
var valueT = valueDoc.Root.QuerySelector("#t");
bool valueClean = valueT.Value.Length == 0 && !valueT.ValueIsDirty && valueT.Matches(":placeholder-shown");
valueT.Value = "typed";
valueDoc.Root.QuerySelector("#o").Checked = true;
RecursiveAI.OneHtml.Mutation.WorkingSnapshot valueSnap = valueDoc.Snapshot();
RecursiveAI.OneHtml.Selectors.FormStateOverrides valueForm = valueDoc.GetFormStateOverrides(valueSnap);
var valueTreeBefore = RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(valueSnap.Document, RecursiveAI.OneHtml.Css.DocumentStyles.Create(valueSnap.Document));
var valueTree = valueTreeBefore.WithFormState(valueForm);
var valueChecker = new RecursiveAI.OneHtml.Accessibility.Validation.Checker();
var valueRecheck = valueChecker.Recheck(valueChecker.Check(valueTreeBefore), valueTree);
bool valueOk = valueClean && valueT.ValueIsDirty && valueT.Value == "typed" && !valueT.Matches(":placeholder-shown") && valueForm.GetValue(valueSnap.ToNode(valueT)) == "typed"
    && valueTree.Find(valueSnap.ToNode(valueT))!.States.Value == "typed" && valueTreeBefore.ToChromeJson().Contains("\"name\":\"invalid\"", StringComparison.Ordinal) && !valueTree.ToChromeJson().Contains("\"name\":\"invalid\"", StringComparison.Ordinal)
    && valueForm.GetDifferences(RecursiveAI.OneHtml.Selectors.FormStateOverrides.Empty).Count >= 2 && valueRecheck.Recheck is not null;
Console.WriteLine($"formValue={valueOk}");

// CSSOM support: a sheet set on an element, selector text, declaration validity, calc simplification and registered custom properties.
RecursiveAI.OneHtml.Mutation.MutableDocument cssomDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!doctype html><style id=s>p{color:red}</style><body><p id=a>x</p>");
RecursiveAI.OneHtml.Mutation.DocumentCommit cssomFirst = cssomDoc.Commit();
RecursiveAI.OneHtml.Css.DocumentStyles cssomBefore = RecursiveAI.OneHtml.Css.DocumentStyles.Create(cssomFirst.Snapshot.Document, null, cssomDoc.CreateStyleSourceOptions(cssomFirst.Snapshot));
RecursiveAI.OneHtml.Mutation.MutableNode cssomStyle = cssomDoc.Root.QuerySelector("#s");
cssomStyle.OwnSheet = RecursiveAI.OneHtml.Css.ElementSheet.FromSheet(
    Stylesheet.Parse("p{color:red}").InsertRule("p{color:green}", 1).InsertRule("a{}", 0).ReplaceRule("b{}", 0).DeleteRule(0));
if (RecursiveAI.OneHtml.Css.ConstructedStyleSheet.Create("@media print{}").InsertRule("a{}", 0, [0]).DeleteRule(0, [0]).Text != "@media print{}"
    || Stylesheet.Parse("a{}").CountRules() != 1)
{
    throw new InvalidOperationException("insertRule");
}
RecursiveAI.OneHtml.Mutation.DocumentCommit cssomCommit = cssomDoc.Commit();
RecursiveAI.OneHtml.Css.RestyleResult cssomRestyle = cssomBefore.Restyle(cssomCommit);
bool cssomSheetOk = cssomStyle.TextContent == "p{color:red}" && cssomRestyle.Styles.GetStyle(cssomCommit.Snapshot.Document.GetElementById("a")).GetComputedValue("color") == "rgb(0, 128, 0)";
bool cssomSelectorOk = RecursiveAI.OneHtml.Selectors.SelectorList.Parse("A.B>C").ToHtmlString() == "a.B > c";
bool cssomSupportOk = !RecursiveAI.OneHtml.Css.DeclarationSupport.IsSupported("width", RecursiveAI.OneHtml.Css.CssTree.ParseComponentValueList("x").Values)
    && RecursiveAI.OneHtml.Css.SpecifiedValueText.Serialize(RecursiveAI.OneHtml.Css.CssTree.ParseComponentValueList("calc(1px + 2PX)").Values) == "calc(3px)"
    && RecursiveAI.OneHtml.Css.DeclarationSupport.IsSupported("top", RecursiveAI.OneHtml.Css.CssTree.ParseComponentValueList("3").Values, RecursiveAI.OneHtml.QuirksMode.Quirks, out RecursiveAI.OneHtml.Css.ComponentValueList quirkyTop)
    && quirkyTop.Raw.ToString() == "3px";
RecursiveAI.OneHtml.Css.StyleContext cssomContext = RecursiveAI.OneHtml.Css.StyleContext.Default.WithRegisteredProperties([("--x", "<length>", false, "4px")]);
RecursiveAI.OneHtml.Document cssomPage = RecursiveAI.OneHtml.Document.Parse("<div style='--x:9px'><span id=c></span></div>");
bool cssomRegisteredOk = RecursiveAI.OneHtml.Css.DocumentStyles.Create(cssomPage, cssomContext).GetStyle(cssomPage.GetElementById("c")).GetPropertyValue("--x") == "4px";
var cssomPlain = RecursiveAI.OneHtml.Css.DocumentStyles.Create(cssomPage);
var cssomLater = cssomPlain.WithContext(cssomPlain.Context.WithRegisteredProperties([("--x", "<length>", false, "4px")]));
cssomRegisteredOk &= cssomLater.GetStyle(cssomPage.GetElementById("c")).GetPropertyValue("--x") == "4px" && cssomLater.CustomPropertiesOnly.Contains(cssomPage.GetElementById("c").Index);
bool cssomOk = cssomSheetOk && cssomSelectorOk && cssomSupportOk && cssomRegisteredOk;
Console.WriteLine($"cssom={cssomOk} sheet={cssomSheetOk} selector={cssomSelectorOk} support={cssomSupportOk} registered={cssomRegisteredOk}");

// @counter-style rules, the new pseudo-elements and the functional :has-slotted().
var counterPseudoDoc = RecursiveAI.OneHtml.Document.Parse("<style>@counter-style dots { system: cyclic; symbols: '*' x; suffix: ' '; } @counter-style decimal { system: cyclic; symbols: a; } " +
    "input::file-selector-button{color:green} p::spelling-error{color:red} p::grammar-error{color:blue} div::scroll-button(*){content:'';color:red} div::scroll-marker-group{content:''}</style>" +
    "<input id=f type=file><p id=p>t</p><div id=d></div>" +
    "<div id=host><template shadowrootmode=open><style>slot{background:red} :has-slotted(em){background:green}</style><slot id=s></slot></template><em></em></div>");
var counterPseudoStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(counterPseudoDoc);
var dots = counterPseudoStyles.FindCounterStyleRule("dots");
bool counterOk = counterPseudoStyles.GetCounterStyleRules().Count == 1 && dots is not null && dots.GetDescriptor("symbols")!.Value == "\"*\" x" && dots.GetDescriptor("suffix")!.Value == "\" \""
    && counterPseudoStyles.FindCounterStyleRule("decimal") is null
    && RecursiveAI.OneHtml.Css.CounterStyleFormatter.Create(counterPseudoStyles).Format("dots", 2) == "x"
    && RecursiveAI.OneHtml.Css.CounterStyleFormatter.Create(counterPseudoStyles).Format("lower-roman", 14) == "xiv"
    && RecursiveAI.OneHtml.Css.CounterStyleFormatter.Create(counterPseudoStyles).FormatMarker("dots", 3) == "* ";
bool pseudoOk = counterPseudoStyles.GetPseudoStyle(counterPseudoDoc.GetElementById("f"), RecursiveAI.OneHtml.Css.PseudoElementKind.FileSelectorButton)?.GetPropertyValue("color") == "green"
    && counterPseudoStyles.GetPseudoStyle(counterPseudoDoc.GetElementById("p"), RecursiveAI.OneHtml.Css.PseudoElementKind.SpellingError)?.GetPropertyValue("color") == "red"
    && counterPseudoStyles.GetPseudoStyle(counterPseudoDoc.GetElementById("p"), RecursiveAI.OneHtml.Css.PseudoElementKind.GrammarError)?.GetPropertyValue("color") == "blue"
    && counterPseudoStyles.GetPseudoStyle(counterPseudoDoc.GetElementById("d"), RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollButtonNext)?.GetPropertyValue("color") == "red"
    && counterPseudoStyles.GetPseudoStyle(counterPseudoDoc.GetElementById("d"), RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollMarkerGroup) is not null;
var boxDoc = RecursiveAI.OneHtml.Document.Parse("<!DOCTYPE html><style>*,::before{--a:1;--b:2;--c:3;--d:4;--e:5;--f:6;--g:7;--h:8} p::before{content:'x'} i::before{color:red}</style><p>a</p><i>b</i>");
var boxStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(boxDoc);
bool boxOk = boxStyles.HasGeneratedContent(boxDoc.Root.QuerySelector("p"), RecursiveAI.OneHtml.Css.PseudoElementKind.Before)
    && !boxStyles.HasGeneratedContent(boxDoc.Root.QuerySelector("i"), RecursiveAI.OneHtml.Css.PseudoElementKind.Before)
    && RecursiveAI.OneHtml.Css.LiveDocumentStyles.Create(boxStyles).HasGeneratedContent(boxDoc.Root.QuerySelector("p"), RecursiveAI.OneHtml.Css.PseudoElementKind.Before);
bool hasSlottedOk = counterPseudoStyles.GetStyle(counterPseudoDoc.GetElementById("host").ShadowRoot.GetElementById("s")).GetPropertyValue("background-color") == "green"
    && RecursiveAI.OneHtml.Selectors.SelectorList.Parse(":has-slotted(.a)").ToString() == ":has-slotted(.a)";
Console.WriteLine($"counterStyle={counterOk} newPseudo={pseudoOk} hasSlotted={hasSlottedOk}");
// Scroll markers, column pseudo-elements and :target-current through a style context and the live state.
var smDoc = RecursiveAI.OneHtml.Document.Parse(System.Text.Encoding.UTF8.GetBytes("<!doctype html><style>a{color:black} a:target-current{color:green} a::scroll-marker{content:'';color:red} a::scroll-marker:target-current{color:blue} .m::column::scroll-marker{content:''} .m::column::scroll-marker-group{content:''} #t{scroll-target-group:auto}</style><a id=a>x</a><div id=m class=m></div><div id=t></div>"));
var smStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(smDoc);
var smA = smDoc.GetElementById("a");
var smLive = RecursiveAI.OneHtml.Css.LiveDocumentStyles.Create(smStyles);
smLive.ApplyState(RecursiveAI.OneHtml.Css.ElementStateChange.TargetCurrent(smA));
bool scrollMarkerOk = smStyles.GetPseudoStyle(smA, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollMarker)?.GetPropertyValue("color") == "red"
    && smStyles.WithContext(RecursiveAI.OneHtml.Css.StyleContext.Default with { TargetCurrent = smA }).GetPseudoStyle(smA, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollMarker)?.GetPropertyValue("color") == "blue"
    && smLive.GetStyle(smA).GetPropertyValue("color") == "green" && smLive.TargetCurrent.Index == smA.Index
    && smLive.GetPseudoStyle(smA, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollMarker)?.GetPropertyValue("color") == "blue"
    && smStyles.GetPseudoStyle(smDoc.GetElementById("m"), RecursiveAI.OneHtml.Css.PseudoElementKind.ColumnScrollMarker) is not null
    && smStyles.GetPseudoStyle(smDoc.GetElementById("m"), RecursiveAI.OneHtml.Css.PseudoElementKind.ColumnScrollMarkerGroup) is not null
    && smStyles.GetStyle(smDoc.GetElementById("t")).GetPropertyValue("scroll-target-group") == "auto"
    && RecursiveAI.OneHtml.Selectors.SelectorList.Parse(".m::column::scroll-marker:target-current").ToString() == ".m::column::scroll-marker:target-current";
var smSetLive = RecursiveAI.OneHtml.Css.LiveDocumentStyles.Create(smStyles);
smSetLive.ApplyState(RecursiveAI.OneHtml.Css.ElementStateChange.TargetCurrentAdd(smA));
smSetLive.ApplyState(RecursiveAI.OneHtml.Css.ElementStateChange.TargetCurrentAdd(smDoc.GetElementById("t")));
scrollMarkerOk = scrollMarkerOk && smSetLive.TargetCurrentSet.Count == 2 && smSetLive.GetStyle(smA).GetPropertyValue("color") == "green"
    && smStyles.WithContext(RecursiveAI.OneHtml.Css.StyleContext.Default.WithTargetCurrentSet([smA])).GetStyle(smA).GetPropertyValue("color") == "green";
// Scroll buttons: :enabled and :disabled after ::scroll-button() read the host's disabled set (static, live), and the button defaults apply.
var sbDoc = RecursiveAI.OneHtml.Document.Parse(System.Text.Encoding.UTF8.GetBytes("<!doctype html><style>#s::scroll-button(*){content:'x';color:red} #s::scroll-button(*):disabled{color:blue}</style><div id=s></div>"));
var sbEl = sbDoc.GetElementById("s");
var sbStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(sbDoc);
var sbDisabled = sbStyles.WithContext(RecursiveAI.OneHtml.Css.StyleContext.Default.WithDisabledScrollButtons([(sbEl, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollButtonUp)]));
var sbLive = RecursiveAI.OneHtml.Css.LiveDocumentStyles.Create(sbStyles);
sbLive.SetScrollButtonDisabled(sbEl, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollButtonNext, true);
scrollMarkerOk = scrollMarkerOk && sbStyles.GetPseudoStyle(sbEl, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollButtonUp)?.GetPropertyValue("color") == "red"
    && sbDisabled.GetPseudoStyle(sbEl, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollButtonUp)?.GetPropertyValue("color") == "blue"
    && sbDisabled.GetPseudoStyle(sbEl, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollButtonUp)?.GetPropertyValue("padding-left") == "6px"
    && sbLive.GetPseudoStyle(sbEl, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollButtonNext)?.GetPropertyValue("color") == "blue"
    && sbLive.GetPseudoStyle(sbEl, RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollButtonPrev)?.GetPropertyValue("color") == "red"
    && sbLive.DisabledScrollButtons.Count == 1;
// The scrollbar pseudo-elements, with the state of the box asked about.
var barDoc = RecursiveAI.OneHtml.Document.Parse("<!doctype html><style>#s::-webkit-scrollbar{width:8px} #s::-webkit-scrollbar:horizontal{height:4px}</style><div id=s></div>");
var barStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(barDoc);
var barEl = barDoc.GetElementById("s");
scrollMarkerOk = scrollMarkerOk && barStyles.GetPseudoStyle(barEl, RecursiveAI.OneHtml.Css.PseudoElementKind.WebkitScrollbar)?.GetPropertyValue("width") == "8px"
    && barStyles.GetPseudoStyle(barEl, RecursiveAI.OneHtml.Css.PseudoElementKind.WebkitScrollbar, RecursiveAI.OneHtml.Css.ScrollbarState.Horizontal)?.GetPropertyValue("height") == "4px"
    && RecursiveAI.OneHtml.Css.LiveDocumentStyles.Create(barStyles).GetPseudoStyle(barEl, RecursiveAI.OneHtml.Css.PseudoElementKind.WebkitScrollbar, RecursiveAI.OneHtml.Css.ScrollbarState.Horizontal)?.GetPropertyValue("height") == "4px";
Console.WriteLine($"scrollMarkers={scrollMarkerOk}");
// Declarative adopted style sheets: the resolver seam, a pending stand-in and its completion.
var u100Opts = new RecursiveAI.OneHtml.Mutation.MutableDocumentOptions { AdoptedSheetSpecifierResolver = spec => spec == "a" ? RecursiveAI.OneHtml.Mutation.AdoptedSheetResolution.Pending("k") : RecursiveAI.OneHtml.Mutation.AdoptedSheetResolution.Unresolvable };
var u100Doc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<body><div id=h><template shadowrootmode=open shadowrootadoptedstylesheets='x a'><i></i></template></div></body>", null, u100Opts);
var u100Root = u100Doc.Root.GetElementById("h").ShadowRoot;
bool standIn = u100Root.AdoptedStyleSheets.Count == 1 && u100Root.AdoptedStyleSheets[0].PendingKey == "k" && u100Root.AdoptedStyleSheetSpecifiers == "x a";
u100Doc.CompleteAdoptedSheet("k", RecursiveAI.OneHtml.Css.ConstructedStyleSheet.Create("i { color: red; }"));
bool completed = u100Root.AdoptedStyleSheets[0].PendingKey is null && u100Root.AdoptedStyleSheets[0].Text == "i { color: red; }";
Console.WriteLine($"adoptedSpecifiers={standIn && completed}");
var partDoc = RecursiveAI.OneHtml.Document.Parse("<style>input{-webkit-margin-start:3px;-webkit-column-break-before:always}</style><input type=color id=c value='#ff0000'>");
var partStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(partDoc);
bool formPartOk = partStyles.GetStyle(partDoc.GetElementById("c")).GetComputedValue("margin-left") == "3px"
    && partStyles.GetStyle(partDoc.GetElementById("c")).GetComputedValue("break-before") == "column"
    && partStyles.GetPseudoStyle(partDoc.GetElementById("c"), RecursiveAI.OneHtml.Css.PseudoElementKind.WebkitColorSwatch)?.GetComputedValue("background-color") == "rgb(255, 0, 0)";
Console.WriteLine($"formPart={formPartOk}");
bool counterPseudoOk = scrollMarkerOk && counterOk && pseudoOk && hasSlottedOk && formPartOk && standIn && completed && boxOk;

// Conformance asks: trusted slotchange, a customized built-in made by its constructor, the namespace URI of attributeChanged, template-content
// hierarchy checks and :focus on a shadow host.
var askDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<div id=h><template shadowrootmode=open><slot id=s></slot><input id=i></template></div><template id=t></template>");
var askHost = askDoc.Root.QuerySelector("#h");
bool askTrusted = false;
askDoc.Root.QuerySelector("#h").ShadowRoot.QuerySelector("#s").AddEventListener("slotchange", e => askTrusted = e.IsTrusted);
askHost.AppendChild(askDoc.CreateElement("span"));
askDoc.NotifyMutationObservers();
var askBuiltin = new AskBuiltinDefinition();
askDoc.CustomElements.Define(askBuiltin);
var askMade = askDoc.CustomElements.ConstructHtmlElement(askBuiltin);
var askClone = askMade.CloneNode();
askMade.SetAttributeNS("urn:example:ns", "p:title", "v");
askClone.SetAttributeNS("urn:example:ns", "p:title", "v");
bool askClonedOk = ReferenceEquals(askDoc.CustomElements.GetDefinition(askClone), askBuiltin) && askDoc.CustomElements.GetIsValue(askClone) == "x-ask";
bool askHierarchy = false;
try { askDoc.Root.QuerySelector("#t").TemplateContent.AppendChild(askDoc.Root.QuerySelector("#t")); }
catch (RecursiveAI.OneHtml.Mutation.DomException e) { askHierarchy = e.Kind == RecursiveAI.OneHtml.Mutation.DomExceptionKind.HierarchyRequest; }
var askInput = askHost.ShadowRoot.QuerySelector("#i");
bool askFocus = RecursiveAI.OneHtml.Events.Focus.FocusElement(askInput) && askHost.Matches(":focus");
bool askOk = askTrusted && askClonedOk && askBuiltin.Uris.Count == 2 && askBuiltin.Uris[0] == "urn:example:ns" && askHierarchy && askFocus;
Console.WriteLine($"conformanceAsks={askOk}");

// Script-host defects: a root a script attached beats a declarative template, XML window documents have the global registry, assign() takes foreign
// nodes, the live form owner, ::backdrop and popovers in the focus order.
var hostSeamsParser = new RecursiveAI.OneHtml.Parsing.IncrementalParser();
RecursiveAI.OneHtml.Parsing.ParserResult hostSeamsR = hostSeamsParser.Feed("<div id=h><script>x</script><template shadowrootmode=open>x</template></div>".AsSpan());
if (hostSeamsR.Status == RecursiveAI.OneHtml.Parsing.ParserStatus.ScriptReady)
{
    hostSeamsR.Script.Parent.AttachShadow(new RecursiveAI.OneHtml.Mutation.ShadowRootInit(RecursiveAI.OneHtml.ShadowRootMode.Closed));
    hostSeamsR = hostSeamsParser.Resume();
}

bool hostSeamsTemplate = hostSeamsParser.End().Status == RecursiveAI.OneHtml.Parsing.ParserStatus.EndOfDocument && hostSeamsParser.Document.GetElementById("h").ShadowRoot.FirstChild.IsNull;
RecursiveAI.OneHtml.Mutation.MutableDocument hostSeamsXml = RecursiveAI.OneHtml.Mutation.MutableDocument.ParseXml("<html xmlns='http://www.w3.org/1999/xhtml'><body><x-smoke id='a'/></body></html>", "application/xhtml+xml");
var hostSeamsDef = new SmokeDefinition();
hostSeamsXml.CustomElements.Define(hostSeamsDef);
bool hostSeamsCe = hostSeamsDef.Log.Contains("constructed");
RecursiveAI.OneHtml.Mutation.MutableDocument hostSeamsDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<form id=f></form><input id=i form=f><div id=ho><template shadowrootmode=open shadowrootslotassignment=manual><slot></slot></template></div><button id=inv popovertarget=p>o</button><button id=nx>n</button><div popover id=p><button id=in>i</button></div>");
bool hostSeamsForm = hostSeamsDoc.GetElementById("i").FormOwner.GetAttribute("id") == "f";
RecursiveAI.OneHtml.Mutation.MutableDocument hostSeamsOther = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<p id=x>t</p>");
hostSeamsDoc.GetElementById("ho").ShadowRoot.FirstChild.Assign(hostSeamsOther.GetElementById("x"));
hostSeamsDoc.SetFormState(hostSeamsDoc.GetElementById("p"), RecursiveAI.OneHtml.Selectors.FormStateKind.PopoverOpen, true);
RecursiveAI.OneHtml.Mutation.MutableNode hostSeamsNext = RecursiveAI.OneHtml.Events.Focus.NextSequential(hostSeamsDoc.Root, hostSeamsDoc.GetElementById("inv"));
bool hostSeamsFocus = hostSeamsNext.GetAttribute("id") == "in";
RecursiveAI.OneHtml.Document hostSeamsSnap = RecursiveAI.OneHtml.Document.Parse("<dialog id=t open>x</dialog>");
RecursiveAI.OneHtml.Node hostSeamsDialog = hostSeamsSnap.GetElementById("t");
RecursiveAI.OneHtml.Css.DocumentStyles hostSeamsStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(hostSeamsSnap, new RecursiveAI.OneHtml.Css.StyleContext { FormState = RecursiveAI.OneHtml.Selectors.FormStateOverrides.Empty.WithModal(hostSeamsDialog, true) });
bool hostSeamsBackdrop = hostSeamsStyles.GetPseudoStyle(hostSeamsDialog, RecursiveAI.OneHtml.Css.PseudoElementKind.Backdrop) is not null;
bool hostSeamsOk = hostSeamsTemplate && hostSeamsCe && hostSeamsForm && hostSeamsFocus && hostSeamsBackdrop;
Console.WriteLine($"hostSeams={hostSeamsOk}");

// Custom property overrides: an animated registered property reaches var() on the element and, by inheritance, its child; zoom is a number.
var overrideDoc = RecursiveAI.OneHtml.Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>@property --w{syntax:'<length>';inherits:true;initial-value:1px}div{width:var(--w);zoom:150%}</style><div id=a><p id=b></p></div>"));
var overrideStyles = DocumentStyles.Create(overrideDoc);
var overrideSet = new CustomPropertyOverrides();
overrideSet.Set(overrideDoc.GetElementById("a"), "--w", "calc(2px + 3px)");
bool overrideOk = overrideStyles.GetStyle(overrideDoc.GetElementById("a"), overrideSet).GetComputedValue("width") == "5px"
    && overrideStyles.GetStyle(overrideDoc.GetElementById("b"), overrideSet).GetPropertyValue("--w") == "5px"
    && overrideStyles.GetStyle(overrideDoc.GetElementById("a")).GetComputedValue("width") == "1px"
    && overrideStyles.GetStyle(overrideDoc.GetElementById("a")).Zoom == 1.5;
Console.WriteLine($"customPropertyOverrides={overrideOk}");

// Typed overrides: a registered length and a number set without text, read into caller-owned storage.
var typedDoc = RecursiveAI.OneHtml.Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>@property --w{syntax:'<length>';inherits:true;initial-value:1px}@property --n{syntax:'<number>';inherits:true;initial-value:0}div,p{margin-left:var(--w);opacity:var(--n)}</style><div id=a><p id=b></p></div>"));
var typedStyles = DocumentStyles.Create(typedDoc);
var typedSet = new CustomPropertyOverrides();
var typedScratch = new StyleScratch();
typedSet.SetTyped(typedDoc.GetElementById("a"), "--w", TypedCustomValue.FromLength(2, RecursiveAI.OneHtml.Css.CssUnit.Em));
typedSet.SetTyped(typedDoc.GetElementById("a"), "--n", TypedCustomValue.FromNumber(0.5));
typedStyles.ResolveInto(typedDoc.GetElementById("a"), typedSet, typedScratch);
bool typedOverrideOk = typedScratch.Count == 8 && typedScratch[0].Property == "--w" && typedScratch[0].HasTypedValue && typedScratch[0].ToCss() == "32px"
    && typedStyles.GetStyle(typedDoc.GetElementById("b"), typedSet).GetComputedValue("margin-left") == "32px";
Console.WriteLine($"typedOverrides={typedOverrideOk}");

// Container queries: caller-supplied sizes, a width query, a container unit and a chained marker.
RecursiveAI.OneHtml.Document cqDoc = RecursiveAI.OneHtml.Document.Parse("<style>#c{container-type:inline-size} #t{color:black;margin-left:10cqw} @container (width > 400px){#t{color:red}} li::before{content:'a'} li::before::marker{color:blue}</style><div id=c><p id=t>x</p></div><ul><li id=l>y</ul>");
var cqSizes = RecursiveAI.OneHtml.Css.ContainerSizes.Empty.With(cqDoc.GetElementById("c"), new RecursiveAI.OneHtml.Css.ContainerSize(500, 100));
var cqStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(cqDoc, RecursiveAI.OneHtml.Css.StyleContext.Default.WithContainerSizes(cqSizes));
var cqPlain = RecursiveAI.OneHtml.Css.DocumentStyles.Create(cqDoc);
bool containerOk = cqStyles.GetStyle(cqDoc.GetElementById("t")).GetPropertyValue("color") == "red"
    && cqStyles.GetStyle(cqDoc.GetElementById("t")).GetComputedValue("margin-left") == "50px"
    && cqPlain.GetStyle(cqDoc.GetElementById("t")).GetPropertyValue("color") == "black"
    && cqStyles.GetPseudoStyle(cqDoc.GetElementById("l"), RecursiveAI.OneHtml.Css.PseudoElementKind.BeforeMarker)?.GetPropertyValue("color") == "blue";
Console.WriteLine($"container: {containerOk}");

// Computed forms: shorthands built from longhands, six significant digits and computed colors.
RecursiveAI.OneHtml.Document formsDoc = RecursiveAI.OneHtml.Document.Parse("<div id=a style=\"display:none;margin:1px 2px;outline:2px solid red;animation:x 1s step-end;transition:opacity 1.23456789s;background:#fff;letter-spacing:1.23456789px\"></div>");
RecursiveAI.OneHtml.Css.ComputedStyle formsStyle = RecursiveAI.OneHtml.Css.DocumentStyles.Create(formsDoc).GetStyle(formsDoc.GetElementById("a"));
bool computedFormsOk = formsStyle.GetComputedValue("margin") == "1px 2px" && formsStyle.GetComputedValue("outline") == "rgb(255, 0, 0) solid 2px"
    && formsStyle.GetComputedValue("animation") == "1s steps(1) x" && formsStyle.GetComputedValue("transition") == "opacity 1.23457s"
    && formsStyle.GetComputedValue("background") == "rgb(255, 255, 255) none repeat scroll 0% 0% / auto padding-box border-box" && formsStyle.GetComputedValue("letter-spacing") == "1.23457px";
Console.WriteLine($"computedForms: {computedFormsOk}");

// Custom properties in resolved keyframes: a registered length computed with em and calc(), an unregistered value after var(), and a round trip through the overrides.
var kfDoc = RecursiveAI.OneHtml.Document.Parse("<style>@property --w{syntax:'<length>';inherits:false;initial-value:0px}@keyframes k{from{--w:1em;--u:var(--base)}to{--w:calc(2em + 1px);--u:b}}#a{font-size:10px;--base:z;animation:k 1s;width:var(--w)}</style><div id=a></div>");
var kfStyles = DocumentStyles.Create(kfDoc);
RecursiveAI.OneHtml.Css.ResolvedKeyframes? kfFrames = kfStyles.GetAnimationKeyframes(kfStyles.GetStyle(kfDoc.GetElementById("a")))[0];
var kfSet = new CustomPropertyOverrides();
kfSet.Set(kfDoc.GetElementById("a"), "--w", kfFrames!.Keyframes[1].CustomValues[1].Value);
bool kfOk = kfFrames.AnimatedCustomProperties.Count == 2
    && kfFrames.Keyframes[0].CustomValues[1].Value == "10px"
    && kfFrames.Keyframes[0].CustomValues[0].Value == "z"
    && kfStyles.GetStyle(kfDoc.GetElementById("a"), kfSet).GetComputedValue("width") == "21px";
Console.WriteLine($"keyframeCustom={kfOk}");

// anchor() and anchor-size() in insets: kept as written, flagged for the caller, malformed forms dropped.
RecursiveAI.OneHtml.Document anDoc = RecursiveAI.OneHtml.Document.Parse("<div id=a style=\"left:anchor(--a right, 5px);top:calc(anchor-size(--a height) / 2);right:7px;bottom:anchor(--a nope)\">");
var anStyle = RecursiveAI.OneHtml.Css.DocumentStyles.Create(anDoc).GetStyle(anDoc.GetElementById("a"));
bool anchorOk = anStyle.Left.NeedsAnchorResolution && anStyle.Left.AnchorText == "anchor(--a right, 5px)"
    && anStyle.Top.NeedsAnchorResolution && !anStyle.Right.NeedsAnchorResolution && anStyle.Bottom.IsAuto
    && anStyle.GetComputedValue("left") == "anchor(--a right, 5px)";
Console.WriteLine($"anchor: {anchorOk}");

// attr() substituted at computed-value time: typed, with a fallback, and a unit keyword.
RecursiveAI.OneHtml.Document attrDoc = RecursiveAI.OneHtml.Document.Parse("<style>#a{width:attr(data-w type(<length>), 1px);height:attr(data-h px);color:attr(data-c type(<color>), blue)}</style><div id=a data-w=5em data-h=7 data-c=bad>");
var attrStyle = RecursiveAI.OneHtml.Css.DocumentStyles.Create(attrDoc).GetStyle(attrDoc.GetElementById("a"));
bool attrOk = attrStyle.GetComputedValue("width") == "5em" && attrStyle.GetComputedValue("height") == "7px" && attrStyle.GetComputedValue("color") == "rgb(0, 0, 255)";
Console.WriteLine($"attr: {attrOk}");

// An explicit inherit takes the parent's computed length; outline-offset inset and outline-color auto are typed.
RecursiveAI.OneHtml.Document inhDoc = RecursiveAI.OneHtml.Document.Parse("<div style='font-size:10px;outline-style:auto;outline-width:1em;outline-offset:inset'><div id=i style='font-size:5px;outline-style:auto;outline-width:inherit;outline-offset:inherit'></div></div>");
var inhStyle = RecursiveAI.OneHtml.Css.DocumentStyles.Create(inhDoc).GetStyle(inhDoc.GetElementById("i"));
bool inhOk = inhStyle.GetComputedValue("outline-width") == "10px" && inhStyle.GetValue("outline-width")!.IsInherited && inhStyle.OutlineOffsetIsInset && inhStyle.OutlineOffsetPx == -10 && inhStyle.OutlineColorIsAuto
    && inhStyle.GetComputedValue(PropertyTable.IdOf("outline-width")) == "10px" && inhStyle.GetPropertyValue(PropertyTable.IdOf("outline-width")) == inhStyle.GetPropertyValue("outline-width")
    && inhStyle.IsDeclared(PropertyTable.IdOf("outline-width")) == inhStyle.IsDeclared("outline-width") && inhStyle.IsExplicitInherit(PropertyTable.IdOf("outline-width")) && inhStyle.GetSource(PropertyTable.IdOf("outline-width")) == inhStyle.GetSource("outline-width");
int[] setIds = new int[PropertyTable.Count];
inhOk &= setIds.AsSpan(0, inhStyle.CopySetPropertyIds(setIds)).Contains(PropertyTable.IdOf("outline-width"));
Console.WriteLine($"inherit: {inhOk}");

// Highlight pseudo-element styles by name, and the legacy -webkit-box display.
var hlDoc = RecursiveAI.OneHtml.Document.Parse("<style>#d::highlight(x){color:red;background-color:yellow;margin:9px} #p::highlight(x){color:blue} #p{display:-webkit-inline-box;float:left} #d::spelling-error{color:green}</style><div id=d><p id=p><b id=b>t</b></p></div>");
var hlStyles = RecursiveAI.OneHtml.Css.DocumentStyles.Create(hlDoc);
var hlLive = RecursiveAI.OneHtml.Css.LiveDocumentStyles.Create(hlStyles);
bool highlightOk = hlStyles.GetHighlightStyle(hlDoc.GetElementById("b"), "x").GetPropertyValue("color") == "blue"
    && hlStyles.GetHighlightStyle(hlDoc.GetElementById("b"), "x").GetPropertyValue("background-color") == "yellow"
    && hlStyles.GetHighlightStyle(hlDoc.GetElementById("b"), "x").GetPropertyValue("margin-top") == "0"
    && hlStyles.GetHighlightStyle(hlDoc.GetElementById("b"), "::spelling-error").GetPropertyValue("color") == "green"
    && hlLive.GetHighlightStyle(hlDoc.GetElementById("b"), "x").GetPropertyValue("color") == "blue"
    && hlLive.GetHighlightStyle(hlDoc.GetElementById("b"), "nothing").GetPropertyValue("background-color") == "transparent"
    && hlStyles.GetStyle(hlDoc.GetElementById("p")).Display.ToCss() == "-webkit-box"
    && hlStyles.GetStyle(hlDoc.GetElementById("p")).Display.Inside == RecursiveAI.OneHtml.Css.DisplayInside.WebkitBox;
Console.WriteLine($"highlight={highlightOk}");
// Form-associated custom elements are labelable: a declared name makes a wrapping label's control and the accessible name.
RecursiveAI.OneHtml.Document faceDoc = RecursiveAI.OneHtml.Document.Parse("<label><x-face id=f></x-face>Name</label>", new RecursiveAI.OneHtml.ParseOptions { FormAssociatedCustomElement = n => n == "x-face" });
RecursiveAI.OneHtml.Node faceNode = faceDoc.DocumentElement.QuerySelector("#f");
bool faceOk = faceDoc.IsFormAssociatedCustomElement(faceNode) && faceNode.Labels.Count == 1
    && RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(faceDoc, RecursiveAI.OneHtml.Css.DocumentStyles.Create(faceDoc)).Find(faceNode)?.Name.Value == "Name";
Console.WriteLine($"formAssociatedLabel={faceOk}");

var moveDoc = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<div id=a><p id=p></p></div><div id=b></div>");
var moveDefinition = new MoveDefinition();
moveDoc.CustomElements.Define(moveDefinition);
var moveElement = moveDoc.CreateElement("x-move");
moveDoc.Root.QuerySelector("#p").AppendChild(moveElement);
var moveHooks = new MoveProbe();
moveDoc.AddMutationHooks(moveHooks);
moveDoc.Commit();
moveDoc.Root.QuerySelector("#b").MoveBefore(moveDoc.Root.QuerySelector("#p"), default);
bool moveOk = moveDefinition.Moves == 1 && moveHooks.Moved == 2 && moveDoc.Commit().Changes.Moved.Count == 1 && moveElement.IsConnected;
Console.WriteLine($"move={moveOk}");
var scripted = RecursiveAI.OneHtml.Document.Parse("<!doctype html><noscript id=n>x</noscript>");
bool scriptingOk = RecursiveAI.OneHtml.Css.DocumentStyles.Create(scripted, RecursiveAI.OneHtml.Css.StyleContext.Default.WithMedia(RecursiveAI.OneHtml.Css.MediaFeatures.Default with { Scripting = "enabled" })).GetStyle(scripted.GetElementById("n")).GetPropertyValue("display") == "none";
Console.WriteLine($"scripting={scriptingOk}");
var positionParser = new RecursiveAI.OneHtml.Parsing.IncrementalParser();
RecursiveAI.OneHtml.Parsing.ParserResult positioned = positionParser.Feed("<body>\r\n  <script>x</script>".AsSpan());
bool scriptPositionOk = positioned.Script.ScriptTextPosition == new RecursiveAI.OneHtml.Mutation.SourcePosition(2, 11);
// Text input decides no encoding; bytes with a byte order mark decide it at once.
var encodingParser = new RecursiveAI.OneHtml.Parsing.IncrementalParser();
encodingParser.Feed([0xEF, 0xBB, 0xBF, (byte)'x']);
scriptPositionOk &= positionParser.Encoding is null && encodingParser.Encoding == RecursiveAI.OneHtml.Encodings.WhatwgEncoding.Utf8;
Console.WriteLine($"scriptPosition={scriptPositionOk}");
// In the body: a noscript element at the start of a document goes into head, which is not rendered.
var unscripted = RecursiveAI.OneHtml.Document.Parse("<!doctype html><body><noscript id=n>x</noscript>");
var noscriptTree = RecursiveAI.OneHtml.Accessibility.AccessibilityTree.Build(unscripted, RecursiveAI.OneHtml.Css.DocumentStyles.Create(unscripted), options: new RecursiveAI.OneHtml.Accessibility.AccessibilityOptions { NoscriptFollowsStyle = true });
bool noscriptOk = noscriptTree.Find(unscripted.GetElementById("n")) is not null;
Console.WriteLine($"noscript={noscriptOk}");
return scriptPositionOk && noscriptOk && scriptingOk && moveOk && faceOk && highlightOk && kfOk && computedFormsOk && overrideOk && typedOverrideOk && hostSeamsOk && counterPseudoOk && askOk && xmlOk && cssomOk && formOk && valueOk && nodeModelOk && mutableShadowOk && scopedEditOk && liveQueryOk && validationOk && htmlOk && cssOk && lossless && elements > 15 && valueApiOk && envOk && queryOk && catalogueOk && editOk && rolesOk && styleOk && liveOk && limitOk && replayOk && restyleEditOk && treeOk && factsOk && updateOk && recheckOk && mutationOk && shadowOk && eventsOk && evFocus && scopedOk && incrOk && refOk && containerOk && anchorOk && attrOk && inhOk && fullOk && ownOk ? 0 : 1;

internal sealed class HookProbe(List<string> log) : RecursiveAI.OneHtml.Mutation.MutationHooks
{
    public override void InsertionSteps(RecursiveAI.OneHtml.Mutation.MutableNode inserted) => log.Add("insert");

    public override void PostConnectionSteps(RecursiveAI.OneHtml.Mutation.MutableNode connected) => log.Add("post");

    public override void RemovingSteps(RecursiveAI.OneHtml.Mutation.MutableNode removed, RecursiveAI.OneHtml.Mutation.MutableNode oldParent) => log.Add("remove");

    public override void ChildrenChangedSteps(RecursiveAI.OneHtml.Mutation.MutableNode parent) => log.Add("children");

    public override void AttributeChangeSteps(RecursiveAI.OneHtml.Mutation.MutableNode element, string localName, RecursiveAI.OneHtml.AttributeNamespace ns, string? oldValue, string? value) => log.Add(element.Document!.IsCopying ? "copy" : "attr");

    public override void CustomElementStateChangeSteps(RecursiveAI.OneHtml.Mutation.MutableNode element, RecursiveAI.OneHtml.Mutation.CustomElementState state) => log.Add("state:" + state);
}

internal sealed class SmokeDefinition : RecursiveAI.OneHtml.Mutation.CustomElementDefinition
{
    public SmokeDefinition()
        : base("x-smoke")
    {
    }

    public List<string> Log { get; } = [];

    public override IReadOnlyCollection<string> ObservedAttributes => ["title"];

    public override RecursiveAI.OneHtml.Mutation.CustomElementCallbacks Callbacks => (RecursiveAI.OneHtml.Mutation.CustomElementCallbacks)15;

    public override RecursiveAI.OneHtml.Mutation.MutableNode Construct(RecursiveAI.OneHtml.Mutation.MutableDocument document)
    {
        RecursiveAI.OneHtml.Mutation.MutableNode e = document.CustomElements.ConstructHtmlElement(this);
        Log.Add("constructed");
        return e;
    }

    public override void Connected(RecursiveAI.OneHtml.Mutation.MutableNode element) => Log.Add("connected");

    public override void Disconnected(RecursiveAI.OneHtml.Mutation.MutableNode element) => Log.Add("disconnected");

    public override void AttributeChanged(RecursiveAI.OneHtml.Mutation.MutableNode element, string localName, string? oldValue, string? newValue, RecursiveAI.OneHtml.AttributeNamespace ns) => Log.Add("attr:" + (newValue ?? oldValue));
}

internal sealed class FormProbe : RecursiveAI.OneHtml.Events.EventHostHooks
{
    public string Log { get; private set; } = string.Empty;

    public override bool BeforeSubmit(RecursiveAI.OneHtml.Mutation.MutableNode form, RecursiveAI.OneHtml.Mutation.MutableNode submitter)
    {
        Log = "before-submit";
        return false;
    }
}

internal sealed class AskBuiltinDefinition : RecursiveAI.OneHtml.Mutation.CustomElementDefinition
{
    public AskBuiltinDefinition()
        : base("x-ask", "p")
    {
    }

    public List<string?> Uris { get; } = [];

    public override IReadOnlyCollection<string> ObservedAttributes => ["title"];

    public override RecursiveAI.OneHtml.Mutation.CustomElementCallbacks Callbacks => RecursiveAI.OneHtml.Mutation.CustomElementCallbacks.AttributeChanged;

    public override RecursiveAI.OneHtml.Mutation.MutableNode Construct(RecursiveAI.OneHtml.Mutation.MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);

    public override void AttributeChangedNs(RecursiveAI.OneHtml.Mutation.MutableNode element, string localName, string? oldValue, string? newValue, string? namespaceUri) => Uris.Add(namespaceUri);
}

internal sealed class MoveProbe : RecursiveAI.OneHtml.Mutation.MutationHooks
{
    public int Moved { get; private set; }

    public override void MovingSteps(RecursiveAI.OneHtml.Mutation.MutableNode moved, RecursiveAI.OneHtml.Mutation.MutableNode oldParent) => Moved++;
}

internal sealed class MoveDefinition : RecursiveAI.OneHtml.Mutation.CustomElementDefinition
{
    public MoveDefinition()
        : base("x-move")
    {
    }

    public int Moves { get; private set; }

    public override RecursiveAI.OneHtml.Mutation.CustomElementCallbacks Callbacks => RecursiveAI.OneHtml.Mutation.CustomElementCallbacks.ConnectedMove;

    public override RecursiveAI.OneHtml.Mutation.MutableNode Construct(RecursiveAI.OneHtml.Mutation.MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);

    public override void ConnectedMove(RecursiveAI.OneHtml.Mutation.MutableNode element) => Moves++;
}

// One node's object is enough here: it follows the node into the other document.
internal sealed class OwnerHooks : RecursiveAI.OneHtml.Events.EventHostHooks
{
    public NodeOwner Owner { get; } = new();

    public override RecursiveAI.OneHtml.Events.IEventListenerOwner? GetListenerOwner(RecursiveAI.OneHtml.Mutation.MutableNode node, bool create) => Owner;
}

internal sealed class NodeOwner : RecursiveAI.OneHtml.Events.IEventListenerOwner
{
    public RecursiveAI.OneHtml.Events.EventListenerList? Listeners { get; set; }
}
