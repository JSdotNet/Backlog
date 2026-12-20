using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Sync.Abstractions.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Repositories.Adapters.Sync;

/// <summary>Repositories' half of the task exchange, for a head that composes the GitHub
/// adapter: the GitHub settings replication port. Repositories answers it because the
/// registry and the accounts it reads by are Repositories' own, the way Work's adapters
/// answer the task replication port (local ADR 0085 §8 and §11).</summary>
public static class RepositoriesSyncRegistration
{
    /// <summary>
    /// Registers <see cref="IGitHubSettingsReplication"/> over the host's
    /// <see cref="GitHubSettingsStore"/>, a singleton: the registry and the account
    /// identities ride the task feed (local ADR 0088 §6 and §7).
    /// <para>
    /// A host calls this beside <c>AddGitHub()</c>. The sync client takes the port as
    /// optional, so a head that composes neither — the phone — skips both kinds.
    /// </para>
    /// </summary>
    public static IServiceCollection AddRepositoriesSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IGitHubSettingsReplication>(sp => new GitHubSettingsReplication(
            sp.GetRequiredService<GitHubSettingsStore>()));

        return services;
    }
}
