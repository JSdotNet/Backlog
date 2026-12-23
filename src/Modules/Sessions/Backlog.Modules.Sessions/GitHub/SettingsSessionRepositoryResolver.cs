using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.GitHub;

/// <summary>
/// Answers <see cref="ISessionRepositoryResolver"/> and <see cref="IRegisteredClones"/> from
/// the repositories configured in Settings. Only a repository with a clone directory on this
/// machine is a candidate. Read on every call, so a clone registered while the pane is open
/// places the next reading.
/// </summary>
/// <remarks>Decision: local ADR 0085 §8</remarks>
public sealed class SettingsSessionRepositoryResolver(GitHubSettingsStore settings) : ISessionRepositoryResolver, IRegisteredClones
{
    public string? RepositoryOf(string workingFolder)
    {
        if (string.IsNullOrWhiteSpace(workingFolder)) return null;

        return RegisteredClones.RepositoryContaining(workingFolder, Clones(settings.Current));
    }

    public IReadOnlyList<RegisteredClone> List() => [.. Clones(settings.Current)];

    private static IEnumerable<RegisteredClone> Clones(GitHubSettings current) =>
        current.Repositories
            .Where(repository => !string.IsNullOrWhiteSpace(repository.CloneDirectory))
            .Select(repository => new RegisteredClone(repository.FullName, repository.CloneDirectory!));
}
