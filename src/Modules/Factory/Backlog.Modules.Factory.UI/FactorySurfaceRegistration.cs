using Backlog.Modules.Factory.Abstractions;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.UI;

/// <summary>
/// Puts the Factory tab in the shell as a takeover-group <see cref="ShellSurface"/> (local ADR
/// 0098 §2), offered behind <see cref="FactoryFeatures.Factory"/> (local ADR 0094 §23), so with
/// the flag off nothing of it shows. The tab reads and saves through
/// <see cref="IFactoryConfigurations"/>, which <c>AddFactory()</c> registers, and the window's
/// repository through <see cref="FactorySurfaceWiring"/>. Safe to call twice.
/// </summary>
public static class FactorySurfaceRegistration
{
    /// <summary>The tab's id: what a route, a tool and a link name.</summary>
    public const string SurfaceId = "factory";

    /// <summary>The tab's place among the takeovers: after the Devbook (20), before Events
    /// (25), where the design draws it.</summary>
    public const int Order = 22;

    public static IServiceCollection AddFactorySurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            SurfaceId,
            "Factory",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(FactorySurface),
            FactoryFeatures.Factory));

        return services;
    }
}
