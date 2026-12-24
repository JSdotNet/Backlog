using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>RaiseImpediment</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). "Today" is the host's
/// clock in local time; the impediment is saved under the goals' gate only once every item it
/// names reads.</summary>
public sealed class RaiseImpedimentHandler(ImpedimentChanges changes, TimeProvider clock)
    : ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>>
{
    public async Task<Result<RaiseImpediment.Response>> Handle(RaiseImpediment.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var raised = Impediment.Raise(Guid.NewGuid(), command.Title, DateOnly.FromDateTime(clock.GetLocalNow().DateTime), clock.GetUtcNow());
        return raised switch
        {
            Ok<Impediment>(var impediment) => await RaisedAsync(impediment).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<RaiseImpediment.Response>> RaisedAsync(Impediment impediment)
        {
            foreach (var requested in command.HoldsBack ?? [])
            {
                var item = ImpedimentChanges.ItemOf(requested);
                Error? refused = item switch
                {
                    Ok<HeldBackItem>(var held) => HeldBack(impediment, held),
                    Failure { Error: var error } => error,
                };
                if (refused is { } failed) return failed;
            }

            return impediment.EditNote(command.Note) switch
            {
                Ok => await changes.AddAsync(impediment, cancellationToken).ConfigureAwait(false) switch
                {
                    Ok<ImpedimentDto>(var saved) => new RaiseImpediment.Response(saved),
                    Failure failure => failure,
                },
                Failure failure => failure,
            };
        }

        // Null when the item is held back, so the loop goes on.
        static Error? HeldBack(Impediment impediment, HeldBackItem held) =>
            impediment.HoldBack(held) switch
            {
                Ok => null,
                Failure { Error: var error } => error,
            };
    }
}
