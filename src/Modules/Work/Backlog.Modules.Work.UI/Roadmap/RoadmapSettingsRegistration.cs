using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// Puts Work's capacity page on the settings screen: the working week.
/// </summary>
/// <remarks>
/// Term: .devbook/domain/work/context.md#working-week (local ADR 0073 §1, local ADR 0019)
/// Offered with no switch, as the <see cref="SettingsSection"/> this adds; its id stays fixed
/// so a remembered settings page still opens it.
/// </remarks>
public static class RoadmapSettingsRegistration
{
    /// <summary>The working week's page: straight after the Insights page.</summary>
    public const int WorkingWeekOrder = 20;

    public static IServiceCollection AddRoadmapSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(SettingsSection)
                && descriptor.ImplementationInstance is SettingsSection { Id: "working-week" }))
        {
            return services;
        }

        services.AddSingleton(new SettingsSection(
            "working-week",
            "Working week",
            WorkingWeekOrder,
            typeof(WorkingWeekSettings),
            Group: SettingsGroup.ProductAreas,
            CardTitles: [WorkingWeekSettings.CardTitle]));

        return services;
    }
}
