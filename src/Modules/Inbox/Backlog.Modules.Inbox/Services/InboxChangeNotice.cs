using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Services;

/// <summary>
/// The notice an open Inbox re-reads on, raised after the commit by <see cref="AnnounceInboxChange"/>
/// for an item a command changed. The pane and the surface hear it as <see cref="IInboxChangeNotice"/>.
/// It carries nothing; nothing that must happen hangs on it.
/// </summary>
/// <remarks>A singleton, because the listener and the writer are rarely in the same scope: the pane
/// subscribes from its window's, and the MCP server writes from a request's.</remarks>
public sealed class InboxChangeNotice : IInboxChangeNotice
{
    public event Action? Changed;

    /// <summary>Tells the listeners once the current unit of work commits; at once outside one.</summary>
    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());
}

/// <summary>An item a command changed is shown again: <see cref="InboxItemChanged"/> raises the
/// <see cref="InboxChangeNotice"/> after the commit, once per command.</summary>
internal sealed class AnnounceInboxChange(InboxChangeNotice notice) : IDomainEventHandler<InboxItemChanged>
{
    public Task<Result> Handle(InboxItemChanged domainEvent, CancellationToken cancellationToken)
    {
        if (TrackedAggregates.Current?.FirstFor(notice) ?? true) notice.Raise();
        return Task.FromResult(Result.Success());
    }
}
