using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Work.Goals.Storage;

/// <summary>
/// The stored shape of one <see cref="Impediment"/>: one JSON document per row of
/// <c>work_impediment</c>, and the <c>impediment</c> document that travels (local ADR
/// 0097 §8). Dates as <c>yyyy-MM-dd</c>, the state by name. Version 2 keeps every
/// held-back item under <c>heldBack</c> and the task ids under <c>holdsBack</c> too, so a
/// version 1 reader still reads the tasks; <see cref="CarryOver"/> keeps what it drops.
/// </summary>
internal sealed record ImpedimentDocument
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>The shape written now: version 1 held back tasks alone.</summary>
    public const int CurrentVersion = 2;

    public int Version { get; init; } = CurrentVersion;

    public Guid Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string? ReportedTo { get; init; }

    public string? HandledBy { get; init; }

    public DateOnly? CheckAgain { get; init; }

    public string? Note { get; init; }

    public List<ImpedimentStateChangeDocument> History { get; init; } = [];

    /// <summary>The ids of the tasks it holds back, in link order — what version 1 reads.</summary>
    public List<Guid> HoldsBack { get; init; } = [];

    /// <summary>Every item it holds back, in link order; null in a version 1 document.</summary>
    public List<HeldBackItemDocument?>? HeldBack { get; init; }

    /// <summary>When the impediment was raised; orders the impediments alike on every device.</summary>
    public DateTimeOffset? CreatedAt { get; init; }

    /// <summary>Whether a version 1 build wrote it: it knows the held-back tasks alone.</summary>
    private bool KnowsTasksOnly => Version < 2 || HeldBack is null;

    public static ImpedimentDocument From(Impediment impediment) =>
        new ImpedimentDocument
        {
            Id = impediment.Id,
            Title = impediment.Title,
            ReportedTo = impediment.ReportedTo,
            HandledBy = impediment.HandledBy,
            CheckAgain = impediment.CheckAgain,
            Note = impediment.Note,
            History = [.. impediment.History.Select(step => new ImpedimentStateChangeDocument { State = step.State, On = step.On, With = step.With })],
            CreatedAt = impediment.CreatedAt
        }.Holding(impediment.HoldsBack);

    /// <summary>This document at version 2 holding back <paramref name="items"/>: every item
    /// under <c>heldBack</c>, and the tasks again under <c>holdsBack</c> for a version 1 reader.</summary>
    private ImpedimentDocument Holding(IReadOnlyList<HeldBackItem> items) =>
        this with
        {
            Version = CurrentVersion,
            HoldsBack = [.. items.Where(item => item.Kind == HeldBackKind.Task).Select(item => item.TaskId!.Value)],
            HeldBack = [.. items.Select(HeldBackItemDocument.From)],
        };

    /// <summary>The impediment this document holds. Throws <see cref="JsonException"/> for
    /// one that does not read as an impediment — no title, or no step in its history — so
    /// the store refuses it as it refuses text that will not parse. A held-back item of a
    /// kind this build does not know, or without its whole identity, is left out.</summary>
    public Impediment ToImpediment()
    {
        if (string.IsNullOrWhiteSpace(Title)) throw new JsonException("An impediment document has no title.");
        if (History is not { Count: > 0 }) throw new JsonException("An impediment document has no history.");

        return Impediment.Restore(
            Id,
            Title,
            ReportedTo,
            HandledBy,
            CheckAgain,
            Note,
            History.Select(step => new ImpedimentStateChange(step.State, step.On, step.With)),
            Items(),
            CreatedAt,
            History[0].On);
    }

    /// <summary>The impediment this document holds as a reader receives it, read without the
    /// aggregate (local ADR 0085 §6) and worked out as <see cref="ToImpediment"/> and the
    /// impediment's <c>Restore</c> work it out: the state is the last step's, a blank
    /// reported-to, handled-by or note is none, and a repeated held-back item is kept once, where
    /// it was first linked. Throws <see cref="JsonException"/> where <see cref="ToImpediment"/> does.</summary>
    public ImpedimentDto ToView()
    {
        if (string.IsNullOrWhiteSpace(Title)) throw new JsonException("An impediment document has no title.");
        if (History is not { Count: > 0 }) throw new JsonException("An impediment document has no history.");

        return new ImpedimentDto(
            Id,
            Title,
            History[^1].State,
            Clean(ReportedTo),
            Clean(HandledBy),
            CheckAgain,
            Clean(Note),
            [.. History.Select(step => new ImpedimentStateChangeDto(step.State, step.On, step.With))],
            [.. Items().Distinct().Select(item => new HeldBackItemDto(item.Kind, item.TaskId, item.Repository, item.Number, item.PlanTag))]);

        static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// What to store when another device's copy <paramref name="inboundJson"/> arrives over
    /// <paramref name="localJson"/> (local ADR 0097 §8). A version 2 copy, or any copy over a
    /// local one holding back only tasks, is taken verbatim. A version 1 copy over one holding
    /// back pull requests or plans keeps them beside the inbound fields and set of tasks.
    /// Pure, and refusing nothing: text that will not read comes back as given.
    /// </summary>
    public static string CarryOver(string? localJson, string inboundJson)
    {
        if (Read(inboundJson) is not { KnowsTasksOnly: true } inbound) return inboundJson;
        if (Read(localJson) is not { } local || local.KnowsTasksOnly) return inboundJson;

        var localItems = local.Items().ToList();
        if (localItems.All(item => item.Kind == HeldBackKind.Task)) return inboundJson;

        var tasks = inbound.Items().ToList();
        List<HeldBackItem> merged =
        [
            .. localItems.Where(item => item.Kind != HeldBackKind.Task || tasks.Contains(item)),
            .. tasks.Where(task => !localItems.Contains(task)),
        ];

        return JsonSerializer.Serialize(inbound.Holding(merged), JsonOptions);
    }

    /// <summary>What it holds back, each item whole: the <c>heldBack</c> list, or the tasks of
    /// <c>holdsBack</c> for a version 1 document.</summary>
    private IEnumerable<HeldBackItem> Items()
    {
        var items = KnowsTasksOnly
            ? (HoldsBack ?? []).Select(HeldBackItem.ForTask)
            : HeldBack!.OfType<HeldBackItemDocument>().Select(item => item.ToItem());

        foreach (var item in items)
        {
            if (item is Ok<HeldBackItem>(var held)) yield return held;
        }
    }

    private static ImpedimentDocument? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            return JsonSerializer.Deserialize<ImpedimentDocument>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed record ImpedimentStateChangeDocument
{
    public ImpedimentState State { get; init; }

    public DateOnly On { get; init; }

    public string? With { get; init; }
}

/// <summary>One held-back item as stored: its kind by name — the names
/// <see cref="GoalAttachmentDocument"/> gives a goal's — and the fields that kind reads.</summary>
internal sealed record HeldBackItemDocument
{
    /// <summary>Null for a kind this build does not know, which leaves the item out rather
    /// than the impediment.</summary>
    [JsonConverter(typeof(LenientHeldBackKindConverter))]
    public HeldBackKind? Kind { get; init; }

    public Guid? TaskId { get; init; }

    public string? Repository { get; init; }

    public int? Number { get; init; }

    public string? Plan { get; init; }

    public static HeldBackItemDocument From(HeldBackItem item) =>
        new()
        {
            Kind = item.Kind,
            TaskId = item.TaskId,
            Repository = item.Repository,
            Number = item.Number,
            Plan = item.PlanTag
        };

    public JSdotNet.Results.Result<HeldBackItem> ToItem() =>
        Kind is { } kind
            ? HeldBackItem.Of(kind, TaskId, Repository, Number, Plan)
            : GoalsErrors.HeldBackItemWithoutIdentity();

    private sealed class LenientHeldBackKindConverter : JsonConverter<HeldBackKind?>
    {
        public override HeldBackKind? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && Enum.TryParse<HeldBackKind>(reader.GetString(), ignoreCase: true, out var kind)
                && Enum.IsDefined(kind)
                ? kind
                : null;

        public override void Write(Utf8JsonWriter writer, HeldBackKind? value, JsonSerializerOptions options)
        {
            if (value is { } kind) writer.WriteStringValue(kind.ToString());
            else writer.WriteNullValue();
        }
    }
}
