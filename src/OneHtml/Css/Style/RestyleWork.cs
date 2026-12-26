using System;

namespace RecursiveAI.OneHtml.Css;

// Elements a restyle looked at, counted on the thread that restyles, so that tests can hold the work to what changed.
internal static class RestyleWork
{
    // Computed values written out from the property up, not answered by their cascaded text.
    [ThreadStatic]
    public static int ValuesWritten;

    // Elements matched against the rules to see whether they answer otherwise than before.
    [ThreadStatic]
    public static int Compared;

    // Nodes stepped over on the way from a change to the elements a selector may now answer otherwise for.
    [ThreadStatic]
    public static int Climbed;

    // Elements whose style was computed, or computed from a new parent style.
    [ThreadStatic]
    public static int Cascaded;

    // Of those, the ones cascaded rather than given their old declared values below the new parent.
    [ThreadStatic]
    public static int FromNothing;

    // Pseudo-element questions that had to match selectors, on the thread that asks.
    [ThreadStatic]
    public static int PseudoMatched;

    // Elements cascaded for the first time when their style was asked for.
    [ThreadStatic]
    public static int Computed;

    // Elements that took the style of an earlier element with the same parent style and rules.
    [ThreadStatic]
    public static int Known;

    // Elements tried as a match of one compound while the matches of a :has() argument are marked.
    [ThreadStatic]
    public static int MarkTried;

    // Nodes whose place in a carried style table was filled one by one, not taken over with its piece.
    [ThreadStatic]
    public static int Carried;

    // Elements above a change that were asked which anchor of a :has() they can be.
    [ThreadStatic]
    public static int AnchorsAsked;

    // Of those, the ones whose class attribute was read apart into names.
    [ThreadStatic]
    public static int AnchorClassesRead;
}
