namespace Backlog.Modules.Devbook.UI;

/// <summary>What the architecture surface shows.</summary>
/// <param name="Reference">The document's path or the view's reference; null for neither. A view of
/// a model drawn from the chapters is named by its chapter, so this alone does not tell the two
/// apart.</param>
/// <param name="IsView">Whether it is a C4 view.</param>
/// <param name="LetGo">Whether the chapter the host asks for was let go with its repository, so this
/// stands in its place.</param>
/// <param name="Moved">Whether the picture was moved to this view from another view or a document of
/// the same repository; false for a document, and for the view a picture opens on.</param>
public sealed record Arc42Shown(string? Reference, bool IsView, bool LetGo, bool Moved);
