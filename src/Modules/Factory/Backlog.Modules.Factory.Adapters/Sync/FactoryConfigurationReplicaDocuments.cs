using Backlog.Modules.Factory.Abstractions;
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
/// </summary>
public static class FactoryConfigurationReplicaDocuments
{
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
}
