using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Abstractions;

/// <summary>One drive's space as Windows reports it.</summary>
/// <param name="Name">The drive, as <c>D:</c>.</param>
/// <param name="FreeBytes">Bytes free for the current user.</param>
/// <param name="TotalBytes">The drive's size in bytes.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public sealed record DriveSpace(string Name, long FreeBytes, long TotalBytes)
{
    /// <summary>The free share of the drive in percent, 0 to 100; 0 for a drive of no size.</summary>
    public double FreePercent => TotalBytes > 0 ? 100d * FreeBytes / TotalBytes : 0d;
}

/// <summary>
/// The free share below which each drive counts as low, in whole percent, as the person set it in
/// Settings. A drive not set has <see cref="Default"/>. Two sets are equal when every drive's limit is.
/// </summary>
/// <remarks>Decision: local ADR 0103 §7.</remarks>
public sealed class DiskLimits : IEquatable<DiskLimits>
{
    /// <summary>The limit of a drive the person did not set: a first guess (local ADR 0103 §7).</summary>
    public const int Default = 15;

    /// <summary>The lowest limit Settings accepts.</summary>
    public const int Lowest = 1;

    /// <summary>The highest limit Settings accepts.</summary>
    public const int Highest = 99;

    private readonly IReadOnlyDictionary<string, int> _set;

    private DiskLimits(IReadOnlyDictionary<string, int> set) => _set = set;

    /// <summary>The drives the app checks, in the order it shows them.</summary>
    public static IReadOnlyList<string> WatchedDrives { get; } = ["C:", "D:"];

    /// <summary>Every drive at <see cref="Default"/>.</summary>
    public static DiskLimits Defaults { get; } = new(new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The drives set apart from the default, by name as <c>D:</c>; a value may still equal it.</summary>
    public IReadOnlyDictionary<string, int> Set => _set;

    /// <summary>Whether <paramref name="percent"/> is a limit Settings accepts, <see cref="Lowest"/> to <see cref="Highest"/>.</summary>
    public static bool IsInRange(int percent) => percent is >= Lowest and <= Highest;

    /// <summary>The limit of <paramref name="drive"/>, named as <c>D:</c> or by any path on it.</summary>
    public int For(string drive) => _set.TryGetValue(DriveOf(drive), out var percent) ? percent : Default;

    /// <summary>These limits with <paramref name="drive"/> at <paramref name="percent"/>. The value is not
    /// checked here: <see cref="IDevPcsSettingsStore.Save"/> refuses one out of range.</summary>
    public DiskLimits With(string drive, int percent)
    {
        var set = new Dictionary<string, int>(_set, StringComparer.OrdinalIgnoreCase) { [DriveOf(drive)] = percent };
        return new DiskLimits(set);
    }

    /// <summary>The drive <paramref name="path"/> is on, as <c>D:</c>; the path itself, upper case, when it names none.</summary>
    public static string DriveOf(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var trimmed = path.Trim();
        return trimmed.Length >= 2 && trimmed[1] == ':' && char.IsAsciiLetter(trimmed[0])
            ? $"{char.ToUpperInvariant(trimmed[0])}:"
            : trimmed.ToUpperInvariant();
    }

    public bool Equals(DiskLimits? other) =>
        other is not null
        && _set.Keys.Concat(other._set.Keys).All(drive => For(drive) == other.For(drive));

    public override bool Equals(object? obj) => Equals(obj as DiskLimits);

    public override int GetHashCode() =>
        WatchedDrives.Aggregate(0, (hash, drive) => HashCode.Combine(hash, For(drive)));
}

/// <summary>What the worktree script says of a worktree: whether its keep rules let it go.</summary>
public enum WorktreeVerdict
{
    /// <summary>Clean, and its branch is merged or gone on the remote.</summary>
    Removable,

    /// <summary>A keep rule holds it; the reason says which.</summary>
    Keep
}

/// <summary>One linked worktree on this PC, as the worktree script reported it and the in-use rule
/// left it.</summary>
/// <param name="Path">The worktree's full path.</param>
/// <param name="Repository">The main worktree's full path, the repository it belongs to.</param>
/// <param name="Branch">Its branch; <c>(detached)</c> for none.</param>
/// <param name="Verdict">Whether it can go.</param>
/// <param name="Reason">Why it can go or why it stays, in one short sentence.</param>
/// <param name="SizeBytes">The bytes its folder holds, links not followed.</param>
/// <param name="LastWrite">When a file in it was last written; null when it holds none.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public sealed record WorktreeCandidate(
    string Path,
    string Repository,
    string Branch,
    WorktreeVerdict Verdict,
    string Reason,
    long SizeBytes,
    DateTimeOffset? LastWrite)
{
    /// <summary>The reason a worktree in use stays (.devbook/domain/dev-pc-management/features.md#worktrees-in-use).</summary>
    public const string InUseReason = "Used in the last 24 hours";

    /// <summary>The root the script reported it under, which its removal is passed: its repository is
    /// there, while the worktree may be on another drive. Null until the coordinator lists it.</summary>
    public string? Root { get; init; }

    /// <summary>The drive it is on, as <c>D:</c>.</summary>
    public string Drive => DiskLimits.DriveOf(Path);

    /// <summary>The folder's own name, as the lists show it.</summary>
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/'));

    /// <summary>The repository folder's own name, as the lists show it.</summary>
    public string RepositoryName => System.IO.Path.GetFileName(Repository.TrimEnd('\\', '/'));
}

/// <summary>What one run of the worktree script over a root reported.</summary>
/// <param name="Worktrees">The linked worktrees found, each with its verdict; empty when none or on a problem.</param>
/// <param name="Problem">Why the script could not report, in one sentence; null when it did.</param>
public sealed record WorktreeReport(IReadOnlyList<WorktreeCandidate> Worktrees, string? Problem = null);

/// <summary>What became of one worktree the person chose to remove.</summary>
public enum WorktreeRemovalAction
{
    /// <summary>Removed from the disk and from its repository's list of worktrees.</summary>
    Removed,

    /// <summary>Not removed: a keep rule holds it now; the reason says which.</summary>
    Kept,

    /// <summary>Git could not remove it; the reason says why.</summary>
    Failed
}

/// <summary>One worktree's outcome of a removal.</summary>
/// <param name="Path">The worktree's full path, as it was passed.</param>
/// <param name="Action">What became of it.</param>
/// <param name="Reason">Why it was kept or failed; empty when removed.</param>
/// <param name="SizeBytes">Its size when it was listed; 0 when it was not.</param>
public sealed record WorktreeRemoval(string Path, WorktreeRemovalAction Action, string Reason, long SizeBytes = 0)
{
    /// <summary>The folder's own name, as the done screen shows it.</summary>
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/'));
}

/// <summary>A watched drive as the last check found it, against its limit.</summary>
/// <param name="Space">Its space.</param>
/// <param name="LimitPercent">Its limit from Settings.</param>
/// <param name="IsLow">Whether its free share is below the limit.</param>
/// <param name="FreeableBytes">What the worktrees that can go on it hold; null until the worktrees are listed.</param>
public sealed record DriveReading(DriveSpace Space, int LimitPercent, bool IsLow, long? FreeableBytes = null)
{
    /// <summary>The drive, as <c>D:</c>.</summary>
    public string Name => Space.Name;
}

/// <summary>
/// What the app knows of this PC's disk space: each watched drive at the last check and, once the
/// worktree script ran, the worktrees that can go and those that stay.
/// </summary>
/// <param name="Drives">The watched drives found, in <see cref="DiskLimits.WatchedDrives"/> order; a missing drive is left out.</param>
/// <param name="CheckedAt">When the drives were read; null before the first check.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public sealed record DiskSpaceReading(IReadOnlyList<DriveReading> Drives, DateTimeOffset? CheckedAt)
{
    /// <summary>Before the first check: no drive, no worktree.</summary>
    public static DiskSpaceReading None { get; } = new([], null);

    /// <summary>Every linked worktree found, removable first; null until the script reported.</summary>
    public IReadOnlyList<WorktreeCandidate>? Worktrees { get; init; }

    /// <summary>When the worktrees were listed; null until they were.</summary>
    public DateTimeOffset? ListedAt { get; init; }

    /// <summary>Why the worktrees could not be listed, in one sentence; null when they were or are not yet.</summary>
    public string? ListProblem { get; init; }

    /// <summary>Whether the worktree script is running now.</summary>
    public bool IsListing { get; init; }

    /// <summary>The drives below their limit.</summary>
    public IReadOnlyList<DriveReading> LowDrives => [.. Drives.Where(drive => drive.IsLow)];

    /// <summary>The worktrees offered for removal; empty until listed.</summary>
    public IReadOnlyList<WorktreeCandidate> Removable =>
        [.. (Worktrees ?? []).Where(worktree => worktree.Verdict is WorktreeVerdict.Removable)];

    /// <summary>The worktrees that stay, each with its reason; empty until listed.</summary>
    public IReadOnlyList<WorktreeCandidate> Kept =>
        [.. (Worktrees ?? []).Where(worktree => worktree.Verdict is WorktreeVerdict.Keep)];
}

/// <summary>What a removal did: each chosen worktree's outcome, and the drives before and after.</summary>
/// <param name="Worktrees">One outcome per worktree chosen, in the order they were passed.</param>
/// <param name="Before">The drives read just before anything was removed.</param>
/// <param name="After">The drives read once the removal ended.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public sealed record DiskCleanup(
    IReadOnlyList<WorktreeRemoval> Worktrees,
    IReadOnlyList<DriveSpace> Before,
    IReadOnlyList<DriveSpace> After)
{
    /// <summary>The bytes that came free, summed over the drives whose free space grew.</summary>
    public long FreedBytes =>
        After.Sum(after => Before.FirstOrDefault(before => string.Equals(before.Name, after.Name, StringComparison.OrdinalIgnoreCase)) is { } before
            ? Math.Max(0, after.FreeBytes - before.FreeBytes)
            : 0);

    /// <summary>The worktrees removed.</summary>
    public IReadOnlyList<WorktreeRemoval> Removed => [.. Worktrees.Where(worktree => worktree.Action is WorktreeRemovalAction.Removed)];

    /// <summary>The worktrees not removed, kept or failed, each with its reason.</summary>
    public IReadOnlyList<WorktreeRemoval> NotRemoved => [.. Worktrees.Where(worktree => worktree.Action is not WorktreeRemovalAction.Removed)];
}

/// <summary>
/// This PC's disk space, as the screens drive it: a check of the watched drives when the app starts
/// and every hour, the worktrees that can go, and their removal. Nothing is removed but the
/// worktrees passed to <see cref="RemoveAsync"/>.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public interface IDiskSpace
{
    /// <summary>The last check and listing; <see cref="DiskSpaceReading.None"/> before the first.</summary>
    DiskSpaceReading Current { get; }

    /// <summary>Raised after every change of <see cref="Current"/>, on any thread.</summary>
    event Action? Changed;

    /// <summary>Checks the drives now and then every hour while the app is open; a second call does nothing.</summary>
    void Start();

    /// <summary>Reads the drives against the limits in Settings now. When one is low, the worktrees are
    /// listed in the background.</summary>
    Task<DiskSpaceReading> CheckAsync(CancellationToken ct = default);

    /// <summary>Reads the drives and lists the worktrees now, as the Disk space screen opens; joins a
    /// listing already running.</summary>
    Task<DiskSpaceReading> ListAsync(CancellationToken ct = default);

    /// <summary>Removes the worktrees the person confirmed, and only those still offered and not in use
    /// now; each other path is reported kept with its reason.</summary>
    Task<DiskCleanup> RemoveAsync(IReadOnlyCollection<string> worktrees, CancellationToken ct = default);
}

/// <summary>Reads a drive's space.</summary>
public interface IDriveSpaceReader
{
    /// <summary>The space of <paramref name="drive"/>, named as <c>D:</c>; null when there is no such drive or it is not ready.</summary>
    DriveSpace? Read(string drive);
}

/// <summary>Runs the worktree script the tool list names (local ADR 0103 §3). It never passes
/// <c>-Force</c>, <c>-IncludeUnmerged</c> or <c>-DeleteBranch</c>.</summary>
public interface IWorktreeScript
{
    /// <summary>Reports every linked worktree under <paramref name="root"/>, with its verdict and size; removes nothing.</summary>
    Task<WorktreeReport> ReportAsync(string root, CancellationToken ct = default);

    /// <summary>Removes the worktrees in <paramref name="worktrees"/>, found under <paramref name="root"/>, that its
    /// keep rules still let go and in which no file was written at or after <paramref name="inUseSince"/>
    /// (.devbook/domain/dev-pc-management/features.md#worktrees-in-use); one outcome per path passed.</summary>
    Task<IReadOnlyList<WorktreeRemoval>> RemoveAsync(
        string root,
        IReadOnlyList<string> worktrees,
        DateTimeOffset inUseSince,
        CancellationToken ct = default);
}

/// <summary>When the Claude and Copilot session logs of a folder were written, without reading what they say.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#worktrees-in-use</remarks>
public interface ISessionLogTimes
{
    /// <summary>For each of <paramref name="worktrees"/> that has session logs, their write times, keyed by
    /// the path as passed, without regard to case; a worktree with none is left out.</summary>
    IReadOnlyDictionary<string, IReadOnlyList<DateTimeOffset>> WritesFor(IReadOnlyCollection<string> worktrees);
}

public static partial class DevToolConfiguration
{
    /// <summary>The list's optional object naming the disk-space feature's script.</summary>
    public const string DiskSpaceName = "diskSpace";

    /// <summary>The field of <see cref="DiskSpaceName"/> naming the worktree script, relative to the scripts folder.</summary>
    public const string WorktreeScriptName = "worktreeScript";

    /// <summary>The worktree script the list names, as written; null when it names none. Whether it stays in
    /// the scripts folder is <see cref="ResolveScript(DevToolConfigurationPaths, string)"/>'s to say.</summary>
    /// <remarks>Decision: local ADR 0103 §3.</remarks>
    public static string? ReadWorktreeScript(JsonNode? root) =>
        (root as JsonObject)?[DiskSpaceName] is JsonObject diskSpace
            && diskSpace[WorktreeScriptName] is JsonValue value
            && value.TryGetValue<string>(out var script)
            && script.Trim() is { Length: > 0 } trimmed
            ? trimmed
            : null;
}
