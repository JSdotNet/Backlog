using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Abstractions;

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

/// <summary>What the person can choose to clean up. Volumes are not among them: they hold data.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public enum DockerCleanupTarget
{
    /// <summary>Containers that are not running (<c>docker container prune</c>).</summary>
    StoppedContainers,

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

/// <summary>What Docker holds on this PC, or why it could not be read.</summary>
/// <param name="State">Whether Docker answered.</param>
/// <param name="Rows">One row per kind Docker reported; empty unless <see cref="DockerState.Ready"/>.</param>
/// <param name="DanglingImages">How many images no tag points to.</param>
/// <param name="DanglingImageBytes">Their summed size; layers they share are counted once per image.</param>
/// <param name="Problem">Why Docker could not be read, in one sentence; null when it was.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed record DockerUsage(
    DockerState State,
    IReadOnlyList<DockerDataRow> Rows,
    int DanglingImages = 0,
    long DanglingImageBytes = 0,
    string? Problem = null)
{
    /// <summary>Not read yet.</summary>
    public static DockerUsage Unknown { get; } = new(DockerState.Unknown, []);

    /// <summary>Everything Docker holds.</summary>
    public long TotalBytes => Rows.Sum(row => row.SizeBytes);

    /// <summary>The row of <paramref name="kind"/>; null when Docker did not report it.</summary>
    public DockerDataRow? Row(DockerDataKind kind) => Rows.FirstOrDefault(row => row.Kind == kind);

    /// <summary>At most what cleaning up <paramref name="target"/> frees, as Docker estimates it.</summary>
    public long FreeableBytes(DockerCleanupTarget target) => target switch
    {
        DockerCleanupTarget.StoppedContainers => Row(DockerDataKind.Containers)?.ReclaimableBytes ?? 0,
        DockerCleanupTarget.DanglingImages => DanglingImageBytes,
        DockerCleanupTarget.BuildCache => Row(DockerDataKind.BuildCache)?.ReclaimableBytes ?? 0,
        _ => 0
    };

    /// <summary>How many things cleaning up <paramref name="target"/> touches; null for the build cache, whose entries mean nothing to a person.</summary>
    public int? CountOf(DockerCleanupTarget target) => target switch
    {
        DockerCleanupTarget.StoppedContainers => Row(DockerDataKind.Containers) is { } containers ? containers.Count - containers.Active : 0,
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

/// <summary>What a Docker clean-up did: each chosen step's outcome, and Docker before and after.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed record DockerCleanup(IReadOnlyList<DockerCleanupStep> Steps, DockerUsage Before, DockerUsage After)
{
    /// <summary>What Docker holds less than before; 0 when the after read failed or nothing shrank.</summary>
    public long FreedBytes => After.State is DockerState.Ready ? Math.Max(0, Before.TotalBytes - After.TotalBytes) : 0;

    /// <summary>The steps Docker did not do.</summary>
    public IReadOnlyList<DockerCleanupStep> Failed => [.. Steps.Where(step => !step.Succeeded)];
}

/// <summary>
/// What Docker holds on this PC, as the Disk space screen drives it. Nothing is cleaned up but the
/// targets passed to <see cref="CleanUpAsync"/>, and volumes never are.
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

    /// <summary>Cleans up the targets the person confirmed on <paramref name="confirmed"/>, in <see cref="DockerCleanupTarget"/>
    /// order, and reads Docker before and after. Refuses every step while Docker is not <see cref="DockerState.Ready"/>, and
    /// a step whose target grew since <paramref name="confirmed"/>, so nothing goes that the confirmation did not show.</summary>
    Task<DockerCleanup> CleanUpAsync(IReadOnlyCollection<DockerCleanupTarget> targets, DockerUsage confirmed, CancellationToken ct = default);
}

/// <summary>Docker on this PC, each call bounded by a deadline: a Docker that does not answer is reported, never waited on.</summary>
public interface IDockerEngine
{
    /// <summary>What Docker holds; a Docker missing or not answering is a usage in that state, not an exception.</summary>
    Task<DockerUsage> ReadAsync(CancellationToken ct = default);

    /// <summary>Cleans up <paramref name="target"/> without asking; the confirmation is the caller's.</summary>
    Task<DockerCleanupStep> CleanUpAsync(DockerCleanupTarget target, CancellationToken ct = default);
}
