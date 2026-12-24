using Backlog.Modules.Factory.UnitTests.Sequencing;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Factory.UnitTests.Rules;

/// <summary>
/// At least one proving test per stand-in rule (local ADR 0079 §4). Each <c>[ProofFact]</c> runs as written
/// and again with its rule knocked out, where it has to fail on an assertion. The id is the
/// invariant chapter's <c>rule:</c> in <c>.devbook/domain/factory/domain.invariants.md#stand-in</c>.
/// </summary>
public sealed class StandInRuleProofs
{
    [ProofFact("factory.stand-in.a-switch-sends-the-change-to-the-person")]
    public void A_devbook_change_goes_to_the_person_while_its_switch_is_on() =>
        new StandInTests().A_devbook_change_goes_to_the_person_while_its_switch_is_on();

    [ProofFact("factory.stand-in.an-unreadable-change-set-goes-to-the-person")]
    public void An_unreadable_change_set_goes_to_the_person_while_protected_areas_is_on() =>
        new StandInTests().An_unreadable_change_set_goes_to_the_person_while_protected_areas_is_on();

    [ProofFact("factory.stand-in.a-failing-merge-check-sends-the-change-back")]
    public void A_failing_merge_check_sends_the_change_back() =>
        new StandInTests().A_failing_merge_check_sends_the_change_back("phase-review", "blockers");

    [ProofFact("factory.stand-in.without-a-reviewer-the-run-waits")]
    public void Without_a_reviewer_the_run_waits() =>
        new StandInTests().Without_a_reviewer_the_run_waits();

    [ProofFact("factory.stand-in.a-switch-sends-the-change-to-the-person")]
    public void A_protected_path_goes_to_the_person() =>
        new StandInTests().A_protected_path_goes_to_the_person("infra/main.tf");
}
