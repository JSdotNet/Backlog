namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Something outside the Devbook pane asking it to open one page or chapter, such as a
/// task's reference pressed in the Tasks pane. A parameter value the pane sees on every
/// render, so the pane follows each <paramref name="Sequence"/> once: the same reference
/// pressed twice opens again, and a re-render never drags the reader back.
/// </summary>
/// <param name="Reference">The reference as authored: <c>path</c> or
/// <c>path#anchor</c>, repository-relative.</param>
/// <param name="Sequence">Which request this is. A new one is a new number.</param>
public sealed record DevbookOpenRequest(string Reference, long Sequence);
