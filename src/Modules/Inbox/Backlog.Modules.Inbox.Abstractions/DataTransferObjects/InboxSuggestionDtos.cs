namespace Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

/// <summary>What a suggestion proposes to change about an item.</summary>
public enum InboxSuggestionKind
{
    /// <summary>Add a tag. <see cref="InboxSuggestionDto.Value"/> is the bare tag.</summary>
    Tag,

    /// <summary>Assign a repository. <see cref="InboxSuggestionDto.Value"/> is its
    /// <c>owner/name</c> id.</summary>
    Repository,

    /// <summary>Decide the item. <see cref="InboxSuggestionDto.Value"/> is the
    /// routing domain's slug: <c>tasks</c>, <c>devbook</c> or <c>archive</c>.</summary>
    Destination
}

/// <summary>
/// One thing Classification proposes for an item, which nothing applies until the reader accepts it
/// (.devbook/domain/inbox/domain.md#classification). <see cref="Key"/> is what a rejection records —
/// <c>tag:sync</c>, <c>repository:owner/name</c>, <c>destination:tasks</c> — and <see cref="Reason"/> says why it was
/// proposed. <see cref="UnavailableReason"/> is set on one that can be read and rejected but not accepted
/// (.devbook/domain/inbox/requirements.md#requirement-a-suggestion-that-cannot-be-taken-says-why).
/// </summary>
public sealed record InboxSuggestionDto(
    string Key,
    InboxSuggestionKind Kind,
    string Value,
    string Reason)
{
    public string? UnavailableReason { get; init; }

    public bool Available => UnavailableReason is null;
}
