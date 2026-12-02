using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Repositories.Adapters.FileSystem;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Repositories.Adapters.UnitTests.FileSystem;

/// <summary>
/// What a host gets for calling <c>AddRepositoriesWorkspaceStores()</c>: each store a singleton
/// over the folder the workspace store names for it, beside the per-user settings and
/// never under the backlog root (local ADR 0074 §2 moved them here from FileSystem).
/// </summary>
public sealed class RepositoriesWorkspaceStoresRegistrationTests
{
    [Theory]
    [InlineData(typeof(ISettledPullRequestStore), typeof(SettledPullRequestStore))]
    public void Every_store_is_a_singleton_answered_from_the_workspace_store(Type port, Type implementation)
    {
        using var temp = new TemporaryDirectory("backlog-repositories-workspace-stores");
        var appData = temp.Path;
        var services = new ServiceCollection();
        services.AddSingleton(new WorkspaceSettingsStore(appData, Path.Combine(appData, "settings.json"), _ => null));
        services.AddRepositoriesWorkspaceStores();

        var descriptor = Assert.Single(services, d => d.ServiceType == port);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.IsType(implementation, provider.GetRequiredService(port));
    }
}
