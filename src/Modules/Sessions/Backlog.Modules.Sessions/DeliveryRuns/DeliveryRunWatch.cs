using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.DeliveryRuns;

/// <summary>
/// One run read repeatedly: the first read walks the dashboards' folders and keeps the files the
/// run was folded from, and every later read reads and folds only those. What the walk could not
/// read is tried again at each read, on its own, and joins as if the walk had read it. A null
/// <paramref name="worktree"/> key reads as no run.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-two-surfaces-reports-of-one-run-are-one-run</remarks>
internal sealed class DeliveryRunWatch(DeliveryRunReader reader, string? worktree, string runId) : IDeliveryRunWatch
{
    /// <summary>The run's files with their last good readings; null before the first read, empty
    /// while no such run is found.</summary>
    private IReadOnlyList<DeliveryRunFile>? _files;

    /// <summary>What the walk could not read and no later read has.</summary>
    private IReadOnlyList<DeliveryRunUnread> _unread = [];

    /// <summary>Every file read so far, the run's or not, while <see cref="_unread"/> holds any: which
    /// files pair is decided among all of them. Empty once nothing is left to join.</summary>
    private IReadOnlyList<DeliveryRunFile> _walked = [];

    public async Task<DeliveryRun?> ReadAsync(CancellationToken cancellationToken = default)
    {
        if (worktree is null) return null;

        if (_files is null)
        {
            var scan = await reader.WalkAsync(cancellationToken).ConfigureAwait(false);

            return Keep(scan.Files, scan.Unread, worktree);
        }

        var files = new List<DeliveryRunFile>(_files.Count);

        foreach (var file in _files)
        {
            files.Add(await reader.ReadAgainAsync(file, cancellationToken).ConfigureAwait(false));
        }

        _files = files;

        if (_unread.Count == 0) return Select(files, worktree);

        var again = await reader.TryAgainAsync(_unread, cancellationToken).ConfigureAwait(false);
        var latest = files.ToDictionary(file => file.Path, StringComparer.Ordinal);

        return Keep([.. _walked.Select(file => latest.GetValueOrDefault(file.Path, file)), .. again.Files], again.Unread, worktree);
    }

    /// <summary>The run among <paramref name="walked"/>, keeping its files for the next read.</summary>
    private DeliveryRun? Keep(IReadOnlyList<DeliveryRunFile> walked, IReadOnlyList<DeliveryRunUnread> unread, string key)
    {
        var found = Select(walked, key);

        _files = found is null ? [] : [.. walked.Where(file => IsPartOf(found, file.Run))];
        _unread = unread;
        _walked = unread.Count == 0 ? [] : walked;

        return found;
    }

    private DeliveryRun? Select(IReadOnlyList<DeliveryRunFile> files, string key) =>
        DeliveryRunReader.Find(DeliveryRunMerging.Merge([.. files.Select(file => file.Run)]), key, runId);

    /// <summary>Whether a file is one <paramref name="merged"/> was folded from. An id means
    /// something only to its own surface, so the two are matched as a pair.</summary>
    private static bool IsPartOf(DeliveryRun merged, DeliveryRun file) =>
        merged.Surfaces.Zip(merged.RunIds).Contains((file.Dashboard, file.Id));
}
