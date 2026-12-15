using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// The <see cref="INotificationAnswerHandler"/> for the <c>sessions</c> source. An answer
/// whose source key is a waiting question's id goes to the <see cref="QuestionRelay"/>
/// (local ADR 0041), which records it and routes it to the waiting hook or into a delivery.
/// Otherwise it is the answer to a run's "Approve or revise" question, recorded on the run
/// as its Personal Validation decision (<see cref="ValidationQuestions"/>), and an Approve +
/// follow-up first files the follow-up entry after the gated entry through Work's
/// <see cref="ITaskFollowUps"/>. The flow reads the decision back from the run, and the pull
/// request is opened at the desktop.
/// <para>
/// Idempotent, as the contract asks: the run and its worktree are read from the answer's
/// source key, and the run file records which question it was answered through, so a
/// replayed answer changes nothing and files nothing. A run that no longer exists has
/// nothing to record on.
/// </para>
/// <para>
/// The follow-up is filed with the run's gate let go — decide under it, release it, file,
/// then record under it again, re-checked — so the run file is never held while another
/// store is awaited. Filing is idempotent on the notification id, so a store that throws
/// leaves the answer to be delivered again. A follow-up Tasks refuses — the gated entry is
/// gone — still records the approval with the person's words, and no follow-up.
/// </para>
/// </summary>
public sealed partial class SessionValidationAnswers(
    IDeliverySurfaceLifecycle lifecycle,
    ILogger<SessionValidationAnswers>? logger = null,
    ITaskFollowUps? followUps = null,
    QuestionRelay? relay = null)
    : INotificationAnswerHandler
{
    private readonly IDeliverySurfaceLifecycle _lifecycle = lifecycle ?? throw new ArgumentNullException(nameof(lifecycle));
    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;

    public string Source => SessionNotificationSubjects.Context;

    public async Task HandleAnswerAsync(NotificationAnswer answer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (relay is not null && await relay.HandleAnswerAsync(answer, cancellationToken).ConfigureAwait(false)) return;

        if (SessionNotificationSubjects.ParseValidationSourceKey(answer.Source.Key) is not { } named)
        {
            AnswerNamesNoRun(_logger, answer.Source.Key);
            return;
        }

        if (_lifecycle is not LocalDeliverySurfaceLifecycle local)
        {
            NoLocalRunFiles(_logger, named.RunId);
            return;
        }

        var step = await local.DecideValidationAnswerAsync(named.Worktree, named.RunId, answer, cancellationToken).ConfigureAwait(false);

        if (step.Kind is not ValidationAnswerKind.FileFollowUp)
        {
            switch (step.Recorded)
            {
                case ValidationRecord.Recorded: AnswerRecorded(_logger, named.RunId); break;
                case ValidationRecord.Dismissed: QuestionDismissed(_logger, named.RunId); break;
                case ValidationRecord.DesktopStands: DesktopDecisionStands(_logger, named.RunId); break;
                default: AnswerChangedNothing(_logger, named.RunId); break;
            }

            return;
        }

        var followUp = await FileAsync(step.Gated!, answer, named.RunId, cancellationToken).ConfigureAwait(false);
        var recorded = await local.RecordValidationAnswerAsync(named.Worktree, named.RunId, answer, followUp, cancellationToken).ConfigureAwait(false);

        if (recorded is not ValidationRecord.Recorded && followUp is { } filed)
        {
            // The narrow window the gate was let go for: the desktop decided while Tasks
            // filed. Its decision stands; the entry stays, for the person to keep or drop.
            DecidedWhileFollowUpFiled(
                _logger,
                named.RunId,
                filed);
        }
    }

    /// <summary>The follow-up's id, or null where none could be filed for good — no Tasks
    /// composed, or Tasks refusing it. A store that throws is left to throw.</summary>
    private async Task<Guid?> FileAsync(GatedEntry gated, NotificationAnswer answer, string runId, CancellationToken cancellationToken)
    {
        if (followUps is null)
        {
            NoFollowUpsComposed(_logger, runId);
            return null;
        }

        var filed = await followUps
            .FileAfterAsync(new TaskFollowUpRequest(gated, answer.Text!.Trim(), answer.NotificationId), cancellationToken)
            .ConfigureAwait(false);

        return filed switch
        {
            Ok<Guid>(var followUpId) => followUpId,
            Error error => NotFiled(error),
            Failure { Error: var error } => NotFiled(error),
        };

        Guid? NotFiled(Error error)
        {
            FollowUpNotFiled(
                _logger,
                runId,
                error.Code);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "An answer with source key {Key} names no run; nothing to do.")]
    private static partial void AnswerNamesNoRun(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Debug, Message = "No local run files are composed; the answer about run {Run} is not recorded.")]
    private static partial void NoLocalRunFiles(ILogger logger, string run);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Recorded the validation answer on run {Run}.")]
    private static partial void AnswerRecorded(ILogger logger, string run);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The validation question about run {Run} was dismissed; nothing is recorded on the run.")]
    private static partial void QuestionDismissed(ILogger logger, string run);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Run {Run} was decided at the desktop first; that decision stands.")]
    private static partial void DesktopDecisionStands(ILogger logger, string run);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The validation answer about run {Run} changed nothing.")]
    private static partial void AnswerChangedNothing(ILogger logger, string run);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Run {Run} was decided at the desktop while follow-up {FollowUp} was filed; the desktop's decision stands and the follow-up is kept.")]
    private static partial void DecidedWhileFollowUpFiled(ILogger logger, string run, Guid followUp);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No Tasks follow-ups are composed; run {Run} records the approval without a follow-up.")]
    private static partial void NoFollowUpsComposed(ILogger logger, string run);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The follow-up asked for on run {Run} was not filed ({Error}); the approval is recorded with its words and no follow-up.")]
    private static partial void FollowUpNotFiled(ILogger logger, string run, string error);
}
