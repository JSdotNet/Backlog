using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.UI.Tasks;
using TaskChain = Backlog.UI.Components.Tasks.TaskChain;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.UnitTests.Tasks.Rules;

// The coverage gates (local ADR 0079 §4): each fails while a rule its assembly declares has
// no [ProofFact] in this project. The Work rules live in three assemblies — the
// aggregates' (tasks, goals and impediments), the published Contracts the parser,
// AgendaTime and the Stand-up Reading sit in, and the Components library whose TaskChain
// works out readiness — so there is one gate per assembly, and the goal and impediment
// proofs under Goals/Rules/ answer to the first two.

/// <summary>Every rule of the Work module — <see cref="TaskItem"/>'s, its value objects' and its text save's, and the goals' and impediments' — is proved.</summary>
public sealed class WorkTaskRulesAreProved() : RuleCoverageGate(typeof(TaskItem).Assembly);

/// <summary>
/// Every rule the Work Contracts declare — <see cref="AgendaTime"/>'s, <see cref="EntryTextParser"/>'s and the Stand-up Reading's — is proved,
/// and so is every <c>RuleAdapter</c> the published commands and the Work UI's forms ask those rules through.
/// </summary>
public sealed class WorkContractsRulesAreProved()
    : RuleCoverageGate(typeof(AgendaTime).Assembly, typeof(AgendaTime).Assembly, typeof(PlannedHoursForm).Assembly);

/// <summary>Every readiness rule <see cref="TaskChain"/> declares is proved.</summary>
public sealed class TaskChainRulesAreProved() : RuleCoverageGate(typeof(TaskChain).Assembly);
