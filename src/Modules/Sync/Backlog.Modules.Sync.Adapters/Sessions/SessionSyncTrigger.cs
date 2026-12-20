using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Sync.Adapters.Sessions;

/// <summary>
/// Sync's half of the Sessions pane's update button (local ADR 0085 §11): once this machine's
/// records have been amended, every one of them is sent again, so the other machines — and the
/// service's own copy — are amended too. The records are this machine's whether or not this
/// runs; it only decides whether they also travel. The Sessions adapters answer the pane's
/// <c>ISessionRecordPublisher</c> over it.
/// </summary>
internal sealed class SessionSyncTrigger(SessionSyncWorker worker, IAppFeatureSettings features) : ISessionSyncTrigger
{
    public bool RepublishAll()
    {
        if (!features.IsEnabled(SyncFeatures.Sync)) return false;

        worker.RepublishEverything();

        return true;
    }
}
