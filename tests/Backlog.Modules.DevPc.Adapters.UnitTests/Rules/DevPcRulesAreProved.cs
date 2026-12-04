using Backlog.Modules.DevPc.Adapters.FileSystem;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Rules;

// The coverage gates (local ADR 0079 §4): each fails while a rule its assembly declares has
// no [ProofFact] in this project. The Dev PC Management rules live in two assemblies — the
// Abstractions, where the per-PC folder is adopted, and the adapters, whose registry lists
// the machines.

/// <summary>Every rule the Dev PC Abstractions declare — <see cref="DevToolConfiguration"/>'s — is proved.</summary>
public sealed class DevPcAbstractionsRulesAreProved() : RuleCoverageGate(typeof(DevToolConfiguration).Assembly);

/// <summary>Every rule the Dev PC adapters declare — <see cref="SessionMachineRegistry"/>'s — is proved.</summary>
public sealed class DevPcAdaptersRulesAreProved() : RuleCoverageGate(typeof(SessionMachineRegistry).Assembly);
