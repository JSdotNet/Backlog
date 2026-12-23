using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Disk;

/// <summary>
/// Docker's share of disk space over its engine port: one read at a time, kept for the screens, and a
/// clean-up of only the targets the person confirmed, read before and after.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed class DockerSpaceCoordinator : IDockerSpace
{
    /// <summary>Why a step was not run: Docker did not answer the read just before it.</summary>
    public const string NotReadyReason = "Docker did not answer, so nothing was cleaned up.";

    /// <summary>Why a step was not run: there is more to clean up than the confirmation showed.</summary>
    public const string ChangedReason = "Docker holds more of these than you confirmed. Look at the list again.";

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

    public async Task<DockerCleanup> CleanUpAsync(IReadOnlyCollection<DockerCleanupTarget> targets, DockerUsage confirmed, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(confirmed);

        var chosen = targets.Distinct().Order().ToList();

        // Docker is read again first: it may have stopped, or gained a stopped container, since the person confirmed.
        var before = (await ReadAsync(fresh: true, ct).ConfigureAwait(false)).Usage;
        if (before.State is not DockerState.Ready)
        {
            return new DockerCleanup([.. chosen.Select(target => new DockerCleanupStep(target, false, NotReadyReason))], before, before);
        }

        var steps = new List<DockerCleanupStep>();
        foreach (var target in chosen)
        {
            steps.Add(Grew(before, confirmed, target)
                ? new DockerCleanupStep(target, false, ChangedReason)
                : await CleanUpGuardedAsync(target, ct).ConfigureAwait(false));
        }

        var after = (await ReadAsync(fresh: true, ct).ConfigureAwait(false)).Usage;

        return new DockerCleanup(steps, before, after);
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
}
