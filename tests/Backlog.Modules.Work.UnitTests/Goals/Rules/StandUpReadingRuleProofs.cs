using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.UnitTests.Goals.Rules;

/// <summary>
/// One proving test per Stand-up Reading rule <see cref="HeldBackItems"/> declares (local ADR
/// 0079 §4). Ready to resolve is read over the published DTOs, never stored, so the rules sit
/// on the function that reads it. The id is the <c>rule:</c> under
/// <c>.devbook/domain/work/domain.impediment.invariants.md#stand-up-reading</c>.
/// </summary>
public sealed class StandUpReadingRuleProofs
{
    private static readonly DateOnly Oct14 = new(2026, 10, 14);

    private static ImpedimentDto Impediment(ImpedimentState state, params HeldBackItemDto[] holds) =>
        new(Guid.NewGuid(), "Bank sample files missing", state, null, null, null, null, [new ImpedimentStateChangeDto(state, Oct14, null)], holds);

    [ProofFact("work.impediment.ready-needs-every-item-settled")]
    public void One_unsettled_item_keeps_an_open_impediment_from_reading_ready()
    {
        var done = Make.Task("Old CSV import", GoalsTaskStatus.Done);
        var going = Make.Task("New CSV import", GoalsTaskStatus.InProgress);
        var impediment = Impediment(ImpedimentState.Reported, HeldBackItemDto.ForTask(done.Id), HeldBackItemDto.ForTask(going.Id));

        Assert.False(HeldBackItems.ReadyToResolve(impediment, [done, going], []));
    }

    [ProofFact("work.impediment.holding-back-nothing-is-never-ready")]
    public void An_open_impediment_that_holds_back_nothing_never_reads_ready()
    {
        var impediment = Impediment(ImpedimentState.Escalated);

        Assert.False(HeldBackItems.ReadyToResolve(impediment, [], []));
    }

    [ProofFact("work.impediment.resolved-is-never-ready")]
    public void A_resolved_impediment_whose_items_are_all_settled_never_reads_ready()
    {
        var done = Make.Task("Old CSV import", GoalsTaskStatus.Done);
        var impediment = Impediment(ImpedimentState.Resolved, HeldBackItemDto.ForTask(done.Id));

        Assert.False(HeldBackItems.ReadyToResolve(impediment, [done], []));
    }
}
