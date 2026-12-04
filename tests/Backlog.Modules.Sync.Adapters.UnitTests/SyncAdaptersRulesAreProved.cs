using Backlog.Modules.Sync.Adapters.Annotations;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The coverage gate (local ADR 0079 §4) over the Sync adapters: fails while a rule the
/// assembly declares has no <c>[ProofFact]</c> in this project. Today those are the two
/// Devbook rules only the sync sessions keep — a remark or a state the service would refuse
/// stays on this device — proved beside the sessions' own tests.
/// </summary>
public sealed class SyncAdaptersRulesAreProved() : RuleCoverageGate(typeof(AnnotationSyncSession).Assembly);
