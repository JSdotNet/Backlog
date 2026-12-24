using Backlog.Modules.Factory.UnitTests.Shipping;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Factory.UnitTests.Rules;

/// <summary>
/// At least one proving test per ship watch rule (local ADR 0079 §4). Each <c>[ProofFact]</c> runs as written
/// and again with its rule knocked out, where it has to fail on an assertion. The id is the
/// invariant chapter's <c>rule:</c> in <c>.devbook/domain/factory/domain.invariants.md#ship-watch</c>.
/// </summary>
public sealed class ShipWatchRuleProofs
{
    [ProofFact("factory.ship-watch.a-watch-lasts-at-most-seven-days")]
    public void A_configuration_that_names_thirty_days_is_watched_seven() =>
        new ShipFlowTests().The_limits_default_to_three_rounds_and_seven_days_and_never_watch_longer();

    [ProofFact("factory.ship-watch.the-same-failure-on-the-same-head-is-queued-once")]
    public Task The_same_failure_on_the_same_head_is_not_queued_again() =>
        new ShipFlowTests().Complete_step_answers_the_event_and_the_same_failure_on_the_same_head_is_not_queued_again();

    [ProofFact("factory.ship-watch.a-push-is-cleared-again-before-it-merges")]
    public Task A_push_goes_through_the_reviewer_and_every_merge_check_again_before_it_is_cleared() =>
        new ShipFlowTests().A_push_goes_through_the_reviewer_and_every_merge_check_again_before_it_is_cleared();

    [ProofFact("factory.ship-watch.the-same-failure-on-the-same-head-is-queued-once")]
    public Task A_branch_event_answered_on_a_head_is_not_queued_again_on_it() =>
        new ShipFlowTests().A_branch_event_answered_on_a_head_is_not_queued_again_on_it();
}
