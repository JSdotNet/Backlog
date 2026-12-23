using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Notifications.UnitTests.Rules;

// The coverage gate (local ADR 0079 §4): it fails while a rule the Notifications assembly
// declares has no [ProofFact] in this project.

/// <summary>Every rule of the Notifications module — <see cref="Notification"/>'s and its replies' — is proved.</summary>
public sealed class NotificationsRulesAreProved() : RuleCoverageGate(typeof(Notification).Assembly);

/// <summary>Every rule Notifications.Contracts declares is proved, and so is every <c>RuleAdapter</c> its
/// published commands ask those rules through.</summary>
public sealed class NotificationsContractsRulesAreProved()
    : RuleCoverageGate(typeof(NotificationDraft).Assembly, typeof(NotificationDraft).Assembly);
