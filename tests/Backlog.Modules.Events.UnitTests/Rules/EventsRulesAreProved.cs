using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Events.UnitTests.Rules;

/// <summary>
/// The coverage gate (local ADR 0079 §4): fails while a rule the Events module declares — the
/// Knowledge Event's, its value objects', the Event Series', the Attachment Request's and the
/// Harvest Task Policy's — has no <c>[ProofFact]</c> in this project.
/// </summary>
public sealed class EventsRulesAreProved() : RuleCoverageGate(typeof(KnowledgeEvent).Assembly);

/// <summary>Every rule Events.Contracts declares is proved, and so is every <c>RuleAdapter</c> its
/// published commands ask those rules through.</summary>
public sealed class EventsContractsRulesAreProved()
    : RuleCoverageGate(typeof(EventsErrors).Assembly, typeof(EventsErrors).Assembly);
