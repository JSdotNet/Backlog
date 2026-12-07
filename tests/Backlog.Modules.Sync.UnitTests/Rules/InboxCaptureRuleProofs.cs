using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features.CaptureInboxItem;
using Backlog.Modules.Sync.Services;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.UnitTests.Rules;

/// <summary>
/// The proof of the Inbox rule the Sync module's capture handler declares (local ADR 0079 §4):
/// run with the rule on and again knocked out, it passes only when the knockout turns it red.
/// The id is the invariant chapter's <c>rule:</c> in <c>.devbook/domain/inbox/domain.invariants.md</c>.
/// </summary>
public sealed class InboxCaptureRuleProofs
{
    private static readonly OwnerScope Phone = new(OwnerId.New(), DeviceId.New());

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemoryAttachmentStore _store = new();
    private readonly InMemoryTaskReplica _replica = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [ProofFact("inbox.item.resent-capture-is-the-same-capture")]
    public async Task A_capture_sent_again_with_its_id_is_answered_as_stored_and_nothing_is_written()
    {
        var id = Guid.CreateVersion7();
        Assert.IsType<Ok<CaptureOutcome>>((await Capture(new CaptureInboxItemCommand(Phone, "Call the dentist", "phone", Id: id))).Value);
        var stored = (await _replica.Find(Phone.OwnerId, id, Cancellation))!.Change;
        _clock.Advance(TimeSpan.FromMinutes(5));

        var resent = Assert.IsType<Ok<CaptureOutcome>>(
            (await Capture(new CaptureInboxItemCommand(Phone, "Call the dentist!", "phone", Id: id))).Value).Value;

        Assert.False(resent.Created);
        Assert.Equal("Call the dentist", resent.Item.Title);
        Assert.Equal(stored, (await _replica.Find(Phone.OwnerId, id, Cancellation))!.Change);
    }

    private Task<Result<CaptureOutcome>> Capture(CaptureInboxItemCommand command) =>
        new CaptureInboxItemCommandHandler(_replica, _store, _clock).Handle(command, Cancellation);
}

/// <summary>
/// The coverage gate (local ADR 0079 §4) for the Inbox rule the Sync module declares, scoped to
/// the Inbox context's rules beside <see cref="SyncModuleRulesAreProved"/>.
/// </summary>
public sealed class InboxCaptureRulesAreProved() : RuleCoverageGate(typeof(CaptureInboxItemCommandHandler).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        rule.Id.StartsWith("inbox.", StringComparison.Ordinal);
}
