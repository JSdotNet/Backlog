namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>A reader asking, from an entry, to read one of the Devbook pages or
/// chapters it points at.</summary>
/// <remarks>The pane raises it and the shell answers it: this project may not reference
/// the Devbook screens, so the request is two strings.</remarks>
/// <param name="RepositoryAlias">The repository whose devbook holds the reference:
/// the entry's own, else the one the list is scoped to; null when there is
/// neither.</param>
/// <param name="Reference">The reference as the entry stores it — <c>path</c> or
/// <c>path#anchor</c>.</param>
public sealed record DevbookReferenceRequest(string? RepositoryAlias, string Reference);
