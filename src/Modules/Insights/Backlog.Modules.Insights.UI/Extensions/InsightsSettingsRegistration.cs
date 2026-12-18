using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.UI.Extensions;

/// <summary>
/// Puts Insights' page on the settings screen: the weekly usage reset and
/// the spend budget. The working week is Work's, and its page is the plan UI's
/// (<c>RoadmapSettingsRegistration</c>, local ADR 0073 §1).
/// </summary>
/// <remarks>
/// The shell knows the page only as the <see cref="SettingsSection"/> this adds, from
/// <see cref="InsightsUiRegistration.AddInsightsUi"/>; it has no switch.
/// </remarks>
public static class InsightsSettingsRegistration
{
    /// <summary>The Insights page's place among the Product areas pages: first.</summary>
    public const int Order = 10;

    public static IServiceCollection AddInsightsSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(new SettingsSection(
            "insights",
            "Insights",
            Order,
            typeof(InsightsSettings),
            null,
            SettingsGroup.ProductAreas,
            CardTitles: [InsightsSettings.UsageResetCardTitle, InsightsSettings.SpendBudgetCardTitle]));

        return services;
    }
}
