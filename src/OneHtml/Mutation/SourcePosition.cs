namespace RecursiveAI.OneHtml.Mutation;

/// <summary>A place in a page's source text.</summary>
/// <param name="Line">The line, starting at 1. CR LF, a lone CR and a lone LF each end one line.</param>
/// <param name="Column">The column, starting at 1, in UTF-16 code units of the decoded text (a tab is one, a character outside the Basic Multilingual Plane two). A byte order mark that the decoder removed is not counted.</param>
public readonly record struct SourcePosition(int Line, int Column);
