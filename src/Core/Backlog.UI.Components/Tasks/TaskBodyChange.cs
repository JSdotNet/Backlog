namespace Backlog.UI.Components.Tasks;

/// <summary>
/// A row's body was typed into. Whether the change is saved, and where, is the host's.
/// </summary>
/// <param name="Id">The row whose body was edited.</param>
/// <param name="Body">The markdown as it now stands, verbatim, after one keystroke.
/// Untrimmed, unlike <see cref="TaskRename.Title"/>: a body's blank lines and trailing
/// newline are the author's. Empty is reported too: the body was deleted.</param>
public sealed record TaskBodyChange(string Id, string Body);
