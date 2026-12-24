using Backlog.Modules.Factory.Checking;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Factory.UnitTests.Rules;

/// <summary>The coverage gate (local ADR 0079 §4): it fails while a rule the Factory assembly
/// declares has no <c>[ProofFact]</c> in this project.</summary>
public sealed class FactoryRulesAreProved() : RuleCoverageGate(typeof(FactoryChecker).Assembly);
