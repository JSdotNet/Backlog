using Backlog.Modules.Notifications.Adapters.Sync;
using Backlog.Modules.Notifications.Adapters.UnitTests.Sync;

using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Notifications.Adapters.UnitTests.Rules;

/// <summary>
/// The proof of the Notifications reply rule the owner's half of the exchange,
/// <see cref="NotificationReplication"/>, declares (local ADR 0085 §11, local ADR 0079 §4): run with
/// its rule on and again knocked out, passing only when the knockout turns it red. The id is the
/// invariant chapter's <c>rule:</c> in <c>.devbook/domain/notifications/domain.invariants.md</c>.
/// </summary>
public sealed class NotificationReplicationRuleProofs
{
    [ProofFact("notifications.reply.comes-from-the-same-owner")]
    public void A_reply_stamped_with_another_owner_is_refused_as_a_foreign_owner() =>
        new NotificationSyncReplicationTests().A_reply_stamped_with_another_owner_is_refused_as_a_foreign_owner();
}

/// <summary>
/// The coverage gate (local ADR 0079 §4) for the Notifications rules the Notifications adapters
/// declare, scoped to the context's own rule ids.
/// </summary>
public sealed class NotificationReplicationRulesAreProved() : RuleCoverageGate(typeof(NotificationReplication).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        rule.Id.StartsWith("notifications.", StringComparison.Ordinal);
}
