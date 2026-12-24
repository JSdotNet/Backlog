using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.UnitTests.Tasks.Rules;

/// <summary>
/// The proving test for the Occurrence Spawning invariant a rule enforces
/// (<c>.devbook/domain/work/domain.invariants.md#occurrence-spawning</c>, local ADR 0079): it runs
/// with the rule on and again knocked out, and passes only when the knockout turns it red. It is
/// the test the chapter already names, run on a fresh instance of its own class.
/// </summary>
public sealed class OccurrenceSpawningRuleProofs
{
    [ProofFact("work.occurrence-spawning.an-occurrence-has-at-most-one-successor")]
    public Task Ticking_an_occurrence_again_spawns_no_second_successor() =>
        new RecurringTaskTests().Unticking_and_ticking_again_keeps_the_one_successor();
}
