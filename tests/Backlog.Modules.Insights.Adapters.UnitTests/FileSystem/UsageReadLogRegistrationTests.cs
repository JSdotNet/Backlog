using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Insights.Adapters.FileSystem;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.Adapters.UnitTests.FileSystem;

/// <summary>
/// What a host gets from <c>AddInsightsWorkspaceStores()</c>: the usage read log, a
/// singleton over the file the workspace store names beside the per-user settings and
/// never under the backlog root (local ADR 0074 §2 moved it here from FileSystem's
/// workspace caches).
/// </summary>
public sealed class UsageReadLogRegistrationTests
{
    [Theory]
    [InlineData(typeof(IUsageReadStatus), typeof(UsageReadLogStore))]
    [InlineData(typeof(IUsageReadRecorder), typeof(UsageReadLogStore))]
    public void The_usage_read_log_is_a_singleton_answered_from_the_workspace_store(Type port, Type implementation)
    {
        using var temp = new TemporaryDirectory("backlog-insights-workspace-stores");
        var appData = temp.Path;
        var services = new ServiceCollection();
        services.AddSingleton(new WorkspaceSettingsStore(appData, Path.Combine(appData, "settings.json"), _ => null));
        services.AddInsightsWorkspaceStores();

        var descriptor = Assert.Single(services, d => d.ServiceType == port);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.IsType(implementation, provider.GetRequiredService(port));
    }
}
