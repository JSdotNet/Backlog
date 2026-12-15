using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Goals.DomainModels;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Features.TrackImpediment;

/// <summary>Raises a New impediment today
/// (<c>.devbook/domain/work/features.goals.md#tracking-an-impediment</c>).</summary>
public sealed record RaiseImpedimentCommand(RaiseImpedimentRequest Request);

/// <summary>Moves an impediment to <paramref name="State"/> today, with who it is with.</summary>
public sealed record MoveImpedimentCommand(Guid ImpedimentId, ImpedimentState State, string? With);

/// <summary>Sets or clears the day to look at an impediment again.</summary>
public sealed record SetCheckAgainCommand(Guid ImpedimentId, DateOnly? CheckAgain);

/// <summary>Replaces or clears an impediment's note.</summary>
public sealed record EditImpedimentNoteCommand(Guid ImpedimentId, string? Note);

/// <summary>Links a task, pull request or plan an impediment holds back.</summary>
public sealed record HoldBackItemCommand(Guid ImpedimentId, HeldBackItemDto Item);

/// <summary>Unlinks a task, pull request or plan an impediment held back. One it does not
/// hold back is refused as <c>work.impediment.release-of-nothing-changes-nothing</c> and
/// writes nothing.</summary>
public sealed record ReleaseItemCommand(Guid ImpedimentId, HeldBackItemDto Item);

/// <summary>Applies one edit the phone asked for (local ADR 0035 §8), while the field it
/// changes still says what the phone saw.</summary>
public sealed record ApplyImpedimentEditCommand(ImpedimentEditDto Edit);

/// <summary>Every change a person makes to an impediment, each one load–change–save under
/// the progress gate. "Today" is the host's clock in local time.</summary>
public sealed class ImpedimentCommandHandler(ImpedimentChanges changes, TimeProvider clock)
    : ICommandHandler<ApplyImpedimentEditCommand, ImpedimentEditOutcome>,
      ICommandHandler<RaiseImpedimentCommand, Result<ImpedimentDto>>,
      ICommandHandler<MoveImpedimentCommand, Result<ImpedimentDto>>,
      ICommandHandler<SetCheckAgainCommand, Result<ImpedimentDto>>,
      ICommandHandler<EditImpedimentNoteCommand, Result<ImpedimentDto>>,
      ICommandHandler<HoldBackItemCommand, Result<ImpedimentDto>>,
      ICommandHandler<ReleaseItemCommand, Result<ImpedimentDto>>
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<Result<ImpedimentDto>> Handle(RaiseImpedimentCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Request);

        var raised = Impediment.Raise(Guid.NewGuid(), command.Request.Title, Today, clock.GetUtcNow());
        return raised switch
        {
            Ok<Impediment>(var impediment) => await RaisedAsync(impediment).ConfigureAwait(false),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result<ImpedimentDto>> RaisedAsync(Impediment impediment)
        {
            foreach (var requested in command.Request.HoldsBack ?? [])
            {
                var item = ItemOf(requested);
                Error? refused = item switch
                {
                    Ok<HeldBackItem>(var held) => HeldBack(impediment, held),
                    Error error => error,
                    Failure { Error: var error } => error,
                };
                if (refused is { } failed) return failed;
            }

            return impediment.EditNote(command.Request.Note) switch
            {
                Ok => await changes.AddAsync(impediment, cancellationToken).ConfigureAwait(false),
                Error error => error,
                Failure failure => failure,
            };
        }

        // Null when the item is held back, so the loop goes on.
        static Error? HeldBack(Impediment impediment, HeldBackItem held) =>
            impediment.HoldBack(held) switch
            {
                Ok => null,
                Error error => error,
                Failure { Error: var error } => error,
            };
    }

    public Task<Result<ImpedimentDto>> Handle(MoveImpedimentCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var today = Today;
        return changes.ChangeAsync(command.ImpedimentId, impediment => impediment.MoveTo(command.State, today, command.With), cancellationToken);
    }

    public Task<Result<ImpedimentDto>> Handle(SetCheckAgainCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return changes.ChangeAsync(
            command.ImpedimentId,
            impediment => impediment.SetCheckAgain(command.CheckAgain),
            cancellationToken);
    }

    public Task<Result<ImpedimentDto>> Handle(EditImpedimentNoteCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return changes.ChangeAsync(
            command.ImpedimentId,
            impediment => impediment.EditNote(command.Note),
            cancellationToken);
    }

    public async Task<Result<ImpedimentDto>> Handle(HoldBackItemCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ItemOf(command.Item) switch
        {
            Ok<HeldBackItem>(var item) => await changes.ChangeAsync(
                command.ImpedimentId,
                impediment => impediment.HoldBack(item),
                cancellationToken).ConfigureAwait(false),
            Error error => error,
            Failure failure => failure,
        };
    }

    /// <summary>
    /// The phone's edit, as one compare-and-set under the gate: an impediment that already says
    /// what the edit asks is <see cref="ImpedimentEditOutcome.Unchanged"/>; one whose field no
    /// longer says what the phone saw is <see cref="ImpedimentEditOutcome.Stale"/>, so a change
    /// made elsewhere since stands; otherwise the move, the check-again date or the note is
    /// applied as the person's own would be. Nothing is written unless it is applied.
    /// </summary>
    public async Task<ImpedimentEditOutcome> Handle(ApplyImpedimentEditCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Edit);

        var edit = command.Edit;
        var today = Today;
        var outcome = ImpedimentEditOutcome.Applied;

        var changed = await changes.ChangeAsync(
            edit.ImpedimentId,
            impediment =>
            {
                if (Says(impediment, edit)) outcome = ImpedimentEditOutcome.Unchanged;
                else if (!StillAsSeen(impediment, edit)) outcome = ImpedimentEditOutcome.Stale;
                if (outcome != ImpedimentEditOutcome.Applied) return Result.Failure(GoalsErrors.ImpedimentEditNotApplied(edit.ImpedimentId));

                switch (edit.Kind)
                {
                    case ImpedimentEditKind.State:
                        var moved = impediment.MoveTo(edit.State!.Value, today, Clean(edit.With));
                        if (moved is Error or Failure) outcome = ImpedimentEditOutcome.Refused;
                        return moved;

                    case ImpedimentEditKind.CheckAgain:
                        return impediment.SetCheckAgain(edit.CheckAgain);

                    default:
                        return impediment.EditNote(edit.Note);
                }
            },
            cancellationToken).ConfigureAwait(false);

        return changed switch
        {
            Ok<ImpedimentDto> => ImpedimentEditOutcome.Applied,
            Error error => error.Code == GoalsErrors.ImpedimentNotFound(edit.ImpedimentId).Code ? ImpedimentEditOutcome.Unknown : outcome,
            Failure { Error: var error } => error.Code == GoalsErrors.ImpedimentNotFound(edit.ImpedimentId).Code ? ImpedimentEditOutcome.Unknown : outcome,
        };
    }

    /// <summary>Whether the impediment already says what <paramref name="edit"/> asks: in the
    /// state asked, on the check-again day asked, or carrying the note asked.</summary>
    private static bool Says(Impediment impediment, ImpedimentEditDto edit) => edit.Kind switch
    {
        ImpedimentEditKind.State => impediment.State == edit.State,
        ImpedimentEditKind.CheckAgain => impediment.CheckAgain == edit.CheckAgain,
        _ => SameNote(impediment.Note, edit.Note),
    };

    /// <summary>Whether the field still says what the phone saw. A state change that names no
    /// state seen is taken as seen, so it is decided by the states' own rules alone.</summary>
    private static bool StillAsSeen(Impediment impediment, ImpedimentEditDto edit) => edit.Kind switch
    {
        ImpedimentEditKind.State => edit.WasState is not { } seen || impediment.State == seen,
        ImpedimentEditKind.CheckAgain => impediment.CheckAgain == edit.WasCheckAgain,
        _ => SameNote(impediment.Note, edit.WasNote),
    };

    private static bool SameNote(string? left, string? right) =>
        string.Equals(Clean(left) ?? string.Empty, Clean(right) ?? string.Empty, StringComparison.Ordinal);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public async Task<Result<ImpedimentDto>> Handle(ReleaseItemCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ItemOf(command.Item) switch
        {
            Ok<HeldBackItem>(var item) => await changes.ChangeAsync(
                command.ImpedimentId,
                impediment => impediment.Release(item),
                cancellationToken).ConfigureAwait(false),
            Error error => error,
            Failure failure => failure,
        };
    }

    /// <summary>The held-back item a caller named, or why it names none.</summary>
    private static Result<HeldBackItem> ItemOf(HeldBackItemDto? item) =>
        item is null
            ? GoalsErrors.HeldBackItemWithoutIdentity()
            : HeldBackItem.Of(item.Kind, item.TaskId, item.Repository, item.Number, item.PlanTag);
}
