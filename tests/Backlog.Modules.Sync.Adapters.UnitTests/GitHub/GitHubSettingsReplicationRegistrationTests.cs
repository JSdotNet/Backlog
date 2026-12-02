using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Sync.Adapters.Extensions;
using Backlog.Modules.Sync.Adapters.GitHub;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sync.Adapters.UnitTests.GitHub;

/// <summary>
/// What a host that composes the GitHub adapter gets for calling
/// <c>AddGitHubSettingsReplication()</c>: the replication port, once, a singleton over
/// the host's settings store (local ADR 0021).
/// </summary>
public sealed class GitHubSettingsReplicationRegistrationTests
{
    [Fact]
    public void The_port_is_registered_once_as_a_singleton()
    {
        var services = new ServiceCollection();
        services.AddGitHubSettingsReplication();

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IGitHubSettingsReplication));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
    }

    [Fact]
    public void The_port_is_answered_over_the_hosts_settings_store()
    {
        using var temp = new TemporaryDirectory("backlog-github-replication-registration");
        var services = new ServiceCollection();
        services.AddSingleton(new GitHubSettingsStore(temp.Combine("github.json")));
        services.AddGitHubSettingsReplication();

        using var provider = services.BuildServiceProvider();

        Assert.IsType<GitHubSettingsReplication>(provider.GetRequiredService<IGitHubSettingsReplication>());
    }
}
