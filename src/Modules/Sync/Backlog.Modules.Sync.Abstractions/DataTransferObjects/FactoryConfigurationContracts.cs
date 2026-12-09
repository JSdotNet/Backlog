namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects;

/// <summary>
/// One valid version of a repository's factory configuration as it crosses the wire (local ADR
/// 0081 §1): its number, the configuration itself as the JSON text devbook's factory contract
/// shapes, who saved it and when, and the version it restored when it was a revert.
/// <para>
/// The configuration travels as text rather than as a typed tree: this project sees nothing of
/// the Factory module, the shape is devbook's, and a field the contract grows later must reach
/// the other desktop untouched. Only a version the contract's checker passed is ever sent; a
/// draft stays on the device that typed it.
/// </para>
/// </summary>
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
/// and its valid versions, oldest first. Kind <c>configuration</c> is the lanes. Kind
/// <c>autonomy</c> is the autonomy record, under its own id in the same container: one version
/// whose configuration text is the record as JSON, so this project still sees nothing of its
/// shape (local ADR 0081 §1).
/// <para>
/// No owner and no device id, for the reason <see cref="TaskChange"/> gives: both come from the
/// caller's validated token.
/// </para>
/// </summary>
/// <param name="RepositoryAlias">The repository, as its registry alias.</param>
/// <param name="Kind">The record kind: <c>configuration</c> or <c>autonomy</c>.</param>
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
