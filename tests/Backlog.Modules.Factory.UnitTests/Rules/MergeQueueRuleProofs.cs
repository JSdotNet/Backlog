using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.UnitTests.Shipping;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Factory.UnitTests.Rules;

/// <summary>
/// One proving test per merge queue rule (local ADR 0079 §4). Each <c>[ProofFact]</c> runs as written
/// and again with its rule knocked out, where it has to fail on an assertion. The id is the
/// invariant chapter's <c>rule:</c> in <c>.devbook/domain/factory/domain.invariants.md#merge-queue</c>.
/// </summary>
public sealed class MergeQueueRuleProofs
{
    [ProofFact("factory.merge-queue.merges-only-at-dark-or-factory-with-auto-merge")]
    public void Below_factory_the_queue_merges_nothing_whatever_the_switch_says() =>
        Assert.False(AutonomyLevels.QueueMerges(AutonomyLevel.Assisted, autoMerge: true));

    [ProofFact("factory.merge-queue.only-a-head-scored-merge-ready-merges")]
    public Task Nothing_merges_that_pr_merge_ready_did_not_score_ready() =>
        new MergeQueueTests().Nothing_merges_that_pr_merge_ready_did_not_score_ready(scored: null);

    [ProofFact("factory.merge-queue.one-merge-at-a-time-per-target")]
    public Task One_merge_at_a_time_per_target_until_its_checks_on_the_target_read_green() =>
        new MergeQueueTests().One_merge_at_a_time_per_target_until_its_checks_on_the_target_read_green();

    [ProofFact("factory.merge-queue.nothing-merges-onto-a-target-that-is-not-green")]
    public Task Nothing_merges_onto_a_target_that_is_not_green() =>
        new MergeQueueTests().Nothing_merges_onto_a_target_that_is_not_green();

    [ProofFact("factory.merge-queue.at-most-the-repositorys-merges-a-day")]
    public Task At_most_the_repositorys_merges_a_day_and_the_rest_wait_for_tomorrow() =>
        new MergeQueueTests().At_most_the_repositorys_merges_a_day_and_the_rest_wait_for_tomorrow();
}
