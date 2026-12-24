using Backlog.Modules.Sync.Domain;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sync.UnitTests.Rules;

/// <summary>
/// The coverage gate (local ADR 0079 §4): it fails while a rule the Sync module declares has no
/// <c>[ProofFact]</c> in this project: the Capture context's rules and the Sync context's own,
/// declared on the handlers, value objects and precedences that enforce them, and for every
/// <c>RuleAdapter</c> its commands ask them through.
/// </summary>
public sealed class SyncModuleRulesAreProved() : RuleCoverageGate(typeof(TaskChangePrecedence).Assembly, typeof(TaskChangePrecedence).Assembly);
