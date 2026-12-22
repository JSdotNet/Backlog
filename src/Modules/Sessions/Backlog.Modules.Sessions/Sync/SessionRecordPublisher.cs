using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sync.Contracts.Services;

namespace Backlog.Modules.Sessions.Sync;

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
