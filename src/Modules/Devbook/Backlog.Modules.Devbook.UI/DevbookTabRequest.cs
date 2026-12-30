namespace Backlog.Modules.Devbook.UI;

/// <summary>
/// Something outside the Devbook pane asking it to open on one tab with no folder: the
/// <see cref="DevbookOpenRequest"/> of a tab, followed once per <paramref name="Sequence"/>
/// as that is.
/// </summary>
/// <param name="TabId">The tab, as <see cref="DevbookSurfaceQuery.Tab"/> names it.</param>
/// <param name="Sequence">Which request this is, numbered with the chapter requests.</param>
public sealed record DevbookTabRequest(string TabId, long Sequence);
