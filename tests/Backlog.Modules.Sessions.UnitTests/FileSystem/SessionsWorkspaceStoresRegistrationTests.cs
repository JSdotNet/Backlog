using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Sessions.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.UnitTests.FileSystem;

/// <summary>
/// What a host gets for calling <c>AddSessionsWorkspaceStores()</c>: each store a singleton
/// over the folder the workspace store names for it, beside the per-user settings and
/// never under the backlog root (local ADR 0085 §8 moved them here from FileSystem).
/// </summary>
public sealed class SessionsWorkspaceStoresRegistrationTests
{
    [Theory]
    [InlineData(typeof(IAgentActivityCache), typeof(AgentActivityCache))]
    [InlineData(typeof(ITranscriptFactsCache), typeof(TranscriptFactsCache))]
    [InlineData(typeof(IAgentSessionRecordStore), typeof(AgentSessionRecordStore))]
    [InlineData(typeof(WorkspacePresenceSettings), typeof(WorkspacePresenceSettings))]
    public void Every_store_is_a_singleton_answered_from_the_workspace_store(Type port, Type implementation)
    {
        using var temp = new TemporaryDirectory("backlog-sessions-workspace-stores");
        var appData = temp.Path;
        var services = new ServiceCollection();
        services.AddSingleton(new WorkspaceSettingsStore(appData, Path.Combine(appData, "settings.json"), _ => null));
        services.AddSessionsWorkspaceStores();

        var descriptor = Assert.Single(services, d => d.ServiceType == port);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.IsType(implementation, provider.GetRequiredService(port));
    }
}
