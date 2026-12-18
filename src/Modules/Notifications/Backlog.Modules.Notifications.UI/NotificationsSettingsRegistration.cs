using global::Backlog.Modules.Notifications.Abstractions;
using global::Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Notifications.UI;

/// <summary>
/// Puts the Notifications page on the settings screen, on the precedent of
/// <c>AddSyncSettings</c>: whether a host's settings screen carries it is the host's decision, and
/// the shell knows the page only as the <see cref="SettingsSection"/> this adds.
/// </summary>
/// <remarks>
/// Offered behind <see cref="NotificationsFeatures.Notifications"/>. The page needs an owner
/// instance (<c>AddNotificationsModule()</c>), so a desktop host adds it and the phone does not,
/// with <see cref="TestNotificationAnswers"/> registered so a test answer is taken once.
/// </remarks>
public static class NotificationsSettingsRegistration
{
    /// <summary>The Notifications page's place among the Product areas pages: after the Devices
    /// page (50), whose pairing it tries out.</summary>
    public const int Order = 60;

    public static IServiceCollection AddNotificationsSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(new SettingsSection(
            "notifications",
            "Notifications",
            Order,
            typeof(NotificationsSettings),
            NotificationsFeatures.Notifications,
            SettingsGroup.ProductAreas,
            CardTitles: NotificationsSettings.CardTitles));

        return services;
    }
}
