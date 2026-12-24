using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Whether Docker answered the last read.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public enum DockerState
{
    /// <summary>Not read yet.</summary>
    Unknown,

    /// <summary>Docker answered; the usage is its own.</summary>
    Ready,

    /// <summary>The <c>docker</c> command is not on this PC.</summary>
    NotInstalled,

    /// <summary>The command ran but Docker did not answer in time or reported that its engine is not running.</summary>
    NotResponding
}

/// <summary>A kind of data <c>docker system df</c> reports.</summary>
public enum DockerDataKind
{
    /// <summary>Images, tagged or not.</summary>
    Images,

    /// <summary>Containers, running or stopped.</summary>
    Containers,

    /// <summary>Local volumes.</summary>
    Volumes,

    /// <summary>The build cache.</summary>
    BuildCache
}

/// <summary>What the person can choose to clean up for the whole PC. Stopped containers are chosen per
/// <see cref="StoppedContainerGroup"/> instead, and named volumes never are: they hold data.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public enum DockerCleanupTarget
{
    /// <summary>Images no tag points to (<c>docker image prune</c>, without <c>--all</c>).</summary>
    DanglingImages,

    /// <summary>Build cache no build uses now (<c>docker builder prune</c>, without <c>--all</c>).</summary>
    BuildCache
}

/// <summary>One row of <c>docker system df</c>.</summary>
/// <param name="Kind">What the row counts.</param>
/// <param name="Count">How many there are.</param>
/// <param name="Active">How many are in use.</param>
/// <param name="SizeBytes">Their size.</param>
/// <param name="ReclaimableBytes">What Docker says it could reclaim of them.</param>
public sealed record DockerDataRow(DockerDataKind Kind, int Count, int Active, long SizeBytes, long ReclaimableBytes);

/// <summary>What a stopped container was traced to.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#containers-by-repository</remarks>
public enum ContainerOriginKind
{
    /// <summary>A Git repository on this PC.</summary>
    Repository,

    /// <summary>A Compose project whose folder is not known.</summary>
    ComposeProject,

    /// <summary>An Aspire application whose folder is not known.</summary>
    AspireApplication,

    /// <summary>Nothing on the container says what created it.</summary>
    Unknown
}

/// <summary>Where a stopped container comes from, by what the container itself says.</summary>
/// <param name="Kind">What it was traced to.</param>
/// <param name="Name">The repository's folder name, the project or the application; empty when unknown.</param>
/// <param name="Path">The repository's main folder; null for every other kind.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#containers-by-repository</remarks>
public sealed record ContainerOrigin(ContainerOriginKind Kind, string Name, string? Path = null)
{
    /// <summary>The origin of every container that could not be traced.</summary>
    public static ContainerOrigin Unknown { get; } = new(ContainerOriginKind.Unknown, string.Empty);

    /// <summary>What two reads recognize the same origin by; case does not count, as in Windows paths.</summary>
    public string Key => $"{Kind}:{Path ?? Name}".ToUpperInvariant();
}

/// <summary>A container that is not running.</summary>
/// <param name="Id">Docker's full id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Origin">Where it comes from.</param>
/// <param name="StoppedAt">When it last stopped; null when it never ran.</param>
/// <param name="SizeBytes">What it wrote itself, without its image; null when Docker did not say.</param>
/// <param name="AnonymousVolumes">How many volumes without a name it has; they are removed with it.</param>
public sealed record StoppedContainer(string Id, string Name, ContainerOrigin Origin, DateTimeOffset? StoppedAt, long? SizeBytes = null, int AnonymousVolumes = 0);

/// <summary>The stopped containers of one origin, which the person chooses as a whole.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#containers-by-repository</remarks>
public sealed record StoppedContainerGroup(ContainerOrigin Origin, IReadOnlyList<StoppedContainer> Containers)
{
    /// <summary>Their summed size; null when the size of one of them is not known.</summary>
    public long? SizeBytes => Containers.All(container => container.SizeBytes is not null) ? Containers.Sum(container => container.SizeBytes ?? 0) : null;

    /// <summary>When the last of them stopped; null when none ever ran.</summary>
    public DateTimeOffset? LastStoppedAt => Containers.Max(container => container.StoppedAt);

    /// <summary>How many volumes without a name go with them.</summary>
    public int AnonymousVolumes => Containers.Sum(container => container.AnonymousVolumes);
}

/// <summary>What Docker holds on this PC, or why it could not be read.</summary>
/// <param name="State">Whether Docker answered.</param>
/// <param name="Rows">One row per kind Docker reported; empty unless <see cref="DockerState.Ready"/>, and when <paramref name="SizeProblem"/> is set.</param>
/// <param name="DanglingImages">How many images no tag points to.</param>
/// <param name="DanglingImageBytes">Their summed size; layers they share are counted once per image.</param>
/// <param name="Problem">Why Docker could not be read, in one sentence; null when it was.</param>
/// <param name="SizeProblem">Why Docker answered without adding up its sizes, in one sentence; null when it did.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed record DockerUsage(
    DockerState State,
    IReadOnlyList<DockerDataRow> Rows,
    int DanglingImages = 0,
    long DanglingImageBytes = 0,
    string? Problem = null,
    string? SizeProblem = null)
{
    /// <summary>Every container that is not running; empty unless <see cref="DockerState.Ready"/>.</summary>
    public IReadOnlyList<StoppedContainer> StoppedContainers { get; init; } = [];

    /// <summary><see cref="StoppedContainers"/> per origin, the largest first and the untraced ones last.</summary>
    public IReadOnlyList<StoppedContainerGroup> StoppedByOrigin =>
    [
        .. StoppedContainers
            .GroupBy(container => container.Origin.Key)
            .Select(group => new StoppedContainerGroup(group.First().Origin, [.. group]))
            .OrderBy(group => group.Origin.Kind is ContainerOriginKind.Unknown)
            .ThenByDescending(group => group.SizeBytes ?? 0)
            .ThenByDescending(group => group.Containers.Count)
            .ThenBy(group => group.Origin.Name, StringComparer.OrdinalIgnoreCase)
    ];

    /// <summary>Not read yet.</summary>
    public static DockerUsage Unknown { get; } = new(DockerState.Unknown, []);

    /// <summary>Everything Docker holds.</summary>
    public long TotalBytes => Rows.Sum(row => row.SizeBytes);

    /// <summary>The row of <paramref name="kind"/>; null when Docker did not report it.</summary>
    public DockerDataRow? Row(DockerDataKind kind) => Rows.FirstOrDefault(row => row.Kind == kind);

    /// <summary>At most what cleaning up <paramref name="target"/> frees, as Docker estimates it.</summary>
    public long FreeableBytes(DockerCleanupTarget target) => target switch
    {
        DockerCleanupTarget.DanglingImages => DanglingImageBytes,
        DockerCleanupTarget.BuildCache => Row(DockerDataKind.BuildCache)?.ReclaimableBytes ?? 0,
        _ => 0
    };

    /// <summary>How many things cleaning up <paramref name="target"/> touches; null for the build cache, whose entries mean nothing to a person.</summary>
    public int? CountOf(DockerCleanupTarget target) => target switch
    {
        DockerCleanupTarget.DanglingImages => DanglingImages,
        _ => null
    };
}

/// <summary>What Docker holds as the Disk space screen shows it: the last read, and whether one runs now.</summary>
/// <param name="Usage">The last read; <see cref="DockerUsage.Unknown"/> before the first.</param>
/// <param name="ReadAt">When it was read; null before the first.</param>
/// <param name="IsReading">Whether a read runs now.</param>
public sealed record DockerReading(DockerUsage Usage, DateTimeOffset? ReadAt, bool IsReading)
{
    /// <summary>Before the first read.</summary>
    public static DockerReading None { get; } = new(DockerUsage.Unknown, null, false);
}

/// <summary>How one clean-up step ended.</summary>
/// <param name="Target">What it cleaned up.</param>
/// <param name="Succeeded">Whether Docker did it.</param>
/// <param name="Problem">Why not, in one sentence; null when it did.</param>
public sealed record DockerCleanupStep(DockerCleanupTarget Target, bool Succeeded, string? Problem = null);

/// <summary>What Docker did of one removal of containers.</summary>
/// <param name="Removed">How many it removed.</param>
/// <param name="Problem">Why it left others, in one sentence; null when it left none.</param>
public sealed record DockerRemoval(int Removed, string? Problem = null);

/// <summary>How a container is now.</summary>
/// <param name="Id">Docker's full id.</param>
/// <param name="IsStopped">Whether it is stopped; false while it runs, restarts or is paused.</param>
/// <param name="StoppedAt">When it last stopped; null when it never ran.</param>
public sealed record ContainerCondition(string Id, bool IsStopped, DateTimeOffset? StoppedAt);

/// <summary>How some containers are now; one that is gone is left out.</summary>
/// <param name="Containers">Those that are there; empty when <paramref name="Problem"/> is set.</param>
/// <param name="Problem">Why Docker could not say, in one sentence; null when it did.</param>
public sealed record ContainerConditions(IReadOnlyList<ContainerCondition> Containers, string? Problem = null);

/// <summary>How the clean-up of one confirmed <see cref="StoppedContainerGroup"/> ended.</summary>
/// <param name="Origin">Whose containers they were.</param>
/// <param name="Removed">How many were removed; null when Docker stopped answering, so it is not known.</param>
/// <param name="Problem">Why some or all stayed, in one sentence; null when none did.</param>
public sealed record DockerGroupCleanup(ContainerOrigin Origin, int? Removed, string? Problem = null);

/// <summary>What a Docker clean-up did: each chosen step's and group's outcome, and Docker before and after.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed record DockerCleanup(IReadOnlyList<DockerCleanupStep> Steps, IReadOnlyList<DockerGroupCleanup> Groups, DockerUsage Before, DockerUsage After)
{
    /// <summary>Whether Docker added up its sizes both before and after, so <see cref="FreedBytes"/> says something.</summary>
    public bool FreedIsKnown => Before is { State: DockerState.Ready, SizeProblem: null } && After is { State: DockerState.Ready, SizeProblem: null };

    /// <summary>What Docker holds less than before; 0 when that is not known or nothing shrank.</summary>
    public long FreedBytes => FreedIsKnown ? Math.Max(0, Before.TotalBytes - After.TotalBytes) : 0;

    /// <summary>How many containers are known to be removed.</summary>
    public int RemovedContainers => Groups.Sum(group => group.Removed ?? 0);

    /// <summary>The steps Docker did not do.</summary>
    public IReadOnlyList<DockerCleanupStep> Failed => [.. Steps.Where(step => !step.Succeeded)];
}

/// <summary>
/// What Docker holds on this PC, as the Disk space screen drives it. Nothing is cleaned up but the
/// targets and containers passed to <see cref="CleanUpAsync"/>, and named volumes never are.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public interface IDockerSpace
{
    /// <summary>The last read.</summary>
    DockerReading Current { get; }

    /// <summary>Raised after every change of <see cref="Current"/>, on any thread.</summary>
    event Action? Changed;

    /// <summary>Reads Docker now; joins a read already running. Never throws for Docker missing or silent: the usage says so.</summary>
    Task<DockerReading> ReadAsync(CancellationToken ct = default);

    /// <summary>Removes the containers of <paramref name="groups"/>, then cleans up <paramref name="targets"/> in
    /// <see cref="DockerCleanupTarget"/> order, both as the person confirmed them on <paramref name="confirmed"/>, and reads
    /// Docker before and after. Refuses everything while Docker is not <see cref="DockerState.Ready"/>, a target that grew
    /// since <paramref name="confirmed"/>, and a group that gained a container or of which one ran since, so nothing goes
    /// that the confirmation did not show.</summary>
    Task<DockerCleanup> CleanUpAsync(IReadOnlyCollection<DockerCleanupTarget> targets, IReadOnlyCollection<StoppedContainerGroup> groups, DockerUsage confirmed, CancellationToken ct = default);
}

/// <summary>Docker on this PC, each call bounded by a deadline: a Docker that does not answer is reported, never waited on.</summary>
public interface IDockerEngine
{
    /// <summary>What Docker holds; a Docker missing or not answering is a usage in that state, not an exception.</summary>
    Task<DockerUsage> ReadAsync(CancellationToken ct = default);

    /// <summary>Cleans up <paramref name="target"/> without asking; the confirmation is the caller's.</summary>
    Task<DockerCleanupStep> CleanUpAsync(DockerCleanupTarget target, CancellationToken ct = default);

    /// <summary>How the containers with these ids are now, without their sizes, so it answers at once.</summary>
    Task<ContainerConditions> ConditionsAsync(IReadOnlyCollection<string> containerIds, CancellationToken ct = default);

    /// <summary>Removes the containers with these ids and their volumes without a name, without asking; the confirmation is
    /// the caller's. One that runs by now stays, and so does every named volume.</summary>
    Task<DockerRemoval> RemoveAsync(IReadOnlyCollection<string> containerIds, CancellationToken ct = default);
}
