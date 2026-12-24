using Backlog.Modules.DevPc.Disk;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

/// <summary>
/// Disk space over its ports (.devbook/domain/dev-pc-management/features.md#disk-space): the drives
/// are checked on start and every hour, a low drive lists the worktrees, a worktree in use is never
/// offered, and a removal passes the script exactly the worktrees the person confirmed.
/// </summary>
public sealed class DiskSpaceCoordinatorTests
{
    private const long Gb = 1_000_000_000;
    private const string Root = @"D:\Repos\Backlog";

    private static readonly DateTimeOffset Noon = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _time = new(Noon);
    private readonly FakeDrives _drives = new();
    private readonly RecordingWorktreeScript _script = new();
    private readonly FakeSessionLogs _logs = new();
    private readonly FakeSettings _settings = new();

    [Fact]
    public void The_drives_are_checked_when_the_app_starts_and_again_every_hour()
    {
        _drives.Set("D:", free: 300 * Gb, total: 500 * Gb);
        using var disk = Coordinator();

        disk.Start();
        Assert.Equal(1, _drives.ReadsOf("D:"));

        _time.Advance(TimeSpan.FromMinutes(59));
        Assert.Equal(1, _drives.ReadsOf("D:"));

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, _drives.ReadsOf("D:"));
    }

    [Fact]
    public async Task A_drive_above_its_limit_lists_no_worktrees()
    {
        _drives.Set("D:", free: 300 * Gb, total: 500 * Gb);
        using var disk = Coordinator();

        var reading = await disk.CheckAsync(TestContext.Current.CancellationToken);
        await disk.Completion;

        Assert.Empty(reading.LowDrives);
        Assert.Null(disk.Current.Worktrees);
        Assert.Empty(_script.ReportedRoots);
    }

    [Fact]
    public async Task A_low_drive_lists_its_worktrees_and_what_they_would_free()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("quiet-otter", 12 * Gb), Removable("calm-birch", 9 * Gb), Kept("plain-raven", "Branch is not merged", 5 * Gb));
        using var disk = Coordinator();

        await disk.CheckAsync(TestContext.Current.CancellationToken);
        await disk.Completion;

        var drive = Assert.Single(disk.Current.LowDrives);
        Assert.Equal("D:", drive.Name);
        Assert.Equal(21 * Gb, drive.FreeableBytes);
        Assert.Equal(["quiet-otter", "calm-birch"], disk.Current.Removable.Select(worktree => worktree.Name));
        Assert.Equal(["plain-raven"], disk.Current.Kept.Select(worktree => worktree.Name));
        Assert.Equal([@"D:\"], _script.ReportedRoots);
    }

    [Fact]
    public async Task A_limit_changed_in_Settings_applies_at_the_next_check()
    {
        _drives.Set("D:", free: 95 * Gb, total: 500 * Gb);
        using var disk = Coordinator();

        Assert.Empty((await disk.CheckAsync(TestContext.Current.CancellationToken)).LowDrives);

        _settings.Limits = DiskLimits.Defaults.With("D:", 20);

        var drive = Assert.Single((await disk.CheckAsync(TestContext.Current.CancellationToken)).LowDrives);
        Assert.Equal(20, drive.LimitPercent);
    }

    [Fact]
    public async Task A_removable_worktree_with_a_session_log_from_the_last_day_stays_as_used()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("amber-lynx", 11 * Gb));
        _logs.Writes[PathOf("amber-lynx")] = [Noon.AddHours(-3)];
        using var disk = Coordinator();

        var reading = await disk.ListAsync(TestContext.Current.CancellationToken);

        Assert.Empty(reading.Removable);
        var kept = Assert.Single(reading.Kept);
        Assert.Equal(WorktreeCandidate.InUseReason, kept.Reason);
    }

    [Fact]
    public async Task Listing_removes_nothing()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("quiet-otter", 12 * Gb));
        using var disk = Coordinator();

        await disk.ListAsync(TestContext.Current.CancellationToken);

        Assert.Empty(_script.Removed);
    }

    [Fact]
    public async Task A_removal_passes_the_script_exactly_the_worktrees_confirmed()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("quiet-otter", 12 * Gb), Removable("brave-finch", 10 * Gb), Removable("calm-birch", 9 * Gb));
        using var disk = Coordinator();
        await disk.ListAsync(TestContext.Current.CancellationToken);

        var cleanup = await disk.RemoveAsync([PathOf("quiet-otter"), PathOf("calm-birch")], TestContext.Current.CancellationToken);

        Assert.Equal([PathOf("quiet-otter"), PathOf("calm-birch")], _script.Removed);
        Assert.Equal(2, cleanup.Removed.Count);
        Assert.Equal(["brave-finch"], disk.Current.Removable.Select(worktree => worktree.Name));
    }

    [Fact]
    public async Task A_worktree_used_since_the_list_was_made_is_not_passed_to_the_script()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("quiet-otter", 12 * Gb));
        using var disk = Coordinator();
        await disk.ListAsync(TestContext.Current.CancellationToken);

        _logs.Writes[PathOf("quiet-otter")] = [Noon];
        var cleanup = await disk.RemoveAsync([PathOf("quiet-otter")], TestContext.Current.CancellationToken);

        Assert.Empty(_script.Removed);
        var kept = Assert.Single(cleanup.NotRemoved);
        Assert.Equal(WorktreeRemovalAction.Kept, kept.Action);
        Assert.Equal(WorktreeCandidate.InUseReason, kept.Reason);
    }

    [Fact]
    public async Task A_worktree_that_was_not_offered_is_not_passed_to_the_script()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Kept("plain-raven", "Branch is not merged", 5 * Gb));
        using var disk = Coordinator();
        await disk.ListAsync(TestContext.Current.CancellationToken);

        var cleanup = await disk.RemoveAsync([PathOf("plain-raven"), PathOf("never-listed")], TestContext.Current.CancellationToken);

        Assert.Empty(_script.Removed);
        Assert.All(cleanup.Worktrees, worktree => Assert.Equal(WorktreeRemovalAction.Kept, worktree.Action));
    }

    [Fact]
    public async Task The_space_freed_is_the_drives_free_space_after_less_before_and_a_failure_keeps_its_reason()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("quiet-otter", 12 * Gb), Removable("calm-birch", 9 * Gb));
        _script.Failing[PathOf("calm-birch")] = "Another program is using a file in it. Close that program and try again.";
        _script.OnRemove = () => _drives.Set("D:", free: 72 * Gb, total: 500 * Gb);
        using var disk = Coordinator();
        await disk.ListAsync(TestContext.Current.CancellationToken);

        var cleanup = await disk.RemoveAsync([PathOf("quiet-otter"), PathOf("calm-birch")], TestContext.Current.CancellationToken);

        Assert.Equal(12 * Gb, cleanup.FreedBytes);
        Assert.Equal(60 * Gb, Assert.Single(cleanup.Before).FreeBytes);
        Assert.Equal(72 * Gb, Assert.Single(cleanup.After).FreeBytes);
        var failed = Assert.Single(cleanup.NotRemoved);
        Assert.Equal(WorktreeRemovalAction.Failed, failed.Action);
        Assert.Equal("Another program is using a file in it. Close that program and try again.", failed.Reason);
        Assert.Equal(9 * Gb, failed.SizeBytes);
    }

    [Fact]
    public async Task A_worktree_on_another_drive_than_its_repository_is_removed_through_the_root_it_was_listed_under()
    {
        _drives.Set("C:", free: 20 * Gb, total: 500 * Gb);
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        var elsewhere = new WorktreeCandidate(PathOf("far-heron"), @"C:\src\app", "far-heron", WorktreeVerdict.Removable, "Branch is merged", 7 * Gb, Noon.AddDays(-3));
        _script.ReportUnder(@"C:\", elsewhere);
        using var disk = new DiskSpaceCoordinator(_settings, _drives, _script, _logs, _time, ["C:", "D:"]);
        await disk.ListAsync(TestContext.Current.CancellationToken);

        var cleanup = await disk.RemoveAsync([PathOf("far-heron")], TestContext.Current.CancellationToken);

        Assert.Equal([(@"C:\", PathOf("far-heron"))], _script.RemovedUnder);
        Assert.Single(cleanup.Removed);
    }

    [Fact]
    public async Task A_removal_tells_the_script_to_keep_a_worktree_written_in_the_last_24_hours()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("quiet-otter", 12 * Gb));
        using var disk = Coordinator();
        await disk.ListAsync(TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromHours(2));

        await disk.RemoveAsync([PathOf("quiet-otter")], TestContext.Current.CancellationToken);

        Assert.Equal(Noon.AddHours(2) - WorktreeInUse.Window, _script.InUseSince);
    }

    [Fact]
    public async Task A_listing_that_fails_outside_the_script_ends_with_its_problem_and_does_not_block_a_removal()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("quiet-otter", 12 * Gb));
        _logs.Failure = new IOException("The session logs could not be read.");
        using var disk = Coordinator();

        var reading = await disk.ListAsync(TestContext.Current.CancellationToken);

        Assert.False(reading.IsListing);
        Assert.Contains("The session logs could not be read.", reading.ListProblem, StringComparison.Ordinal);
        _logs.Failure = null;
        var cleanup = await disk.RemoveAsync([PathOf("quiet-otter")], TestContext.Current.CancellationToken);
        Assert.Equal(WorktreeRemovalAction.Kept, Assert.Single(cleanup.Worktrees).Action);
    }

    [Fact]
    public async Task A_root_whose_report_has_a_problem_keeps_the_worktrees_it_listed_before()
    {
        _drives.Set("C:", free: 20 * Gb, total: 500 * Gb);
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.ReportUnder(@"C:\", new WorktreeCandidate(@"C:\wt\old-crane", @"C:\src\app", "old-crane", WorktreeVerdict.Removable, "Branch is merged", 3 * Gb, Noon.AddDays(-3)));
        _script.ReportUnder(@"D:\", Removable("quiet-otter", 12 * Gb), Kept("plain-raven", "Branch is not merged", 5 * Gb));
        using var disk = new DiskSpaceCoordinator(_settings, _drives, _script, _logs, _time, ["C:", "D:"]);
        await disk.ListAsync(TestContext.Current.CancellationToken);

        _script.ReportUnder(@"C:\");
        _script.Problems[@"D:\"] = "The worktree script did not finish.";
        var reading = await disk.ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["quiet-otter"], reading.Removable.Select(worktree => worktree.Name));
        Assert.Equal(["plain-raven"], reading.Kept.Select(worktree => worktree.Name));
        Assert.Equal("The worktree script did not finish.", reading.ListProblem);

        await disk.RemoveAsync([PathOf("quiet-otter")], TestContext.Current.CancellationToken);
        Assert.Equal([(@"D:\", PathOf("quiet-otter"))], _script.RemovedUnder);
    }

    [Fact]
    public async Task A_root_whose_report_throws_keeps_the_worktrees_it_listed_before()
    {
        _drives.Set("D:", free: 60 * Gb, total: 500 * Gb);
        _script.Report(Removable("quiet-otter", 12 * Gb));
        using var disk = Coordinator();
        await disk.ListAsync(TestContext.Current.CancellationToken);

        _script.ReportFailure = new IOException("The script went away.");
        var reading = await disk.ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["quiet-otter"], reading.Removable.Select(worktree => worktree.Name));
        Assert.Contains("The script went away.", reading.ListProblem, StringComparison.Ordinal);
    }

    private DiskSpaceCoordinator Coordinator() => new(_settings, _drives, _script, _logs, _time, ["D:"]);

    private static string PathOf(string name) => $@"D:\worktrees\Backlog\{name}";

    private static WorktreeCandidate Removable(string name, long size) =>
        new(PathOf(name), Root, name, WorktreeVerdict.Removable, "Branch is merged", size, Noon.AddDays(-3));

    private static WorktreeCandidate Kept(string name, string reason, long size) =>
        new(PathOf(name), Root, name, WorktreeVerdict.Keep, reason, size, Noon.AddDays(-3));

    private sealed class FakeDrives : IDriveSpaceReader
    {
        private readonly Dictionary<string, DriveSpace> _spaces = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _reads = new(StringComparer.OrdinalIgnoreCase);

        public void Set(string drive, long free, long total) => _spaces[drive] = new DriveSpace(drive, free, total);

        public int ReadsOf(string drive) => _reads.GetValueOrDefault(drive);

        public DriveSpace? Read(string drive)
        {
            _reads[drive] = ReadsOf(drive) + 1;
            return _spaces.GetValueOrDefault(drive);
        }
    }

    private sealed class RecordingWorktreeScript : IWorktreeScript
    {
        private readonly Dictionary<string, List<WorktreeCandidate>> _byRoot = new(StringComparer.OrdinalIgnoreCase);
        private List<WorktreeCandidate> _worktrees = [];

        public List<string> ReportedRoots { get; } = [];

        public List<string> Removed { get; } = [];

        public List<(string Root, string Path)> RemovedUnder { get; } = [];

        public DateTimeOffset? InUseSince { get; private set; }

        /// <summary>The roots whose report has a problem and, as the real script then answers, no worktrees.</summary>
        public Dictionary<string, string> Problems { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Exception? ReportFailure { get; set; }

        public Dictionary<string, string> Failing { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Action? OnRemove { get; set; }

        /// <summary>What every root reports, unless <see cref="ReportUnder"/> named the root.</summary>
        public void Report(params WorktreeCandidate[] worktrees) => _worktrees = [.. worktrees];

        /// <summary>What <paramref name="root"/> alone reports; every other root then reports none.</summary>
        public void ReportUnder(string root, params WorktreeCandidate[] worktrees)
        {
            _byRoot[root] = [.. worktrees];
            _worktrees = [];
        }

        public Task<WorktreeReport> ReportAsync(string root, CancellationToken ct = default)
        {
            ReportedRoots.Add(root);
            if (ReportFailure is { } failure) throw failure;
            if (Problems.TryGetValue(root, out var problem)) return Task.FromResult(new WorktreeReport([], problem));

            return Task.FromResult(new WorktreeReport([.. _byRoot.GetValueOrDefault(root) ?? _worktrees]));
        }

        public Task<IReadOnlyList<WorktreeRemoval>> RemoveAsync(string root, IReadOnlyList<string> worktrees, DateTimeOffset inUseSince, CancellationToken ct = default)
        {
            Removed.AddRange(worktrees);
            RemovedUnder.AddRange(worktrees.Select(path => (root, path)));
            InUseSince = inUseSince;
            OnRemove?.Invoke();

            IReadOnlyList<WorktreeRemoval> outcomes = [.. worktrees.Select(path => Failing.TryGetValue(path, out var reason)
                ? new WorktreeRemoval(path, WorktreeRemovalAction.Failed, reason)
                : new WorktreeRemoval(path, WorktreeRemovalAction.Removed, string.Empty))];
            return Task.FromResult(outcomes);
        }
    }

    private sealed class FakeSessionLogs : ISessionLogTimes
    {
        public Dictionary<string, IReadOnlyList<DateTimeOffset>> Writes { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Exception? Failure { get; set; }

        public IReadOnlyDictionary<string, IReadOnlyList<DateTimeOffset>> WritesFor(IReadOnlyCollection<string> worktrees) =>
            Failure is { } failure
                ? throw failure
                : worktrees.Where(Writes.ContainsKey).ToDictionary(path => path, path => Writes[path], StringComparer.OrdinalIgnoreCase);
    }

    private sealed class FakeSettings : IDevPcsSettingsStore
    {
        public DiskLimits Limits { get; set; } = DiskLimits.Defaults;

        public DevPcsSettings Load() => new() { DiskLimits = Limits };

        public bool Save(DevPcsSettings settings)
        {
            Limits = settings.DiskLimits;
            return true;
        }
    }
}
