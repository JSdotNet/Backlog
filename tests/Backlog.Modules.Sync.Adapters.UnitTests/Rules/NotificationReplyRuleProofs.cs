using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.SharedKernel;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests.Rules;

/// <summary>
/// The proofs of the two Notifications reply rules the owner's exchange,
/// <see cref="NotificationSyncSession"/>, declares (local ADR 0079 §4): each run with its rule on
/// and again knocked out, passing only when the knockout turns it red. The id is the invariant
/// chapter's <c>rule:</c> in <c>.devbook/domain/notifications/domain.invariants.md</c>. Each proof
/// is the test the chapter already names, run on a fresh instance of its own class, because that
/// class drives the exchange over a scripted wire and the rule is only honestly seen in what
/// reaches the owner's gate.
/// </summary>
public sealed class NotificationReplyRuleProofs
{
    [ProofFact("notifications.reply.comes-from-the-same-owner")]
    public Task A_reply_stamped_with_another_owner_is_rejected_and_never_reaches_the_gate() =>
        new NotificationSyncTests().A_reply_stamped_with_another_owner_is_rejected_and_never_reaches_the_gate();

    [ProofFact("notifications.reply.comes-from-a-device-paired-now")]
    public Task A_reply_from_a_revoked_device_is_rejected_and_the_question_can_be_answered_again() =>
        new NotificationSyncTests().A_reply_from_a_device_not_paired_now_is_rejected_and_the_question_can_be_answered_again(DeviceStanding.Revoked);
}

/// <summary>
/// The coverage gate (local ADR 0079 §4) for the Notifications rules the Sync adapters declare.
/// Scoped to the Notifications context's rules, so a rule of another context brings its own gate.
/// </summary>
public sealed class NotificationReplyRulesAreProved() : RuleCoverageGate(typeof(NotificationSyncSession).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        rule.Id.StartsWith("notifications.", StringComparison.Ordinal);
}
