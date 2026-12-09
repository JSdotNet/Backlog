using Backlog.Modules.Notifications.DomainModels;

using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Notifications.UnitTests.Rules;

// The coverage gate (local ADR 0079 §4): it fails while a rule the Notifications assembly
// declares has no [ProofFact] in this project.

/// <summary>Every rule of the Notifications module — <see cref="Notification"/>'s and its replies' — is proved.</summary>
public sealed class NotificationsRulesAreProved() : RuleCoverageGate(typeof(Notification).Assembly);
