using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Adapters.GitHub;
using Backlog.Modules.Factory.Adapters.Sync;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Extensions;
using Backlog.Modules.Sync.Abstractions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Factory.Adapters;

/// <summary>What a desktop head composes for the Factory (local ADR 0079 §1).</summary>
public static class FactoryAdaptersRegistration
{
    /// <summary>
    /// Registers the Factory module over its file store under <paramref name="rootDirectory"/>
    /// — asked on every call, so a moved backlog takes its configurations along — and
    /// <see cref="FactoryConfigurationReplication"/> behind
    /// <see cref="IFactoryConfigurationReplication"/>, transient like the exchange that asks for
    /// it; the autonomy record's file store and its GitHub facts source.
    /// </summary>
    public static IServiceCollection AddFactory(this IServiceCollection services, Func<IServiceProvider, Func<string>> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.TryAddSingleton(sp => new FactoryConfigurationStore(rootDirectory(sp)));
        services.TryAddSingleton<IFactoryConfigurationStore>(sp => sp.GetRequiredService<FactoryConfigurationStore>());
        // The autonomy record beside them, in its own folder (local ADR 0079 §1), and the facts a
        // raise reads from the default branch on GitHub (§3). A host without GitHub registered
        // gets the module's unknown-facts source, which raises nothing above Assisted.
        services.TryAddSingleton(sp => new FactoryAutonomyStore(rootDirectory(sp)));
        services.TryAddSingleton<IFactoryAutonomyStore>(sp => sp.GetRequiredService<FactoryAutonomyStore>());
        services.TryAddSingleton<IAutonomyRepositoryFactsSource>(sp =>
            sp.GetService<GitHubSettingsStore>() is { } settings
            && sp.GetService<IGitHubDefaultBranchSafeguardsClient>() is { } safeguards
                ? new GitHubAutonomyRepositoryFacts(alias => settings.Current.Find(alias), safeguards)
                : new UnknownAutonomyRepositoryFacts());
        services.TryAddTransient<IFactoryConfigurationReplication, FactoryConfigurationReplication>();
        services.AddFactoryModule();

        return services;
    }
}
