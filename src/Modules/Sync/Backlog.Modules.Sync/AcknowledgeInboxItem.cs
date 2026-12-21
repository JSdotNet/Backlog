using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>AcknowledgeInboxItem</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class AcknowledgeInboxItem
{
    /// <summary>A device says the capture has been dealt with and the inbox need
    /// not offer it again — the phone's own "Triage" button, or a desktop that has
    /// no other way to say so.</summary>
    public sealed record Command(OwnerScope Scope, Guid Id);

    /// <summary>
    /// Tombstones the capture document — the same tombstone the desktop pushes when it
    /// acknowledges, so "dealt with" means one thing whichever end says it.
    /// <para>
    /// Another owner's document, or one that is not a capture, is not found rather than
    /// forbidden: "forbidden" would confirm the id exists.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/capture/domain.invariants.md#invariant-acknowledging-releases-the-held-attachments</remarks>
    public sealed class Handler(
        ITaskReplica replica,
        CaptureAttachmentRelease release,
        TimeProvider clock)
        : ICommandHandler<Command, Result>
    {
        public async Task<Result> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var found = await replica.Find(command.Scope.OwnerId, command.Id, cancellationToken);

            if (found is null
                || found.Change.DeletedAt is not null
                || !string.Equals(found.Change.Task.Type, CaptureInboxItem.Handler.CaptureType, StringComparison.Ordinal))
            {
                return Result.Failure(Error.NotFound(
                    SyncErrorCodes.InboxItemNotFound,
                    "No capture with that id is waiting for this owner."));
            }

            // Never earlier than the capture's own stamp. The replica refuses a
            // write that does not supersede the version it holds (TaskChangePrecedence),
            // and the capture was stamped by the phone's clock: a phone running
            // ahead of this service would otherwise have its acknowledgement
            // silently dropped and the capture stay in every inbox.
            var now = clock.GetUtcNow();
            if (now <= found.Change.UpdatedAt) now = found.Change.UpdatedAt.AddTicks(1);

            var acknowledged = found.Change with { UpdatedAt = now, DeletedAt = now };

            // Released only when the tombstone was taken. The replica refuses a
            // write it has already moved past, and releasing then would delete the
            // files of a capture that is still waiting.
            if (await replica.Upsert(command.Scope, [acknowledged], cancellationToken) > 0)
            {
                await release.Release(command.Scope.OwnerId, found.Change, cancellationToken);
            }

            return Result.Success();
        }
    }
}
