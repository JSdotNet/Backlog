using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.Disk;

/// <summary>
/// Drives and worktrees that exist only in memory, for the web harness: the report waits a moment and
/// answers the worktrees given, and a removal only takes them off the list and adds their size to their
/// drive's free space. It starts no process and touches no file (local ADR 0103 §1).
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public sealed class SimulatedDisk : IDriveSpaceReader, IWorktreeScript, ISessionLogTimes
{
    /// <summary>Why a worktree named to fail is not removed, as Windows' own refusal reads.</summary>
    public const string FailureReason = "Another program is using a file in it. Close that program and try again.";

    private const long Gb = 1_000_000_000;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, DriveSpace> _drives;
    private readonly List<WorktreeCandidate> _worktrees;
    private readonly HashSet<string> _failing;
    private readonly TimeSpan _delay;
    private readonly TimeProvider _time;

    /// <param name="drives">The drives there are.</param>
    /// <param name="worktrees">The worktrees the report answers, verdicts included.</param>
    /// <param name="time">The clock the delay runs on.</param>
    /// <param name="delay">How long a report or a removal takes.</param>
    /// <param name="failing">The paths or folder names of the worktrees whose first removal fails.</param>
    public SimulatedDisk(
        IEnumerable<DriveSpace> drives,
        IEnumerable<WorktreeCandidate> worktrees,
        TimeProvider time,
        TimeSpan delay,
        IEnumerable<string>? failing = null)
    {
        ArgumentNullException.ThrowIfNull(drives);
        ArgumentNullException.ThrowIfNull(worktrees);

        _drives = drives.ToDictionary(drive => DiskLimits.DriveOf(drive.Name), StringComparer.OrdinalIgnoreCase);
        _worktrees = [.. worktrees];
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _delay = delay;
        _failing = new HashSet<string>(failing ?? [], StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The design's PC: D: at 12% free under its limit, C: at 23%, four worktrees that can go,
    /// three that stay, and <c>calm-birch-d35e</c>'s first removal failing.</summary>
    public static SimulatedDisk Sample(TimeProvider time, TimeSpan delay)
    {
        ArgumentNullException.ThrowIfNull(time);

        var now = time.GetUtcNow();
        WorktreeCandidate Worktree(string repository, string name, WorktreeVerdict verdict, string reason, double gb, double hoursAgo) =>
            new($@"D:\worktrees\{repository}\{name}", $@"D:\Repos\{repository}", name, verdict, reason, (long)(gb * Gb), now.AddHours(-hoursAgo));

        return new SimulatedDisk(
            [new DriveSpace("C:", 230 * Gb, 1_000 * Gb), new DriveSpace("D:", 60 * Gb, 500 * Gb)],
            [
                Worktree("Backlog", "quiet-otter-41c2", WorktreeVerdict.Removable, "Branch is merged", 12.1, 240),
                Worktree("Backlog", "brave-finch-9a07", WorktreeVerdict.Removable, "Branch is merged", 10.4, 120),
                Worktree("Backlog", "calm-birch-d35e", WorktreeVerdict.Removable, "Branch is gone on the remote", 9.0, 96),
                Worktree("devbook", "swift-heron-70b8", WorktreeVerdict.Removable, "Branch is merged", 6.9, 72),
                Worktree("Backlog", "amber-lynx-2f6d", WorktreeVerdict.Removable, "Branch is merged", 11.3, 2),
                Worktree("Backlog", "early-maple-c81b", WorktreeVerdict.Keep, "Has open changes", 8.7, 50),
                Worktree("devbook", "plain-raven-5e90", WorktreeVerdict.Keep, "Branch is not merged", 5.2, 300)
            ],
            time,
            delay,
            ["calm-birch-d35e"]);
    }

    public DriveSpace? Read(string drive)
    {
        lock (_gate)
        {
            return _drives.GetValueOrDefault(DiskLimits.DriveOf(drive));
        }
    }

    public async Task<WorktreeReport> ReportAsync(string root, CancellationToken ct = default)
    {
        await Task.Delay(_delay, _time, ct).ConfigureAwait(false);

        lock (_gate)
        {
            return new WorktreeReport([.. _worktrees.Where(worktree => string.Equals(worktree.Drive, DiskLimits.DriveOf(root), StringComparison.OrdinalIgnoreCase))]);
        }
    }

    public async Task<IReadOnlyList<WorktreeRemoval>> RemoveAsync(
        string root,
        IReadOnlyList<string> worktrees,
        DateTimeOffset inUseSince,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(worktrees);

        await Task.Delay(_delay, _time, ct).ConfigureAwait(false);

        lock (_gate)
        {
            return [.. worktrees.Select(path => Remove(path, inUseSince))];
        }
    }

    /// <summary>None: in the simulation a worktree is in use by its newest write alone.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<DateTimeOffset>> WritesFor(IReadOnlyCollection<string> worktrees) =>
        new Dictionary<string, IReadOnlyList<DateTimeOffset>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Removes one worktree from the simulation; the caller holds the lock.</summary>
    private WorktreeRemoval Remove(string path, DateTimeOffset inUseSince)
    {
        if (_worktrees.FirstOrDefault(worktree => string.Equals(worktree.Path, path, StringComparison.OrdinalIgnoreCase)) is not { } found)
        {
            return new WorktreeRemoval(path, WorktreeRemovalAction.Kept, "Not a worktree on this PC");
        }

        if (found.Verdict is not WorktreeVerdict.Removable)
        {
            return new WorktreeRemoval(path, WorktreeRemovalAction.Kept, found.Reason);
        }

        if (found.LastWrite >= inUseSince)
        {
            return new WorktreeRemoval(path, WorktreeRemovalAction.Kept, WorktreeCandidate.InUseReason);
        }

        // Fails once, so the done screen's "Try again" can be walked to its end.
        if (_failing.Remove(found.Path) | _failing.Remove(found.Name))
        {
            return new WorktreeRemoval(path, WorktreeRemovalAction.Failed, FailureReason);
        }

        _worktrees.Remove(found);
        if (_drives.TryGetValue(found.Drive, out var drive))
        {
            _drives[found.Drive] = drive with { FreeBytes = Math.Min(drive.TotalBytes, drive.FreeBytes + found.SizeBytes) };
        }

        return new WorktreeRemoval(path, WorktreeRemovalAction.Removed, string.Empty);
    }
}
