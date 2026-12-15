using Backlog.Modules.Repositories.Abstractions.Environments;
using Backlog.Modules.Repositories.Services;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Repositories.UnitTests.Rules;

// The coverage gate (local ADR 0079 §4): it fails while a rule the Repositories module declares
// has no [ProofFact] in this project.

/// <summary>Every rule the Repositories module declares — the environments' — is proved.</summary>
public sealed class RepositoriesModuleRulesAreProved() : RuleCoverageGate(typeof(Environments).Assembly);

/// <summary>
/// The proving test for the environment invariant a rule enforces
/// (<c>.devbook/domain/repositories/domain.invariants.md#repository-registry</c>, local ADR 0079):
/// it runs with the rule on and again knocked out, and passes only when the knockout turns it red.
/// It is the test the chapter already names, run on a fresh instance of its own class.
/// </summary>
public sealed class EnvironmentRuleProofs
{
    [ProofFact("repositories.repository-registry.an-environment-has-a-name-and-a-launch-link")]
    public void An_environment_without_a_name_or_an_openable_launch_link_is_not_added()
    {
        new EnvironmentsTests().An_environment_needs_a_name_and_a_launch_link_that_can_be_opened("", "https://x.example.com", LaunchLinkKind.Url);
        new EnvironmentsTests().An_environment_needs_a_name_and_a_launch_link_that_can_be_opened("Staging", "  ", LaunchLinkKind.Url);
        new EnvironmentsTests().An_environment_needs_a_name_and_a_launch_link_that_can_be_opened("Staging", "ftp://staging.example.com", LaunchLinkKind.Url);
    }
}
