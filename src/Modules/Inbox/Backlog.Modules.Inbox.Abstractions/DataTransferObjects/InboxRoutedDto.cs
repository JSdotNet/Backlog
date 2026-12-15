namespace Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

/// <summary>What routing produced: the item that was routed and the entries the
/// Work context created for it. The pane raises this so the shell can refresh
/// the Tasks pane without knowing what changed there.</summary>
public sealed record InboxRoutedDto(Guid InboxItemId, IReadOnlyList<Guid> TaskIds);
