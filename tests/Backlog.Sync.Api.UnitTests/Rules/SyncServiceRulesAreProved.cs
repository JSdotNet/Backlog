using Backlog.Sync.Api.Endpoints;
using JSdotNet.Domain.Testing;

namespace Backlog.Sync.Api.UnitTests.Rules;

/// <summary>
/// The coverage gate (local ADR 0079 §4): it fails while a rule the sync service declares at its
/// edge has no <c>[ProofFact]</c> in this project.
/// </summary>
public sealed class SyncServiceRulesAreProved() : RuleCoverageGate(typeof(SyncResults).Assembly);
