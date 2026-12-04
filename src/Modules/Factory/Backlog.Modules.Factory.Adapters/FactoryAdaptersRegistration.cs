using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Adapters.Sync;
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
    /// it.
    /// </summary>
    public static IServiceCollection AddFactory(this IServiceCollection services, Func<IServiceProvider, Func<string>> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.TryAddSingleton(sp => new FactoryConfigurationStore(rootDirectory(sp)));
        services.TryAddSingleton<IFactoryConfigurationStore>(sp => sp.GetRequiredService<FactoryConfigurationStore>());
        services.TryAddTransient<IFactoryConfigurationReplication, FactoryConfigurationReplication>();
        services.AddFactoryModule();

        return services;
    }
}
