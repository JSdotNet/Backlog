using JSdotNet.Domain.Testing;

namespace Backlog.Infrastructure.GitHub.UnitTests.Rules;

/// <summary>
/// The coverage gate (local ADR 0079 §4): fails while a rule the GitHub adapter declares —
/// <see cref="GitHubSettingsStore"/>'s and <see cref="GitHubSettings"/>' Repository Registry
/// rules — has no <c>[ProofFact]</c> in this project.
/// </summary>
public sealed class RepositoryRegistryRulesAreProved() : RuleCoverageGate(typeof(GitHubSettingsStore).Assembly);
