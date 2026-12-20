using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Sessions.Adapters.Sync;

/// <summary>
/// The Sessions pane's update button, asked of sync (local ADR 0085 §11): once this machine's
/// records are amended, every one of them is sent again, over the trigger Sync's loop answers.
/// A head that composed no session exchange has no trigger, and answers that sync is not there
/// to carry it.
/// </summary>
internal sealed class SessionRecordPublisher(ISessionSyncTrigger? trigger) : ISessionRecordPublisher
{
    public bool RepublishAll() => trigger?.RepublishAll() ?? false;
}
