using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Connectors;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;

namespace Backlog.Modules.Work.Tasks.Storage;

/// <summary>
/// The owned collections of a task, as they are written into their JSON columns.
/// <para>
/// A task is one consistency boundary and the port only ever reads or writes a
/// whole one, so these collections are payload rather than query surface. Child
/// tables would buy six joins and a cascade policy for a shape nothing ever
/// queries into.
/// </para>
/// </summary>
internal static class TaskPayloads
{
    /// <summary>Shared options for every JSON column (<see cref="SqliteJsonColumns.Options"/>).</summary>
    public static JsonSerializerOptions Options => SqliteJsonColumns.Options;

    public static string Write<T>(IReadOnlyList<T> items) => SqliteJsonColumns.Write(items);

    public static List<T> Read<T>(string? json) => SqliteJsonColumns.Read<T>(json);

    /// <summary>The <c>planned_hours</c> column. A value that does not parse reads as no
    /// blocks: one hand-edited row must cost its plan, not every read of the task.</summary>
    public static List<PlannedHoursPayload> ReadPlannedHours(string? json)
    {
        try
        {
            return Read<PlannedHoursPayload>(json);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The <c>source_ref</c> column: one JSON object, or null for local
    /// work.</summary>
    public static string? WriteSourceRef(SourceRef? sourceRef) =>
        sourceRef is null
            ? null
            : JsonSerializer.Serialize(
                new SourceRefPayload(
                    sourceRef.ConnectorId,
                    sourceRef.Target,
                    sourceRef.ExternalId,
                    sourceRef.Url,
                    sourceRef.DisplayKey,
                    sourceRef.Assignee,
                    sourceRef.SourceState,
                    sourceRef.SourceUpdatedAt,
                    sourceRef.Flags.Count == 0 ? null : [.. sourceRef.Flags],
                    sourceRef.NormalisedState is { } state ? NormalisedSourceStates.ToWire(state) : null,
                    sourceRef.SourceTitle,
                    sourceRef.Blocked ? true : null,
                    sourceRef.BlockedReason,
                    sourceRef.WaitsOn.Count == 0 ? null : [.. sourceRef.WaitsOn],
                    sourceRef.WriteBackRefusal),
                Options);

    /// <summary>Reads the <c>source_ref</c> column back. A value that does not parse,
    /// or names no connector or item, reads as no reference: one hand-edited row
    /// must cost that link, not every read of the task — the rule the Devbook
    /// references are read by.</summary>
    public static SourceRef? ReadSourceRef(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        SourceRefPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<SourceRefPayload>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }

        if (payload is null
            || string.IsNullOrWhiteSpace(payload.ConnectorId)
            || string.IsNullOrWhiteSpace(payload.ExternalId))
        {
            return null;
        }

        return new SourceRef(
            payload.ConnectorId,
            payload.Target,
            payload.ExternalId,
            payload.Url,
            payload.DisplayKey,
            payload.Assignee,
            payload.SourceState,
            payload.SourceUpdatedAt,
            payload.Flags,
            NormalisedSourceStates.FromWire(payload.NormalisedState),
            payload.SourceTitle)
        {
            Blocked = payload.Blocked == true,
            BlockedReason = payload.BlockedReason,
            WaitsOn = payload.WaitsOn ?? [],
            WriteBackRefusal = payload.WriteBackRefusal,
        };
    }
}

/// <summary>One block of planned hours as the <c>planned_hours</c> column holds it.</summary>
internal sealed record PlannedHoursPayload(DateOnly On, decimal Hours);

internal sealed record SubItemPayload(string Id, string Title, string Status, string? Notes, int Order);

internal sealed record UsageEventPayload(DateTimeOffset Timestamp, string Action);

internal sealed record ProjectionPayload(string RepoId, string ExternalId, string TargetType);

internal sealed record SourceRefPayload(
    string ConnectorId,
    string Target,
    string ExternalId,
    string Url,
    string DisplayKey,
    string? Assignee,
    string SourceState,
    DateTimeOffset SourceUpdatedAt,
    List<string>? Flags,
    string? NormalisedState = null,
    string? SourceTitle = null,
    bool? Blocked = null,
    string? BlockedReason = null,
    List<string>? WaitsOn = null,
    string? WriteBackRefusal = null);
