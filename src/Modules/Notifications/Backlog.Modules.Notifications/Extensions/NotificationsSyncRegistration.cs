using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.FileSystem;
using Backlog.Modules.Notifications.Sync;
using Backlog.Modules.Sync.Contracts.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Notifications.Extensions;

/// <summary>The Notifications context's half of the notification exchange and of the pairing
/// questions (local ADR 0085 §11): what an owner desktop that composes <c>AddNotificationsModule()</c>
/// registers beside <c>AddSyncClient</c> and <c>AddNotificationSyncClient</c>.</summary>
public static class NotificationsSyncRegistration
{
    /// <summary>
    /// Registers <see cref="NotificationReplication"/> behind <see cref="INotificationReplication"/>
    /// over the module's snapshots and reply gate, and whichever of <see cref="INotifications"/>
    /// and <see cref="INotificationRepositorySource"/> the head composes; <see cref="PairingNotices"/>
    /// behind <see cref="IPairingNotices"/>; and <see cref="NotificationImageFiles"/> behind
    /// <see cref="INotificationImageFiles"/>, which the owner's centre draws a screenshot from and
    /// the exchange uploads it from. Transient ports, like the exchange that asks for them: they
    /// hold nothing. A port the head registered first is kept.
    /// </summary>
    public static IServiceCollection AddNotificationsSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<INotificationReplication, NotificationReplication>();
        services.TryAddTransient<IPairingNotices, PairingNotices>();
        services.TryAddSingleton<INotificationImageFiles, NotificationImageFiles>();

        return services;
    }
}
