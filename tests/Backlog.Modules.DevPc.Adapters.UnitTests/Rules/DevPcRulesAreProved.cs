using JSdotNet.Domain.Testing;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Rules;

// The coverage gate (local ADR 0079 §4): it fails while a rule its assembly declares has no
// [ProofFact] in this project. The Dev PC Management rules live in the Abstractions, where the
// per-PC folder is adopted; the adapters declare none, so they need no gate.

/// <summary>Every rule the Dev PC Abstractions declare — <see cref="DevToolConfiguration"/>'s — is proved.</summary>
public sealed class DevPcAbstractionsRulesAreProved() : RuleCoverageGate(typeof(DevToolConfiguration).Assembly);
