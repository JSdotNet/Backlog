using System.Globalization;
using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Notifications.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Notifications;

/// <summary>
/// How the merge queue reaches the person (local ADR 0081 §7), through Notifications (ADR 0039):
/// <list type="bullet">
/// <item>a merge in the spot-check share is a question with <b>Looks right</b> and <b>Revert</b>,
/// read back at the queue's next look — the Factory's answer handler takes it and does nothing,
/// as it does for a gate;</item>
/// <item>a merge that turned its target red is a critical alert: what reverted it, and that the
/// repository is paused;</item>
/// <item>a pause after failures in a row is a critical alert too: that the repository stays
/// paused until the person resumes it on the Factory map;</item>
/// <item>a pause that lifted is an informational alert.</item>
/// </list>
/// Every call is best effort: a refusal is logged, and the queue never stops for it.
/// </summary>
public sealed partial class MergeQueueNotices(Func<INotifications?> notifications, ILogger<MergeQueueNotices>? logger = null) : IMergeQueueNotices
{
    /// <summary>The source context the Factory's notifications are raised under.</summary>
    public const string Context = "factory";

    /// <summary>The subject type of a merge.</summary>
    public const string SubjectType = "merge";

    /// <summary>The spot-check's choice ids.</summary>
    public const string LooksRight = "looks-right";

    /// <inheritdoc cref="LooksRight"/>
    public const string Revert = "revert";

    private const string Handle = "notification:";

    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;

    /// <inheritdoc />
    public async Task<string?> SpotCheckAsync(MergeNotice merge, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(merge);

        var pull = PullOf(merge);
        var answer = new AnswerSpec(
        [
            new AnswerChoice(LooksRight, "Looks right", AnswerChoiceStyle.Primary),
            new AnswerChoice(Revert, "Revert", AnswerChoiceStyle.Destructive),
        ]);

        var id = await PublishAsync(
            new NotificationDraft(
                new NotificationSource(Context, $"merge/{merge.RunId}"),
                Subject(merge),
                NotificationKind.Question,
                NotificationSeverity.Info,
                NotificationText.Cut($"Spot-check {pull}", 80),
                NotificationText.Cut($"The merge queue merged {pull} into {merge.Target}. Does it look right?", 180),
                $"Backlog's merge queue merged **{pull}** into `{merge.Target}`, and this merge falls in the spot-check share."
                    + "\n\n**Looks right** lets it stand. **Revert** opens a pull request reverting it, which Backlog merges once its checks pass."
                    + (Link(merge) is { } link ? $"\n\n[Open the pull request]({link})" : string.Empty),
                answer,
                DeepLink: Link(merge),
                Origin: NotificationOrigin.Fit(NotificationOrigins.Backlog, $"Factory · {pull}")),
            pull,
            cancellationToken).ConfigureAwait(false);

        return id is { } published ? Handle + published.ToString("D") : null;
    }

    /// <inheritdoc />
    public async Task<SpotCheckAnswer?> ReadSpotCheckAsync(string handle, CancellationToken cancellationToken = default)
    {
        if (Parse(handle) is not { } id || notifications() is not { } port) return null;

        try
        {
            return await port.GetAnswerAsync(id, cancellationToken).ConfigureAwait(false) is Ok<NotificationAnswer?> { Value: { } answer }
                ? answer.ChoiceIds.FirstOrDefault() switch
                {
                    LooksRight => SpotCheckAnswer.LooksRight,
                    Revert => SpotCheckAnswer.Revert,
                    _ => null,
                }
                : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            NoticeFailed(_logger, exception, handle);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task CloseSpotCheckAsync(string handle, string reason, CancellationToken cancellationToken = default)
    {
        if (Parse(handle) is not { } id || notifications() is not { } port) return;

        try
        {
            _ = await port.CloseAsync(id, reason, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            NoticeFailed(_logger, exception, handle);
        }
    }

    /// <inheritdoc />
    public async Task PausedAsync(MergeNotice merge, string reason, PauseCause held, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(merge);

        var pull = PullOf(merge);
        _ = await PublishAsync(
            new NotificationDraft(
                new NotificationSource(Context, $"merge/{merge.RunId}"),
                Subject(merge),
                NotificationKind.Alert,
                NotificationSeverity.Critical,
                NotificationText.Cut($"{merge.Target} turned red: {merge.Repository} paused", 80),
                NotificationText.Cut(reason, 180),
                held == PauseCause.FailuresInARow
                    ? $"{reason}\n\n**{merge.Repository}** stays paused for failures in a row: the merge queue merges nothing there and no run starts until you resume it on the Factory map, and then until `{merge.Target}` is green again. Its autonomy level is unchanged."
                    : $"{reason}\n\n**{merge.Repository}** is paused: the merge queue merges nothing there and no run starts until `{merge.Target}` is green again. Its autonomy level is unchanged.",
                DeepLink: Link(merge),
                Origin: NotificationOrigin.Fit(NotificationOrigins.Backlog, $"Factory · {pull}")),
            pull,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task FailuresPausedAsync(RepositoryPause pause, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pause);

        _ = await PublishAsync(
            new NotificationDraft(
                new NotificationSource(Context, $"pause/{pause.Repository}"),
                new NotificationSubject(Context, "pause", pause.Repository),
                NotificationKind.Alert,
                NotificationSeverity.Critical,
                NotificationText.Cut($"{pause.Repository} paused after failures in a row", 80),
                NotificationText.Cut(pause.Reason, 180),
                $"{pause.Reason}\n\n**{pause.Repository}** is paused: no run starts there and the merge queue merges nothing until you resume it on the Factory map. Its autonomy level is unchanged.",
                Origin: NotificationOrigin.Fit(NotificationOrigins.Backlog, $"Factory · {pause.Repository}")),
            pause.Repository,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ResumedAsync(RepositoryPause pause, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pause);

        var text = pause.Cause == PauseCause.FailuresInARow
            ? $"{pause.Repository} resumed on the Factory map: runs start and the merge queue merges there again, and the failures before it no longer count."
            : $"{pause.Target} is green again, so {pause.Repository} resumed: the merge queue merges and runs start there again.";
        _ = await PublishAsync(
            new NotificationDraft(
                new NotificationSource(Context, $"pause/{pause.Repository}"),
                new NotificationSubject(Context, "pause", pause.Repository),
                NotificationKind.Alert,
                NotificationSeverity.Info,
                NotificationText.Cut($"{pause.Repository} resumed", 80),
                NotificationText.Cut(text, 180),
                text,
                Origin: NotificationOrigin.Fit(NotificationOrigins.Backlog, $"Factory · {pause.Repository}")),
            pause.Repository,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<Guid?> PublishAsync(NotificationDraft draft, string about, CancellationToken cancellationToken)
    {
        if (notifications() is not { } port) return null;

        try
        {
            var result = await port.PublishAsync(draft, cancellationToken).ConfigureAwait(false);
            if (result is Ok<Guid> ok) return ok.Value;
            if (result is Error error) NoticeNotRaised(_logger, about, error.Message);
            if (result is Failure { Error: var firstError }) NoticeNotRaised(_logger, about, firstError.Message);
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            NoticeFailed(_logger, exception, about);
            return null;
        }
    }

    private static NotificationSubject Subject(MergeNotice merge) =>
        new(Context, SubjectType, string.Create(CultureInfo.InvariantCulture, $"{merge.Repository}#{merge.PullRequest}"));

    private static string PullOf(MergeNotice merge) => string.Create(CultureInfo.InvariantCulture, $"{merge.Repository}#{merge.PullRequest}");

    private static string? Link(MergeNotice merge) => NotificationOrigin.IsOpenLink(merge.Url) ? merge.Url : null;

    private static Guid? Parse(string handle) =>
        handle.StartsWith(Handle, StringComparison.Ordinal) && Guid.TryParse(handle.AsSpan(Handle.Length), out var id) ? id : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "The merge queue's notice about {Subject} was refused: {Reason}")]
    private static partial void NoticeNotRaised(ILogger logger, string subject, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The merge queue's notice about {Subject} could not be raised or read")]
    private static partial void NoticeFailed(ILogger logger, Exception exception, string subject);
}
