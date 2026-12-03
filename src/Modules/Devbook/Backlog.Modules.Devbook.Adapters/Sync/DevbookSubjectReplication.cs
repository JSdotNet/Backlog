using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Devbook.Adapters.Sync;

/// <summary>
/// Devbook's answer to the devbook subject exchange's port (local ADR 0074 §2): the push reads
/// the states changed here through <see cref="IDevbookSubjectStateStore"/> as wire documents,
/// and a pulled document is read by <see cref="DevbookSubjectReplicaDocuments"/> and handed to
/// <see cref="IDevbookSubjectStateStore.Apply"/>.
/// <para>
/// Against the local copy, an arriving version wins only when its <c>UpdatedAt</c> is later —
/// the rule the replica applies to a push, here <see cref="DevbookSubjectRules.Supersedes"/> —
/// and then it wins whole: state, who, when, approval and acceptance together. The store
/// applies that rule in the same step as its write, so nothing set on this device while a page
/// is merged can be overwritten.
/// </para>
/// </summary>
public sealed partial class DevbookSubjectReplication : IDevbookSubjectReplication
{
    private readonly IDevbookSubjectStateStore _store;
    private readonly ILogger _log;

    public DevbookSubjectReplication(IDevbookSubjectStateStore store, ILogger<DevbookSubjectReplication>? log = null)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
        _log = log ?? NullLogger<DevbookSubjectReplication>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<DevbookSubjectChange> ListChangedSince(DateTimeOffset watermark) =>
        [.. _store.ListChangedSince(watermark).Select(DevbookSubjectReplicaDocuments.ToChange)];

    /// <inheritdoc />
    public bool Offer(DevbookSubjectChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (DevbookSubjectReplicaDocuments.ToState(change) is not { } arriving)
        {
            LogSubjectSkipped(_log, change.Id);
            return false;
        }

        // The store decides against its own copy, under the lock it writes
        // under: a merge that read the local copy first and wrote second
        // would let a state set here in between be overwritten by an older
        // one, and lost for good.
        return _store.Apply(arriving);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping devbook subject {SubjectId} from the sync service: this device could not file it under its subject.")]
    private static partial void LogSubjectSkipped(ILogger logger, Guid subjectId);
}
