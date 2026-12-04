using Backlog.Modules.Sync.DomainModels;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sync.UnitTests.Rules;

/// <summary>
/// The coverage gate (local ADR 0079 §4): it fails while a rule the Sync module declares has no
/// <c>[ProofFact]</c> in this project. Today those are the Capture context's rules, declared on
/// the handlers and the precedence that enforce them.
/// </summary>
public sealed class SyncModuleRulesAreProved() : RuleCoverageGate(typeof(TaskChangePrecedence).Assembly);
