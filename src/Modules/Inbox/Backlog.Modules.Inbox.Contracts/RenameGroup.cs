namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RenameGroup</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RenameGroupHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RenameGroup
{
    /// <summary>Renames a group, under the same rules as renaming a list.</summary>
    public sealed record Command(Guid GroupId, string Name);
}
