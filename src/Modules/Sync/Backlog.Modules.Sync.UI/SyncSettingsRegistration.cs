using Backlog.Modules.Sync.Abstractions;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Sync.UI;

/// <summary>
/// Puts the Devices page on the settings screen.
/// </summary>
/// <remarks>
/// <para>
/// Whether a host's settings screen carries the page is the host's decision; the shell
/// knows it only as the <see cref="SettingsSection"/> this adds. Offered behind
/// <see cref="SyncFeatures.Sync"/>: while sync is off the menu marks the page Off.
/// </para>
/// </remarks>
public static class SyncSettingsRegistration
{
    /// <summary>The Devices page's place among the Product areas pages: last.</summary>
    public const int Order = 50;

    public static IServiceCollection AddSyncSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(new SettingsSection(
            "devices",
            "Devices",
            Order,
            typeof(DevicesSettings),
            SyncFeatures.Sync,
            SettingsGroup.ProductAreas,
            CardTitles: DevicesSettings.CardTitles,
            BadgeSource: typeof(DevicePairingBadgeSource)));

        // The value the menu draws beside the page's name, a singleton as
        // ISettingsBadgeSource asks: the shell holds it while the screen is open.
        services.TryAddSingleton<DevicePairingBadgeSource>();

        return services;
    }
}
