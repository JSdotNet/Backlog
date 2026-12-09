using System.Text.Json;
using System.Text.Json.Serialization;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Factory.Adapters.Sync;

/// <summary>
/// Where the factory configuration exchange's wire shape and the Factory's record meet, in both
/// directions (local ADR 0081 §1).
/// <para>
/// A change this device could not file reads as null rather than throwing: one the wire's own
/// rule refuses, one filed under any id but <see cref="FactoryConfigurationIds.For"/> of its
/// alias and kind — that is what keeps two devices on one document per repository — and one
/// whose live version this device's checker refuses, since a draft never replicates and a run
/// must never start on an invalid version whatever device saved it. Older versions are kept as
/// they were saved; a revert checks the one it restores again.
/// </para>
/// <para>
/// The autonomy record crosses as kind <c>autonomy</c> under its own id: one version whose text
/// is the record as JSON — its level and <see cref="AutonomyRecord.LevelSetAt"/>, the limits,
/// switches, reviewer, auto-merge and protected paths — and whose by and at are the record's.
/// <see cref="AutonomyRecord.OtherDeviceLevel"/> never crosses: a push carries this desktop's
/// own level alone. One whose text does not read as a record, whose settings devbook's contract
/// refuses, or whose level was set after the record last changed is not filed.
/// </para>
/// </summary>
public static class FactoryConfigurationReplicaDocuments
{
    private static readonly JsonSerializerOptions AutonomyJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>The wire shape of one record: its versions, never its draft.</summary>
    public static FactoryConfigurationChange ToChange(FactoryConfigurationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return new FactoryConfigurationChange(
            record.Id,
            record.UpdatedAt,
            new FactoryConfigurationPayload(
                record.RepositoryAlias,
                FactoryConfigurationIds.ConfigurationKind,
                [.. record.Versions.Select(v => new FactoryConfigurationVersionPayload(v.Number, v.Configuration, v.By, v.At, v.RevertedFrom))]));
    }

    /// <summary>The record for one arriving change, with no draft, or null when this device
    /// could not file it — see the class remarks.</summary>
    public static FactoryConfigurationRecord? ToRecord(FactoryConfigurationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (FactoryConfigurationRecordLimits.WhyRefused(change) is not null) return null;

        var payload = change.Configuration;

        if (payload.Kind != FactoryConfigurationIds.ConfigurationKind) return null;
        if (change.Id != FactoryConfigurationIds.For(payload.RepositoryAlias, payload.Kind)) return null;
        if (FactoryChecker.Check(payload.Versions[^1].Configuration).Count > 0) return null;

        return new FactoryConfigurationRecord(
            change.Id,
            payload.RepositoryAlias,
            [.. payload.Versions.Select(v => new FactoryConfigurationVersion(v.Version, v.Configuration, v.By, v.At, v.RevertedFrom))],
            Draft: null,
            change.UpdatedAt);
    }

    /// <summary>The wire shape of an autonomy record: this desktop's own level, never the one it
    /// holds as another device's.</summary>
    public static FactoryConfigurationChange ToChange(AutonomyRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var text = JsonSerializer.Serialize(
            new AutonomyText(record.Level, record.LevelSetAt, record.Limits, record.Switches, record.Reviewer, record.AutoMerge, record.ProtectedPaths),
            AutonomyJson);

        return new FactoryConfigurationChange(
            record.Id,
            record.UpdatedAt,
            new FactoryConfigurationPayload(
                record.RepositoryAlias,
                FactoryConfigurationIds.AutonomyKind,
                [new FactoryConfigurationVersionPayload(1, text, record.By ?? string.Empty, record.UpdatedAt)]));
    }

    /// <summary>The autonomy record for one arriving change, or null when this device could not
    /// file it — see the class remarks. Its level is the sender's own; whether it applies here is
    /// <see cref="AutonomyReplicas.Merge"/>'s rule.</summary>
    public static AutonomyRecord? ToAutonomyRecord(FactoryConfigurationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (FactoryConfigurationRecordLimits.WhyRefused(change) is not null) return null;

        var payload = change.Configuration;

        if (payload.Kind != FactoryConfigurationIds.AutonomyKind) return null;
        if (change.Id != FactoryConfigurationIds.For(payload.RepositoryAlias, payload.Kind)) return null;

        var version = payload.Versions[0];
        AutonomyText? text;
        try
        {
            text = JsonSerializer.Deserialize<AutonomyText>(version.Configuration, AutonomyJson);
        }
        catch (JsonException)
        {
            return null;
        }

        if (text is null
            || !Enum.IsDefined(text.Level)
            || text.Limits is null
            || text.Switches is null
            || text.Reviewer is null
            || text.ProtectedPaths is null
            || text.ProtectedPaths.Any(path => string.IsNullOrWhiteSpace(path))
            || text.LevelSetAt > change.UpdatedAt)
        {
            return null;
        }

        var record = new AutonomyRecord(
            change.Id,
            payload.RepositoryAlias,
            text.Level,
            text.Limits,
            text.Switches,
            text.Reviewer,
            text.AutoMerge,
            text.ProtectedPaths,
            version.By,
            change.UpdatedAt,
            text.LevelSetAt);

        return FactoryAutonomy.Problems(record).Count > 0 ? null : record;
    }

    /// <summary>The autonomy record's text on the wire: everything but its id, alias, by and
    /// when, which the envelope carries, and the other device's level, which never travels.
    /// A missing <c>levelSetAt</c> reads as a level nobody set.</summary>
    private sealed record AutonomyText(
        AutonomyLevel Level,
        DateTimeOffset LevelSetAt,
        AutonomyLimits Limits,
        AutonomySwitches Switches,
        AutonomyReviewer Reviewer,
        bool AutoMerge,
        IReadOnlyList<string> ProtectedPaths);
}
