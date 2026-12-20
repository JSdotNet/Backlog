using Android.App;

using Backlog.Mobile.UI.Notifications;

using Firebase.Messaging;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.Mobile;

/// <summary>
/// Where Firebase hands this app its token and the data-only, high-priority messages
/// Notification Hubs relays, so this runs whether the app is on screen or not running.
/// A message names a notification and its state; the phone pulls the feed first, then shows
/// the entry or takes it out of the tray. A pull that fails still shows the message's own words,
/// without actions.
/// </summary>
/// <remarks>Decision: local ADR 0039 §4. The work is waited for under <see cref="Budget"/>, since
/// Firebase may end the process once <see cref="OnMessageReceived"/> returns (.devbook/arc42/adr/guidelines/0004-observability-and-resilience.md).</remarks>
[Service(Exported = false)]
[IntentFilter(new[] { "com.google.firebase.MESSAGING_EVENT" })]
public sealed partial class BacklogFirebaseMessagingService : FirebaseMessagingService
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(15);

    // The binding marks this override "deprecated" and names no replacement; Firebase's own
    // Android API still has onNewToken as the one place a refreshed token arrives. The base
    // method does nothing, so it is not called.
#pragma warning disable CS0672
    public override void OnNewToken(string token)
#pragma warning restore CS0672
    {
        if (IPlatformApplication.Current?.Services.GetService<PushRegistration>() is { } registration)
        {
            // Not awaited: registration is bounded and reports its own failures, and the next
            // start of the app tries again.
            _ = registration.TokenRefreshedAsync(token);
        }
    }

    public override void OnMessageReceived(RemoteMessage message)
    {
        base.OnMessageReceived(message);

        var services = IPlatformApplication.Current?.Services;
        if (services is null || PushMessage.Parse(message.Data?.AsReadOnly()) is not { } push) return;

        try
        {
            // A worker thread Firebase owns, which must not return before the tray is drawn.
            if (!Task.Run(() => ShowAsync(services, push)).Wait(Budget))
            {
                if (services.GetService<ILogger<BacklogFirebaseMessagingService>>() is { } logger)
                    LogPushNotShownInBudget(logger, Budget);
            }
        }
        catch (AggregateException ex)
        {
            if (services.GetService<ILogger<BacklogFirebaseMessagingService>>() is { } logger)
                LogPushNotShown(logger, ex.InnerException?.GetType().Name);
        }
    }

    private static async Task ShowAsync(IServiceProvider services, PushMessage push)
    {
        var presenter = services.GetRequiredService<PushTrayPresenter>();
        var projection = services.GetRequiredService<NotificationViewProjection>();

        // Settled: out of the tray at once, whatever the pull then says.
        if (!push.Shows) presenter.Cancel(push.Id);

        try
        {
            using var budget = new CancellationTokenSource(Budget - TimeSpan.FromSeconds(3));
            await projection.PullAsync(budget.Token);
        }
        catch (Exception ex)
        {
            if (services.GetService<ILogger<BacklogFirebaseMessagingService>>() is { } logger)
                LogPullAfterPushUnanswered(logger, ex.GetType().Name);
        }

        if (!push.Shows) return;

        if (PushTray.Entry(push, projection.Find(push.Id)) is { } entry)
        {
            presenter.Show(entry);
        }
        else
        {
            presenter.Cancel(push.Id);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A push was not shown within {Budget}; the tray may not hold it.")]
    private static partial void LogPushNotShownInBudget(ILogger logger, TimeSpan budget);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A push could not be shown: {Error}")]
    private static partial void LogPushNotShown(ILogger logger, string? error);

    [LoggerMessage(Level = LogLevel.Information, Message = "The pull after a push did not answer: {Error}")]
    private static partial void LogPullAfterPushUnanswered(ILogger logger, string error);
}
