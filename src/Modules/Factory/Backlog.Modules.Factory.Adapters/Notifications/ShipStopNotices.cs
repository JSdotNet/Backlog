using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Notifications.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Notifications;

/// <summary>
/// Tells the person a ship flow stopped (local ADR 0094 §2), as a warning alert on every paired
/// device, with the pull request one click away: from here the change is theirs to take on. One
/// per run — a later stop of the same run replaces nothing, because a flow stops once.
/// </summary>
public sealed partial class ShipStopNotices(Func<NotificationPublishing?> notifications, ILogger<ShipStopNotices>? logger = null) : IShipNotices
{
    /// <summary>The boundary a ship notice comes from.</summary>
    public const string Context = "factory";

    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;

    /// <inheritdoc />
    public async Task StoppedAsync(ShipStop stop, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stop);

        if (notifications() is not { } port) return;

        var pull = $"{stop.Repository}#{stop.PullRequest}";
        var link = NotificationOrigin.IsOpenLink(stop.Url) ? stop.Url : null;
        var body = $"The ship flow stopped watching **{pull}**: {stop.Reason}\n\n"
            + "Nothing merges it now. Take it from here"
            + (link is null ? "." : $": [open the pull request]({link}).");

        try
        {
            var result = await port.Publish.Handle(new PublishNotification.Command(new NotificationDraft(
                    new NotificationSource(Context, $"ship/{stop.RunId}"),
                    new NotificationSubject(Context, "ship", stop.RunId),
                    NotificationKind.Alert,
                    NotificationSeverity.Warning,
                    NotificationText.Cut($"Ship flow stopped on {pull}", 80),
                    NotificationText.Cut(stop.Reason, 180),
                    body,
                    DeepLink: link,
                    Origin: NotificationOrigin.Fit(NotificationOrigins.Backlog, $"Factory · {pull}"))), cancellationToken).ToIdAsync().ConfigureAwait(false);

            if (result is JSdotNet.Results.Failure { Error: var error }) NoticeNotRaised(_logger, pull, error.Message);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            NoticeFailed(_logger, exception, pull);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The ship flow's stop notice for {PullRequest} was refused: {Reason}")]
    private static partial void NoticeNotRaised(ILogger logger, string pullRequest, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The ship flow's stop notice for {PullRequest} could not be raised")]
    private static partial void NoticeFailed(ILogger logger, Exception exception, string pullRequest);
}
