namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RenameList</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RenameListHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RenameList
{
    /// <summary>Renames a list. The name is trimmed, must not be empty, and must
    /// not collide with a sibling's — renaming a list to its own name, in any
    /// case, is allowed and is how a person fixes capitalisation.</summary>
    public sealed record Command(Guid ListId, string Name);
}
