using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Factory.Extensions;

/// <summary>
/// The module's composition root (guideline ADR 0005, local ADR 0079). A host calls
/// <see cref="AddFactoryModule"/> once, beside a registration of
/// <see cref="IFactoryConfigurationStore"/> and <see cref="IFactoryAutonomyStore"/> — the file
/// stores in the Factory's adapters — and, where it has GitHub to ask, an
/// <see cref="IAutonomyRepositoryFactsSource"/>.
/// </summary>
public static class FactoryModuleRegistration
{
    /// <summary>Registers <see cref="IFactoryConfigurations"/>, and <see cref="IFactoryAutonomy"/>
    /// with <see cref="IAutonomyLevelChanges"/> — one <see cref="FactoryAutonomy"/> — singletons
    /// over the host's stores, clock, facts source and Windows Hello.</summary>
    public static IServiceCollection AddFactoryModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IFactoryConfigurations>(sp =>
            new FactoryConfigurations(
                sp.GetRequiredService<IFactoryConfigurationStore>(),
                sp.GetService<TimeProvider>()));

        // A host with no GitHub reads every fact as unknown, and one with no Windows Hello
        // answers every ask as unavailable: either way nothing is raised it could not check.
        services.TryAddSingleton<IAutonomyRepositoryFactsSource, UnknownAutonomyRepositoryFacts>();
        services.TryAddSingleton(sp =>
            new FactoryAutonomy(
                sp.GetRequiredService<IFactoryAutonomyStore>(),
                sp.GetRequiredService<IAutonomyRepositoryFactsSource>(),
                sp.GetService<IUserConsent>() ?? new UnavailableUserConsent(),
                sp.GetService<TimeProvider>()));
        services.TryAddSingleton<IFactoryAutonomy>(sp => sp.GetRequiredService<FactoryAutonomy>());
        services.TryAddSingleton<IAutonomyLevelChanges>(sp => sp.GetRequiredService<FactoryAutonomy>());

        return services;
    }
}
