using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Repositories.Adapters.GitHub;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Repositories.Adapters;

/// <summary>The GitHub settings replication port's composition, for a head that
/// composes the GitHub adapter. Repositories answers it because the registry and the
/// accounts it reads by are Repositories' own, the way Work's adapters answer the task
/// replication port (local ADR 0074 §2).</summary>
public static class GitHubSettingsReplicationRegistration
{
    /// <summary>
    /// Registers <see cref="IGitHubSettingsReplication"/> over the host's
    /// <see cref="GitHubSettingsStore"/>, a singleton: the registry and the account
    /// identities ride the task feed (local ADR 0021).
    /// <para>
    /// A host calls this beside <c>AddGitHub()</c>. The sync client takes the port as
    /// optional, so a head that composes neither — the phone — skips both kinds.
    /// </para>
    /// </summary>
    public static IServiceCollection AddGitHubSettingsReplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IGitHubSettingsReplication>(sp => new GitHubSettingsReplication(
            sp.GetRequiredService<GitHubSettingsStore>()));

        return services;
    }
}
