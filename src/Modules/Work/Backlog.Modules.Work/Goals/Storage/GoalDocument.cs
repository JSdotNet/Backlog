using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Work.Goals.Storage;

/// <summary>
/// The stored shape of one <see cref="Goal"/>: one JSON document per row of
/// <c>work_goal</c>, and the <c>goal</c> document that travels between devices
/// (local ADR 0097 §8). Dates are written as <c>yyyy-MM-dd</c> and the kind by name, so
/// the stored text reads the same on every machine. A goal without a due date has no
/// <c>dueDate</c>: never an explicit null, which a build that required a date cannot read.
/// </summary>
internal sealed record GoalDocument
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>The only shape written so far.</summary>
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    public Guid Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string? Outcome { get; init; }

    /// <summary>The due date, or null for none; <c>0001-01-01</c> reads as none too
    /// (<see cref="GoalsDocuments.StoredDueDate"/>).</summary>
    public DateOnly? DueDate { get; init; }

    public List<GoalAttachmentDocument> Attachments { get; init; } = [];

    /// <summary>When the goal was set; orders the goals alike on every device until the person
    /// places one (<see cref="GoalOrder"/>).</summary>
    public DateTimeOffset? CreatedAt { get; init; }

    /// <summary>Where the person placed the goal in their order, or absent for a goal never
    /// placed — which keeps the v1 shape. A build that does not know it reads the goal by
    /// <see cref="CreatedAt"/>, the order it was set in.</summary>
    public long? Rank { get; init; }

    /// <summary>Fields a newer build wrote that this one does not know, kept so a save here
    /// writes them back rather than stripping them from that build's goal.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }

    /// <summary>When a person deleted the goal, or absent while it exists. A document
    /// carrying it is a <b>tombstone</b>: the goal's id and title and nothing it held, kept
    /// so the deletion travels as the goal's last change and no older copy brings the goal
    /// back.</summary>
    public DateTimeOffset? DeletedAt { get; init; }

    [JsonIgnore]
    public bool IsTombstone => DeletedAt is not null;

    public static GoalDocument Tombstone(Guid id, string title, DateTimeOffset deletedAt) =>
        new() { Id = id, Title = title, DeletedAt = deletedAt };

    public static GoalDocument From(Goal goal) =>
        new()
        {
            Id = goal.Id.Value,
            Title = goal.Title,
            Outcome = goal.Outcome,
            DueDate = goal.DueDate,
            Attachments = [.. goal.Attachments.Select(GoalAttachmentDocument.From)],
            CreatedAt = goal.CreatedAt,
            Rank = goal.Rank
        };

    /// <summary>The goal this document holds. Throws <see cref="JsonException"/> for one
    /// that does not read as a goal — no title, or an attachment of no known kind — so the
    /// store refuses it as it refuses text that will not parse. <paramref name="setAt"/> is
    /// when the goal reads as set when the document does not say; <paramref name="version"/> is
    /// the version its row is at, which the document does not carry, since it travels.</summary>
    public Goal ToGoal(DateTimeOffset? setAt = null, uint version = 0)
    {
        if (string.IsNullOrWhiteSpace(Title)) throw new JsonException("A goal document has no title.");

        return Goal.Restore(new GoalId(Id), Title, Outcome, GoalsDocuments.StoredDueDate(DueDate), ReadAttachments(), CreatedAt ?? setAt, Rank, version);
    }

    /// <summary>The goal this document holds as a reader receives it, read without the aggregate
    /// (local ADR 0085 §6) and worked out as <see cref="ToGoal"/> and the goal's
    /// <c>Restore</c> work it out: a blank outcome is none, <c>0001-01-01</c> no due date, and a
    /// repeated attachment is kept once, where it was first attached. Throws
    /// <see cref="JsonException"/> where <see cref="ToGoal"/> does.</summary>
    public GoalDto ToView()
    {
        if (string.IsNullOrWhiteSpace(Title)) throw new JsonException("A goal document has no title.");

        return new GoalDto(
            Id,
            Title,
            string.IsNullOrWhiteSpace(Outcome) ? null : Outcome,
            GoalsDocuments.StoredDueDate(DueDate),
            [.. ReadAttachments().Distinct().Select(attachment => new GoalAttachmentDto(attachment.ToItem(), attachment.AttachedOn))]);
    }

    /// <summary>Each stored attachment as it reads; throws <see cref="JsonException"/> for one of no
    /// known kind or missing what its kind needs.</summary>
    private List<GoalAttachment> ReadAttachments()
    {
        var attachments = new List<GoalAttachment>();
        foreach (var stored in Attachments ?? [])
        {
            var attachment = GoalAttachment.Of(stored.Kind, stored.Plan, stored.TaskId, stored.Repository, stored.Number, stored.AttachedOn);
            attachments.Add(attachment switch
            {
                Ok<GoalAttachment>(var read) => read,
                Failure { Error: var error } => throw new JsonException($"A goal document holds an attachment that does not read: {error.Code}."),
            });
        }

        return attachments;
    }
}

internal sealed record GoalAttachmentDocument
{
    public GoalAttachmentKind Kind { get; init; }

    public string? Plan { get; init; }

    public Guid? TaskId { get; init; }

    public string? Repository { get; init; }

    public int? Number { get; init; }

    public DateOnly AttachedOn { get; init; }

    public static GoalAttachmentDocument From(GoalAttachment attachment) =>
        new()
        {
            Kind = attachment.Kind,
            Plan = attachment.Plan,
            TaskId = attachment.TaskId,
            Repository = attachment.Repository,
            Number = attachment.Number,
            AttachedOn = attachment.AttachedOn
        };
}
