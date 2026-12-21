using System.Diagnostics;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync;

/// <summary>The <c>PushTasks</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static partial class PushTasks
{
    /// <summary>
    /// A device hands over everything it has changed since it last managed to.
    /// <para>
    /// The scope comes from the token and the changes come from the body, and the
    /// two never mix: nothing in a <see cref="TaskChange"/> can name an owner, so
    /// there is no batch a client could compose that writes outside its own
    /// partition.
    /// </para>
    /// </summary>
    public sealed record Command(OwnerScope Scope, IReadOnlyList<TaskChange> Changes);

    /// <summary>
    /// Writes the batch and answers how much of it was taken. <see cref="PushTasksResponse.Accepted"/>
    /// is short by every change the replica already held the same or a later version of, such as a
    /// device's echo of what it pulled; that is not an error. A tombstone for a capture or a note
    /// releases the files the held document named, and a note edit the files it drops, but only once the
    /// replica is seen to hold that change, so a stale one releases nothing.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-the-later-stamp-wins-and-a-tombstone-wins-a-tie</remarks>
    /// <remarks>Decision: local ADR 0087 §9</remarks>
    public sealed partial class Handler(
        ITaskReplica replica,
        CaptureAttachmentRelease release,
        ILogger<Handler> logger)
        : ICommandHandler<Command, Result<PushTasksResponse>>
    {
        /// <summary>The kind token a note document carries. A literal, for the reason
        /// <see cref="CaptureInboxItem.Handler.CaptureType"/> is one: the service
        /// may not reference the Inbox that names it.</summary>
        internal const string NoteType = "note";

        public async Task<Result<PushTasksResponse>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            using var activity = SyncTelemetry.Source.StartActivity("sync.push_tasks", ActivityKind.Internal);
            activity?.SetTag(SyncTelemetry.OwnerIdTag, command.Scope.OwnerId.ToString());
            activity?.SetTag(SyncTelemetry.DeviceIdTag, command.Scope.DeviceId.ToString());
            activity?.SetTag(SyncTelemetry.BatchSizeTag, command.Changes.Count);

            var withdrawn = await CapturesWithFiles(command, cancellationToken);
            var dropping = await NotesDroppingFiles(command, cancellationToken);

            int accepted;
            try
            {
                accepted = await replica.Upsert(command.Scope, command.Changes, cancellationToken);
            }
            catch (Exception) when (withdrawn.Count > 0 && !cancellationToken.IsCancellationRequested)
            {
                // The replica writes a batch several documents at once, so a push
                // that failed on one document may already have written a tombstone
                // beside it. Release now or never: the retry reads that capture as
                // a tombstone already and would not count it as withdrawn. The read
                // back below confirms which tombstones landed, and the push's own
                // failure is what the device hears whatever the release does.
                await ReleaseAfterFailedPush(command.Scope.OwnerId, withdrawn, cancellationToken);
                throw;
            }

            await ReleaseLanded(command.Scope.OwnerId, withdrawn, cancellationToken);
            await ReleaseDropped(command.Scope.OwnerId, dropping, cancellationToken);

            return new PushTasksResponse(accepted);
        }

        /// <summary>Releases the files of every withdrawn capture whose tombstone the
        /// replica now holds.</summary>
        private async Task ReleaseLanded(OwnerId owner, List<TaskChange> withdrawn, CancellationToken cancellationToken)
        {
            foreach (var capture in withdrawn)
            {
                if (await replica.Find(owner, capture.Id, cancellationToken) is { Change.DeletedAt: not null })
                {
                    await release.Release(owner, capture, cancellationToken);
                }
            }
        }

        /// <summary>Releases each file a note edit dropped, once the note the replica holds no
        /// longer names it. A failed push releases none: nothing was confirmed dropped, and the
        /// device sends the edit again.</summary>
        private async Task ReleaseDropped(OwnerId owner, List<(TaskChange Held, IReadOnlyList<AttachmentMetadata> Dropped)> dropping, CancellationToken cancellationToken)
        {
            foreach (var (held, dropped) in dropping)
            {
                if (await replica.Find(owner, held.Id, cancellationToken) is not { Change: { DeletedAt: null } stored }) continue;

                var named = (stored.Task.Attachments ?? []).Select(attachment => attachment.Id).ToHashSet();
                var gone = dropped.Where(attachment => !named.Contains(attachment.Id)).ToList();
                if (gone.Count > 0) await release.Release(owner, held with { Task = held.Task with { Attachments = gone } }, cancellationToken);
            }
        }

        /// <summary>The live notes this push edits to name fewer files than the replica holds,
        /// with the files they drop. One read per note edit in the batch, read only for a
        /// payload that says it is a note, and none for anything else.</summary>
        private async Task<List<(TaskChange Held, IReadOnlyList<AttachmentMetadata> Dropped)>> NotesDroppingFiles(Command command, CancellationToken cancellationToken)
        {
            var notes = new List<(TaskChange, IReadOnlyList<AttachmentMetadata>)>();

            foreach (var change in command.Changes)
            {
                if (change.DeletedAt is not null || change.Task.Type != NoteType) continue;

                if (await replica.Find(command.Scope.OwnerId, change.Id, cancellationToken) is
                    {
                        Change: { DeletedAt: null, Task: { Type: NoteType, Attachments.Count: > 0 } } held,
                    })
                {
                    var kept = (change.Task.Attachments ?? []).Select(attachment => attachment.Id).ToHashSet();
                    var dropped = held.Task.Attachments!.Where(attachment => !kept.Contains(attachment.Id)).ToList();
                    if (dropped.Count > 0) notes.Add((held, dropped));
                }
            }

            return notes;
        }

        /// <summary>
        /// <see cref="ReleaseLanded"/> on the way out of a failed push. Best effort,
        /// as every release is: a replica that cannot be read back, or a push
        /// cancelled meanwhile, is logged and leaves the files to the 30-day
        /// lifecycle rule rather than replacing the failure the device must hear.
        /// </summary>
        private async Task ReleaseAfterFailedPush(OwnerId owner, List<TaskChange> withdrawn, CancellationToken cancellationToken)
        {
            try
            {
                await ReleaseLanded(owner, withdrawn, cancellationToken);
            }
            catch (Exception failure)
            {
                LogReleaseAfterFailedPushFailed(logger, failure, withdrawn.Count);
            }
        }

        [LoggerMessage(
            Level = LogLevel.Warning,
            Message = "Could not release the files of {Count} withdrawn captures after a push failed; the storage lifecycle rule will remove any that were tombstoned.")]
        private static partial void LogReleaseAfterFailedPushFailed(ILogger logger, Exception exception, int count);

        /// <summary>The live captures with files that this push tombstones, as the
        /// replica holds them now. One read per tombstone in the batch and none for
        /// anything else: a push is almost entirely edits, and a deletion of an
        /// ordinary task costs the lookup that tells it apart.</summary>
        private async Task<List<TaskChange>> CapturesWithFiles(Command command, CancellationToken cancellationToken)
        {
            var captures = new List<TaskChange>();

            foreach (var change in command.Changes)
            {
                if (change.DeletedAt is null) continue;

                if (await replica.Find(command.Scope.OwnerId, change.Id, cancellationToken) is
                    {
                        Change: { DeletedAt: null, Task: { Type: CaptureInboxItem.Handler.CaptureType or NoteType, Attachments.Count: > 0 } } held,
                    })
                {
                    captures.Add(held);
                }
            }

            return captures;
        }
    }
}
