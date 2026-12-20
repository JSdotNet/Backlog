namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects;

/// <summary>
/// The kinds of factory record the wire knows. Kind <see cref="Configuration"/>, the lanes,
/// does not replicate: they live in the repository's <c>.devbook/factory.json</c>
/// (local ADR 0094 §22), so the service takes none on a push and hands none out on a pull, and a
/// document already stored under it is left in place, unread. Kind <see cref="Autonomy"/>
/// travels through the container and route.
/// </summary>
public static class FactoryRecordKinds
{
    /// <summary>The lanes, as the versioned store kept them: retired from replication.</summary>
    public const string Configuration = "configuration";

    /// <summary>The autonomy record: one version, the record as JSON.</summary>
    public const string Autonomy = "autonomy";

    /// <summary>Whether <paramref name="change"/> is of the one kind that still replicates. A
    /// change with no record, as a caller's JSON may leave it, does not.</summary>
    public static bool Replicates(FactoryConfigurationChange? change) =>
        string.Equals(change?.Configuration?.Kind, Autonomy, StringComparison.Ordinal);
}

/// <summary>
/// One valid version of a repository's factory configuration as it crosses the wire: its
/// number, the configuration as the JSON text devbook's factory contract shapes, who saved it
/// and when, and the version it restored when it was a revert. Only a version the contract's
/// checker passed is ever sent; a draft stays on the device that typed it.
/// <para>
/// Text rather than a typed tree: this project sees nothing of the Factory module, and a field
/// the contract grows later must reach the other desktop untouched.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0094 §22</remarks>
/// <param name="Version">The version's number, from 1, rising by one per version.</param>
/// <param name="Configuration">The configuration as JSON text.</param>
/// <param name="By">Who saved it, as a display name — never an identity.</param>
/// <param name="At">When it was saved, on the device that saved it.</param>
/// <param name="RevertedFrom">The earlier version a revert restored, or absent.</param>
public sealed record FactoryConfigurationVersionPayload(
    int Version,
    string Configuration,
    string By,
    DateTimeOffset At,
    int? RevertedFrom = null);

/// <summary>
/// A repository's factory record as it crosses the wire: which repository, which record kind,
/// and its valid versions, oldest first. Kind <c>autonomy</c> is one version whose configuration
/// text is the record as JSON; kind <c>configuration</c> does not replicate — see
/// <see cref="FactoryRecordKinds"/>. No owner and no device id: both come from the caller's
/// validated token.
/// </summary>
/// <remarks>Decision: local ADR 0094 §22</remarks>
/// <param name="RepositoryAlias">The repository, as its registry alias.</param>
/// <param name="Kind">The record kind: <c>autonomy</c>; <c>configuration</c> is retired.</param>
/// <param name="Versions">Every valid version this device keeps, oldest first.</param>
public sealed record FactoryConfigurationPayload(
    string RepositoryAlias,
    string Kind,
    IReadOnlyList<FactoryConfigurationVersionPayload> Versions);

/// <summary>
/// One repository's factory record at one moment, as a device pushes it or pulls it.
/// Whole-document last-write-wins with no tombstone, as <see cref="DevbookSubjectChange"/>: a
/// strictly later <see cref="UpdatedAt"/> wins whole, a tie is refused, and a record is never
/// deleted.
/// <para>
/// <see cref="Id"/> is derived from the alias and the kind rather than drawn, so two devices
/// that each seeded a repository write one document between them.
/// </para>
/// </summary>
public sealed record FactoryConfigurationChange(Guid Id, DateTimeOffset UpdatedAt, FactoryConfigurationPayload Configuration);

/// <summary>A change as it comes back out of the replica, with the device that wrote it and the
/// store's own ordering stamp — see <see cref="TaskChangeRecord"/>.</summary>
public sealed record FactoryConfigurationChangeRecord(FactoryConfigurationChange Change, Guid DeviceId, long ServerTimestamp);

/// <summary>A batch of changes from one device.</summary>
public sealed record PushFactoryConfigurationsRequest(IReadOnlyList<FactoryConfigurationChange> Configurations);

/// <summary>How many changes the replica took — short of the batch by every change that was not
/// a later version than the one it held.</summary>
public sealed record PushFactoryConfigurationsResponse(int Accepted);

/// <summary>One page of the owner's factory configuration feed, and where to resume —
/// <see cref="PullTasksResponse"/>'s contract.</summary>
public sealed record PullFactoryConfigurationsResponse(IReadOnlyList<FactoryConfigurationChangeRecord> Configurations, string Since, bool HasMore);
