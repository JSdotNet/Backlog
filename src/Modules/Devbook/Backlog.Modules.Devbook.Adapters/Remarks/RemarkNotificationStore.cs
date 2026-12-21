using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Remarks;
using Backlog.Modules.Notifications.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Devbook.Adapters.Remarks;

/// <summary>
/// The remark store as every caller sees it, watched for a remark that arrives and one that
/// ends (<c>.devbook/domain/notifications/context.md</c>), by Devbook's
/// <see cref="RemarkAlertRules"/>: a remark synced in through
/// <see cref="IDevbookAnnotationStore.Apply"/> raises an info alert linking its chapter
/// (<see cref="DevbookNotificationSubjects.ChapterLink"/>); one that leaves open closes every
/// notification about it with <see cref="DevbookNotificationSubjects.ResolvedReason"/>. Both
/// are started, not awaited, after the write; a failure is logged, and
/// <see cref="RemarkSubjectProbe"/> asks again about a missed close at the next start.
/// </summary>
public sealed partial class RemarkNotificationStore(
    IDevbookAnnotationStore inner,
    Func<NotificationPublishing?> notifications,
    ILogger<RemarkNotificationStore>? logger = null,
    TimeProvider? time = null) : IDevbookAnnotationStore
{
    private const int MaxTitleLength = 80;
    private const int MaxSummaryLength = 180;

    private readonly IDevbookAnnotationStore _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly Func<NotificationPublishing?> _notifications = notifications ?? throw new ArgumentNullException(nameof(notifications));
    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public event Action? Changed
    {
        add => _inner.Changed += value;
        remove => _inner.Changed -= value;
    }

    public IReadOnlyList<DevbookAnnotation> List(string? repositoryAlias, string chapterPath, string? branch = null) =>
        _inner.List(repositoryAlias, chapterPath, branch);

    public DevbookAnnotation? Find(Guid id) => _inner.Find(id);

    public DevbookAnnotation Add(
        string? repositoryAlias,
        string chapterPath,
        int blockIndex,
        string author,
        string? blockHash = null,
        DevbookAnnotationKind kind = DevbookAnnotationKind.Comment,
        string? branch = null,
        string? quote = null) =>
        _inner.Add(repositoryAlias, chapterPath, blockIndex, author, blockHash, kind, branch, quote);

    public void Edit(Guid id, string body) => _inner.Edit(id, body);

    public void SetResolved(Guid id, bool resolved) => Watching(id, () => _inner.SetResolved(id, resolved));

    public void Delete(Guid id) => Watching(id, () => _inner.Delete(id));

    public void Apply(DevbookAnnotation replicated)
    {
        ArgumentNullException.ThrowIfNull(replicated);

        var before = _inner.Find(replicated.Id);

        Watching(replicated.Id, () => _inner.Apply(replicated));

        var after = _inner.Find(replicated.Id);
        if (RemarkAlertRules.Arrived(before, after, _time.GetUtcNow()))
        {
            LastAlert = AlertAsync(after!);
        }
    }

    /// <summary>Straight through, and silent: an imported remark was read out of the
    /// repository's own chapter on this device, not left on another one, so it raises
    /// no alert however recent its fence's date. Nothing it writes was open here
    /// before, so nothing closes either.</summary>
    public int ImportIfAbsent(IReadOnlyList<DevbookAnnotation> imported) =>
        _inner.ImportIfAbsent(imported);

    public IReadOnlyList<DevbookAnnotation> ListChangedSince(DateTimeOffset watermark) =>
        _inner.ListChangedSince(watermark);

    /// <summary>The close started by the last call that ended a remark; what a test awaits.</summary>
    internal Task LastClose { get; private set; } = Task.CompletedTask;

    /// <summary>The alert started by the last remark that arrived; what a test awaits.</summary>
    internal Task LastAlert { get; private set; } = Task.CompletedTask;

    private void Watching(Guid id, Action write)
    {
        var before = _inner.Find(id);

        write();

        if (RemarkAlertRules.Ended(before, _inner.Find(id)))
        {
            LastClose = CloseAsync(id);
        }
    }

    private static NotificationSubject Subject(Guid id) =>
        new(DevbookNotificationSubjects.Context, DevbookNotificationSubjects.Remark, DevbookNotificationSubjects.Id(id));

    private async Task AlertAsync(DevbookAnnotation remark)
    {
        try
        {
            if (_notifications() is not { } notifications) return;

            var published = await notifications.Publish.Handle(new PublishNotification.Command(Draft(remark))).ToIdAsync().ConfigureAwait(false);
            if (published is Failure { Error: var firstError }) AlertNotRaised(_logger, remark.Id, firstError.Message);
        }
        catch (Exception exception)
        {
            AlertRaiseFailed(_logger, exception, remark.Id);
        }
    }

    /// <summary>The alert: "Remark left on &lt;chapter&gt;", the remark's words as the summary
    /// and quoted in the body, about the remark, linking to its chapter.</summary>
    internal static NotificationDraft Draft(DevbookAnnotation remark)
    {
        var chapter = OneLine(remark.ChapterPath);
        var words = OneLine(remark.Body);
        var quoted = string.Join('\n', remark.Body.Trim().Split('\n').Select(line => "> " + line.TrimEnd('\r')));

        return new NotificationDraft(
            new NotificationSource(DevbookNotificationSubjects.Context, DevbookNotificationSubjects.Id(remark.Id)),
            Subject(remark.Id),
            NotificationKind.Alert,
            NotificationSeverity.Info,
            NotificationText.Cut("Remark left on " + chapter, MaxTitleLength),
            NotificationText.Cut(words, MaxSummaryLength),
            $"""
            A remark was left on `{chapter}`{(string.IsNullOrWhiteSpace(remark.Author) ? string.Empty : $" by {OneLine(remark.Author)}")}:

            {quoted}
            """,
            DeepLink: DevbookNotificationSubjects.ChapterLink(remark.RepositoryAlias, remark.ChapterPath),
            Origin: NotificationOrigin.Fit(NotificationOrigins.Backlog, chapter, askedBy: remark.Author));
    }

    private static string OneLine(string? text) => NotificationText.OneLine(text);

    private async Task CloseAsync(Guid id)
    {
        try
        {
            if (_notifications() is not { } notifications) return;

            var closed = await notifications.CloseForSubject.Handle(new CloseNotificationsForSubject.Command(Subject(id), DevbookNotificationSubjects.ResolvedReason)).ToCountAsync().ConfigureAwait(false);
            if (closed is Failure { Error: var firstError }) NotificationsNotClosed(_logger, id, firstError.Message);
        }
        catch (Exception exception)
        {
            ClosingNotificationsFailed(_logger, exception, id);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "No alert was raised for remark {Id}: {Error}")]
    private static partial void AlertNotRaised(ILogger logger, Guid id, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Raising the alert for remark {Id} failed; the remark is kept.")]
    private static partial void AlertRaiseFailed(ILogger logger, Exception exception, Guid id);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Notifications about remark {Id} were not closed: {Error}")]
    private static partial void NotificationsNotClosed(ILogger logger, Guid id, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closing the notifications about remark {Id} failed; the next start's probe asks again.")]
    private static partial void ClosingNotificationsFailed(ILogger logger, Exception exception, Guid id);
}
