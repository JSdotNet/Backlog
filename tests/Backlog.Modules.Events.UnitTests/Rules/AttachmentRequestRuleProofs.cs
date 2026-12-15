using Backlog.Modules.Events.DomainModels;
using Backlog.Modules.Events.DomainModels.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Events.UnitTests.Rules;

/// <summary>
/// The proving test of <see cref="AttachmentRequestRules"/> (local ADR 0079 §4): its id is the
/// <c>rule:</c> of
/// <c>.devbook/domain/events/domain.invariants.md#invariant-a-request-names-one-event-and-one-talk-note</c>.
/// </summary>
public sealed class AttachmentRequestRuleProofs
{
    [ProofFact("events.attachment-request.names-one-event-and-one-note")]
    public void A_request_without_an_event_is_refused()
    {
        var result = AttachmentRequest.Create(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), "Keynote");

        Assert.True(result is Error { Code: "events.attachment-request.names-one-event-and-one-note" } or Failure { Error: { Code: "events.attachment-request.names-one-event-and-one-note" } });
    }
}
