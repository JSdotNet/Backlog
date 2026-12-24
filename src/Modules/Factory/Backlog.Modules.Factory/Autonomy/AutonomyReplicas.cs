using Backlog.Modules.Factory.Contracts;

namespace Backlog.Modules.Factory.Autonomy;

/// <summary>
/// How an autonomy record another device sent meets the one this desktop holds: the settings
/// follow whole-record last-write-wins on <see cref="AutonomyRecord.UpdatedAt"/>; a replica never
/// raises the level, a lower one applies only when set later than
/// <see cref="AutonomyRecord.LevelSetAt"/>, and a higher one is kept as
/// <see cref="AutonomyRecord.OtherDeviceLevel"/>.
/// </summary>
/// <remarks>Rule: local ADR 0094 §22</remarks>
public static class AutonomyReplicas
{
    /// <summary>
    /// The record this desktop keeps once <paramref name="arriving"/> is taken into
    /// <paramref name="held"/> — a repository with none holds its default record — or null when
    /// nothing changes. <paramref name="arriving"/>'s own <see cref="AutonomyRecord.OtherDeviceLevel"/>
    /// is never read. A lower level taken from a record no later than this desktop's is stamped at
    /// <paramref name="stampFloor"/> or one tick past this desktop's stamp, whichever is later.
    /// </summary>
    /// <remarks>The push sends only what is past its watermark, so the caller's floor lies past every
    /// stamp this device holds and the lower travels on. Rule: local ADR 0094 §22</remarks>
    public static AutonomyRecord? Merge(AutonomyRecord? held, AutonomyRecord arriving, DateTimeOffset stampFloor)
    {
        ArgumentNullException.ThrowIfNull(arriving);

        var current = held ?? AutonomyRecord.Default(arriving.RepositoryAlias);
        var settingsLater = arriving.UpdatedAt > current.UpdatedAt;
        var lowered = AutonomyRecordRules.APulledLevelAppliesOnlyWhenLowerAndLater.Check((arriving, current));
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
