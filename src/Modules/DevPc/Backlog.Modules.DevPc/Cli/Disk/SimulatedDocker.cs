using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Cli.Disk;

/// <summary>
/// A Docker that exists only in memory, for the web harness: a read waits a moment and answers the
/// usage given, or the state given when Docker is to be missing or silent, and a clean-up only takes
/// the target's or the containers' share off the usage. It starts no process (local ADR 0103 §1).
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed class SimulatedDocker : IDockerEngine
{
    private const long Gb = 1_000_000_000;

    private readonly Lock _gate = new();
    private readonly TimeProvider _time;
    private readonly TimeSpan _delay;
    private readonly DockerState _state;
    private DockerUsage _usage;

    /// <param name="usage">What Docker holds while it answers.</param>
    /// <param name="time">The clock the delay runs on.</param>
    /// <param name="delay">How long a read or a step takes.</param>
    /// <param name="state">How Docker answers: <see cref="DockerState.Ready"/>, or missing or silent.</param>
    public SimulatedDocker(DockerUsage usage, TimeProvider time, TimeSpan delay, DockerState state = DockerState.Ready)
    {
        _usage = usage ?? throw new ArgumentNullException(nameof(usage));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _delay = delay;
        _state = state;
    }

    /// <summary>A developer's Docker: 41.7 GB, of which 6 dangling images and the build cache can give back 17.8 GB,
    /// 6 stopped containers of three origins and one untraced 1.4 GB, and named volumes that stay.</summary>
    public static SimulatedDocker Sample(TimeProvider time, TimeSpan delay, DockerState state = DockerState.Ready) =>
        new(
            new DockerUsage(
                DockerState.Ready,
                [
                    new DockerDataRow(DockerDataKind.Images, 24, 5, (long)(21.6 * Gb), (long)(14.3 * Gb)),
                    new DockerDataRow(DockerDataKind.Containers, 9, 3, (long)(1.9 * Gb), (long)(1.4 * Gb)),
                    new DockerDataRow(DockerDataKind.Volumes, 7, 4, (long)(8.4 * Gb), (long)(2.1 * Gb)),
                    new DockerDataRow(DockerDataKind.BuildCache, 212, 0, (long)(9.8 * Gb), (long)(9.8 * Gb))
                ],
                DanglingImages: 6,
                DanglingImageBytes: 8 * Gb)
            {
                StoppedContainers = SampleContainers(time.GetUtcNow())
            },
            time,
            delay,
            state);

    /// <summary>The sample's stopped containers: a repository's, an Aspire application's, a Compose project's and an untraced one.</summary>
    private static IReadOnlyList<StoppedContainer> SampleContainers(DateTimeOffset now)
    {
        const long mb = 1_000_000;
        var backlog = new ContainerOrigin(ContainerOriginKind.Repository, "Backlog", @"D:\Repos\Backlog");
        var shop = new ContainerOrigin(ContainerOriginKind.AspireApplication, "Shop.Web");
        var mail = new ContainerOrigin(ContainerOriginKind.ComposeProject, "mail-tools");

        return
        [
            new StoppedContainer("c1", "cosmos-594ab418", backlog, now.AddHours(-2), 520 * mb),
            new StoppedContainer("c2", "storage-594ab418", backlog, now.AddHours(-2), 80 * mb, AnonymousVolumes: 1),
            new StoppedContainer("c3", "cosmos-8e8d691c", backlog, now.AddDays(-9), 300 * mb),
            new StoppedContainer("c4", "sql-22f66cf3", shop, now.AddDays(-34), 350 * mb),
            new StoppedContainer("c5", "mail-tools-smtp-1", mail, now.AddDays(-1), 100 * mb),
            new StoppedContainer("c6", "quirky_curie", ContainerOrigin.Unknown, null, 50 * mb)
        ];
    }

    public async Task<DockerUsage> ReadAsync(CancellationToken ct = default)
    {
        await Task.Delay(_delay, _time, ct).ConfigureAwait(false);

        return _state switch
        {
            DockerState.NotInstalled => new DockerUsage(DockerState.NotInstalled, [], Problem: "Docker is not installed on this PC."),
            DockerState.NotResponding => new DockerUsage(DockerState.NotResponding, [], Problem: "Docker did not answer within 20 seconds and was stopped. Is Docker Desktop running?"),
            _ => Usage
        };
    }

    public async Task<DockerCleanupStep> CleanUpAsync(DockerCleanupTarget target, CancellationToken ct = default)
    {
        await Task.Delay(_delay, _time, ct).ConfigureAwait(false);

        if (_state is not DockerState.Ready) return new DockerCleanupStep(target, false, "Docker did not answer.");

        lock (_gate)
        {
            _usage = target switch
            {
                DockerCleanupTarget.DanglingImages => Shrink(_usage, DockerDataKind.Images, row => row with
                {
                    Count = row.Count - _usage.DanglingImages,
                    SizeBytes = row.SizeBytes - _usage.DanglingImageBytes,
                    ReclaimableBytes = Math.Max(0, row.ReclaimableBytes - _usage.DanglingImageBytes)
                }) with { DanglingImages = 0, DanglingImageBytes = 0 },
                _ => Shrink(_usage, DockerDataKind.BuildCache, row => row with
                {
                    Count = row.Active,
                    SizeBytes = row.SizeBytes - row.ReclaimableBytes,
                    ReclaimableBytes = 0
                })
            };
        }

        return new DockerCleanupStep(target, true);
    }

    public async Task<ContainerConditions> ConditionsAsync(IReadOnlyCollection<string> containerIds, CancellationToken ct = default)
    {
        await Task.Delay(_delay, _time, ct).ConfigureAwait(false);

        return _state is DockerState.Ready
            ? new ContainerConditions([.. Usage.StoppedContainers.Where(container => containerIds.Contains(container.Id)).Select(container => new ContainerCondition(container.Id, true, container.StoppedAt))])
            : new ContainerConditions([], "Docker did not answer.");
    }

    public async Task<DockerRemoval> RemoveAsync(IReadOnlyCollection<string> containerIds, CancellationToken ct = default)
    {
        await Task.Delay(_delay, _time, ct).ConfigureAwait(false);

        if (_state is not DockerState.Ready) return new DockerRemoval(0, "Docker did not answer.");

        lock (_gate)
        {
            var removed = _usage.StoppedContainers.Where(container => containerIds.Contains(container.Id)).ToList();
            var bytes = removed.Sum(container => container.SizeBytes ?? 0);
            _usage = Shrink(_usage, DockerDataKind.Containers, row => row with
            {
                Count = row.Count - removed.Count,
                SizeBytes = row.SizeBytes - bytes,
                ReclaimableBytes = Math.Max(0, row.ReclaimableBytes - bytes)
            }) with
            {
                StoppedContainers = [.. _usage.StoppedContainers.Except(removed)]
            };

            return new DockerRemoval(removed.Count);
        }
    }

    private DockerUsage Usage
    {
        get
        {
            lock (_gate)
            {
                return _usage;
            }
        }
    }

    private static DockerUsage Shrink(DockerUsage usage, DockerDataKind kind, Func<DockerDataRow, DockerDataRow> shrink) =>
        usage with { Rows = [.. usage.Rows.Select(row => row.Kind == kind ? shrink(row) : row)] };
}
