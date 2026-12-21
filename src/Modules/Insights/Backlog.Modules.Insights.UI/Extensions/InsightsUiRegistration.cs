using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.UI.Extensions;

/// <summary>
/// Wires what the pane itself brings: the Insights page on the settings screen.
/// <para>
/// The provider adapters and the cross-context joins are <c>AddInsightsAdapters()</c>'s,
/// so this project hosts without any provider client. The machine filter's
/// <c>IMachineRegistry</c> is <c>AddMachineRegistry()</c>'s (local ADR 0073 §7, local ADR 0103).
/// </para>
/// </summary>
public static class InsightsUiRegistration
{
    public static IServiceCollection AddInsightsUi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddInsightsSettings();

        return services;
    }
}
