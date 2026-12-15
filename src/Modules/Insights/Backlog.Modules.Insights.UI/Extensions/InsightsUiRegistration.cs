using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.UI.Extensions;

/// <summary>
/// Wires what the pane itself brings: the Insights page on the settings screen.
/// <para>
/// The provider adapters are not here. They live in
/// <c>Backlog.Modules.Insights.Adapters</c> and are registered there —
/// <c>AddInsightsAdapters()</c> — so this project hosts without any provider client,
/// together with the joins with Sessions, Devbook and Work, such as
/// <c>IAssistantSessionSource</c>. The machine filter reads Dev PCs'
/// <c>IMachineRegistry</c>, which <c>AddDevPcAdapters()</c> registers (local ADR 0073 §7).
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
