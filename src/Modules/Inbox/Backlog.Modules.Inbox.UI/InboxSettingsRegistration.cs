using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Inbox.UI;

/// <summary>
/// Puts the Inbox's page on the settings screen.
/// </summary>
/// <remarks>
/// <para>
/// An extension method on the precedent of <see cref="InboxAiContentRegistration"/>:
/// whether a host's settings screen carries the Inbox is the host's decision, and
/// the shell knows the page only as the <see cref="SettingsSection"/> this adds.
/// </para>
/// <para>
/// Offered with no feature key: the Inbox is always on, so the menu never marks
/// the page Off.
/// </para>
/// </remarks>
public static class InboxSettingsRegistration
{
    /// <summary>The Inbox page's place among the Product areas pages: after the
    /// Insights page and Work's Working week page.</summary>
    public const int Order = 30;

    public static IServiceCollection AddInboxSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(new SettingsSection(
            "inbox",
            "Inbox",
            Order,
            typeof(InboxSettings),
            FeatureKey: null,
            SettingsGroup.ProductAreas,
            CardTitles: [InboxSettings.CardTitle],
            BadgeSource: typeof(InboxRoutingRulesBadgeSource)));

        // The value the menu draws beside the page's name, a singleton as
        // ISettingsBadgeSource asks: the shell holds it while the screen is open.
        services.TryAddSingleton<InboxRoutingRulesBadgeSource>();

        return services;
    }
}
