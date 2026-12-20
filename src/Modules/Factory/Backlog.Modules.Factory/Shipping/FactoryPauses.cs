using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.Shipping;

/// <summary>
/// The Factory map's view of a repository's pause and its Resume (local ADR 0094 §27): the pause
/// is kept by repository, so the alias the map names is resolved to its <c>owner/name</c> first.
/// </summary>
/// <param name="pauses">The pauses.</param>
/// <param name="notices">How the person is told the repository resumed.</param>
/// <param name="repositoryOf">The <c>owner/name</c> of a repository alias, or null for one
/// Backlog does not know.</param>
/// <param name="clock">When a resume happens.</param>
public sealed class FactoryPauses(
    IRepositoryPauses pauses,
    IMergeQueueNotices notices,
    Func<string, string?> repositoryOf,
    TimeProvider? clock = null) : IFactoryPauses
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <inheritdoc />
    public FactoryPause? Find(string repositoryAlias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        return repositoryOf(repositoryAlias) is { } repository && pauses.Find(repository) is { } pause
            ? new FactoryPause(pause.Reason, pause.PausedAt, pause.Cause == PauseCause.FailuresInARow)
            : null;
    }

    /// <inheritdoc />
    public async Task<bool> ResumeAsync(string repositoryAlias, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        // The check and the lift are one step in the store, so a red target's pause that lands
        // between them is never lifted by the person's click.
        if (repositoryOf(repositoryAlias) is not { } repository
            || pauses.Resume(repository, PauseCause.FailuresInARow, _clock.GetUtcNow()) is not { } pause)
        {
            return false;
        }

        try
        {
            await notices.ResumedAsync(pause, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The repository resumed; a notice that could not be raised does not undo that.
        }

        return true;
    }
}
