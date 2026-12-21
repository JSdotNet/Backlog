namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>SetTags</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>SetTagsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetTags
{
    /// <summary>Replaces an item's tags with what the person picked. Bare names;
    /// every tag written this way is theirs, so none is auto-generated.</summary>
    public sealed record Command(Guid Id, IReadOnlyList<string> Tags);
}
