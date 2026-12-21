using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Work.Contracts.Tasks;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Notifications.Storage;

/// <summary>
/// One notification as the JSON document its row holds — the shape local ADR 0039 §3 gives the
/// travelling <c>notification</c> document, kept here as the owner's local copy. Versioned so a
/// later shape can be told from this one.
/// </summary>
internal sealed record NotificationDocument(
    int Version,
    Guid Id,
    Guid OwnerInstanceId,
    NotificationSource Source,
    NotificationSubject? Subject,
    NotificationKind Kind,
    NotificationSeverity Severity,
    string Title,
    string Summary,
    string BodyMd,
    AnswerSpec? Answer,
    string? DeepLink,
    bool IsPrivate,
    DateTimeOffset CreatedAt,
    NotificationState State,
    DateTimeOffset? SettledAt,
    string? CloseReason,
    NotificationAnswer? Accepted,
    DateTimeOffset? AnswerDeliveredAt,
    NotificationOrigin? Origin = null,
    IReadOnlyList<NotificationAction>? Actions = null,
    IReadOnlyList<NotificationImage>? Images = null,
    Guid? AcknowledgedFromDeviceId = null)
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>The only shape written so far.</summary>
    public const int CurrentVersion = 1;

    public static NotificationDocument From(Notification notification) => new(
        CurrentVersion,
        notification.Id,
        notification.OwnerInstanceId,
        notification.Source,
        notification.Subject,
        notification.Kind,
        notification.Severity,
        notification.Title,
        notification.Summary,
        notification.BodyMarkdown,
        notification.AnswerSpec,
        notification.DeepLink,
        notification.IsPrivate,
        notification.CreatedAt,
        notification.State,
        notification.SettledAt,
        notification.CloseReason,
        notification.Answer,
        notification.AnswerDeliveredAt,
        notification.Origin,
        // Written only when there are some, so a document without actions carries no actions field.
        notification.Actions.Count == 0 ? null : notification.Actions,
        // Likewise the screenshots: a document without them carries no screenshots field.
        notification.Images.Count == 0 ? null : notification.Images,
        // Written only once an alert is acknowledged; an older row reads as not recorded.
        notification.AcknowledgedFromDeviceId);

    /// <summary>The notification this document holds. Throws <see cref="JsonException"/> for one
    /// that parsed but does not read as a notification — a missing owner, source or title — so the
    /// store skips the row rather than handing the module a notification without them.</summary>
    public Notification ToNotification()
    {
        var read = Read();

        return Notification.Restore(
            read.Id,
            read.OwnerInstanceId,
            read.Source,
            read.Subject,
            read.Kind,
            read.Severity,
            read.Title,
            read.Summary,
            read.BodyMd,
            read.Answer,
            read.DeepLink,
            read.IsPrivate,
            read.CreatedAt,
            read.State,
            read.SettledAt,
            read.CloseReason,
            read.Accepted,
            read.AnswerDeliveredAt,
            read.Origin,
            read.Actions,
            read.Images,
            read.AcknowledgedFromDeviceId);
    }

    /// <summary>The notification as a screen reads it, projected from this document as the read port
    /// answers it, without building the aggregate; the same as the aggregate's view of the same row.</summary>
    public NotificationView ToView()
    {
        var read = Read();
        return new NotificationView(
            read.Id, read.OwnerInstanceId, read.Source, read.Subject, read.Kind, read.Severity, read.Title, read.Summary, read.BodyMd,
            read.Answer, read.DeepLink, read.IsPrivate, read.CreatedAt, read.State, read.SettledAt, read.CloseReason, read.Accepted,
            read.Origin, read.Actions ?? [], read.Images is { Count: > 0 } images ? images : null, read.AcknowledgedFromDeviceId);
    }

    /// <summary>The notification whole, as the exchange reads it; see <see cref="ToView"/>.</summary>
    public NotificationSnapshot ToSnapshot()
    {
        var read = Read();
        return new NotificationSnapshot(
            read.Id, read.OwnerInstanceId, read.Source, read.Subject, read.Kind, read.Severity, read.Title, read.Summary, read.BodyMd,
            read.Answer, read.DeepLink, read.IsPrivate, read.CreatedAt, read.State, read.SettledAt, read.CloseReason, read.Accepted,
            read.Origin, read.Images is { Count: > 0 } images ? images : null, read.AcknowledgedFromDeviceId);
    }

    /// <summary>Where the notification stands, as a publisher polls it; see <see cref="ToView"/>.</summary>
    public NotificationStatus ToStatus()
    {
        var read = Read();
        return new NotificationStatus(read.Id, read.Source, read.Subject, read.Kind, read.State, read.CloseReason, read.Accepted);
    }

    /// <summary>This document checked and read as the module reads every stored notification: a field
    /// written blank reads as its empty value, a part that lost what it needs reads as none, and a task
    /// subject under its old context reads under the new. Throws <see cref="JsonException"/> for one that
    /// does not read as a notification.</summary>
    private NotificationDocument Read()
    {
        if (Version != CurrentVersion) throw new JsonException($"A notification document of version {Version} is not one this build reads.");
        if (Id == Guid.Empty || OwnerInstanceId == Guid.Empty) throw new JsonException("A notification document names its id and its owner instance.");
        if (Source is null || string.IsNullOrWhiteSpace(Source.Context) || string.IsNullOrWhiteSpace(Source.Key))
            throw new JsonException("A notification document names its source.");
        if (string.IsNullOrWhiteSpace(Title)) throw new JsonException("A notification document has a title.");
        if (!Enum.IsDefined(Kind) || !Enum.IsDefined(Severity) || !Enum.IsDefined(State))
            throw new JsonException("A notification document's kind, severity and state come from their fixed sets.");
        if (Kind == NotificationKind.Question && Answer is null) throw new JsonException("A question document carries its answer spec.");
        if (Accepted is not null && (Accepted.NotificationId != Id || Accepted.Source is null))
            throw new JsonException("A notification document's accepted answer names the notification and its source.");

        return this with
        {
            Subject = CurrentSubject(Subject),
            Summary = Summary ?? string.Empty,
            BodyMd = BodyMd ?? string.Empty,
            Answer = Answer is null ? null : Answer with { Choices = Answer.Choices ?? [] },
            Accepted = Accepted is null ? null : Accepted with { ChoiceIds = Accepted.ChoiceIds ?? [] },
            // A stored origin without its system reads as none, rather than costing the row.
            Origin = string.IsNullOrWhiteSpace(Origin?.System) ? null : Origin,
            // An action that lost its label or link reads as none, rather than costing the row.
            Actions = Actions?.Where(action => action is not null && !string.IsNullOrWhiteSpace(action.Label) && !string.IsNullOrWhiteSpace(action.Link)).ToList(),
            // A screenshot that lost its name or path reads as none, rather than costing the row.
            Images = Images?.Where(image => image is not null && !string.IsNullOrWhiteSpace(image.Name) && !string.IsNullOrWhiteSpace(image.Path)).ToList(),
        };
    }

    /// <summary>A task subject stored under the context it carried before Tasks and Roadmap
    /// Planning merged into Work reads under the new one (local ADR 0085 §4), so closing a
    /// task's notifications, the startup probe and the repository filing all find it. The
    /// row is rewritten under the new context the next time it is saved.</summary>
    private static NotificationSubject? CurrentSubject(NotificationSubject? subject) =>
        subject is not null && TaskNotificationSubjects.IsLegacy(subject.Context, subject.Type)
            ? subject with { Context = TaskNotificationSubjects.Context }
            : subject;
}
