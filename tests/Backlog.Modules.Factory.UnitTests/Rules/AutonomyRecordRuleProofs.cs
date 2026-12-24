using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Contracts;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Factory.UnitTests.Rules;

/// <summary>
/// At least one proving test per rule in <see cref="AutonomyRecordRules"/>, and for the effective level's in
/// <see cref="AutonomyLevels"/> (local ADR 0079 §4). Each <c>[ProofFact]</c> runs as written and
/// again with its rule knocked out, where it has to fail on an assertion. The id is the invariant
/// chapter's <c>rule:</c> in <c>.devbook/domain/factory/domain.invariants.md#autonomy-record</c>.
/// </summary>
public sealed class AutonomyRecordRuleProofs
{
    [ProofFact("factory.autonomy-record.a-raise-goes-up-one-level")]
    public Task Nothing_is_above_dark() => new FactoryAutonomyTests().Nothing_is_above_dark();

    [ProofFact("factory.autonomy-record.a-raise-needs-every-precondition")]
    public Task Raising_to_factory_is_refused_without_asking_while_a_precondition_is_missing() =>
        new FactoryAutonomyTests().Raising_to_factory_is_refused_without_asking_while_a_precondition_is_missing(AutonomyPrecondition.BranchProtection);

    [ProofFact("factory.autonomy-record.an-unread-fact-counts-as-missing")]
    public Task A_fact_that_could_not_be_read_counts_as_missing() =>
        new FactoryAutonomyTests().A_fact_that_could_not_be_read_counts_as_missing();

    [ProofFact("factory.autonomy-record.a-raise-lands-only-where-it-was-asked-from")]
    public Task A_lower_while_windows_hello_asks_keeps_the_raise_from_landing() =>
        new FactoryAutonomyTests().A_lower_while_windows_hello_asks_keeps_the_raise_from_landing();

    [ProofFact("factory.autonomy-record.a-lower-never-raises")]
    public void Lower_never_raises() => new FactoryAutonomyTests().Lower_never_raises(AutonomyLevel.Dark);

    [ProofFact("factory.autonomy-record.a-run-applies-the-lower-of-level-and-ceiling")]
    public void A_level_above_its_ceiling_applies_as_the_ceiling() =>
        Assert.Equal(AutonomyLevel.Factory, AutonomyLevels.Effective(AutonomyLevel.Dark, AutonomyLevel.Factory));

    [ProofFact("factory.autonomy-record.a-pulled-level-applies-only-when-lower-and-later")]
    public void A_higher_level_pulled_in_is_kept_as_the_other_devices_and_never_applied() =>
        new AutonomyReplicasTests().A_higher_level_pulled_in_is_kept_as_the_other_devices_and_never_applied();

    [ProofFact("factory.autonomy-record.a-raise-lands-only-where-it-was-asked-from")]
    public Task Clearing_the_protected_paths_while_windows_hello_asks_keeps_the_raise_from_landing() =>
        new FactoryAutonomyTests().Clearing_the_protected_paths_while_windows_hello_asks_keeps_the_raise_from_landing();

    [ProofFact("factory.autonomy-record.a-pulled-level-applies-only-when-lower-and-later")]
    public void A_lower_set_before_this_devices_raise_does_not_apply() =>
        new AutonomyReplicasTests().A_lower_set_before_this_devices_raise_does_not_apply();
}
