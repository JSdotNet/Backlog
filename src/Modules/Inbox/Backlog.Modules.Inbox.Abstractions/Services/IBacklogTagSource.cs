namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// The tags the backlog already uses, offered to the Inbox's tag picker beside its own items' tags; a port, since the
/// Inbox may not see Tasks (.devbook/domain/inbox/dependencies.md#notes). Bare general words only — <c>infra</c>, never
/// <c>#infra</c>, <c>@bob</c> or <c>+release-q4</c> — since routing writes only a tag that opens with a letter.
/// </summary>
public interface IBacklogTagSource
{
    /// <summary>The distinct general tags in use across the backlog, bare, in
    /// the order they first appear. Empty when nothing is tagged.</summary>
    Task<IReadOnlyList<string>> TagsInUseAsync(CancellationToken cancellationToken = default);
}
