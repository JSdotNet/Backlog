using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Factory.Extensions;

/// <summary>
/// The module's composition root (guideline ADR 0003, local ADR 0094 §22). A host calls
/// <see cref="AddFactoryModule"/> once, beside a registration of
/// <see cref="IFactoryLocalStore"/> and <see cref="IFactoryAutonomyStore"/> — the file stores in
/// the Factory's adapters — and, where it has a clone or GitHub to read from, an
/// <see cref="IFactoryConfigurationFiles"/> and an <see cref="IAutonomyRepositoryFactsSource"/>;
/// where it can open a pull request, an <see cref="IFactoryProposals"/>.
/// </summary>
public static class FactoryModuleRegistration
{
    /// <summary>Registers <see cref="IFactoryConfigurations"/>, and <see cref="IFactoryAutonomy"/>
    /// with <see cref="IAutonomyLevelChanges"/> — one <see cref="FactoryAutonomy"/> — singletons
    /// over the host's stores, clock, facts source and Windows Hello.</summary>
    public static IServiceCollection AddFactoryModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // A host with nothing to read a repository from reads every file as unreadable.
        services.TryAddSingleton<IFactoryConfigurationFiles, UnreadableFactoryConfigurationFiles>();
        // A host that cannot open a pull request keeps every passing edit as a draft.
        services.TryAddSingleton<IFactoryProposals, UnavailableFactoryProposals>();
        services.TryAddSingleton<IFactoryConfigurations>(sp =>
            new FactoryConfigurations(
                sp.GetRequiredService<IFactoryLocalStore>(),
                sp.GetRequiredService<IFactoryConfigurationFiles>(),
                sp.GetService<TimeProvider>(),
                sp.GetRequiredService<IFactoryProposals>(),
                sp.GetService<IFactoryAutonomyStore>()));

        // A host with no GitHub reads every fact as unknown, and one with no Windows Hello
        // answers every ask as unavailable: either way nothing is raised it could not check.
        services.TryAddSingleton<IAutonomyRepositoryFactsSource, UnknownAutonomyRepositoryFacts>();
        services.TryAddSingleton(sp =>
            new FactoryAutonomy(
                sp.GetRequiredService<IFactoryAutonomyStore>(),
                sp.GetRequiredService<IAutonomyRepositoryFactsSource>(),
                sp.GetService<IUserConsent>() ?? new UnavailableUserConsent(),
                sp.GetService<TimeProvider>(),
                sp.GetService<IFactoryLocalStore>(),
                sp.GetRequiredService<IFactoryConfigurations>()));
        services.TryAddSingleton<IFactoryAutonomy>(sp => sp.GetRequiredService<FactoryAutonomy>());
        services.TryAddSingleton<IAutonomyLevelChanges>(sp => sp.GetRequiredService<FactoryAutonomy>());

        // The sequencer's tools and the tab's reads and writes, each a handler over the above and
        // the adapters' services.
        return services.AddFactoryUseCases();
    }
}
