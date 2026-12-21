using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// One edit the phone asked for (local ADR 0097 §7), applied while the field it changes still says
/// what the phone saw. Sent by <see cref="ImpedimentEditIntake"/>, the answer to Sync's
/// <see cref="IImpedimentEditIntake"/>; the same impediment behaviours a person's own changes on the
/// desktop go through.
/// </summary>
public static class ApplyImpedimentEdit
{
    /// <summary>Applies <paramref name="Edit"/> today, the host's clock in local time.</summary>
    public sealed record Command(ImpedimentEditDto Edit);

    /// <summary>What the edit came to.</summary>
    public sealed record Response(ImpedimentEditOutcome Outcome);

    /// <summary>
    /// The phone's edit, as one compare-and-set under the gate: an impediment that already says
    /// what the edit asks is <see cref="ImpedimentEditOutcome.Unchanged"/>; one whose field no
    /// longer says what the phone saw is <see cref="ImpedimentEditOutcome.Stale"/>, so a change
    /// made elsewhere since stands; otherwise the move, the check-again date or the note is
    /// applied as the person's own would be. Nothing is written unless it is applied.
    /// </summary>
    public sealed class Handler(ImpedimentChanges changes, TimeProvider clock) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            ArgumentNullException.ThrowIfNull(command.Edit);

            var edit = command.Edit;
            var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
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
                            var moved = impediment.MoveTo(new MoveImpediment.Command(edit.ImpedimentId, edit.State!.Value, Clean(edit.With)), today);
                            if (moved is Failure) outcome = ImpedimentEditOutcome.Refused;
                            return moved;

                        case ImpedimentEditKind.CheckAgain:
                            return impediment.SetCheckAgain(edit.CheckAgain);

                        default:
                            return impediment.EditNote(edit.Note);
                    }
                },
                cancellationToken).ConfigureAwait(false);

            return new Response(changed switch
            {
                Ok<ImpedimentDto> => ImpedimentEditOutcome.Applied,
                Failure { Error: var error } => error.Code == GoalsErrors.ImpedimentNotFound(edit.ImpedimentId).Code ? ImpedimentEditOutcome.Unknown : outcome,
            });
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
    }
}
