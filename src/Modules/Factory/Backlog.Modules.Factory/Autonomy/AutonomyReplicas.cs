using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.Autonomy;

/// <summary>
/// How an autonomy record another device sent meets the one this desktop holds (local ADR 0081
/// §1 and §3). The two halves of the record follow two rules:
/// <list type="bullet">
/// <item>The settings — limits, switches, reviewer, auto-merge, protected paths — are saved by a
/// plain edit on any device, so they follow whole-record last-write-wins: a strictly later
/// <see cref="AutonomyRecord.UpdatedAt"/> replaces them, a tie or an older one does not.</item>
/// <item>The level is raised only by a person's click with Windows Hello on the desktop it
/// applies to, so a replica never raises it. A lower level applies only when a person set it
/// later than this desktop's level was set (<see cref="AutonomyRecord.LevelSetAt"/>): a device
/// that never raised still reads Assisted, and saving a switch there must not lower a desktop
/// raised since. A higher level is kept as <see cref="AutonomyRecord.OtherDeviceLevel"/>, to be
/// shown, never applied.</item>
/// </list>
/// </summary>
public static class AutonomyReplicas
{
    /// <summary>
    /// The record this desktop keeps once <paramref name="arriving"/> is taken into
    /// <paramref name="held"/> — a repository with none holds its default record — or null when
    /// nothing changes. <paramref name="arriving"/>'s own <see cref="AutonomyRecord.OtherDeviceLevel"/>
    /// is never read. A lower level taken from a record older than this desktop's is stamped one
    /// tick past it, so the push sends the lower on.
    /// </summary>
    public static AutonomyRecord? Merge(AutonomyRecord? held, AutonomyRecord arriving)
    {
        ArgumentNullException.ThrowIfNull(arriving);

        var current = held ?? AutonomyRecord.Default(arriving.RepositoryAlias);
        var settingsLater = arriving.UpdatedAt > current.UpdatedAt;
        var lowered = arriving.Level < current.Level && arriving.LevelSetAt > current.LevelSetAt;

        if (!settingsLater && !lowered) return null;

        var next = current;

        if (settingsLater)
        {
            next = next with
            {
                Limits = arriving.Limits,
                Switches = arriving.Switches,
                Reviewer = arriving.Reviewer,
                AutoMerge = arriving.AutoMerge,
                ProtectedPaths = arriving.ProtectedPaths,
                By = arriving.By,
                UpdatedAt = arriving.UpdatedAt,
            };
        }

        if (lowered)
        {
            next = next with
            {
                Level = arriving.Level,
                LevelSetAt = arriving.LevelSetAt,
                By = arriving.By,
                UpdatedAt = settingsLater ? next.UpdatedAt : current.UpdatedAt.AddTicks(1),
            };
        }

        next = next with { OtherDeviceLevel = arriving.Level > next.Level ? arriving.Level : null };

        return held is not null && next == held ? null : next;
    }
}
