using Backlog.Modules.DevPc.Disk;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

/// <summary>
/// When a drive is low (.devbook/domain/dev-pc-management/features.md#disk-space) and when a worktree
/// is in use (.devbook/domain/dev-pc-management/features.md#worktrees-in-use).
/// </summary>
public sealed class DiskRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(149, 1000, 15, true)]   // 14.9% under the default limit
    [InlineData(150, 1000, 15, false)]  // 15% equals the limit, so not low
    [InlineData(190, 1000, 20, true)]   // 19% under a limit of 20 set in Settings
    [InlineData(230, 1000, 20, false)]  // 23% over a limit of 20
    [InlineData(0, 0, 15, false)]       // a drive of no size is never low
    public void A_drive_is_low_only_when_its_free_share_is_below_its_limit(long free, long total, int limit, bool low)
    {
        Assert.Equal(low, DiskLimit.IsLow(new DriveSpace("D:", free, total), limit));
    }

    [Fact]
    public void A_drive_not_set_in_Settings_has_a_limit_of_15()
    {
        Assert.Equal(15, DiskLimits.Defaults.For("D:"));
        Assert.Equal(20, DiskLimits.Defaults.With("d:", 20).For(@"D:\worktrees\x"));
    }

    [Theory]
    [InlineData(23 * 60 + 59, null, null, true)]   // a file written 23h59m ago
    [InlineData(24 * 60, null, null, true)]        // exactly 24 hours counts
    [InlineData(24 * 60 + 1, null, null, false)]   // a file written 24h01m ago, no logs
    [InlineData(48 * 60, 60, null, true)]          // an old file, a Claude log an hour old
    [InlineData(48 * 60, null, 120, true)]         // an old file, a Copilot log two hours old
    [InlineData(48 * 60, 25 * 60, 30 * 60, false)] // every time older than a day
    public void A_worktree_is_in_use_when_a_file_or_a_session_log_changed_in_the_last_24_hours(
        int fileMinutesAgo, int? claudeMinutesAgo, int? copilotMinutesAgo, bool inUse)
    {
        var logs = new[] { claudeMinutesAgo, copilotMinutesAgo }
            .OfType<int>()
            .Select(minutes => Now.AddMinutes(-minutes));

        Assert.Equal(inUse, WorktreeInUse.IsInUse(Now.AddMinutes(-fileMinutesAgo), logs, Now));
    }

    [Fact]
    public void A_worktree_with_no_file_and_no_log_is_not_in_use()
    {
        Assert.False(WorktreeInUse.IsInUse(null, [], Now));
    }
}
