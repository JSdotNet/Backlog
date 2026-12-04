using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Factory.Extensions;

/// <summary>
/// The module's composition root (guideline ADR 0005, local ADR 0079). A host calls
/// <see cref="AddFactoryModule"/> once, beside a registration of
/// <see cref="IFactoryConfigurationStore"/> — the file store in the Factory's adapters.
/// </summary>
public static class FactoryModuleRegistration
{
    /// <summary>Registers <see cref="IFactoryConfigurations"/>, a singleton over the host's
    /// store and clock.</summary>
    public static IServiceCollection AddFactoryModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IFactoryConfigurations>(sp =>
            new FactoryConfigurations(
                sp.GetRequiredService<IFactoryConfigurationStore>(),
                sp.GetService<TimeProvider>()));

        return services;
    }
}
