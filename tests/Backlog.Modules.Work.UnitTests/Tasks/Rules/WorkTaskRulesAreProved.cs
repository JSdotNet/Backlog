using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks.DomainModels;
using TaskChain = Backlog.UI.Components.Tasks.TaskChain;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.Tasks.UnitTests.Rules;

// The coverage gates (local ADR 0079 §4): each fails while a rule its assembly declares has
// no [ProofFact] in this project. The Work task rules live in three assemblies — the
// aggregate's, the published Abstractions the parser and AgendaTime sit in, and the
// Components library whose TaskChain works out readiness — so there is one gate per assembly.

/// <summary>Every rule of the Work module — <see cref="TaskItem"/>'s, its value objects' and its text save's — is proved.</summary>
public sealed class WorkTaskRulesAreProved() : RuleCoverageGate(typeof(TaskItem).Assembly);

/// <summary>Every rule the Work Abstractions declare — <see cref="AgendaTime"/>'s and <see cref="EntryTextParser"/>'s — is proved.</summary>
public sealed class WorkAbstractionsRulesAreProved() : RuleCoverageGate(typeof(AgendaTime).Assembly);

/// <summary>Every readiness rule <see cref="TaskChain"/> declares is proved.</summary>
public sealed class TaskChainRulesAreProved() : RuleCoverageGate(typeof(TaskChain).Assembly);
