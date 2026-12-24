using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Disk;

/// <summary>
/// Docker's share of disk space over its engine port: one read at a time, kept for the screens, and a
/// clean-up of only the targets and containers the person confirmed, read before and after.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed class DockerSpaceCoordinator : IDockerSpace
{
    /// <summary>Why a step was not run: Docker did not answer the read just before it.</summary>
    public const string NotReadyReason = "Docker did not answer, so nothing was cleaned up.";

    /// <summary>Why a step was not run: there is more to clean up than the confirmation showed.</summary>
    public const string ChangedReason = "Docker holds more of these than you confirmed. Look at the list again.";

    /// <summary>Why a group was left: a container joined it, or one of them ran since the confirmation.</summary>
    public const string GroupChangedReason = "These containers changed since you confirmed. Look at the list again.";

    /// <summary>Why a group was left: Docker answered the read before it, but not the look at its containers.</summary>
    public const string GroupUnansweredReason = "Docker did not answer, so these containers were left.";

    /// <summary>Why the build cache was left: without sizes nothing says whether it grew.</summary>
    public const string SizesUnknownReason = "Docker did not add up its sizes, so the build cache was left.";

    private readonly IDockerEngine _engine;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private DockerReading _current = DockerReading.None;
    private Task<DockerReading>? _reading;

    public DockerSpaceCoordinator(IDockerEngine engine, TimeProvider time)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    public DockerReading Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public event Action? Changed;

    public Task<DockerReading> ReadAsync(CancellationToken ct = default) => ReadAsync(fresh: false, ct);

    public async Task<DockerCleanup> CleanUpAsync(IReadOnlyCollection<DockerCleanupTarget> targets, IReadOnlyCollection<StoppedContainerGroup> groups, DockerUsage confirmed, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(confirmed);

        var chosen = targets.Distinct().Order().ToList();

        // Docker is read again first: it may have stopped, or gained a stopped container, since the person confirmed.
        var before = (await ReadAsync(fresh: true, ct).ConfigureAwait(false)).Usage;
        if (before.State is not DockerState.Ready)
        {
            return new DockerCleanup(
                [.. chosen.Select(target => new DockerCleanupStep(target, false, NotReadyReason))],
                [.. groups.Select(group => new DockerGroupCleanup(group.Origin, 0, NotReadyReason))],
                before,
                before);
        }

        var removals = new List<DockerGroupCleanup>();
        foreach (var group in groups)
        {
            removals.Add(await RemoveGuardedAsync(group, before, ct).ConfigureAwait(false));
        }

        var steps = new List<DockerCleanupStep>();
        foreach (var target in chosen)
        {
            steps.Add(
                target is DockerCleanupTarget.BuildCache && before.SizeProblem is not null ? new DockerCleanupStep(target, false, SizesUnknownReason)
                : Grew(before, confirmed, target) ? new DockerCleanupStep(target, false, ChangedReason)
                : await CleanUpGuardedAsync(target, ct).ConfigureAwait(false));
        }

        var after = (await ReadAsync(fresh: true, ct).ConfigureAwait(false)).Usage;

        return new DockerCleanup(steps, removals, before, after);
    }

    /// <summary>Whether <paramref name="confirmed"/> no longer says what is there: its origin has a container it did not
    /// show, or one it showed ran since or belongs elsewhere now. Containers that are gone change nothing.</summary>
    internal static bool HasChanged(DockerUsage now, StoppedContainerGroup confirmed)
    {
        var shown = confirmed.Containers.ToDictionary(container => container.Id, StringComparer.Ordinal);

        return now.StoppedContainers.Any(container =>
            shown.TryGetValue(container.Id, out var before)
                ? container.StoppedAt != before.StoppedAt || container.Origin.Key != confirmed.Origin.Key
                : container.Origin.Key == confirmed.Origin.Key);
    }

    /// <summary>Whether <paramref name="now"/> holds more of <paramref name="target"/> than <paramref name="confirmed"/> showed.</summary>
    internal static bool Grew(DockerUsage now, DockerUsage confirmed, DockerCleanupTarget target) =>
        now.CountOf(target) > confirmed.CountOf(target) || now.FreeableBytes(target) > confirmed.FreeableBytes(target);

    /// <summary>Joins the read running now, or, when <paramref name="fresh"/>, waits it out and starts one of its own,
    /// so a read begun before a clean-up step is never taken for the read after it.</summary>
    private async Task<DockerReading> ReadAsync(bool fresh, CancellationToken ct)
    {
        if (fresh && CurrentRead is { } earlier)
        {
            await earlier.WaitAsync(ct).ConfigureAwait(false);
        }

        Task<DockerReading> reading;
        lock (_gate)
        {
            if (_reading is { IsCompleted: false } running)
            {
                reading = running;
            }
            else
            {
                _current = _current with { IsReading = true };
                reading = _reading = Task.Run(ReadGuardedAsync, CancellationToken.None);
            }
        }

        Changed?.Invoke();

        return await reading.WaitAsync(ct).ConfigureAwait(false);
    }

    private Task<DockerReading>? CurrentRead
    {
        get
        {
            lock (_gate)
            {
                return _reading is { IsCompleted: false } running ? running : null;
            }
        }
    }

    /// <summary>One read; whatever fails ends it with the problem recorded, so <see cref="DockerReading.IsReading"/> never stays set.</summary>
    private async Task<DockerReading> ReadGuardedAsync()
    {
        DockerUsage usage;
        try
        {
            usage = await _engine.ReadAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            usage = new DockerUsage(DockerState.NotResponding, [], Problem: $"Docker could not be read: {exception.Message}");
        }

        DockerReading reading;
        lock (_gate)
        {
            reading = _current = new DockerReading(usage, _time.GetUtcNow(), false);
        }

        Changed?.Invoke();

        return reading;
    }

    private async Task<DockerCleanupStep> CleanUpGuardedAsync(DockerCleanupTarget target, CancellationToken ct)
    {
        try
        {
            return await _engine.CleanUpAsync(target, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            return new DockerCleanupStep(target, false, exception.Message);
        }
    }

    /// <summary>Removes the containers of <paramref name="group"/> that are still there, when nothing about
    /// the group changed: not in <paramref name="now"/>, and not since.</summary>
    private async Task<DockerGroupCleanup> RemoveGuardedAsync(StoppedContainerGroup group, DockerUsage now, CancellationToken ct)
    {
        if (HasChanged(now, group)) return new DockerGroupCleanup(group.Origin, 0, GroupChangedReason);

        try
        {
            // The read waited for sizes, so each group is looked at once more just before it goes.
            var current = await _engine.ConditionsAsync([.. group.Containers.Select(container => container.Id)], ct).ConfigureAwait(false);
            if (current.Problem is not null) return new DockerGroupCleanup(group.Origin, 0, GroupUnansweredReason);

            var shown = group.Containers.ToDictionary(container => container.Id, container => container.StoppedAt, StringComparer.Ordinal);
            if (current.Containers.Any(container => !container.IsStopped || container.StoppedAt != shown[container.Id]))
            {
                return new DockerGroupCleanup(group.Origin, 0, GroupChangedReason);
            }

            List<string> ids = [.. current.Containers.Select(container => container.Id)];
            if (ids.Count == 0) return new DockerGroupCleanup(group.Origin, 0);

            var removal = await _engine.RemoveAsync(ids, ct).ConfigureAwait(false);
            if (removal.Problem is null) return new DockerGroupCleanup(group.Origin, removal.Removed);

            // A removal stopped at its deadline did not say what it had removed by then.
            var left = await _engine.ConditionsAsync(ids, ct).ConfigureAwait(false);
            return new DockerGroupCleanup(group.Origin, left.Problem is null ? ids.Count - left.Containers.Count : null, removal.Problem);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            return new DockerGroupCleanup(group.Origin, null, exception.Message);
        }
    }
}
