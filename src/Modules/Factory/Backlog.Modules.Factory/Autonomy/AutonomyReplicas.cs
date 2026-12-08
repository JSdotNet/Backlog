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
    /// is never read.
    /// <para>
    /// A lower level taken from a record no later than this desktop's is stamped at
    /// <paramref name="stampFloor"/> or one tick past this desktop's stamp, whichever is later.
    /// The push sends only what is past its watermark, which may already stand past this
    /// record's stamp — a configuration saved since moves it too — so the caller passes a floor
    /// past every stamp this device holds, and the lower travels on to the other devices.
    /// </para>
    /// <para>
    /// Every arriving record whose level a person set after this desktop's and after the other
    /// device's level already kept becomes <see cref="AutonomyRecord.OtherDeviceLevel"/>, the
    /// newest setting winning, whether or not its settings or its level are taken — shown, never
    /// applied, and changing no stamp.
    /// </para>
    /// </summary>
    public static AutonomyRecord? Merge(AutonomyRecord? held, AutonomyRecord arriving, DateTimeOffset stampFloor)
    {
        ArgumentNullException.ThrowIfNull(arriving);

        var current = held ?? AutonomyRecord.Default(arriving.RepositoryAlias);
        var settingsLater = arriving.UpdatedAt > current.UpdatedAt;
        var lowered = arriving.Level < current.Level && arriving.LevelSetAt > current.LevelSetAt;
        var seen = arriving.LevelSetAt > current.LevelSetAt
            && arriving.LevelSetAt > (current.OtherDeviceLevelSetAt ?? DateTimeOffset.MinValue);

        if (!settingsLater && !lowered && !seen) return null;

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

        // Settings taken from a later record while this desktop keeps a lower level a person set
        // after that record's: the merged record carries the lower, so it is stamped past the
        // arriving record and every stamp held here, or the service, already at the arriving
        // stamp, refuses it as a tie and the other devices never take the lower. A higher level
        // kept here is never stamped on: no other device applies it, and two devices would echo
        // it to each other forever.
        if (settingsLater && !lowered && current.Level < arriving.Level && current.LevelSetAt > arriving.LevelSetAt)
        {
            var pastArriving = arriving.UpdatedAt.AddTicks(1);
            // The record carries this desktop's lower, so it keeps the name of who set it.
            next = next with { By = current.By, UpdatedAt = stampFloor > pastArriving ? stampFloor : pastArriving };
        }

        if (lowered)
        {
            var pastHeld = current.UpdatedAt.AddTicks(1);
            next = next with
            {
                Level = arriving.Level,
                LevelSetAt = arriving.LevelSetAt,
                By = arriving.By,
                UpdatedAt = settingsLater ? next.UpdatedAt : (stampFloor > pastHeld ? stampFloor : pastHeld),
            };
        }

        if (seen)
        {
            next = next with { OtherDeviceLevel = arriving.Level, OtherDeviceLevelSetAt = arriving.LevelSetAt };
        }

        return held is not null && next == held ? null : next;
    }
}
