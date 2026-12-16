namespace Backlog.UI.Components.Diagrams.C4;

/// <summary>
/// One request to open a view in the C4 zoom navigation, made by a host — an arc42 chapter
/// offering "Open in the C4 model" on the view it embeds, or a decision record on the
/// element it lands on. Matched by reference, so asking twice for the same view opens it
/// twice; <see cref="C4ZoomExplorer"/> honours each instance once.
/// </summary>
/// <param name="ViewKey">The view to open, by its key in the workspace.</param>
/// <param name="SelectId">The element to leave selected on it, or null to select nothing.</param>
/// <param name="OpenCode">Whether to open the Code level of <paramref name="SelectId"/>
/// over the view; ignored for an element with no Code level.</param>
public sealed class C4ZoomOpen(string ViewKey, string? SelectId = null, bool OpenCode = false)
{
    public string ViewKey { get; } = ViewKey;

    public string? SelectId { get; } = SelectId;

    public bool OpenCode { get; } = OpenCode;
}
