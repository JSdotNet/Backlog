using JSdotNet.Domain.Testing;

namespace Backlog.Infrastructure.GitHub.UnitTests.Rules;

/// <summary>
/// The proving tests for the Repository Registry's evidence-source invariants
/// (<c>.devbook/domain/repositories/domain.invariants.md#repository-registry</c>, local ADR 0079):
/// each runs with its rule on and again knocked out, and passes only when the knockout turns it
/// red. Each proof is the test the chapter already names, run on a fresh instance of its own
/// class, so the proof is that very test going red without the rule.
/// </summary>
public sealed class EvidenceSourceRuleProofs
{
    [ProofFact("repositories.repository-registry.evidence-source-is-one-git-would-take")]
    public void A_ref_or_a_folder_git_would_not_take_is_refused_and_nothing_saved()
    {
        Run(test => test.A_ref_or_prefix_git_would_not_take_is_refused_and_nothing_saved("evidence main", null));
        Run(test => test.A_ref_or_prefix_git_would_not_take_is_refused_and_nothing_saved("evidence/main", "../outside"));
    }

    [ProofFact("repositories.repository-registry.other-edits-keep-the-evidence-source")]
    public void Every_other_registry_edit_keeps_the_evidence_source() =>
        Run(test => test.Every_other_mutator_keeps_the_source());

    private static void Run(Action<EvidenceSourceSettingsTests> test)
    {
        using var tests = new EvidenceSourceSettingsTests();
        test(tests);
    }
}
