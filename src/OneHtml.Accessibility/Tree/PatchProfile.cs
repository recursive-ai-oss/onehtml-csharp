namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// What a tree's builder noticed about its document that decides whether a later edit can be applied as a patch: the features whose effects
/// reach across the tree (references between elements, <c>label</c> elements, <c>aria-owns</c>, shadow trees, a positive <c>tabindex</c>, rendered facts
/// and the work limits) make a patch unsafe, so a tree that has any is rebuilt on every edit.
/// </summary>
internal sealed class PatchProfile
{
    /// <summary>True when none of the cross-tree features is present.</summary>
    public bool Patchable { get; init; }

    /// <summary>True when the document has a <c>label</c> element, so the label index of the names is needed.</summary>
    public bool HasLabels { get; init; }

    /// <summary>The number of element nodes in the tree.</summary>
    public int ElementCount { get; init; }

    /// <summary>How many patches the tree stands on since a tree built or updated in full; a long chain is flattened.</summary>
    public int Depth { get; init; }

    /// <summary>Who refers to which ID, once it has been needed.</summary>
    public DependencyIndex? Refs { get; set; }
}
