using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Sync.Abstractions.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The two ports a desktop head registers by forwarding to another project's
/// registration (local ADR 0074 §2), asserted the same way for the MAUI head and
/// the desktop harness.
/// </summary>
internal static class ForwardedPorts
{
    public static void AssertComposed(IServiceProvider services)
    {
        // Sync's port, answered in Repositories' adapters (which own the registry
        // and the accounts) and never in Sync's, which the phone composes too.
        var replication = services.GetService<IGitHubSettingsReplication>();
        Assert.NotNull(replication);
        Assert.Equal("Backlog.Modules.Repositories.Adapters", replication.GetType().Assembly.GetName().Name);
        Assert.Same(replication, services.GetRequiredService<IGitHubSettingsReplication>());

        // The Brain's watch and the Devbook panes share one refresher: the port is
        // the concrete registration, not a second instance beside it.
        Assert.Same(
            services.GetRequiredService<DevbookDatabaseRefresher>(),
            services.GetRequiredService<IDevbookDatabaseRefresher>());
    }
}
