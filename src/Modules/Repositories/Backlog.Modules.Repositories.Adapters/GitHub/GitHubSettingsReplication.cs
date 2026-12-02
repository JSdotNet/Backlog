using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel.Replication;

namespace Backlog.Modules.Repositories.Adapters.GitHub;

/// <summary>
/// The published <see cref="IGitHubSettingsReplication"/> port over the settings
/// store: the repository registry and the account identities as two whole
/// documents, last write wins on each one's own stamp (local ADR 0021).
/// <para>
/// A thin door rather than a second owner of the rules. Which copy wins and what a
/// copy may change on this machine are the store's, because only the store knows
/// which half of a repository is shared and which is this machine's; this forwards,
/// mapping the port's document and copy to the store's own, and nothing more. Both
/// are synchronous file work behind an asynchronous port, as the roadmap's pace
/// file is.
/// </para>
/// <para>
/// Here, in Repositories' adapters, because the registry and the accounts are
/// Repositories' and the GitHub technology project references no module (local
/// ADR 0074 §1 and §2), the way Work's adapters answer the task replication port.
/// Not in Sync's adapters, which every head composes: the phone would then carry
/// the GitHub assembly for a port it never registers. A singleton over the store
/// singleton, so the subscription below never keeps anything alive past its time.
/// </para>
/// </summary>
internal sealed class GitHubSettingsReplication : IGitHubSettingsReplication
{
    private readonly GitHubSettingsStore _store;

    public GitHubSettingsReplication(GitHubSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
        _store.SharedDocumentChanged += () => Changed?.Invoke();
    }

    public event Action? Changed;

    public Task<GitHubReplicaCopyDto?> ReadAsync(
        GitHubReplicaDocument document,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(_store.ReadReplica(SharedDocument(document)) is { } copy
            ? new GitHubReplicaCopyDto(copy.Content, copy.UpdatedAt)
            : null);
    }

    public Task<ReplicaOutcome> ApplyAsync(
        GitHubReplicaDocument document,
        GitHubReplicaCopyDto inbound,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(_store.ApplyReplica(
            SharedDocument(document),
            new GitHubSharedCopy(inbound.Content, inbound.UpdatedAt)));
    }

    /// <summary>The store's name for a document the port names. A value the store
    /// does not know passes through as itself, which the store reads as no document
    /// and answers as it always has: nothing to read, and unreadable to apply.</summary>
    private static GitHubSharedDocument SharedDocument(GitHubReplicaDocument document) => document switch
    {
        GitHubReplicaDocument.Registry => GitHubSharedDocument.Registry,
        GitHubReplicaDocument.Accounts => GitHubSharedDocument.Accounts,
        _ => (GitHubSharedDocument)(int)document,
    };
}
