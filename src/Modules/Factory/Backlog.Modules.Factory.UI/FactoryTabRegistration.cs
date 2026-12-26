using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel;
using Backlog.UI.Components.Icons;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.UI;

/// <summary>
/// Supplies the Factory tab to the Devbook as a <see cref="DevbookSuppliedTab"/>, offered behind
/// <see cref="FactoryFeatures.Factory"/> (local ADR 0094 §23), so with the flag off nothing of it
/// shows. The tab reads and saves through <see cref="IFactoryConfigurations"/>, which
/// <c>AddFactory()</c> registers.
/// </summary>
public static class FactoryTabRegistration
{
    /// <summary>The tab's id among the Devbook's tabs.</summary>
    public const string TabId = "factory";

    /// <summary>The tab's place among the tabs other contexts supply.</summary>
    public const int Order = 10;

    /// <summary>Safe to call twice: a second call adds nothing, so the Devbook's refusal of a
    /// taken id is not tripped.</summary>
    public static IServiceCollection AddFactoryTab(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(DevbookSuppliedTab)
                && descriptor.ImplementationInstance is DevbookSuppliedTab { Id: TabId }))
        {
            return services;
        }

        services.AddSingleton(new DevbookSuppliedTab(
            TabId,
            "Factory",
            Order,
            typeof(FactorySurface),
            typeof(FactoryIcon),
            FactoryFeatures.Factory));

        // The page was a surface of its own under this id (local ADR 0098 §4).
        services.AddSingleton(new OlderSurfaceId(
            TabId,
            DevbookSurfaceQuery.SurfaceId,
            new Dictionary<string, string>(StringComparer.Ordinal) { [DevbookSurfaceQuery.Tab] = TabId },
            FactoryFeatures.Factory));

        return services;
    }
}
