using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Repositories.GitHub;

/// <summary>Repositories' <see cref="IShownRepositories"/> over the GitHub settings file and the
/// device's Show archived, which is off for a host that composes none.</summary>
public sealed class GitHubShownRepositories(GitHubSettingsStore settings, IShowArchivedRepositories? showArchived = null) : IShownRepositories
{
    public IReadOnlyList<ShownRepository> Shown
    {
        get
        {
            var current = settings.Current;
            var offered = showArchived?.Shown == true ? current.Repositories : current.ActiveRepositories;
            return [.. offered.Select(repository => new ShownRepository(repository.Alias, repository.FullName))];
        }
    }

    public bool IsConfigured => settings.Current.Repositories.Count > 0;

    public bool IsReadable => settings.RegistryError is null;

    public string? AliasOf(string? name) => settings.Current.Find(name)?.Alias;

    public event Action? Changed
    {
        add
        {
            settings.Changed += value;
            if (showArchived is not null) showArchived.Changed += value;
        }
        remove
        {
            settings.Changed -= value;
            if (showArchived is not null) showArchived.Changed -= value;
        }
    }
}
