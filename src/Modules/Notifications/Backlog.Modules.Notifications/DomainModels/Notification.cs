using System.Text;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.DomainModels.Rules;
using Backlog.SharedKernel.Storage;

using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Notifications.DomainModels;

/// <summary>
/// One message a source raises on an owner instance
/// (<c>.devbook/domain/notifications/domain.md#notification</c>, local ADR 0039): its kind,
/// severity, content and lifecycle, and the consistency boundary for its answer.
/// <para>
/// Its rules are <c>.devbook/domain/notifications/domain.invariants.md</c>, each with a unit
/// test in <c>Backlog.Modules.Notifications.UnitTests</c>: only the owner instance changes it;
/// a question has an answer spec and a subject; kind and severity come from their fixed sets;
/// there is no deadline and no default answer; the state moves once, forward from Open; a
/// question has at most one answer; the content stays within its bounds; and a reply is
/// accepted only when it fits the spec, the question is open, it comes from the owner when
/// the question says so, and it is addressed to this owner instance.
/// </para>
/// <para>
/// <c>reply.foreign_owner</c> — a reply from a device under another account — is the sync
/// service's check first (ADR 0039 §2), and the owner's second check needs the account the
/// replica carries. Neither exists before the sync exchange does, so this step checks only that
/// the reply is addressed to this instance (<c>reply.wrong_instance</c>).
/// </para>
/// <para>
/// Every change takes the acting instance's id and is refused for any other than
/// <see cref="OwnerInstanceId"/> (<c>notification.not_owner</c>): one writer per document is
/// what lets the replica carry it without merge rules.
/// </para>
/// <para>
/// Every invariant it holds is a named rule in <see cref="NotificationRules"/> or
/// <see cref="ReplyRules"/>, each proved by a knockout test, and every change returns a
/// <see cref="Result"/> (local ADR 0079). A refusal a rule makes is coded with the rule's id;
/// the codes named on the members below are the ones each edge publishes for it through
/// <see cref="NotificationsPublishedCodes"/>, which sources and viewers match on.
/// </para>
/// </summary>
public sealed class Notification : AggregateRoot<Guid>
{
    /// <summary>The most characters a title holds.</summary>
    public const int MaxTitleLength = 80;

    /// <summary>The most characters a summary holds.</summary>
    public const int MaxSummaryLength = 180;

    /// <summary>The most bytes of UTF-8 Markdown a body holds: 32 KB.</summary>
    public const int MaxBodyBytes = NotificationText.MaxBodyBytes;

    private Notification(
        Guid id,
        Guid ownerInstanceId,
        NotificationSource source,
        NotificationSubject? subject,
        NotificationKind kind,
        NotificationSeverity severity,
        string title,
        string summary,
        string bodyMarkdown,
        AnswerSpec? answerSpec,
        string? deepLink,
        bool isPrivate,
        DateTimeOffset createdAt,
        NotificationOrigin? origin,
        IReadOnlyList<NotificationAction>? actions = null,
        IReadOnlyList<NotificationImage>? images = null)
        : base(id)
    {
        Origin = origin;
        Actions = actions ?? [];
        Images = images ?? [];
        OwnerInstanceId = ownerInstanceId;
        Source = source;
        Subject = subject;
        Kind = kind;
        Severity = severity;
        Title = title;
        Summary = summary;
        BodyMarkdown = bodyMarkdown;
        AnswerSpec = answerSpec;
        DeepLink = deepLink;
        IsPrivate = isPrivate;
        CreatedAt = createdAt;
    }

    /// <summary>The device that published it, its only writer.</summary>
    public Guid OwnerInstanceId { get; }

    public NotificationSource Source { get; }

    public NotificationSubject? Subject { get; }

    public NotificationKind Kind { get; }

    public NotificationSeverity Severity { get; }

    public string Title { get; }

    public string Summary { get; }

    public string BodyMarkdown { get; }

    /// <summary>The answers a question accepts; null on an alert.</summary>
    public AnswerSpec? AnswerSpec { get; }

    public string? DeepLink { get; }

    public bool IsPrivate { get; }

    /// <summary>Where it came from, in words a person reads, or null
    /// (<c>.devbook/domain/notifications/domain.md#origin</c>).</summary>
    public NotificationOrigin? Origin { get; }

    /// <summary>What an alert offers to open in Backlog beside Acknowledge; empty for none
    /// and for every question.</summary>
    public IReadOnlyList<NotificationAction> Actions { get; }

    /// <summary>The screenshots it opens with, as files on this desktop (local ADR 0039 §7);
    /// empty for none.</summary>
    public IReadOnlyList<NotificationImage> Images { get; }

    public DateTimeOffset CreatedAt { get; }

    public NotificationState State { get; private set; } = NotificationState.Open;

    /// <summary>When it left Open, or null while it is open.</summary>
    public DateTimeOffset? SettledAt { get; private set; }

    /// <summary>Why it was closed, or null.</summary>
    public string? CloseReason { get; private set; }

    /// <summary>The accepted answer, or null.</summary>
    public NotificationAnswer? Answer { get; private set; }

    /// <summary>When the source's handler took the answer, or null while it still has to be
    /// handed over — the replay's marker.</summary>
    public DateTimeOffset? AnswerDeliveredAt { get; private set; }

    /// <summary>The device an alert was acknowledged on — this owner's own instance, or the
    /// paired viewer whose acknowledgement it took first (local ADR 0039 §2) — or null while it
    /// is not acknowledged, and for one stored before the device was recorded.</summary>
    public Guid? AcknowledgedFromDeviceId { get; private set; }

    public bool IsOpen => State == NotificationState.Open;

    /// <summary>Whether an accepted answer is still waiting for its handler.</summary>
    public bool AwaitsDelivery => Answer is not null && AnswerDeliveredAt is null;

    /// <summary>
    /// A new Open notification owned by <paramref name="ownerInstanceId"/>. Refused when the
    /// draft breaks a rule: an unknown kind or severity, a question without an answer spec or a
    /// subject, an alert with an answer spec, an answer spec of no allowed shape, a missing
    /// source or title, or content past its bounds.
    /// </summary>
    public static Result<Notification> Publish(Guid id, Guid ownerInstanceId, NotificationDraft draft, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (!NotificationRules.KindAndSeverityAreKnown.Check((draft.Kind, draft.Severity)))
            return Enum.IsDefined(draft.Kind) ? NotificationsErrors.UnknownSeverity() : NotificationsErrors.UnknownKind();

        if (draft.Source is null || string.IsNullOrWhiteSpace(draft.Source.Context) || string.IsNullOrWhiteSpace(draft.Source.Key))
            return NotificationsErrors.SourceRequired();

        if (draft.Subject is { } named
            && (string.IsNullOrWhiteSpace(named.Context) || string.IsNullOrWhiteSpace(named.Type) || string.IsNullOrWhiteSpace(named.Id)))
            return NotificationsErrors.SubjectIncomplete();

        if (!NotificationRules.QuestionHasAnswerSpecAndSubject.Check((draft.Kind, draft.Answer is not null, draft.Subject is not null)))
        {
            return draft.Kind == NotificationKind.Question
                ? NotificationsErrors.QuestionIncomplete()
                : NotificationsErrors.AlertWithAnswerSpec();
        }

        var shape = draft.Kind == NotificationKind.Question && draft.Answer is not null
            ? AnswerSpecRules.Validate(draft.Answer)
            : Result.Success();
        if (shape is Failure shapeFailure)
            return shapeFailure;

        var title = draft.Title?.Trim() ?? string.Empty;
        if (title.Length == 0 || !NotificationText.IsOneLine(title))
            return NotificationsErrors.TitleRequired();

        var summary = draft.Summary?.Trim() ?? string.Empty;
        var body = draft.BodyMarkdown ?? string.Empty;
        var bodyBytes = Encoding.UTF8.GetByteCount(body);

        if (!NotificationRules.ContentStaysWithinBounds.Check((title.Length, summary.Length, bodyBytes)))
        {
            var rule = NotificationRules.ContentStaysWithinBounds.Id;
            return title.Length > MaxTitleLength ? NotificationsErrors.ContentTooLong("title", MaxTitleLength, "characters", rule)
                : summary.Length > MaxSummaryLength ? NotificationsErrors.ContentTooLong("summary", MaxSummaryLength, "characters", rule)
                : NotificationsErrors.ContentTooLong("body", MaxBodyBytes, "bytes of Markdown", rule);
        }

        var origin = Checked(draft.Origin);
        return origin switch
        {
            Ok<NotificationOrigin?>(var checkedOrigin) => WithActions(checkedOrigin),
            Failure failure => failure,
        };

        Result<Notification> WithActions(NotificationOrigin? checkedOrigin)
        {
            var actions = Checked(draft.Actions, draft.Kind);
            return actions switch
            {
                Ok<IReadOnlyList<NotificationAction>>(var checkedActions) => Made(checkedOrigin, checkedActions),
                Failure failure => failure,
            };
        }

        Result<Notification> Made(NotificationOrigin? checkedOrigin, IReadOnlyList<NotificationAction> checkedActions)
        {
            var images = Checked(draft.Images);
            return images switch
            {
                Ok<IReadOnlyList<NotificationImage>>(var checkedImages) => new Notification(
                    id,
                    ownerInstanceId,
                    draft.Source with { Context = draft.Source.Context.Trim(), Key = draft.Source.Key.Trim() },
                    draft.Subject,
                    draft.Kind,
                    draft.Severity,
                    title,
                    summary,
                    body,
                    draft.Answer,
                    string.IsNullOrWhiteSpace(draft.DeepLink) ? null : draft.DeepLink.Trim(),
                    draft.IsPrivate,
                    createdAt,
                    checkedOrigin,
                    checkedActions,
                    checkedImages),
                Failure failure => failure,
            };
        }
    }
    /// <summary>
    /// The draft's screenshots, as named; empty when it has none. Refused
    /// (<c>notification.image_invalid</c>) when <see cref="NotificationRules.AtMostSixScreenshots"/>
    /// does not hold. The file itself is not looked at: publishing reads nothing.
    /// </summary>
    private static Result<IReadOnlyList<NotificationImage>> Checked(IReadOnlyList<NotificationImage>? images)
    {
        if (images is null || images.Count == 0) return Result.Success<IReadOnlyList<NotificationImage>>([]);

        if (!NotificationRules.AtMostSixScreenshots.Check(images))
            return NotificationContent.ImagesProblem(images) ?? NotificationsErrors.ImageInvalid("The screenshots are out of bounds.", NotificationRules.AtMostSixScreenshots.Id);

        // The same file named twice is one screenshot; the first naming stands. Two spellings
        // are the same file by this file system's own rule for case.
        return Result.Success<IReadOnlyList<NotificationImage>>([.. images.DistinctBy(image => image?.Path ?? string.Empty, LocalPaths.Comparer)]);
    }

    /// <summary>
    /// The draft's actions, each label trimmed; empty when it has none. Refused
    /// (<c>notification.action_invalid</c>, <c>notification.content_too_long</c>) when
    /// <see cref="NotificationRules.OnlyAnAlertCarriesActions"/> does not hold.
    /// </summary>
    private static Result<IReadOnlyList<NotificationAction>> Checked(IReadOnlyList<NotificationAction>? actions, NotificationKind kind)
    {
        if (actions is null || actions.Count == 0) return Result.Success<IReadOnlyList<NotificationAction>>([]);

        if (!NotificationRules.OnlyAnAlertCarriesActions.Check((actions, kind)))
            return NotificationContent.ActionsProblem(actions, kind) ?? NotificationsErrors.ActionInvalid("The actions are out of bounds.");

        return Result.Success<IReadOnlyList<NotificationAction>>(
            [.. actions.Select(action => new NotificationAction(action?.Label?.Trim() ?? string.Empty, action?.Link?.Trim() ?? string.Empty))]);
    }

    /// <summary>
    /// The draft's origin, trimmed, with blank parts dropped; or null when it has none. Refused
    /// (<c>notification.origin_invalid</c>, <c>notification.content_too_long</c>) when
    /// <see cref="NotificationRules.OriginStaysWithinBounds"/> does not hold.
    /// </summary>
    private static Result<NotificationOrigin?> Checked(NotificationOrigin? origin)
    {
        if (origin is null) return Result.Success<NotificationOrigin?>(null);

        if (!NotificationRules.OriginStaysWithinBounds.Check(origin))
            return NotificationContent.OriginProblem(origin) ?? NotificationsErrors.OriginInvalid("The origin is out of bounds.");

        return Result.Success<NotificationOrigin?>(new NotificationOrigin(
            origin.System?.Trim() ?? string.Empty,
            Blank(origin.Place),
            Blank(origin.AskedBy),
            Blank(origin.Via),
            Blank(origin.OpenLink)));
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Rehydration from storage. Trusted, as every stored aggregate is: the rules held
    /// when it was written.</summary>
    public static Notification Restore(
        Guid id,
        Guid ownerInstanceId,
        NotificationSource source,
        NotificationSubject? subject,
        NotificationKind kind,
        NotificationSeverity severity,
        string title,
        string summary,
        string bodyMarkdown,
        AnswerSpec? answerSpec,
        string? deepLink,
        bool isPrivate,
        DateTimeOffset createdAt,
        NotificationState state,
        DateTimeOffset? settledAt,
        string? closeReason,
        NotificationAnswer? answer,
        DateTimeOffset? answerDeliveredAt,
        NotificationOrigin? origin = null,
        IReadOnlyList<NotificationAction>? actions = null,
        IReadOnlyList<NotificationImage>? images = null,
        Guid? acknowledgedFromDeviceId = null) =>
        new(id, ownerInstanceId, source, subject, kind, severity, title, summary, bodyMarkdown, answerSpec, deepLink, isPrivate, createdAt, origin, actions, images)
        {
            State = state,
            SettledAt = settledAt,
            CloseReason = closeReason,
            Answer = answer,
            AnswerDeliveredAt = answerDeliveredAt,
            AcknowledgedFromDeviceId = acknowledgedFromDeviceId
        };

    /// <summary>Acknowledges an open alert on the owner's own screen, recording the owner as the
    /// device it was acknowledged on. Refused, by
    /// <see cref="NotificationRules.AcknowledgementSettlesOnlyAnOpenAlert"/>, for a question
    /// (<c>notification.wrong_kind</c>) and for an alert already settled
    /// (<c>notification.already_settled</c>).</summary>
    public Result Acknowledge(Guid actingInstanceId, DateTimeOffset at)
    {
        if (!NotificationRules.OnlyTheOwnerChangesIt.Check((actingInstanceId, OwnerInstanceId))) return Result.Failure(NotificationsErrors.NotOwner());

        if (!NotificationRules.AcknowledgementSettlesOnlyAnOpenAlert.Check((Kind, State)))
        {
            return Result.Failure(Kind == NotificationKind.Alert
                ? NotificationsErrors.AlreadySettled(State, NotificationRules.AcknowledgementSettlesOnlyAnOpenAlert.Id)
                : NotificationsErrors.WrongKind(Kind, NotificationRules.AcknowledgementSettlesOnlyAnOpenAlert.Id));
        }

        State = NotificationState.Acknowledged;
        SettledAt = at;
        AcknowledgedFromDeviceId = OwnerInstanceId;
        return Result.Success();
    }

    /// <summary>
    /// Takes a viewer's acknowledgement of an alert: a reply with no choice, no text and no note
    /// (local ADR 0039 §2, amended 2026-11-04). The first moves the open alert to Acknowledged and
    /// records the device it came from; one that reaches an alert already acknowledged changes
    /// nothing, so the second of two devices is ignored. Refused, in this order, for an acting
    /// instance other than the owner (<c>notification.not_owner</c>), a reply to another
    /// notification or addressed to another owner instance (<c>reply.invalid</c>,
    /// <c>reply.wrong_instance</c>), a question (<c>notification.wrong_kind</c>), a reply that
    /// carries a choice, text or a note (<c>reply.invalid</c>), and an alert that closed first
    /// (<c>reply.closed</c>).
    /// </summary>
    public Result Acknowledge(NotificationReply acknowledgement, Guid actingInstanceId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(acknowledgement);

        if (!NotificationRules.OnlyTheOwnerChangesIt.Check((actingInstanceId, OwnerInstanceId))) return Result.Failure(NotificationsErrors.NotOwner());
        if (acknowledgement.NotificationId != Id) return Result.Failure(NotificationsErrors.ReplyInvalid("The acknowledgement is for another notification."));
        if (acknowledgement.OwnerInstanceId != OwnerInstanceId) return Result.Failure(NotificationsErrors.ReplyWrongInstance());
        if (Kind != NotificationKind.Alert) return Result.Failure(NotificationsErrors.WrongKind(Kind, NotificationRules.AcknowledgementSettlesOnlyAnOpenAlert.Id));

        if (acknowledgement.ChoiceIds is { Count: > 0 }
            || !string.IsNullOrWhiteSpace(acknowledgement.Text)
            || !string.IsNullOrWhiteSpace(acknowledgement.Note))
        {
            return Result.Failure(NotificationsErrors.ReplyInvalid("An acknowledgement carries no choice, text or note."));
        }

        // The first acknowledgement settled it; a later one, from this device or another, is
        // taken and changes nothing.
        if (State == NotificationState.Acknowledged) return Result.Success();

        if (!NotificationRules.AcknowledgementSettlesOnlyAnOpenAlert.Check((Kind, State))) return Result.Failure(NotificationsErrors.ReplyClosed(Kind));

        State = NotificationState.Acknowledged;
        SettledAt = at;
        AcknowledgedFromDeviceId = acknowledgement.FromDeviceId;
        return Result.Success();
    }

    /// <summary>
    /// Accepts <paramref name="reply"/> as the question's one answer. Refused, in this order,
    /// for an acting instance other than the owner (<c>notification.not_owner</c>), a reply to
    /// another notification or addressed to another owner instance (<c>reply.invalid</c>,
    /// <c>reply.wrong_instance</c>), an
    /// alert (<c>notification.wrong_kind</c>), a question already answered
    /// (<c>notification.already_answered</c>) or closed (<c>reply.closed</c>), a viewer's reply
    /// to an owner-only question (<c>reply.owner_only</c>), and a reply that does not fit the
    /// answer spec (<c>reply.invalid</c>).
    /// </summary>
    public Result<NotificationAnswer> Accept(NotificationReply reply, Guid actingInstanceId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(reply);

        if (!NotificationRules.OnlyTheOwnerChangesIt.Check((actingInstanceId, OwnerInstanceId))) return NotificationsErrors.NotOwner();
        if (reply.NotificationId != Id) return NotificationsErrors.ReplyInvalid("The reply answers another notification.");
        if (reply.OwnerInstanceId != OwnerInstanceId) return NotificationsErrors.ReplyWrongInstance();
        if (Kind != NotificationKind.Question || AnswerSpec is null) return NotificationsErrors.WrongKind(Kind, NotificationRules.StateMovesOnceFromOpen.Id);

        if (!NotificationRules.QuestionHasAtMostOneAnswer.Check(State)) return NotificationsErrors.AlreadyAnswered();
        if (!ReplyRules.ClosedQuestionTakesNoReply.Check(State)) return NotificationsErrors.ReplyClosed();
        if (RefusedMove(NotificationState.Answered) is { } refused) return refused;

        if (!ReplyRules.OwnerOnlyQuestionTakesOwnersReply.Check((AnswerSpec.AnswerOn, reply.FromDeviceId, OwnerInstanceId)))
            return NotificationsErrors.ReplyOwnerOnly();

        if (!ReplyRules.FitsTheAnswerSpec.Check((AnswerSpec, reply.ChoiceIds, reply.Text, reply.Note)))
        {
            return ReplyValidation.Validate(AnswerSpec, reply.ChoiceIds, reply.Text, reply.Note) is Failure { Error: var fitsError }
                ? fitsError
                : NotificationsErrors.ReplyInvalid("The reply does not fit the question.", ReplyRules.FitsTheAnswerSpec.Id);
        }

        var answer = new NotificationAnswer(
            Id,
            Source,
            reply.Id,
            reply.FromDeviceId,
            [.. reply.ChoiceIds ?? []],
            string.IsNullOrWhiteSpace(reply.Text) ? null : reply.Text,
            at,
            string.IsNullOrWhiteSpace(reply.Note) ? null : reply.Note.Trim());

        Answer = answer;
        State = NotificationState.Answered;
        SettledAt = at;
        return answer;
    }

    /// <summary>Closes an open notification for the publisher. Refused for one already
    /// settled (<c>notification.already_settled</c>).</summary>
    public Result Close(Guid actingInstanceId, string? reason, DateTimeOffset at)
    {
        if (!NotificationRules.OnlyTheOwnerChangesIt.Check((actingInstanceId, OwnerInstanceId))) return Result.Failure(NotificationsErrors.NotOwner());
        if (RefusedMove(NotificationState.Closed) is { } refused) return Result.Failure(refused);

        State = NotificationState.Closed;
        SettledAt = at;
        CloseReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        return Result.Success();
    }

    /// <summary>Whether it is about <paramref name="subject"/>: all three parts equal.</summary>
    public bool IsAbout(NotificationSubject subject) =>
        Subject is { } own
        && string.Equals(own.Context, subject.Context, StringComparison.Ordinal)
        && string.Equals(own.Type, subject.Type, StringComparison.Ordinal)
        && string.Equals(own.Id, subject.Id, StringComparison.Ordinal);

    /// <summary>Closes an open notification because its subject ended. Refused for one about
    /// another subject, and for one already settled.</summary>
    public Result CloseForSubject(NotificationSubject subject, string reason, Guid actingInstanceId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(subject);

        if (!NotificationRules.OnlyTheOwnerChangesIt.Check((actingInstanceId, OwnerInstanceId))) return Result.Failure(NotificationsErrors.NotOwner());
        if (!IsAbout(subject)) return Result.Failure(NotificationsErrors.OtherSubject());

        return Close(actingInstanceId, reason, at);
    }

    /// <summary>Records that the source's handler took the answer, so the replay skips it. A
    /// notification with no answer, or one already handed over, keeps what it had.</summary>
    public Result MarkAnswerDelivered(DateTimeOffset at)
    {
        if (Answer is not null && AnswerDeliveredAt is null) AnswerDeliveredAt = at;
        return Result.Success();
    }

    /// <summary>Why answering or closing is refused by
    /// <see cref="NotificationRules.StateMovesOnceFromOpen"/>, or null: the wrong kind for that
    /// move (<c>notification.wrong_kind</c>), or a notification already settled
    /// (<c>notification.already_settled</c>). Acknowledging has its own rule.</summary>
    private Error? RefusedMove(NotificationState target)
    {
        if (NotificationRules.StateMovesOnceFromOpen.Check((Kind, State, target))) return null;

        var wrongKind = target == NotificationState.Answered && Kind != NotificationKind.Question;

        var rule = NotificationRules.StateMovesOnceFromOpen.Id;
        return wrongKind ? NotificationsErrors.WrongKind(Kind, rule) : NotificationsErrors.AlreadySettled(State, rule);
    }
}
