namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Something outside the Devbook pane asking it to open on one supplied tab: the
/// <see cref="DevbookOpenRequest"/> of a tab, followed once per <paramref name="Sequence"/>
/// as that is.
/// </summary>
/// <param name="TabId">The tab, by its <see cref="DevbookSuppliedTab.Id"/>.</param>
/// <param name="Sequence">Which request this is, numbered with the chapter requests.</param>
public sealed record DevbookTabRequest(string TabId, long Sequence);
