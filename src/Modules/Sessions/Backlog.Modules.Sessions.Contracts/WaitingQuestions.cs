using JSdotNet.Domain.Entities;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Contracts;

/// <summary>How a session asked (<c>.devbook/domain/sessions/domain.md#waiting-question</c>).</summary>
public enum WaitingQuestionKind
{
    /// <summary>A question dialog (<c>AskUserQuestion</c>) of one to four questions,
    /// known by its tool use id.</summary>
    Dialog,

    /// <summary>One question written in prose at the end of a turn.</summary>
    Prose
}

/// <summary>Where a <see cref="WaitingQuestion"/> was sent when it was asked, from the
/// person's presence at that moment (local ADR 0094 §8). Set once, never changed.</summary>
public enum WaitingQuestionRoute
{
    /// <summary>The person was at the keyboard: the question stays in the session and is
    /// published only once the notify delay passes.</summary>
    Session,

    /// <summary>The person was away: the question is published at once.</summary>
    Backlog
}

/// <summary>Where a <see cref="WaitingQuestion"/> stands
/// (<c>.devbook/domain/sessions/domain.md#waiting-question</c>).</summary>
public enum WaitingQuestionState
{
    /// <summary>Nothing published yet; it waits for its escalate at.</summary>
    InSession,

    /// <summary>Published, one notification per question.</summary>
    Notified,

    /// <summary>Answered in the session, or every one of its notifications has an
    /// accepted answer. Final.</summary>
    Answered,

    /// <summary>The session ended, or a caller withdrew it timed out. Final.</summary>
    Closed
}

/// <summary>Where the answer to a <see cref="WaitingQuestion"/> stands on its way to the
/// session through the Manager. A lapsed claim reads as Pending again.</summary>
public enum AnswerDeliveryState
{
    /// <summary>Waiting for the Manager to claim it.</summary>
    Pending,

    /// <summary>The Manager holds it under a two-minute lease.</summary>
    Claimed,

    /// <summary>The Manager sent the answer to the session.</summary>
    Delivered
}

/// <summary>Why a <see cref="WaitingQuestion"/> was closed (local ADR 0094 §8).</summary>
public enum WaitingQuestionCloseReason
{
    /// <summary>The person answered in the session; the answers are kept and shown on
    /// every viewer of its notifications.</summary>
    AnsweredInSession,

    /// <summary>The caller stopped waiting. The current hook never sends it, since the
    /// dialog always opens (local ADR 0094 §8).</summary>
    TimedOut,

    /// <summary>The session ended.</summary>
    SessionEnded
}

/// <summary>One option a dialog question offers, as <c>AskUserQuestion</c> shapes it.</summary>
/// <param name="Label">What the person picks.</param>
/// <param name="Description">What picking it means, or null.</param>
public sealed record RelayOption(string Label, string? Description = null);

/// <summary>
/// One question a session asked, in the dialog's shape: a short header, the question, and
/// its options. A question without options — every prose question — takes an open answer
/// only.
/// </summary>
/// <param name="Question">The question as the session wrote it.</param>
/// <param name="Header">The dialog's short header, or null.</param>
/// <param name="Options">The options, empty for an open question.</param>
/// <param name="MultiSelect">Whether several options may be picked.</param>
public sealed record RelayQuestion(
    string Question,
    string? Header = null,
    IReadOnlyList<RelayOption>? Options = null,
    bool MultiSelect = false)
{
    /// <summary>The options, never null.</summary>
    public IReadOnlyList<RelayOption> Choices => Options ?? [];

    /// <summary>Whether the question takes an open answer only.</summary>
    public bool IsOpenOnly => Choices.Count == 0;

    /// <summary>A prose question: one free-text question with no options.</summary>
    public static RelayQuestion Prose(string question) => new(question);

    public bool Equals(RelayQuestion? other) =>
        other is not null
        && string.Equals(Question, other.Question, StringComparison.Ordinal)
        && string.Equals(Header, other.Header, StringComparison.Ordinal)
        && MultiSelect == other.MultiSelect
        && Choices.SequenceEqual(other.Choices);

    public override int GetHashCode() => HashCode.Combine(Question, Header, MultiSelect, Choices.Count);
}

/// <summary>
/// The answer one question got: the labels of the options picked, or the open text — the
/// dialog's "Other". Wherever it was given, it reads the same.
/// </summary>
/// <param name="Choices">The labels of the options picked; empty for an open answer.</param>
/// <param name="Text">The open answer, or null.</param>
public sealed record RelayAnswer(IReadOnlyList<string> Choices, string? Text = null)
{
    /// <summary>The device the person answered on, as the sync service authenticated it —
    /// this desktop's installation identity for an answer given here — or null for an answer
    /// given in the session. Not part of what the answer says, so not compared.</summary>
    public Guid? FromDeviceId { get; init; }

    /// <summary>An open answer.</summary>
    public static RelayAnswer Open(string text) => new([], text);

    /// <summary>The answer as one line: the picked labels joined, or the text.</summary>
    public string Display =>
        Choices.Count > 0 ? string.Join(", ", Choices) : (Text ?? string.Empty).Trim();

    public bool Equals(RelayAnswer? other) =>
        other is not null
        && string.Equals(Text, other.Text, StringComparison.Ordinal)
        && Choices.SequenceEqual(other.Choices, StringComparer.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Text, Choices.Count);
}

/// <summary>
/// One question a session asked the person and is waiting on — the record of the Sessions
/// context's Question Relay (<c>.devbook/domain/sessions/domain.md#waiting-question</c>,
/// local ADR 0094 §8). The relay owns the waiting and the route; Notifications owns the
/// notifications it publishes, one per question, in <see cref="NotificationIds"/>.
/// </summary>
/// <param name="Id">The question's own id, and the source key of its notifications.</param>
/// <param name="SessionId">The session that asked.</param>
/// <param name="ToolUseId">The dialog's tool use id; null for a prose question.</param>
/// <param name="Kind">Dialog or prose.</param>
/// <param name="Route">Where it was sent when asked.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Questions">The questions, one to four.</param>
/// <param name="NotificationIds">One per question, in order, once Notified; else empty.</param>
/// <param name="Answers">One per question, in order, null while that one is unanswered.</param>
/// <param name="AskedAt">When it was registered.</param>
/// <param name="EscalateAt">When it becomes a notification if still InSession.</param>
/// <param name="Delivery">The delivery's state, once its answer must reach the session
/// through the Manager; null otherwise.</param>
/// <param name="CloseReason">Why it was closed, once closed or answered in the session.</param>
/// <param name="EndedAt">When it was answered or closed.</param>
public sealed record WaitingQuestion(
    Guid Id,
    string SessionId,
    string? ToolUseId,
    WaitingQuestionKind Kind,
    WaitingQuestionRoute Route,
    WaitingQuestionState State,
    IReadOnlyList<RelayQuestion> Questions,
    IReadOnlyList<Guid> NotificationIds,
    IReadOnlyList<RelayAnswer?> Answers,
    DateTimeOffset AskedAt,
    DateTimeOffset EscalateAt,
    AnswerDeliveryState? Delivery,
    WaitingQuestionCloseReason? CloseReason,
    DateTimeOffset? EndedAt) : IEntity<Guid>
{
    /// <summary>When it would have escalated with no project manager's hold, while such a hold
    /// moves <see cref="EscalateAt"/> out; null when none does, and once a publish claimed or
    /// postponed it.</summary>
    /// <remarks>Rule: local ADR 0094 §17</remarks>
    public DateTimeOffset? EscalateAtUnheld { get; init; }

    /// <summary>The dispatcher that last claimed its delivery — the holder while Claimed,
    /// the sender once Delivered; null while none has, and after a release.</summary>
    public string? DeliveryClaimedBy { get; init; }

    /// <summary>When the claim on its delivery runs out, while Claimed. On a Pending
    /// delivery a dispatcher released, when the wait route offers it again; null otherwise.</summary>
    public DateTimeOffset? DeliveryLeaseEndsAt { get; init; }

    /// <summary>Its delivery's state at <paramref name="now"/>: a Claimed delivery whose
    /// lease has run out reads as Pending again.</summary>
    public AnswerDeliveryState? DeliveryAt(DateTimeOffset now) =>
        Delivery == AnswerDeliveryState.Claimed && (DeliveryLeaseEndsAt is not { } end || end <= now)
            ? AnswerDeliveryState.Pending
            : Delivery;

    /// <summary>Whether the wait route offers its delivery at <paramref name="now"/>: it
    /// reads as Pending and no release holds it back.</summary>
    public bool DeliveryIsDueAt(DateTimeOffset now) =>
        DeliveryAt(now) == AnswerDeliveryState.Pending
        && (Delivery == AnswerDeliveryState.Claimed || DeliveryLeaseEndsAt is not { } heldUntil || heldUntil <= now);

    /// <summary>Whether it is still waiting: InSession or Notified.</summary>
    public bool IsOpen => State is WaitingQuestionState.InSession or WaitingQuestionState.Notified;

    /// <summary>Whether its notify delay has passed while it is still InSession.</summary>
    public bool IsDueAt(DateTimeOffset now) => State == WaitingQuestionState.InSession && EscalateAt <= now;

    /// <summary>Whether its delivery is still to be sent: Pending or Claimed. Such a
    /// delivery is withdrawn when the person answers in the session or the session ends.</summary>
    public bool HasUnsentDelivery => Delivery is AnswerDeliveryState.Pending or AnswerDeliveryState.Claimed;

    public bool Equals(WaitingQuestion? other) =>
        other is not null
        && Id == other.Id
        && string.Equals(SessionId, other.SessionId, StringComparison.Ordinal)
        && string.Equals(ToolUseId, other.ToolUseId, StringComparison.Ordinal)
        && Kind == other.Kind
        && Route == other.Route
        && State == other.State
        && Questions.SequenceEqual(other.Questions)
        && NotificationIds.SequenceEqual(other.NotificationIds)
        && Answers.SequenceEqual(other.Answers)
        && AskedAt == other.AskedAt
        && EscalateAt == other.EscalateAt
        && EscalateAtUnheld == other.EscalateAtUnheld
        && Delivery == other.Delivery
        && string.Equals(DeliveryClaimedBy, other.DeliveryClaimedBy, StringComparison.Ordinal)
        && DeliveryLeaseEndsAt == other.DeliveryLeaseEndsAt
        && CloseReason == other.CloseReason
        && EndedAt == other.EndedAt;

    public override int GetHashCode() => Id.GetHashCode();
}

/// <summary>What one operation on a waiting question did: the question as it now stands,
/// or the reason it was refused and the question as it was.</summary>
public sealed record WaitingQuestionOutcome(WaitingQuestion? Question, string? Refusal)
{
    public bool Succeeded => Refusal is null;

    public static WaitingQuestionOutcome Done(WaitingQuestion question) => new(question, null);

    public static WaitingQuestionOutcome Refused(WaitingQuestion? question, string refusal) => new(question, refusal);
}

/// <summary>
/// The Waiting Question's states and transitions (local ADR 0094 §8), as pure functions of
/// the question and the clock. The store applies them inside one write.
/// <code>
/// [new] → InSession → Notified (published: at once when away, else at escalate)
/// InSession or Notified → Answered, or → Closed (timed out, or the session ended)
/// </code>
/// Answered and Closed are final; a Notified question never returns to InSession.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#waiting-question</remarks>
public static class WaitingQuestions
{
    /// <summary>
    /// A session that would read Running or Stalled reads Waiting while it holds a Waiting
    /// Question in InSession or Notified, and a Finished session never reads Waiting
    /// (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079). The
    /// effect is that reading, in <see cref="StateWith"/>.
    /// </summary>
    public static readonly Effect AnOpenWaitingQuestionMakesALiveSessionWaiting =
        Rule.Effect("sessions.session-log.an-open-waiting-question-makes-a-live-session-waiting");

    // The Question Relay's rules (.devbook/domain/sessions/domain.invariants.md
    // #question-relay, local ADR 0079). Each refusal keeps the wording it always had: the
    // relay, the delivery tools and the dispatch skill relay it as it is.

    /// <summary>A Waiting Question's route is set from the person's Presence when it is
    /// asked: away, it is routed to Backlog and due at once. The effect is that routing, in
    /// <see cref="Ask"/>; nothing else writes a route.</summary>
    public static readonly Effect PresencePicksTheRouteOnce =
        Rule.Effect("sessions.question-relay.presence-picks-the-route-once");

    /// <summary>Only an InSession question is published or postponed, so a Notified one
    /// never returns to InSession; asked in <see cref="Notify"/> and <see cref="Postpone"/>.</summary>
    public static readonly Guard<WaitingQuestionState> PresenceNeverTakesAQuestionBack =
        Rule.Guard<WaitingQuestionState>(
            "sessions.question-relay.presence-never-takes-a-question-back",
            state => state == WaitingQuestionState.InSession,
            state => $"The question is {state}, and only an InSession question is published.");

    /// <summary>A second ask for the same session and tool use answers the question already
    /// registered. The effect is the lookup in <see cref="DuplicateOf"/>.</summary>
    public static readonly Effect OneWaitingQuestionPerToolUse =
        Rule.Effect("sessions.question-relay.one-waiting-question-per-tool-use");

    /// <summary>An Answered or Closed question changes no further: <see cref="Close"/>
    /// refuses it, but for withdrawing an unsent delivery
    /// (<see cref="AnAnswerInTheSessionWithdrawsAnUndeliveredDelivery"/>).</summary>
    public static readonly Guard<WaitingQuestion> AnsweredAndClosedAreFinal =
        Rule.Guard<WaitingQuestion>(
            "sessions.question-relay.answered-and-closed-are-final",
            question => question.IsOpen,
            question => $"The question is {question.State}, which is final.");

    /// <summary>A question answered in the session moves to Answered with its answers and
    /// gets no delivery. The effect is that close, in <see cref="Close"/>.</summary>
    public static readonly Effect AnAnswerInTheSessionClosesTheQuestionEverywhere =
        Rule.Effect("sessions.question-relay.an-answer-in-the-session-closes-the-question-everywhere");

    /// <summary>A question answered in Backlog first, whose delivery is not yet sent, gets
    /// no message once the person answers it in the session or the session ends: the
    /// delivery is withdrawn and the question stays Answered with Backlog's answers. The
    /// effect is that withdrawal, in <see cref="Close"/>.</summary>
    public static readonly Effect AnAnswerInTheSessionWithdrawsAnUndeliveredDelivery =
        Rule.Effect("sessions.question-relay.an-answer-in-the-session-withdraws-an-undelivered-delivery");

    /// <summary>A delivery holds the question as the session asked it and the answer the
    /// owner accepted. The effect is that text, in <see cref="DeliveryText"/>.</summary>
    public static readonly Effect ADeliveryCarriesOnlyTheStoredQuestionAndTheAcceptedAnswer =
        Rule.Effect("sessions.question-relay.a-delivery-carries-only-the-stored-question-and-the-accepted-answer");

    /// <summary>A delivery is claimed only while it reads Pending, so one dispatcher holds
    /// it at a time; asked in <see cref="ClaimDelivery"/>.</summary>
    public static readonly Guard<AnswerDeliveryState?> OnlyOneManagerHoldsADelivery =
        Rule.Guard<AnswerDeliveryState?>(
            "sessions.question-relay.only-one-manager-holds-a-delivery",
            state => state == AnswerDeliveryState.Pending,
            state => state is null
                ? "The question has no delivery."
                : $"The delivery is {state}, and only a Pending delivery can be claimed.");

    /// <summary>A delivery is handed out only for a session the Claude desktop app holds
    /// open: one whose target names a desktop session. Asked by the dispatch wait route
    /// through <see cref="FirstDeliverable"/>.</summary>
    public static readonly Guard<SessionTarget> DeliveriesGoOnlyToASessionTheDesktopAppHoldsOpen =
        Rule.Guard<SessionTarget>(
            "sessions.question-relay.deliveries-go-only-to-a-session-the-desktop-app-holds-open",
            target => target.DesktopSessionId is not null,
            target => $"The Claude desktop app holds no open session for '{target.SessionId}'.");

    /// <summary>The most questions one dialog holds.</summary>
    public const int MaxQuestions = 4;

    /// <summary>The fewest options a dialog question with options offers.</summary>
    public const int MinOptions = 2;

    /// <summary>The most options a dialog question offers.</summary>
    public const int MaxOptions = 4;

    /// <summary>
    /// A new waiting question, InSession: a dialog when <paramref name="toolUseId"/> is
    /// given, else a prose question. Its route is <c>backlog</c> when the person is away
    /// — due at once — and <c>session</c> otherwise, due <paramref name="notifyAfter"/>
    /// from now. With <paramref name="projectManagerTick"/>, a project manager is checked in
    /// and the question is held from the person for that tick: due no sooner than
    /// <c>now + tick</c> (local ADR 0094 §17).
    /// </summary>
    /// <exception cref="ArgumentException">The questions are not one to four dialog
    /// questions, or one open question for prose.</exception>
    public static WaitingQuestion Ask(
        string sessionId,
        string? toolUseId,
        IReadOnlyList<RelayQuestion> questions,
        bool isAway,
        TimeSpan notifyAfter,
        DateTimeOffset now,
        TimeSpan? projectManagerTick = null)
    {
        ArgumentNullException.ThrowIfNull(questions);

        var session = Required(sessionId, nameof(sessionId));
        var toolUse = string.IsNullOrWhiteSpace(toolUseId) ? null : toolUseId.Trim();
        var kind = toolUse is null ? WaitingQuestionKind.Prose : WaitingQuestionKind.Dialog;

        if (Problem(kind, questions) is { } problem) throw new ArgumentException(problem, nameof(questions));
        if (notifyAfter < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(notifyAfter));

        var asked = new WaitingQuestion(
            Guid.NewGuid(),
            session,
            toolUse,
            kind,
            WaitingQuestionRoute.Session,
            WaitingQuestionState.InSession,
            [.. questions],
            NotificationIds: [],
            Answers: [.. questions.Select(_ => (RelayAnswer?)null)],
            AskedAt: now,
            EscalateAt: now + notifyAfter,
            Delivery: null,
            CloseReason: null,
            EndedAt: null);

        var routed = PresencePicksTheRouteOnce.Apply(asked, isAway, static (question, away) =>
            away ? question with { Route = WaitingQuestionRoute.Backlog, EscalateAt = question.AskedAt } : question);

        if (projectManagerTick is { } tick && tick > TimeSpan.Zero && routed.EscalateAt < now + tick)
        {
            routed = routed with { EscalateAt = now + tick, EscalateAtUnheld = routed.EscalateAt };
        }

        return routed;
    }

    /// <summary>
    /// Records a project manager's answer to question <paramref name="index"/> of a question
    /// Backlog still holds — InSession, published to nobody (local ADR 0094 §17). Once every
    /// question has one, the question is Answered and its answers become a Pending delivery, as
    /// an answer accepted in Backlog does (local ADR 0094 §9). Refused on any other state, once it
    /// is due to the person — the hold has ended — on an index it does not hold, and on a question
    /// already answered.
    /// </summary>
    public static WaitingQuestionOutcome AnswerHeld(
        WaitingQuestion question,
        int index,
        RelayAnswer answer,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);

        if (index < 0 || index >= question.Questions.Count)
            return WaitingQuestionOutcome.Refused(question, "The question holds no such part.");
        if (question.State != WaitingQuestionState.InSession)
            return WaitingQuestionOutcome.Refused(question, $"The question is {question.State}, and only a question Backlog still holds takes a project manager's answer here.");
        if (question.EscalateAt <= now)
            return WaitingQuestionOutcome.Refused(question, "The project manager's hold on the question has ended, and it has gone to the person.");
        if (question.Answers[index] is not null)
            return WaitingQuestionOutcome.Refused(question, "That question already has its answer.");

        var answers = question.Answers.ToArray();
        answers[index] = answer;

        var changed = question with { Answers = answers };

        if (answers.Any(given => given is null)) return WaitingQuestionOutcome.Done(changed);

        return WaitingQuestionOutcome.Done(changed with
        {
            State = WaitingQuestionState.Answered,
            EndedAt = now,
            Delivery = AnswerDeliveryState.Pending
        });
    }

    /// <summary>Why <paramref name="questions"/> cannot be asked as <paramref name="kind"/>,
    /// or null when they can.</summary>
    public static string? Problem(WaitingQuestionKind kind, IReadOnlyList<RelayQuestion>? questions)
    {
        if (questions is null || questions.Count == 0) return "A waiting question holds at least one question.";

        if (questions.Any(question => question is null || string.IsNullOrWhiteSpace(question.Question)))
            return "Every question has its text.";

        if (kind == WaitingQuestionKind.Prose)
        {
            return questions.Count == 1 && questions[0].IsOpenOnly
                ? null
                : "A prose question is one free-text question, without options.";
        }

        if (questions.Count > MaxQuestions) return $"A dialog holds one to {MaxQuestions} questions.";

        foreach (var question in questions)
        {
            var options = question.Choices;

            if (options.Count == 0) continue;

            if (options.Count is < MinOptions or > MaxOptions)
                return $"A dialog question offers {MinOptions} to {MaxOptions} options.";

            if (options.Any(option => option is null || string.IsNullOrWhiteSpace(option.Label)))
                return "Every option has a label.";

            if (options.Select(option => option.Label.Trim()).Distinct(StringComparer.Ordinal).Count() != options.Count)
                return "Every option of a question has its own label.";
        }

        return null;
    }

    /// <summary>The open question among <paramref name="held"/> — or any question, open or
    /// not — registered for the same session and tool use as <paramref name="candidate"/>,
    /// or null. A prose question has no tool use, so it is never a duplicate.</summary>
    public static WaitingQuestion? DuplicateOf(WaitingQuestion candidate, IEnumerable<WaitingQuestion> held)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(held);

        if (candidate.ToolUseId is null) return null;

        return OneWaitingQuestionPerToolUse.Apply((WaitingQuestion?)null, (candidate, held), static (_, ask) =>
            ask.held
                .Where(question =>
                    string.Equals(question.SessionId, ask.candidate.SessionId, StringComparison.Ordinal)
                    && string.Equals(question.ToolUseId, ask.candidate.ToolUseId, StringComparison.Ordinal))
                .OrderBy(question => question.AskedAt)
                .FirstOrDefault());
    }

    /// <summary>InSession → Notified, with one published notification per question.
    /// Refused on any other state, or when the ids do not match the questions.</summary>
    public static WaitingQuestionOutcome Notify(WaitingQuestion question, IReadOnlyList<Guid> notificationIds)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(notificationIds);

        var notInSessionVerdict = PresenceNeverTakesAQuestionBack.Enforce(question.State);
        if (notInSessionVerdict is Failure { Error: var firstNotInSession })
            return WaitingQuestionOutcome.Refused(question, firstNotInSession.Message);

        if (notificationIds.Count != question.Questions.Count)
            return WaitingQuestionOutcome.Refused(question, "A waiting question is published as one notification per question.");

        return WaitingQuestionOutcome.Done(question with
        {
            State = WaitingQuestionState.Notified,
            NotificationIds = [.. notificationIds]
        });
    }

    /// <summary>
    /// Records the accepted answer to the notification <paramref name="notificationId"/>.
    /// Once every question has one, the question is Answered and its answers become a
    /// Pending delivery: no hook holds the dialog, so every answer from Backlog reaches the
    /// session through the Manager (local ADR 0094 §9). A second answer to the same notification changes
    /// nothing, so a replayed answer is harmless.
    /// </summary>
    public static WaitingQuestionOutcome Answer(
        WaitingQuestion question,
        Guid notificationId,
        RelayAnswer answer,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);

        var index = IndexOf(question, notificationId);

        if (index < 0) return WaitingQuestionOutcome.Refused(question, "The notification is not one of this question's.");
        if (question.State != WaitingQuestionState.Notified)
            return WaitingQuestionOutcome.Refused(question, $"The question is {question.State}, and only a Notified question takes an answer from Backlog.");
        if (question.Answers[index] is not null)
            return WaitingQuestionOutcome.Refused(question, "That question already has its answer.");

        var answers = question.Answers.ToArray();
        answers[index] = answer;

        var changed = question with { Answers = answers };

        if (answers.Any(given => given is null)) return WaitingQuestionOutcome.Done(changed);

        return WaitingQuestionOutcome.Done(changed with
        {
            State = WaitingQuestionState.Answered,
            EndedAt = now,
            Delivery = AnswerDeliveryState.Pending
        });
    }

    /// <summary>
    /// Ends an open question with <paramref name="reason"/>. Answered in the session, it is
    /// Answered with <paramref name="answers"/> — one per question — and gets no delivery;
    /// timed out or session ended, it is Closed. On an Answered question whose delivery is
    /// not yet sent it withdraws the delivery and keeps Backlog's answers; every other close
    /// of an Answered or Closed question is refused.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-an-answer-in-the-session-withdraws-a-delivery-not-yet-sent</remarks>
    public static WaitingQuestionOutcome Close(
        WaitingQuestion question,
        WaitingQuestionCloseReason reason,
        IReadOnlyList<RelayAnswer>? answers,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (!Enum.IsDefined(reason)) throw new ArgumentOutOfRangeException(nameof(reason));

        // An answer in the session withdraws only a delivery no dispatcher holds: a claimed one is
        // being sent, and the message it sends is itself a prompt the hooks close with. The
        // session ending withdraws a claimed one too, since nobody can receive it.
        var withdraws = question.State == WaitingQuestionState.Answered && reason switch
        {
            WaitingQuestionCloseReason.AnsweredInSession => question.DeliveryAt(now) == AnswerDeliveryState.Pending,
            WaitingQuestionCloseReason.SessionEnded => question.HasUnsentDelivery,
            _ => false
        };

        if (withdraws)
        {
            var withdrawn = AnAnswerInTheSessionWithdrawsAnUndeliveredDelivery.Apply(question, reason, static (answered, _) =>
                answered with
                {
                    Delivery = null,
                    DeliveryClaimedBy = null,
                    DeliveryLeaseEndsAt = null
                });

            return WaitingQuestionOutcome.Done(withdrawn);
        }

        var finalVerdict = AnsweredAndClosedAreFinal.Enforce(question);
        if (finalVerdict is Failure { Error: var firstFinal })
            return WaitingQuestionOutcome.Refused(question, firstFinal.Message);

        if (reason == WaitingQuestionCloseReason.AnsweredInSession
            && (answers is null || answers.Count != question.Questions.Count || answers.Any(given => given is null)))
        {
            return WaitingQuestionOutcome.Refused(question, "An answer in the session gives one answer per question.");
        }

        var closed = question with
        {
            State = WaitingQuestionState.Closed,
            Delivery = null,
            CloseReason = reason,
            EndedAt = now
        };

        if (reason == WaitingQuestionCloseReason.AnsweredInSession)
        {
            closed = AnAnswerInTheSessionClosesTheQuestionEverywhere.Apply(closed, answers!, static (ended, given) =>
                ended with { State = WaitingQuestionState.Answered, Answers = [.. given] });
        }

        return WaitingQuestionOutcome.Done(closed);
    }

    /// <summary>
    /// Moves an InSession question's escalate at to <paramref name="until"/>: what a
    /// publish Notifications refused does, so the question waits in the session and is
    /// tried again once per notify delay rather than on every tick. Refused on any other
    /// state; the route is never changed.
    /// </summary>
    public static WaitingQuestionOutcome Postpone(WaitingQuestion question, DateTimeOffset until)
    {
        ArgumentNullException.ThrowIfNull(question);

        return PresenceNeverTakesAQuestionBack.Check(question.State)
            ? WaitingQuestionOutcome.Done(question with { EscalateAt = until, EscalateAtUnheld = null })
            : WaitingQuestionOutcome.Refused(question, $"The question is {question.State}, and only an InSession question waits to be published.");
    }

    /// <summary>
    /// Ends a project manager's hold on a question: its escalate at goes back to when it would have
    /// escalated unheld, so one asked while away is due now and one asked at the keyboard keeps its
    /// notify delay. The route is never changed. Refused unless such a hold still runs at
    /// <paramref name="now"/>: a publish claim or a postponed publish is no hold.
    /// </summary>
    /// <remarks>Rule: local ADR 0094 §17</remarks>
    public static WaitingQuestionOutcome ReleaseHold(WaitingQuestion question, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);

        return question is { State: WaitingQuestionState.InSession, EscalateAtUnheld: { } unheld } && question.EscalateAt > now
            ? WaitingQuestionOutcome.Done(question with { EscalateAt = unheld, EscalateAtUnheld = null })
            : WaitingQuestionOutcome.Refused(question, $"No project manager's hold runs on the question at {now:O}.");
    }

    /// <summary>How long a publisher's claim holds a due question before another publisher
    /// may take it: well past the few Notifications writes a publish takes.</summary>
    public static readonly TimeSpan PublishLease = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Claims a due InSession question for publishing by moving its escalate at to
    /// <paramref name="leaseEnds"/>: written in one store transition, so of every publisher
    /// sharing the store — the desktop app and the harnesses on one <c>backlog.db</c> — only
    /// the first finds it due, and the rest leave it alone. Refused unless the question
    /// <see cref="WaitingQuestion.IsDueAt">is due</see> at <paramref name="now"/>. A claim
    /// lapses by itself: once <paramref name="leaseEnds"/> passes, the question is due again,
    /// so a publisher that crashed holding it does not strand it.
    /// </summary>
    public static WaitingQuestionOutcome ClaimPublish(WaitingQuestion question, DateTimeOffset now, DateTimeOffset leaseEnds)
    {
        ArgumentNullException.ThrowIfNull(question);

        return question.IsDueAt(now)
            ? WaitingQuestionOutcome.Done(question with { EscalateAt = leaseEnds, EscalateAtUnheld = null })
            : WaitingQuestionOutcome.Refused(question, question.State == WaitingQuestionState.InSession
                ? $"The question is not due until {question.EscalateAt:O}; another publisher may hold it."
                : $"The question is {question.State}, and only an InSession question is published.");
    }

    /// <summary>How long a claim holds a delivery before it reads as Pending again, and how
    /// long a released delivery is held back from the wait route.</summary>
    public static readonly TimeSpan DeliveryLease = TimeSpan.FromMinutes(2);

    /// <summary>Pending → Claimed by <paramref name="dispatcher"/> until
    /// <see cref="DeliveryLease"/> from <paramref name="now"/>. Refused unless the delivery
    /// reads as Pending, so two dispatchers never both hold one delivery, and while a
    /// release still holds it back, so a session that could not be reached is not tried
    /// again on every turn.</summary>
    public static WaitingQuestionOutcome ClaimDelivery(WaitingQuestion question, string dispatcher, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);

        var who = Required(dispatcher, nameof(dispatcher));
        var state = question.DeliveryAt(now);

        var notPendingVerdict = OnlyOneManagerHoldsADelivery.Enforce(state);
        if (notPendingVerdict is Failure { Error: var firstNotPending })
        {
            return WaitingQuestionOutcome.Refused(question, firstNotPending.Message);
        }

        if (!question.DeliveryIsDueAt(now))
        {
            return WaitingQuestionOutcome.Refused(question,
                $"The delivery was released and is held back until {question.DeliveryLeaseEndsAt:O}.");
        }

        return WaitingQuestionOutcome.Done(question with
        {
            Delivery = AnswerDeliveryState.Claimed,
            DeliveryClaimedBy = who,
            DeliveryLeaseEndsAt = now + DeliveryLease
        });
    }

    /// <summary>Claimed → Delivered, reported by the dispatcher that claimed it once it sent
    /// the answer to the session. Delivered is final. Taken from that dispatcher after its
    /// lease ran out too, as long as no other claimed it since: the answer was sent, and
    /// refusing the report would only have the route offer it again and send it twice.</summary>
    public static WaitingQuestionOutcome MarkDelivered(WaitingQuestion question, string dispatcher, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);

        var who = Required(dispatcher, nameof(dispatcher));
        var lapsedButStillTheirs = question.Delivery == AnswerDeliveryState.Claimed
            && string.Equals(question.DeliveryClaimedBy, who, StringComparison.Ordinal);

        if (!lapsedButStillTheirs && DeliveryHeldBy(question, who, now) is { } refusal)
            return WaitingQuestionOutcome.Refused(question, refusal);

        return WaitingQuestionOutcome.Done(question with
        {
            Delivery = AnswerDeliveryState.Delivered,
            DeliveryLeaseEndsAt = null
        });
    }

    /// <summary>Claimed → Pending, given back by the dispatcher holding the claim: the
    /// session could not be reached, or the dispatcher restarted. The wait route offers it
    /// again once <see cref="DeliveryLease"/> has passed, so a session that cannot be
    /// reached is not offered on every call.</summary>
    public static WaitingQuestionOutcome ReleaseDelivery(WaitingQuestion question, string dispatcher, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (DeliveryHeldBy(question, Required(dispatcher, nameof(dispatcher)), now) is { } refusal)
            return WaitingQuestionOutcome.Refused(question, refusal);

        return WaitingQuestionOutcome.Done(question with
        {
            Delivery = AnswerDeliveryState.Pending,
            DeliveryClaimedBy = null,
            DeliveryLeaseEndsAt = now + DeliveryLease
        });
    }

    /// <summary>The deliveries among <paramref name="held"/> the wait route offers at
    /// <paramref name="now"/>, a lapsed claim included, oldest answer first.</summary>
    public static IReadOnlyList<WaitingQuestion> DueDeliveries(IEnumerable<WaitingQuestion> held, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(held);

        return
        [
            .. held
                .Where(question => question.DeliveryIsDueAt(now))
                .OrderBy(question => question.EndedAt ?? question.AskedAt)
                .ThenBy(question => question.Id)
        ];
    }

    /// <summary>The first of the <paramref name="due"/> deliveries whose session the Claude
    /// desktop app holds open, by the targets <paramref name="targets"/> resolved for their
    /// session ids, or null. The dispatch wait route hands it out before any session
    /// request.</summary>
    public static WaitingQuestion? FirstDeliverable(
        IReadOnlyList<WaitingQuestion> due,
        IReadOnlyDictionary<string, SessionTarget> targets)
    {
        ArgumentNullException.ThrowIfNull(due);
        ArgumentNullException.ThrowIfNull(targets);

        return due.FirstOrDefault(question =>
            targets.TryGetValue(question.SessionId, out var target)
            && DeliveriesGoOnlyToASessionTheDesktopAppHoldsOpen.Check(target));
    }

    /// <summary>The question and the answer a delivery carries, as the Manager's message
    /// quotes them: one question and its answer as they are, several numbered one per line.</summary>
    public static (string Question, string Answer) DeliveryText(WaitingQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        return ADeliveryCarriesOnlyTheStoredQuestionAndTheAcceptedAnswer.Apply((string.Empty, string.Empty), question, static (_, stored) =>
            StoredText(stored));
    }

    private static (string Question, string Answer) StoredText(WaitingQuestion question)
    {
        if (question.Questions.Count == 1)
            return (question.Questions[0].Question.Trim(), question.Answers.FirstOrDefault()?.Display ?? string.Empty);

        var asked = new List<string>(question.Questions.Count);
        var answered = new List<string>(question.Questions.Count);

        for (var i = 0; i < question.Questions.Count; i++)
        {
            var n = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            asked.Add($"{n}. {question.Questions[i].Question.Trim()}");
            answered.Add($"{n}. {(i < question.Answers.Count ? question.Answers[i]?.Display : null) ?? string.Empty}");
        }

        return (string.Join('\n', asked), string.Join('\n', answered));
    }

    private static string? DeliveryHeldBy(WaitingQuestion question, string dispatcher, DateTimeOffset now)
    {
        var state = question.DeliveryAt(now);

        if (state != AnswerDeliveryState.Claimed)
        {
            return question.Delivery == AnswerDeliveryState.Claimed
                ? "The claim's lease has run out, so the delivery is Pending again."
                : state is null ? "The question has no delivery." : $"The delivery is {state}, not Claimed.";
        }

        return string.Equals(question.DeliveryClaimedBy, dispatcher, StringComparison.Ordinal)
            ? null
            : "Another dispatcher holds the claim.";
    }

    /// <summary>The index of the question <paramref name="notificationId"/> was published
    /// for, or -1.</summary>
    public static int IndexOf(WaitingQuestion question, Guid notificationId)
    {
        ArgumentNullException.ThrowIfNull(question);

        for (var i = 0; i < question.NotificationIds.Count; i++)
        {
            if (question.NotificationIds[i] == notificationId) return i;
        }

        return -1;
    }

    /// <summary>The wire spelling of a close reason: <c>answered-in-session</c>,
    /// <c>timed-out</c> or <c>session-ended</c>.</summary>
    public static string Spelling(WaitingQuestionCloseReason reason) => reason switch
    {
        WaitingQuestionCloseReason.AnsweredInSession => "answered-in-session",
        WaitingQuestionCloseReason.TimedOut => "timed-out",
        WaitingQuestionCloseReason.SessionEnded => "session-ended",
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    };

    /// <summary>The close reason a wire spelling names, or null.</summary>
    public static WaitingQuestionCloseReason? ParseReason(string? spelling) => (spelling ?? string.Empty).Trim() switch
    {
        "answered-in-session" => WaitingQuestionCloseReason.AnsweredInSession,
        "timed-out" => WaitingQuestionCloseReason.TimedOut,
        "session-ended" => WaitingQuestionCloseReason.SessionEnded,
        _ => null
    };

    /// <summary>A live session's state with its open waiting questions read in: Running or
    /// Stalled become Waiting while it holds one, and Finished stays Finished
    /// (<c>domain.invariants.md#invariant-an-open-waiting-question-makes-a-live-session-waiting</c>).</summary>
    public static AgentSessionState StateWith(AgentSessionState state, bool holdsOpenQuestion) =>
        AnOpenWaitingQuestionMakesALiveSessionWaiting.Apply(state, holdsOpenQuestion, static (session, holds) =>
            holds && session is AgentSessionState.Running or AgentSessionState.Stalled ? AgentSessionState.Waiting : session);

    private static string Required(string? value, string name)
    {
        var trimmed = (value ?? string.Empty).Trim();

        return trimmed.Length == 0 ? throw new ArgumentException($"{name} is required.", name) : trimmed;
    }
}

/// <summary>
/// PORT — this machine's waiting questions (local ADR 0094 §8). One row per question in the
/// app's local database, beside the session requests; it does not replicate.
/// <para>
/// Every write reads and writes in one transaction, so a transition checks the state and
/// moves it in the same write.
/// </para>
/// </summary>
public interface IWaitingQuestionStore
{
    /// <summary>Stores <paramref name="candidate"/>, or answers the question already
    /// registered for the same session and tool use and stores nothing.</summary>
    Task<WaitingQuestion> RegisterAsync(WaitingQuestion candidate, CancellationToken cancellationToken = default);

    /// <summary>The question with <paramref name="id"/>, or null.</summary>
    Task<WaitingQuestion?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Every question, or only the open ones, oldest first.</summary>
    Task<IReadOnlyList<WaitingQuestion>> ListAsync(bool openOnly = false, CancellationToken cancellationToken = default);

    /// <summary>Every question whose delivery is Pending or Claimed, oldest first: what the
    /// wait route and <c>list_deliveries</c> read, a lapsed claim included.</summary>
    async Task<IReadOnlyList<WaitingQuestion>> ListUndeliveredAsync(CancellationToken cancellationToken = default) =>
        [.. (await ListAsync(false, cancellationToken).ConfigureAwait(false))
            .Where(question => question.Delivery is AnswerDeliveryState.Pending or AnswerDeliveryState.Claimed)];

    /// <summary>Applies <paramref name="transition"/> to the question with
    /// <paramref name="id"/> in one write, keeping the result when it succeeded.</summary>
    Task<WaitingQuestionOutcome> ChangeAsync(
        Guid id,
        Func<WaitingQuestion, WaitingQuestionOutcome> transition,
        CancellationToken cancellationToken = default);
}
