using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// One answer delivery as the Manager is given it (local ADR 0094 §9): the waiting
/// question's id, the session that asked, the question and the accepted answer. The wait
/// route and the delivery tools both answer with it.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-a-delivery-carries-only-the-stored-question-and-the-accepted-answer</remarks>
/// <param name="Kind">Always <c>delivery</c>, so one wait answer tells a delivery from a
/// session request.</param>
/// <param name="Id">The waiting question's id, which <c>claim_delivery</c> and
/// <c>mark_delivery</c> take.</param>
/// <param name="SessionId">The session that asked, by its canonical transcript id.</param>
/// <param name="DesktopSessionId">The Claude desktop app's id for that session — the id
/// <c>send_message</c> takes — while the desktop app holds it open; null means there is
/// nobody to send the answer to.</param>
/// <param name="Question">The question as the session asked it; several, numbered one per line.</param>
/// <param name="Answer">The accepted answer; several, numbered one per line.</param>
/// <param name="State"><c>pending</c>, <c>claimed</c> or <c>delivered</c>, as it reads now:
/// a claim whose lease ran out reads <c>pending</c>.</param>
/// <param name="ClaimedBy">The dispatcher holding it, while claimed.</param>
/// <param name="LeaseEndsAt">When the claim runs out, while claimed.</param>
/// <param name="AnsweredAt">When the answer was accepted.</param>
/// <param name="QuestionKind"><c>dialog</c> or <c>prose</c>: a dialog's session is mid-turn on
/// it, so a host that queues the message ends that turn first (local ADR 0094 §9).</param>
public sealed record AnswerDeliveryPayload(
    string Kind,
    Guid Id,
    string SessionId,
    string? DesktopSessionId,
    string Question,
    string Answer,
    string State,
    string? ClaimedBy,
    DateTimeOffset? LeaseEndsAt,
    DateTimeOffset? AnsweredAt,
    string QuestionKind)
{
    /// <summary>The <see cref="Kind"/> every delivery carries.</summary>
    public const string DeliveryKind = "delivery";

    /// <summary>The delivery of <paramref name="question"/> as it reads at <paramref name="now"/>.</summary>
    public static AnswerDeliveryPayload From(WaitingQuestion question, SessionTarget? target, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);

        var state = question.DeliveryAt(now);
        var claimed = state == AnswerDeliveryState.Claimed;
        var (asked, answer) = WaitingQuestions.DeliveryText(question);

        return new AnswerDeliveryPayload(
            DeliveryKind,
            question.Id,
            target?.SessionId ?? question.SessionId,
            target?.DesktopSessionId,
            asked,
            answer,
            state is { } known ? SessionRequestPayload.WireName(known) : "none",
            claimed ? question.DeliveryClaimedBy : null,
            claimed ? question.DeliveryLeaseEndsAt : null,
            question.EndedAt,
            question.Kind == WaitingQuestionKind.Dialog ? "dialog" : "prose");
    }
}

/// <summary>What <c>claim_delivery</c> answered.</summary>
/// <param name="Claimed">Whether this dispatcher now holds the delivery under the
/// 2-minute lease. False when another holds it or it was delivered already.</param>
/// <param name="Refusal">Why it was not claimed, or null.</param>
/// <param name="Delivery">The delivery as it now stands.</param>
public sealed record DeliveryClaimPayload(bool Claimed, string? Refusal, AnswerDeliveryPayload Delivery);

/// <summary>What <c>mark_delivery</c> answered.</summary>
/// <param name="Outcome"><c>delivered</c> or <c>released</c>, as asked.</param>
/// <param name="Marked">Whether the delivery moved. False when this dispatcher does not
/// hold the claim.</param>
/// <param name="Refusal">Why it did not move, or null.</param>
/// <param name="Delivery">The delivery as it now stands.</param>
public sealed record DeliveryMarkPayload(string Outcome, bool Marked, string? Refusal, AnswerDeliveryPayload Delivery);

/// <summary>What <c>list_deliveries</c> answered: the deliveries not yet delivered, oldest
/// answer first.</summary>
/// <param name="State">The state the list was narrowed to, or null for both.</param>
public sealed record DeliveriesPayload(string? State, int Count, IReadOnlyList<AnswerDeliveryPayload> Deliveries);
