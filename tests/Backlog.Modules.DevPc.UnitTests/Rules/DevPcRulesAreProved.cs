using JSdotNet.Domain.Testing;

namespace Backlog.Modules.DevPc.UnitTests.Rules;

// The coverage gate (local ADR 0079 §4): it fails while a rule its assembly declares has no
// [ProofFact] in this project. The Dev PC Management rules live in the Contracts, where the
// per-PC folder is adopted; the module declares none, so it needs no gate.

/// <summary>Every rule the Dev PC Contracts declare — <see cref="DevToolConfiguration"/>'s — is proved.</summary>
public sealed class DevPcContractsRulesAreProved() : RuleCoverageGate(typeof(DevToolConfiguration).Assembly);
