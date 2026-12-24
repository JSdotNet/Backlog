using Backlog.Modules.Factory.UnitTests.FileSystem;
using Backlog.Modules.Factory.UnitTests.Shipping;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Factory.UnitTests.Rules;

/// <summary>
/// One proving test per repository pause rule (local ADR 0079 §4). Each <c>[ProofFact]</c> runs as written
/// and again with its rule knocked out, where it has to fail on an assertion. The id is the
/// invariant chapter's <c>rule:</c> in <c>.devbook/domain/factory/domain.invariants.md#repository-pause</c>.
/// </summary>
public sealed class RepositoryPauseRuleProofs
{
    [ProofFact("factory.repository-pause.a-red-target-goes-beneath-a-failures-pause")]
    public Task A_red_target_never_replaces_a_failures_pause() =>
        new MergeQueueTests().A_red_target_never_replaces_a_failures_pause_so_a_green_target_does_not_lift_it();

    [ProofFact("factory.repository-pause.a-pause-lifts-only-for-its-own-cause")]
    public void Resume_lifts_only_the_cause_asked_for()
    {
        using var tests = new MergeQueueAdapterTests();

        tests.A_failures_pause_keeps_a_red_targets_beneath_it_and_resume_lifts_only_the_cause_asked_for();
    }
}
