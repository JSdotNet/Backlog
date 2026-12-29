using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions;

/// <summary>
/// The Sessions context's question relay: registers the questions a session asks as
/// <see cref="WaitingQuestion"/>s, routes each by <see cref="IPresence"/>, publishes it
/// through <see cref="NotificationPublishing"/> and turns every answer accepted in Backlog into a
/// delivery for the Manager. It keeps only the waiting question; the rest is Notifications'.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#question-relay (local ADR 0094 §8)</remarks>
public sealed partial class QuestionRelay : IQuestionRelay, IHeldQuestions, IProjectManagerHolds
{
    /// <summary>
    /// An answer becomes a delivery only when the device it came from is one of
    /// the owner's paired devices now
    /// (<c>.devbook/domain/sessions/domain.invariants.md#question-relay</c>, local ADR 0079):
    /// asked of the device's standing in <see cref="HandleAnswerAsync"/>. A revoked or
    /// unknown device's answer is dropped and audited; one that cannot be checked throws
    /// before it is asked, so the answer is replayed.
    /// </summary>
    internal static readonly Guard<DeviceStanding> OnlyAPairedDevicesAnswerReachesTheSession =
        Rule.Guard<DeviceStanding>(
            "sessions.question-relay.only-a-paired-devices-answer-reaches-the-session",
            standing => standing == DeviceStanding.Paired,
            standing => $"The answer came from a {standing} device.");

    private readonly IWaitingQuestionStore _store;
    private readonly IPresence? _presence;
    private readonly Func<TimeSpan> _notifyAfter;
    private readonly Func<NotificationPublishing?> _notifications;
    private readonly Func<bool> _available;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly Func<IAgentSessionSource?>? _sessions;
    private readonly Func<IPairedDevices?>? _devices;
    private readonly Func<IMcpAuditLog?>? _audit;
    private readonly Func<IProjectManagerPresence?>? _projectManagers;

    // One publish at a time in this process: a cheap guard in front of the claim in the
    // store, which is what keeps processes sharing one backlog.db from publishing twice.
    private readonly SemaphoreSlim _publishing = new(1, 1);

    // What a held get_answer awaits: one completion source per question somebody is
    // waiting on, completed and dropped the moment the question is answered or closed.
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource> _ended = new();

    /// <param name="store">This machine's waiting questions.</param>
    /// <param name="presence">Where the person is; null reads as at the keyboard, so a head
    /// that cannot read input still publishes a question nobody answers once the delay passes.</param>
    /// <param name="notifyAfter">The "notify after" setting, read on every question.</param>
    /// <param name="notifications">Notifications, resolved when publishing so the two
    /// singletons never wait on each other; null when the host composed none.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">Where a refused publish or close is noted.</param>
    /// <param name="available">Whether the <c>notifications</c> flag is on, read on every
    /// question; always on when null. With it off nothing is registered (ADR 0094 §8).</param>
    /// <param name="sessions">Where a publish looks up the session that asked, for the title;
    /// never a source that reads the relay back, which could close questions mid-publish. Null,
    /// a miss or a lookup past <see cref="SessionLookupLimit"/> leaves the title naming no place.</param>
    /// <param name="devices">Whether the device an answer came from is paired now, asked before
    /// the answer becomes a delivery. Null, or a factory answering null, takes every
    /// answer — a host with no sync client receives none from another device.</param>
    /// <param name="audit">Where an answer dropped for its device is recorded; null records it
    /// in the log alone.</param>
    /// <param name="projectManagers">Whether a project manager is checked in for the asking
    /// session's repository, and its tick: while one that answers questions is, the question goes to
    /// it first and is held from the person for that tick (local ADR 0094 §17). Null, or a factory answering null, holds
    /// nothing, as does a session whose repository cannot be read.</param>
    public QuestionRelay(
        IWaitingQuestionStore store,
        IPresence? presence,
        Func<TimeSpan> notifyAfter,
        Func<NotificationPublishing?> notifications,
        TimeProvider? clock = null,
        ILogger<QuestionRelay>? logger = null,
        Func<bool>? available = null,
        Func<IAgentSessionSource?>? sessions = null,
        Func<IPairedDevices?>? devices = null,
        Func<IMcpAuditLog?>? audit = null,
        Func<IProjectManagerPresence?>? projectManagers = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(notifyAfter);
        ArgumentNullException.ThrowIfNull(notifications);

        _store = store;
        _presence = presence;
        _notifyAfter = notifyAfter;
        _notifications = notifications;
        _available = available ?? (() => true);
        _clock = clock ?? TimeProvider.System;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        _sessions = sessions;
        _devices = devices;
        _audit = audit;
        _projectManagers = projectManagers;
    }

    private DateTimeOffset Now => _clock.GetUtcNow();

    /// <summary>How long a publish waits for the session's name: it holds the publish gate and
    /// the claim's lease meanwhile, and a question without the name still reaches the person.</summary>
    internal static readonly TimeSpan SessionLookupLimit = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Registers a question <paramref name="sessionId"/> asked: a dialog of one to four
    /// questions when <paramref name="toolUseId"/> is given, else one free-text question.
    /// Answers the waiting question, with its route; a repeat call for the same tool use
    /// answers the one already registered. With the <c>notifications</c> flag off or no
    /// Notifications composed, answers <c>notifications.not_available</c> (local ADR 0094 §8).
    /// A refused publish is answered as that failure and retried after the notify delay.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-one-waiting-question-per-tool-use</remarks>
    public async Task<Result<WaitingQuestion>> AskAsync(
        string sessionId,
        string? toolUseId,
        IReadOnlyList<RelayQuestion> questions,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            return Error.Validation("relay.session_required", "A waiting question needs the session that asked.");

        var kind = string.IsNullOrWhiteSpace(toolUseId) ? WaitingQuestionKind.Prose : WaitingQuestionKind.Dialog;

        if (WaitingQuestions.Problem(kind, questions) is { } problem)
            return Error.Validation("relay.questions_invalid", problem);

        if (!_available() || _notifications() is null) return NotAvailable();

        var tick = await ProjectManagerTickAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var candidate = WaitingQuestions.Ask(sessionId, toolUseId, questions, _presence?.IsAway ?? false, _notifyAfter(), Now, tick);
        var registered = await _store.RegisterAsync(candidate, cancellationToken).ConfigureAwait(false);

        if (registered.Id != candidate.Id || registered.Route != WaitingQuestionRoute.Backlog)
            return registered;

        return await PublishIfDueAsync(registered.Id, asking: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Every question Backlog holds for a project manager now — open, published to nobody yet
    /// (InSession), not yet due to the person, and asked in a session whose repository has a
    /// project manager checked in that answers questions —
    /// one per unanswered question of a dialog, oldest first: what a project manager reads first
    /// (local ADR 0094 §17). With none checked in, or one that answers no questions, none is held. The first question of a waiting question is held under its own id, each
    /// later one under an id derived from it (<see cref="HeldId"/>).
    /// </summary>
    public async Task<IReadOnlyList<HeldQuestion>> ListHeldAsync(CancellationToken cancellationToken = default)
    {
        var held = new List<HeldQuestion>();

        var now = Now;

        foreach (var question in await _store.ListAsync(openOnly: true, cancellationToken).ConfigureAwait(false))
        {
            if (question.State != WaitingQuestionState.InSession || HoldEnded(question, now)) continue;
            if (await ProjectManagerTickAsync(question.SessionId, cancellationToken).ConfigureAwait(false) is null) continue;

            var session = await SessionOfAsync(question.SessionId, cancellationToken).ConfigureAwait(false);

            for (var i = 0; i < question.Questions.Count; i++)
            {
                if (question.Answers[i] is not null) continue;

                var draft = Draft(question, i, session);
                held.Add(new HeldQuestion(
                    HeldId(question.Id, i),
                    question.SessionId,
                    draft.Title,
                    draft.Summary,
                    draft.BodyMarkdown,
                    question.AskedAt,
                    question.EscalateAt,
                    draft.Answer!,
                    draft.Source,
                    draft.Subject,
                    draft.Origin));
            }
        }

        return held;
    }

    /// <summary>
    /// A project manager's answer to a question Backlog holds (local ADR 0094 §17): checked
    /// against the question's answer spec, then recorded; once every question of the waiting
    /// question has one, its answers wait as a delivery, as an answer accepted in Backlog does.
    /// Null when no open question is held under <paramref name="id"/>. The project manager is asked
    /// first for one tick only: once the question is due to the person, or published to them, its
    /// answer is refused with <c>relay.hold_ended</c>, which says to pass the question on — the
    /// person's answer is the one the question now waits on.
    /// </summary>
    public async Task<Result<HeldAnswer>?> AnswerHeldAsync(
        Guid id,
        IReadOnlyList<string> choiceIds,
        string? text,
        string? note = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choiceIds);

        WaitingQuestion? found = null;
        var index = -1;

        foreach (var question in await _store.ListAsync(openOnly: true, cancellationToken).ConfigureAwait(false))
        {
            for (var i = 0; i < question.Questions.Count && found is null; i++)
            {
                if (question.Answers[i] is null && HeldId(question.Id, i) == id)
                {
                    found = question;
                    index = i;
                }
            }

            if (found is not null) break;
        }

        if (found is null) return null;

        // Asked first for one tick (local ADR 0094 §17): once the hold has ended the question has
        // gone to the person, and the first answer wins, so the project manager's would race theirs.
        if (found.State != WaitingQuestionState.InSession || HoldEnded(found, Now)) return HoldEndedFor(found);

        // Held only while its repository's project manager is checked in and answers questions: a
        // question waiting in the session without one stays the person's.
        if (await ProjectManagerTickAsync(found.SessionId, cancellationToken).ConfigureAwait(false) is null) return null;

        if (HeldAnswerOf(found.Questions[index], choiceIds, text) is not { } answer)
        {
            return Error.Validation("relay.answers_invalid", "The answer does not fit the question: pick its choices by id, or write the text it takes.");
        }

        var now = Now;
        var outcome = await _store.ChangeAsync(found.Id, held => WaitingQuestions.AnswerHeld(held, index, answer, now), cancellationToken).ConfigureAwait(false);

        if (outcome.Question is null) return null;

        // Published, or come due, between the read and the write.
        if (!outcome.Succeeded && (outcome.Question.State != WaitingQuestionState.InSession || HoldEnded(outcome.Question, now)))
            return HoldEndedFor(outcome.Question);

        if (!outcome.Succeeded) return Error.Conflict("relay.already_ended", outcome.Refusal!);

        if (outcome.Question.State == WaitingQuestionState.Answered)
        {
            Release(found.Id);
            AnsweredAsDelivery(_logger, found.Id);
        }

        return new HeldAnswer(id, [.. choiceIds], string.IsNullOrWhiteSpace(text) ? null : text.Trim(), string.IsNullOrWhiteSpace(note) ? null : note.Trim(), now);
    }

    /// <summary>
    /// Ends the hold on every question held for <paramref name="repository"/>'s project manager and
    /// publishes each one due without it, answering how many holds it ended. A question whose
    /// session or repository is not known stays held. With the <c>notifications</c> flag off it
    /// ends none.
    /// </summary>
    /// <exception cref="TimeoutException">The sessions could not be read in time; every question
    /// stays held.</exception>
    /// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-a-question-is-held-for-a-project-manager-first</remarks>
    public async Task<int> ReleaseHeldAsync(string repository, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        if (!_available()) return 0;

        var held = (await _store.ListAsync(openOnly: true, cancellationToken).ConfigureAwait(false))
            .Where(question => question.EscalateAtUnheld is not null)
            .ToList();

        if (held.Count == 0) return 0;

        var sessions = await SessionsAsync(cancellationToken).ConfigureAwait(false);
        var released = 0;

        foreach (var question in held)
        {
            var session = SessionIn(sessions, question.SessionId);
            if (!string.Equals(RepositoryOf(session)?.Trim(), repository.Trim(), StringComparison.OrdinalIgnoreCase)) continue;

            try
            {
                var now = Now;
                var outcome = await _store.ChangeAsync(question.Id, asked => WaitingQuestions.ReleaseHold(asked, now), cancellationToken).ConfigureAwait(false);
                if (outcome.Succeeded) released++;

                // Also for one whose tick has just passed, which the escalation timer has not reached yet.
                await PublishIfDueAsync(question.Id, session, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                PublishingQuestionFailed(_logger, exception, question.Id);
            }
        }

        return released;
    }

    ProjectManagerDuty IProjectManagerHolds.Duty => ProjectManagerDuty.Questions;

    Task<int> IProjectManagerHolds.ReleaseAsync(string repository, CancellationToken cancellationToken) =>
        ReleaseHeldAsync(repository, cancellationToken);

    /// <summary>Whether <paramref name="question"/>'s hold for a project manager is over at
    /// <paramref name="now"/>: it is due to be published to the person.</summary>
    private static bool HoldEnded(WaitingQuestion question, DateTimeOffset now) => question.EscalateAt <= now;

    /// <summary>The refusal of a project manager's answer to <paramref name="question"/> once its
    /// hold has ended: it names the end and says to pass the question on.</summary>
    private static Error HoldEndedFor(WaitingQuestion question) =>
        Error.Conflict(
            "relay.hold_ended",
            $"The project manager's hold on this question ended at {question.EscalateAt:O}, and it has gone to the person, whose answer it waits on; pass it on to the person rather than answer it.");

    /// <summary>The id question <paramref name="index"/> of waiting question
    /// <paramref name="question"/> is held under: the question's own id for the first, and for
    /// each later one that id with its last byte turned by the index.</summary>
    public static Guid HeldId(Guid question, int index)
    {
        if (index == 0) return question;

        var bytes = question.ToByteArray();
        bytes[15] ^= (byte)index;

        return new Guid(bytes);
    }

    /// <summary>The answer <paramref name="choiceIds"/> and <paramref name="text"/> give
    /// <paramref name="question"/>, read against its answer spec (<see cref="Spec"/>), or null when
    /// they do not fit it: an open question takes text; a choice question takes its own choice
    /// ids — one, or at least one where several may be picked — or, beside a single choice, text
    /// alone as its "Other".</summary>
    internal static RelayAnswer? HeldAnswerOf(RelayQuestion question, IReadOnlyList<string> choiceIds, string? text)
    {
        var written = string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        if (question.IsOpenOnly) return choiceIds.Count == 0 && written is not null ? RelayAnswer.Open(written) : null;

        var labels = new List<string>();

        foreach (var picked in choiceIds.Distinct(StringComparer.Ordinal))
        {
            var at = Enumerable.Range(0, question.Choices.Count).FirstOrDefault(i => string.Equals(ChoiceId(i), picked, StringComparison.Ordinal), -1);
            if (at < 0) return null;

            labels.Add(question.Choices[at].Label);
        }

        if (labels.Count == 0) return !question.MultiSelect && written is not null ? RelayAnswer.Open(written) : null;
        if (!question.MultiSelect && labels.Count > 1) return null;

        return new RelayAnswer(labels, written);
    }

    Task<IReadOnlyList<HeldQuestion>> IHeldQuestions.ListAsync(CancellationToken cancellationToken) =>
        ListHeldAsync(cancellationToken);

    Task<Result<HeldAnswer>?> IHeldQuestions.AnswerAsync(Guid id, IReadOnlyList<string> choiceIds, string? text, string? note, CancellationToken cancellationToken) =>
        AnswerHeldAsync(id, choiceIds, text, note, cancellationToken);

    /// <summary>The tick of the project manager checked in for the repository
    /// <paramref name="sessionId"/> runs in, or null: none composed, none checked in, one
    /// that answers no questions, or a repository that cannot be read. Never stops a question being asked.</summary>
    private async Task<TimeSpan?> ProjectManagerTickAsync(string sessionId, CancellationToken cancellationToken)
    {
        if (_projectManagers?.Invoke() is not { } presence) return null;

        try
        {
            var session = await SessionOfAsync(sessionId, cancellationToken).ConfigureAwait(false);

            return await presence.TickForAsync(RepositoryOf(session), ProjectManagerDuty.Questions, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ProjectManagerNotRead(_logger, exception, sessionId);
            return null;
        }
    }

    /// <summary>The waiting question with <paramref name="id"/>, or null.</summary>
    public Task<WaitingQuestion?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        _store.GetAsync(id, cancellationToken);

    /// <summary>
    /// Holds until the question is answered or closed, or <paramref name="wait"/> passes, by
    /// awaiting the completion source an answer or a close completes — never a loop. Answers
    /// the question as it then stands, or null for an unknown id. Reading it records nothing:
    /// the answer reaches the session as a delivery whoever waits.
    /// </summary>
    public async Task<WaitingQuestion?> WaitAsync(Guid id, TimeSpan wait, CancellationToken cancellationToken = default)
    {
        if (wait <= TimeSpan.Zero) return await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);

        // Taken before the state is read, so an answer that lands in between completes it.
        var ended = _ended.GetOrAdd(id, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        var held = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);

        if (held is null || !held.IsOpen)
        {
            if (held is null) _ended.TryRemove(new KeyValuePair<Guid, TaskCompletionSource>(id, ended));
            else Release(id);

            return held;
        }

        try
        {
            await ended.Task.WaitAsync(wait, _clock, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // The wait ran out with the question still open: the caller asks again.
        }

        return await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Closes an open question with <paramref name="reason"/> — answered in the session with
    /// <paramref name="answers"/>, one per question; timed out; or session ended — and closes
    /// each of its notifications through <see cref="NotificationPublishing.Close"/>, with the
    /// answer given in the session as the reason. On a question Backlog answered first whose
    /// delivery is not yet sent, it withdraws the delivery and closes no notification.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-an-answer-in-the-session-withdraws-a-delivery-not-yet-sent</remarks>
    public async Task<Result<WaitingQuestion>> CloseAsync(
        Guid id,
        WaitingQuestionCloseReason reason,
        IReadOnlyList<RelayAnswer>? answers = null,
        CancellationToken cancellationToken = default)
    {
        var now = Now;
        var withdrawal = false;
        var outcome = await _store.ChangeAsync(
            id,
            question =>
            {
                withdrawal = question.State == WaitingQuestionState.Answered;
                return WaitingQuestions.Close(question, reason, answers, now);
            },
            cancellationToken).ConfigureAwait(false);

        if (outcome.Question is null)
            return Error.NotFound("relay.not_found", $"No waiting question has the id '{id:D}'.");

        if (!outcome.Succeeded)
        {
            return outcome.Question.IsOpen
                ? Error.Validation("relay.answers_invalid", outcome.Refusal!)
                : Error.Conflict("relay.already_ended", outcome.Refusal!);
        }

        Release(id);

        if (withdrawal)
        {
            DeliveryWithdrawn(_logger, id, WaitingQuestions.Spelling(reason));
            return outcome.Question;
        }

        await CloseNotificationsAsync(outcome.Question, cancellationToken).ConfigureAwait(false);

        return outcome.Question;
    }

    /// <summary>Closes every open question <paramref name="sessionId"/> holds as session
    /// ended, and withdraws every delivery of its answered questions not yet sent, so an
    /// ended session is never sent an answer. Answers how many open questions it closed.</summary>
    public async Task<int> CloseForSessionAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var closed = 0;

        foreach (var question in await _store.ListAsync(openOnly: false, cancellationToken).ConfigureAwait(false))
        {
            if (!string.Equals(question.SessionId, sessionId, StringComparison.Ordinal)) continue;
            if (!question.IsOpen && !question.HasUnsentDelivery) continue;

            var result = await CloseAsync(question.Id, WaitingQuestionCloseReason.SessionEnded, null, cancellationToken).ConfigureAwait(false);
            if (result is Ok<WaitingQuestion> { Value.State: WaitingQuestionState.Closed }) closed++;
        }

        return closed;
    }

    /// <summary>The sessions holding an open waiting question now.</summary>
    public async Task<IReadOnlySet<string>> WaitingSessionsAsync(CancellationToken cancellationToken = default)
    {
        var open = await _store.ListAsync(openOnly: true, cancellationToken).ConfigureAwait(false);

        return open.Select(question => question.SessionId).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Publishes every InSession question whose notify delay has passed — a dialog still
    /// open in the session included — and answers how many it published. What the
    /// escalation timer runs.
    /// </summary>
    public async Task<int> EscalateDueAsync(CancellationToken cancellationToken = default)
    {
        if (!_available()) return 0;

        var now = Now;
        var published = 0;

        foreach (var question in await _store.ListAsync(openOnly: true, cancellationToken).ConfigureAwait(false))
        {
            if (!question.IsDueAt(now)) continue;

            try
            {
                var result = await PublishIfDueAsync(question.Id, asking: null, cancellationToken).ConfigureAwait(false);
                if (result is Ok<WaitingQuestion> { Value.State: WaitingQuestionState.Notified }) published++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                PublishingQuestionFailed(_logger, exception, question.Id);
            }
        }

        return published;
    }

    /// <summary>
    /// Takes an accepted answer for the <c>sessions</c> source. Answers false when its
    /// source key names no waiting question — a Personal Validation answer, say — so the
    /// handler can route it elsewhere. Idempotent: an answer already recorded changes nothing.
    /// </summary>
    public async Task<bool> HandleAnswerAsync(NotificationAnswer answer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (!Guid.TryParse(answer.Source.Key, out var id)) return false;

        var now = Now;

        var held = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);

        // An answer that outruns the write recording the question's notifications is not
        // taken, so Notifications replays it on the next start rather than losing it.
        if (held is { State: WaitingQuestionState.InSession })
        {
            throw new InvalidOperationException(
                $"Waiting question {id:D} is still being published; its answer is replayed once it is.");
        }

        // An answer steers the agent, so only one from a device paired now becomes a delivery
        // (ADR 0093 §16). A device that cannot be checked throws, and the
        // answer is replayed on the next start rather than taken unchecked.
        // Only for an answer the question would take, so a stray reply is never audited.
        if (held is { IsOpen: true }
            && WaitingQuestions.IndexOf(held, answer.NotificationId) >= 0
            && !await FromPairedDeviceAsync(held, answer, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        var outcome = await _store.ChangeAsync(
            id,
            question => WaitingQuestions.IndexOf(question, answer.NotificationId) is var index and >= 0
                ? WaitingQuestions.Answer(question, answer.NotificationId, ToRelayAnswer(question.Questions[index], answer), now)
                : WaitingQuestionOutcome.Refused(question, "The notification is not one of this question's."),
            cancellationToken).ConfigureAwait(false);

        if (outcome.Question is null)
        {
            AnswerNamesUnheldQuestion(_logger, id);
            return true;
        }

        if (!outcome.Succeeded)
        {
            AnswerChangedNothing(_logger, id, outcome.Refusal);
            return true;
        }

        if (outcome.Question.State == WaitingQuestionState.Answered)
        {
            Release(id);
            AnsweredAsDelivery(_logger, id);
        }

        return true;
    }

    /// <summary>The source key of a waiting question's notifications: its id.</summary>
    public static string SourceKey(WaitingQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        return question.Id.ToString("D");
    }

    /// <summary>The choice id of option <paramref name="index"/>, from zero.</summary>
    public static string ChoiceId(int index) => $"option-{(index + 1).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// The notification one question of <paramref name="question"/> is published as: a
    /// Question from the <c>sessions</c> source keyed by the waiting question's id, about
    /// the session. Options become single or multiple choice — with an open answer beside
    /// a single choice, as the dialog's "Other" — and a question without options takes an
    /// open answer only. With <paramref name="session"/> known the title reads
    /// <c>repository · session title · what to do</c>; see <see cref="NotificationText.Glance"/>.
    /// </summary>
    public static NotificationDraft Draft(WaitingQuestion question, int index, AgentSession? session = null)
    {
        ArgumentNullException.ThrowIfNull(question);

        var asked = question.Questions[index];

        return new NotificationDraft(
            new NotificationSource(SessionNotificationSubjects.Context, SourceKey(question)),
            new NotificationSubject(SessionNotificationSubjects.Context, SessionNotificationSubjects.Session, question.SessionId),
            NotificationKind.Question,
            NotificationSeverity.Info,
            Title(question, asked, index, session),
            OneLine(asked.Question, Limits.Summary),
            Body(question, asked, index),
            Spec(asked),
            // Said the way a run's Personal Validation says it, so the centre reads the relay
            // as an agent's question. The title names the place when the session is known, so
            // the origin names none.
            Origin: NotificationOrigin.Fit(NotificationOrigins.ClaudeCode, via: NotificationOrigins.AgentSession));
    }

    /// <summary>The answer spec of one question; see <see cref="Draft"/>.</summary>
    public static AnswerSpec Spec(RelayQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (question.IsOpenOnly) return new AnswerSpec([], Open: new OpenAnswer("Your answer"));

        var choices = question.Choices
            .Select((option, i) => new AnswerChoice(ChoiceId(i), OneLine(option.Label, Limits.Title)))
            .ToArray();

        // Notifications refuses an open answer beside a multiple choice
        // (AnswerSpecRules), so "Other" is offered beside a single choice only.
        return question.MultiSelect
            ? new AnswerSpec(choices, AllowMultiple: true, MinChoices: 1)
            : new AnswerSpec(choices, Open: new OpenAnswer("Other"));
    }

    /// <summary>The accepted answer to one question, as option labels or open text.</summary>
    public static RelayAnswer ToRelayAnswer(RelayQuestion question, NotificationAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);

        var labels = new List<string>();

        foreach (var id in answer.ChoiceIds)
        {
            for (var i = 0; i < question.Choices.Count; i++)
            {
                if (string.Equals(ChoiceId(i), id, StringComparison.Ordinal)) labels.Add(question.Choices[i].Label);
            }
        }

        return new RelayAnswer(labels, string.IsNullOrWhiteSpace(answer.Text) ? null : answer.Text.Trim())
        {
            FromDeviceId = answer.FromDeviceId
        };
    }

    /// <summary>
    /// Whether <paramref name="answer"/> came from a device paired now. One that did not —
    /// revoked, or never one of the owner's — is dropped: logged by its device and the
    /// question's id, never its text, and recorded in the audit log. The second line after
    /// <c>NotificationSyncSession</c>: it catches an answer accepted before a revocation.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-only-a-paired-devices-answer-reaches-the-session</remarks>
    private async Task<bool> FromPairedDeviceAsync(WaitingQuestion question, NotificationAnswer answer, CancellationToken cancellationToken)
    {
        if (_devices?.Invoke() is not { } devices) return true;

        var standing = await devices.StandingOfAsync(answer.FromDeviceId, cancellationToken).ConfigureAwait(false);
        if (OnlyAPairedDevicesAnswerReachesTheSession.Check(standing)) return true;

        AnswerFromUnpairedDeviceDropped(
            _logger,
            question.Id,
            DroppedAnswerAudit.DeviceLabel(standing),
            answer.FromDeviceId);

        await DroppedAnswerAudit.AppendAsync(
            _audit?.Invoke(),
            Now,
            standing,
            answer.FromDeviceId,
            question.Id,
            exception => DroppedAnswerNotAudited(_logger, exception, question.Id),
            cancellationToken).ConfigureAwait(false);

        return false;
    }

    /// <summary>The reason each notification of <paramref name="question"/> closes with.</summary>
    public static string CloseReasonFor(WaitingQuestion question, int index)
    {
        ArgumentNullException.ThrowIfNull(question);

        return question.CloseReason switch
        {
            WaitingQuestionCloseReason.AnsweredInSession when question.Answers.ElementAtOrDefault(index) is { } given =>
                $"Answered in the session: {given.Display}",
            WaitingQuestionCloseReason.AnsweredInSession => "Answered in the session",
            WaitingQuestionCloseReason.TimedOut => "The question timed out in the session",
            WaitingQuestionCloseReason.SessionEnded => SessionNotificationSubjects.SessionEndedReason,
            _ => "Not published"
        };
    }

    async Task<QuestionRelayResult> IQuestionRelay.AskAsync(
        string sessionId,
        string? toolUseId,
        IReadOnlyList<RelayQuestion> questions,
        CancellationToken cancellationToken) =>
        ToPort(await AskAsync(sessionId, toolUseId, questions, cancellationToken).ConfigureAwait(false));

    Task<WaitingQuestion?> IQuestionRelay.FindAsync(Guid id, CancellationToken cancellationToken) =>
        _store.GetAsync(id, cancellationToken);

    async Task<QuestionRelayResult> IQuestionRelay.CloseAsync(
        Guid id,
        WaitingQuestionCloseReason reason,
        IReadOnlyList<RelayAnswer>? answers,
        CancellationToken cancellationToken) =>
        ToPort(await CloseAsync(id, reason, answers, cancellationToken).ConfigureAwait(false));

    private static QuestionRelayResult ToPort(Result<WaitingQuestion> result) =>
        result switch
        {
            Ok<WaitingQuestion>(var question) => QuestionRelayResult.Of(question),
            Failure { Error: var error } => QuestionRelayResult.Refused(error.Code, error.Message),
        };

    /// <summary>Completes and drops the completion source a held wait on <paramref name="id"/> awaits.</summary>
    private void Release(Guid id)
    {
        if (_ended.TryRemove(id, out var ended)) ended.TrySetResult();
    }

    /// <summary>Why a part the project manager answered is taken back from the person.</summary>
    internal const string AnsweredByProjectManager = "Answered by the project manager";

    private static Error NotAvailable() =>
        Error.Unexpected("notifications.not_available", "Notifications are not available on this desktop.");

    /// <param name="asking">The session that asked, where the caller already read it; looked up when null.</param>
    private async Task<Result<WaitingQuestion>> PublishIfDueAsync(Guid id, AgentSession? asking, CancellationToken cancellationToken)
    {
        await _publishing.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } question)
                return Error.NotFound("relay.not_found", $"No waiting question has the id '{id:D}'.");

            if (!question.IsDueAt(Now)) return question;

            if (_notifications() is not { } notifications) return NotAvailable();

            // Claimed in the store before anything is published: the desktop app and the
            // harnesses share one backlog.db, and each has its own gate, so only the publisher
            // whose claim lands publishes. A publisher that crashes after publishing and before
            // Notify below leaves the question InSession; once its lease lapses another
            // publishes it again — a duplicate notification, accepted over a lost question.
            var now = Now;
            var claim = await _store.ChangeAsync(
                id,
                held => WaitingQuestions.ClaimPublish(held, now, now + WaitingQuestions.PublishLease),
                cancellationToken).ConfigureAwait(false);

            if (!claim.Succeeded) return claim.Question ?? question;

            question = claim.Question!;

            var session = asking ?? await SessionOfAsync(question.SessionId, cancellationToken).ConfigureAwait(false);
            var ids = new List<Guid>(question.Questions.Count);

            for (var i = 0; i < question.Questions.Count; i++)
            {
                var published = await notifications.Publish.Handle(new PublishNotification.Command(Draft(question, i, session)), cancellationToken).ToIdAsync().ConfigureAwait(false);

                Error? failure = published switch
                {
                    Ok<Guid>(var notificationId) => Added(notificationId),
                    Failure { Error: var refused } => await PostponedAsync(refused).ConfigureAwait(false),
                };
                if (failure is { } failed) return failed;
            }

            var outcome = await _store.ChangeAsync(id, held => WaitingQuestions.Notify(held, ids), cancellationToken).ConfigureAwait(false);

            if (outcome.Succeeded && outcome.Question is { } notified)
            {
                // A part the project manager answered while it was held is settled: its
                // notification is taken back at once, so the person is asked only what is left.
                for (var i = 0; i < ids.Count; i++)
                {
                    if (notified.Answers[i] is not null)
                        await CloseAllAsync(notifications, [ids[i]], AnsweredByProjectManager, cancellationToken).ConfigureAwait(false);
                }
            }

            if (!outcome.Succeeded)
            {
                // Answered or closed in the session while publishing: take the notifications
                // back, with the reason it ended for.
                for (var i = 0; i < ids.Count; i++)
                {
                    var reason = outcome.Question is { } ended ? CloseReasonFor(ended, i) : "Not published";
                    await CloseAllAsync(notifications, [ids[i]], reason, cancellationToken).ConfigureAwait(false);
                }
            }

            return outcome.Question ?? question;

            // Null once the notification is held, so the next question is published.
            Error? Added(Guid notificationId)
            {
                ids.Add(notificationId);
                return null;
            }

            async Task<Error?> PostponedAsync(Error refused)
            {
                QuestionNotPublished(_logger, id, refused.Message);
                await CloseAllAsync(notifications, ids, "Not published", cancellationToken).ConfigureAwait(false);

                // Held in the session and tried again once per notify delay, never on
                // every tick: a refusal that keeps recurring must not buzz the phone.
                var later = Now + _notifyAfter();
                await _store.ChangeAsync(id, held => WaitingQuestions.Postpone(held, later), cancellationToken).ConfigureAwait(false);

                return refused;
            }
        }
        finally
        {
            _publishing.Release();
        }
    }

    /// <summary>The session that asked, or null: a title must never stop a question being
    /// published, so a catalog that cannot be read, or not within
    /// <see cref="SessionLookupLimit"/>, only leaves it naming no place.</summary>
    private async Task<AgentSession?> SessionOfAsync(string sessionId, CancellationToken cancellationToken)
    {
        try
        {
            return SessionIn(await SessionsAsync(cancellationToken).ConfigureAwait(false), sessionId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            SessionLookupFailed(_logger, exception, sessionId);
            return null;
        }
    }

    /// <summary>The sessions this machine knows, none where no source is composed.</summary>
    /// <exception cref="TimeoutException">Not read within <see cref="SessionLookupLimit"/>.</exception>
    private async Task<IReadOnlyList<AgentSession>> SessionsAsync(CancellationToken cancellationToken)
    {
        if (_sessions?.Invoke() is not { } source) return [];

        var catalog = await source.GetSessionsAsync(cancellationToken)
            .WaitAsync(SessionLookupLimit, _clock, cancellationToken)
            .ConfigureAwait(false);

        return catalog.Sessions;
    }

    private static AgentSession? SessionIn(IReadOnlyList<AgentSession> sessions, string sessionId) =>
        sessions.FirstOrDefault(session => string.Equals(session.Id, sessionId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The repository <paramref name="session"/> runs in, or null when it names none.</summary>
    private static string? RepositoryOf(AgentSession? session) =>
        string.IsNullOrWhiteSpace(session?.ResolvedRepository) ? session?.Repository : session.ResolvedRepository;

    private async Task CloseNotificationsAsync(WaitingQuestion question, CancellationToken cancellationToken)
    {
        if (question.NotificationIds.Count == 0 || _notifications() is not { } notifications) return;

        for (var i = 0; i < question.NotificationIds.Count; i++)
        {
            var closed = await notifications.Close.Handle(new CloseNotification.Command(question.NotificationIds[i], CloseReasonFor(question, i)), cancellationToken).ConfigureAwait(false);

            // One already answered in Backlog is settled, and stays as it was answered.
            if (closed is Failure { Error: var firstError })
            {
                QuestionNotificationNotClosed(_logger, question.NotificationIds[i], question.Id, firstError.Message);
            }
        }
    }

    private async Task CloseAllAsync(NotificationPublishing notifications, IEnumerable<Guid> ids, string reason, CancellationToken cancellationToken)
    {
        foreach (var notificationId in ids)
        {
            var closed = await notifications.Close.Handle(new CloseNotification.Command(notificationId, reason), cancellationToken).ConfigureAwait(false);
            if (closed is Failure { Error: var firstError }) NotificationNotClosed(_logger, notificationId, firstError.Message);
        }
    }

    /// <summary>The place and what to do, when the session names a repository or a title; see
    /// <see cref="Draft"/>. Otherwise the header — and without a header the question's text is
    /// the summary, so the title says who asks rather than repeating it, with its place when
    /// the dialog holds several.</summary>
    private static string Title(WaitingQuestion question, RelayQuestion asked, int index, AgentSession? session)
    {
        var header = string.IsNullOrWhiteSpace(asked.Header) ? null : asked.Header;
        var several = question.Questions.Count > 1;
        var repository = RepositoryOf(session);

        // The name the sidebar shows, ahead of the transcript's, which is often only the
        // worktree folder's (AgentSession.DesktopTitle).
        var change = string.IsNullOrWhiteSpace(session?.DesktopTitle) ? session?.Title : session.DesktopTitle;

        if (session is not null && !(string.IsNullOrWhiteSpace(repository) && string.IsNullOrWhiteSpace(change)))
        {
            var ask = header is not null
                ? $"Answer: {header}"
                : several
                    ? string.Create(CultureInfo.InvariantCulture, $"Answer {index + 1} of {question.Questions.Count}")
                    : "Answer the question";

            return NotificationText.Glance(repository, change, ask, Limits.Title);
        }

        if (header is not null) return OneLine(header, Limits.Title);

        return several
            ? string.Create(CultureInfo.InvariantCulture, $"A session asks ({index + 1} of {question.Questions.Count})")
            : "A session asks";
    }

    private static string Body(WaitingQuestion question, RelayQuestion asked, int index)
    {
        var body = new StringBuilder();

        if (question.Questions.Count > 1)
        {
            body.Append("Question ").Append(index + 1).Append(" of ").Append(question.Questions.Count).AppendLine(" the session asked.");
        }

        // Both cards draw the body under the summary, so the question goes here only when the
        // summary's bound cut it short.
        if (OneLine(asked.Question, int.MaxValue).Length > Limits.Summary)
        {
            if (body.Length > 0) body.AppendLine();
            body.AppendLine(asked.Question.Trim());
        }

        if (asked.Choices.Count > 0)
        {
            if (body.Length > 0) body.AppendLine();

            foreach (var option in asked.Choices)
            {
                body.Append("- **").Append(option.Label.Trim()).Append("**");
                if (!string.IsNullOrWhiteSpace(option.Description)) body.Append(" — ").Append(option.Description.Trim());
                body.AppendLine();
            }
        }

        var text = body.ToString().TrimEnd();

        // Notifications measures the body in UTF-8 bytes: keep whole text elements until it fits.
        if (Encoding.UTF8.GetByteCount(text) <= Limits.Body) return text;

        var cut = new StringBuilder();
        var bytes = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);

        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            var size = Encoding.UTF8.GetByteCount(element);

            if (bytes + size > Limits.Body) break;

            cut.Append(element);
            bytes += size;
        }

        return cut.ToString();
    }

    private static string OneLine(string text, int limit)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return line.Length <= limit ? line : string.Concat(line.AsSpan(0, limit - 1), "…");
    }

    private static class Limits
    {
        public const int Title = 80;
        public const int Summary = 180;
        public const int Body = 32 * 1024;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing waiting question {Question} failed; the others are still tried.")]
    private static partial void PublishingQuestionFailed(ILogger logger, Exception exception, Guid question);

    [LoggerMessage(Level = LogLevel.Debug, Message = "An answer names waiting question {Question}, which this desktop does not hold.")]
    private static partial void AnswerNamesUnheldQuestion(ILogger logger, Guid question);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The answer to waiting question {Question} changed nothing: {Reason}")]
    private static partial void AnswerChangedNothing(ILogger logger, Guid question, string? reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The undelivered answer to waiting question {Question} was withdrawn: {Reason}.")]
    private static partial void DeliveryWithdrawn(ILogger logger, Guid question, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Waiting question {Question} is answered; its answer waits as a delivery.")]
    private static partial void AnsweredAsDelivery(ILogger logger, Guid question);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The answer to waiting question {Question} came from {Standing} {Device}; it is dropped and never reaches the session.")]
    private static partial void AnswerFromUnpairedDeviceDropped(ILogger logger, Guid question, string standing, Guid device);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The dropped answer to waiting question {Question} was not written to the audit log.")]
    private static partial void DroppedAnswerNotAudited(ILogger logger, Exception exception, Guid question);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Waiting question {Question} was not published: {Error}")]
    private static partial void QuestionNotPublished(ILogger logger, Guid question, string error);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Session {Session} could not be looked up for its question's title.")]
    private static partial void SessionLookupFailed(ILogger logger, Exception exception, string session);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Notification {Notification} of waiting question {Question} was not closed: {Error}")]
    private static partial void QuestionNotificationNotClosed(ILogger logger, Guid notification, Guid question, string error);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Whether a project manager is checked in for session {Session}'s repository could not be read; its question is not held.")]
    private static partial void ProjectManagerNotRead(ILogger logger, Exception exception, string session);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Notification {Notification} was not closed: {Error}")]
    private static partial void NotificationNotClosed(ILogger logger, Guid notification, string error);
}
