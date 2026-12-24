using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;

namespace Backlog.Modules.Repositories.GitHub;

/// <summary>Repositories' <see cref="IPullRequestPins"/> over the per-user pins file
/// (local ADR 0085 §5).</summary>
public sealed class GitHubPullRequestPins(PullRequestPinsStore store) : IPullRequestPins
{
    private readonly PullRequestPinsStore _store = store ?? throw new ArgumentNullException(nameof(store));

    public IReadOnlyList<PullRequestReference> Pins =>
        [.. _store.Pins.Select(pin => new PullRequestReference(pin.RepositoryFullName, pin.Number))];

    public event Action? Changed
    {
        add => _store.Changed += value;
        remove => _store.Changed -= value;
    }

    public bool IsPinned(string repositoryFullName, int number) => _store.IsPinned(repositoryFullName, number);

    public void Pin(string repositoryFullName, int number) => _store.Pin(repositoryFullName, number);

    public void Unpin(string repositoryFullName, int number) => _store.Unpin(repositoryFullName, number);
}
