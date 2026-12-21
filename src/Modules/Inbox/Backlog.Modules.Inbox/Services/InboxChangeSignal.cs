using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Services;

/// <summary>The one <see cref="IInboxChangeSignal"/>: an event, raised as asked.</summary>
public sealed class InboxChangeSignal : IInboxChangeSignal
{
    public event Action? Changed;

    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());
}
