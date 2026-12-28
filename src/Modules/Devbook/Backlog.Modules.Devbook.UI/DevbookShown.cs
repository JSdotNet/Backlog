namespace Backlog.Desktop.UI.Devbook;

/// <summary>What opens the Devbook again on what a pane shows now. Both null when nothing
/// does.</summary>
/// <param name="Chapter">The reference of the chapter, page or C4 view, or of the folder a tab is
/// drawn from, as <see cref="DevbookSurfaceQuery.Chapter"/> takes it; null while <paramref name="Tab"/> is given.</param>
/// <param name="Tab">The tab with no folder that is open, as <see cref="DevbookSurfaceQuery.Tab"/>
/// takes it; null for any other.</param>
public sealed record DevbookShown(string? Chapter, string? Tab);
