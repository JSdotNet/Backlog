using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features.CaptureInboxItem;
using Backlog.Modules.Sync.Features.ListInbox;
using Backlog.Modules.Sync.Ports;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.Features.EditCapture;

/// <summary>The phone rewords one of its captures while the desktop has not
/// decided it yet: a new <paramref name="Title"/> and <paramref name="BodyMd"/>,
/// a null body meaning none. The endpoint has bounded both before this is
/// built.</summary>
public sealed record EditCaptureCommand(OwnerScope Scope, Guid Id, string Title, string? BodyMd);

/// <summary>
/// Replaces the title and body of a waiting capture and nothing else. When this service's time is
/// not later than the held stamp, the edit is stamped one tick after it, since
/// <see cref="TaskChangePrecedence"/> would refuse it as stale otherwise. Anything but a waiting
/// capture of this owner answers not found, one tombstoned between the read and the write included.
/// </summary>
/// <remarks>Rule: .devbook/domain/capture/domain.invariants.md#invariant-an-edit-changes-only-a-waiting-captures-title-and-body</remarks>
public sealed class EditCaptureCommandHandler(ITaskReplica replica, TimeProvider clock)
    : ICommandHandler<EditCaptureCommand, Result<InboxItem>>
{
    /// <summary>
    /// An edit changes only a waiting capture: the held document has to be a live capture
    /// (local ADR 0079; <c>.devbook/domain/capture/domain.invariants.md</c>). The replica looks it
    /// up under the caller's owner, so another owner's document never reaches the rule. The
    /// handler answers a violation with a refusal coded by this rule's id, which the sync edges
    /// publish as <see cref="SyncErrorCodes.InboxItemNotFound"/>, the code the clients already
    /// read; nothing held, and a write the replica refused, keep that code themselves. That the
    /// edit replaces the title and body alone is the <c>with</c> below.
    /// </summary>
    public static readonly Guard<TaskChange> EditChangesOnlyAWaitingCapture = Rule.Guard<TaskChange>(
        "capture.capture.edit-changes-only-a-waiting-capture",
        held => held.DeletedAt is null
            && string.Equals(held.Task.Type, CaptureInboxItemCommandHandler.CaptureType, StringComparison.Ordinal),
        held => $"{held.Id:D} is not a capture waiting for the desktop.");

    public async Task<Result<InboxItem>> Handle(
        EditCaptureCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var found = await replica.Find(command.Scope.OwnerId, command.Id, cancellationToken);

        if (found is null)
        {
            return NotWaiting();
        }

        if (!EditChangesOnlyAWaitingCapture.Check(found.Change))
        {
            return NotWaiting(EditChangesOnlyAWaitingCapture.Id);
        }

        var now = clock.GetUtcNow();
        if (now <= found.Change.UpdatedAt) now = found.Change.UpdatedAt.AddTicks(1);

        var edited = found.Change with
        {
            UpdatedAt = now,
            Task = found.Change.Task with { Title = command.Title, ContentMd = command.BodyMd ?? string.Empty },
        };

        if (await replica.Upsert(command.Scope, [edited], cancellationToken) == 0)
        {
            return NotWaiting();
        }

        return ListInboxQueryHandler.Project(edited);
    }

    private static Result<InboxItem> NotWaiting(string code = SyncErrorCodes.InboxItemNotFound) =>
        Result.Failure<InboxItem>(Error.NotFound(code, "No capture with that id is waiting for this owner."));
}
