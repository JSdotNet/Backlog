using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.Rules;

// The coverage gates (local ADR 0079 §4): each fails while a rule its assembly declares has
// no [ProofFact] in this project. The Devbook rules live in two assemblies — the Abstractions,
// beside the Remark and Subject State records the stores keep, and the Adapters, whose graph
// builder holds the planning-field rules — so there is one gate per assembly. The two rules
// the sync sessions keep are gated in Backlog.Modules.Sync.Adapters.UnitTests.

/// <summary>Every Remark and Subject State rule the Devbook Abstractions declare is proved.</summary>
public sealed class DevbookAbstractionsRulesAreProved() : RuleCoverageGate(typeof(DevbookAnnotation).Assembly);

/// <summary>Every rule the Devbook Adapters declare — the graph builder's planning-field rules — is proved.</summary>
public sealed class DevbookAdaptersRulesAreProved() : RuleCoverageGate(typeof(DevbookAnnotationStore).Assembly);
