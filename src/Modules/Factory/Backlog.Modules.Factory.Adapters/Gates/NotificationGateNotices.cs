using System.Globalization;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Factory.Adapters.Gates;

/// <summary>
/// How a run's gates reach the person (local ADR 0079 §5):
/// <list type="bullet">
/// <item>an <c>inform</c> is an alert that holds nothing (ADR 0039);</item>
/// <item>an <c>ask</c> is a waiting question of the session the run's record names, routed by
/// the person's presence (ADR 0041 §1) and read back through the relay as the dialog's hook
/// would; a run whose record names no session asks through a notification question
/// instead;</item>
/// <item>a fact gate that timed out asks, as a notification question, whether to continue
/// anyway or keep waiting.</item>
/// </list>
/// A handle names where its question lives — <c>relay:</c> or <c>notification:</c> and its id —
/// so a later look reads it from the same place. Every call is best effort: a refusal reads as
/// nothing asked, and the run is never stopped by it.
/// </summary>
/// <param name="notifications">The notifications this host publishes, or null on one without them.</param>
/// <param name="relay">The question relay, or null on a host that composes none.</param>
/// <param name="surface">The delivery surface, read for the run's session.</param>
public sealed class NotificationGateNotices(
    Func<INotifications?> notifications,
    Func<IQuestionRelay?> relay,
    IDeliverySurfaceLifecycle? surface) : IGateNotices
{
    /// <summary>The source context the Factory's notifications are raised under.</summary>
    public const string Source = "factory";

    /// <summary>The subject type of a run's gate.</summary>
    public const string SubjectType = "run-gate";

    /// <summary>The choice ids of the questions this raises.</summary>
    public const string Approve = "approve";

    /// <inheritdoc cref="Approve"/>
    public const string Decline = "decline";

    /// <inheritdoc cref="Approve"/>
    public const string Revise = "revise";

    /// <inheritdoc cref="Approve"/>
    public const string Continue = "continue";

    /// <inheritdoc cref="Approve"/>
    public const string KeepWaiting = "wait";

    /// <summary>The labels a waiting question offers, mapped back onto the engine's decisions.</summary>
    public const string ContinueLabel = "Continue";

    /// <inheritdoc cref="ContinueLabel"/>
    public const string StopLabel = "Stop";

    private const string RelayHandle = "relay:";
    private const string NotificationHandle = "notification:";

    /// <inheritdoc />
    public async Task InformAsync(GateNotice notice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notice);

        if (notifications() is not { } owner) return;

        _ = await owner.PublishAsync(
            Draft(notice, NotificationKind.Alert, NotificationSeverity.Info, notice.Text, answer: null),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<string?> AskAsync(GateNotice notice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notice);

        if (relay() is { } questions && await SessionOfAsync(notice, cancellationToken).ConfigureAwait(false) is { } sessionId)
        {
            var asked = await questions.AskAsync(
                sessionId,
                ToolUseId(notice),
                [new RelayQuestion(notice.Text, Header: "Gate", Options: [new RelayOption(ContinueLabel, "Let the run go on."), new RelayOption(StopLabel, "Stop the run here.")])],
                cancellationToken).ConfigureAwait(false);

            if (asked.Succeeded) return RelayHandle + asked.Question!.Id.ToString("D");
        }

        var answer = new AnswerSpec(
        [
            new AnswerChoice(Approve, ContinueLabel, AnswerChoiceStyle.Primary),
            new AnswerChoice(Revise, "Revise", TakesText: true, Placeholder: "What should change?"),
            new AnswerChoice(Decline, StopLabel, AnswerChoiceStyle.Destructive),
        ]);

        return await PublishQuestionAsync(Draft(notice, NotificationKind.Question, NotificationSeverity.Warning, notice.Text, answer), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<GateReply?> ReadReplyAsync(string handle, CancellationToken cancellationToken = default)
    {
        if (Parse(handle, RelayHandle) is { } questionId)
        {
            // Read as the dialog's hook would, so the answer comes back here and the Manager does
            // not also deliver it to the session (ADR 0041 §2).
            if (relay() is not { } questions
                || await questions.WaitAsync(questionId, TimeSpan.Zero, cancellationToken).ConfigureAwait(false) is not { State: WaitingQuestionState.Answered } question
                || question.Answers.FirstOrDefault() is not { } reply)
            {
                return null;
            }

            return RelayReply(reply);
        }

        if (await AnswerAsync(handle, cancellationToken).ConfigureAwait(false) is not { } answer) return null;

        return answer.ChoiceIds.FirstOrDefault() switch
        {
            Approve => new GateReply(SequencerSteps.Approve, answer.Note),
            Revise => new GateReply(SequencerSteps.Revise, answer.Text ?? answer.Note),
            Decline => new GateReply(SequencerSteps.Decline, answer.Note),
            _ => null,
        };
    }

    /// <summary>A waiting question's reply as a decision: Continue approves, Stop declines, and the
    /// person's own words ask for a revision with them.</summary>
    internal static GateReply? RelayReply(RelayAnswer reply)
    {
        ArgumentNullException.ThrowIfNull(reply);

        if (reply.Choices.Contains(ContinueLabel, StringComparer.Ordinal)) return new GateReply(SequencerSteps.Approve, reply.Text);
        if (reply.Choices.Contains(StopLabel, StringComparer.Ordinal)) return new GateReply(SequencerSteps.Decline, reply.Text);
        return string.IsNullOrWhiteSpace(reply.Text) ? null : new GateReply(SequencerSteps.Revise, reply.Text);
    }

    /// <inheritdoc />
    public async Task<string?> AskToContinueAsync(GateNotice notice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notice);

        var answer = new AnswerSpec(
        [
            new AnswerChoice(Continue, "Continue anyway", AnswerChoiceStyle.Primary),
            new AnswerChoice(KeepWaiting, "Keep waiting"),
        ]);

        return await PublishQuestionAsync(
            Draft(notice, NotificationKind.Question, NotificationSeverity.Warning, $"The run parked at {notice.Step}. {notice.Text}", answer),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool?> ReadContinueAsync(string handle, CancellationToken cancellationToken = default) =>
        (await AnswerAsync(handle, cancellationToken).ConfigureAwait(false))?.ChoiceIds.FirstOrDefault() switch
        {
            Continue => true,
            KeepWaiting => false,
            _ => null,
        };

    /// <inheritdoc />
    public async Task CloseAsync(string handle, string reason, CancellationToken cancellationToken = default)
    {
        if (Parse(handle, RelayHandle) is { } questionId)
        {
            if (relay() is { } questions) _ = await questions.CloseAsync(questionId, WaitingQuestionCloseReason.AnsweredInSession, cancellationToken: cancellationToken).ConfigureAwait(false);
            return;
        }

        if (Parse(handle, NotificationHandle) is { } notificationId && notifications() is { } owner)
        {
            _ = await owner.CloseAsync(notificationId, reason, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<string?> PublishQuestionAsync(NotificationDraft draft, CancellationToken cancellationToken)
    {
        if (notifications() is not { } owner) return null;

        return await owner.PublishAsync(draft, cancellationToken).ConfigureAwait(false) is Ok<Guid> { Value: var id }
            ? NotificationHandle + id.ToString("D")
            : null;
    }

    private async Task<NotificationAnswer?> AnswerAsync(string handle, CancellationToken cancellationToken)
    {
        if (Parse(handle, NotificationHandle) is not { } notificationId || notifications() is not { } owner) return null;

        return await owner.GetAnswerAsync(notificationId, cancellationToken).ConfigureAwait(false) is Ok<NotificationAnswer?> { Value: { } answer }
            ? answer
            : null;
    }

    private async Task<string?> SessionOfAsync(GateNotice notice, CancellationToken cancellationToken)
    {
        if (surface is null) return null;

        var run = await surface.GetRunAsync(notice.Worktree, notice.RunId, cancellationToken).ConfigureAwait(false);
        return run?.SessionIds.LastOrDefault(id => !string.IsNullOrWhiteSpace(id));
    }

    /// <summary>The dialog id a gate's question is registered under: one per run, gate and visit,
    /// so a second ask for the same visit answers the question already registered.</summary>
    internal static string ToolUseId(GateNotice notice) =>
        string.Create(CultureInfo.InvariantCulture, $"factory:{notice.RunId}:{notice.Step}:{notice.ReachedAt?.UtcTicks ?? 0}");

    private static Guid? Parse(string handle, string prefix) =>
        handle.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParse(handle.AsSpan(prefix.Length), out var id) ? id : null;

    internal static NotificationDraft Draft(GateNotice notice, NotificationKind kind, NotificationSeverity severity, string text, AnswerSpec? answer)
    {
        var title = kind == NotificationKind.Alert ? $"Run passed {notice.Step}" : $"Run waits at {notice.Step}";

        return new NotificationDraft(
            new NotificationSource(Source, notice.RunId),
            new NotificationSubject(Source, SubjectType, string.Create(CultureInfo.InvariantCulture, $"{notice.RunId}/{notice.Step}")),
            kind,
            severity,
            Fit(title, 80),
            Fit(text, 180),
            $"{text}\n\nRun `{notice.RunId}` in {notice.Repository}, gate `{notice.Step}` ({notice.Kind}).",
            answer,
            Origin: new NotificationOrigin("Backlog", Fit(notice.Repository, NotificationOrigin.MaxPlaceLength), Via: "Factory gate"));
    }

    private static string Fit(string text, int length)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= length ? line : string.Concat(line.AsSpan(0, length - 1), "…");
    }
}
