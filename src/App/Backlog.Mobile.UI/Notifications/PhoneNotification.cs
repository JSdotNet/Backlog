using System.Globalization;

using Backlog.Mobile.UI.Outbox;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;

namespace Backlog.Mobile.UI.Notifications;

/// <summary>
/// Where one notification stands as this phone sees it — the owner's state, read against the
/// replies this phone made (<c>.devbook/domain/notifications/features.md#answering-from-another-device</c>).
/// </summary>
public enum NotificationStanding
{
    /// <summary>An open question this phone may answer.</summary>
    Answerable,

    /// <summary>An open question that says <c>answerOn: owner</c>: shown, never answered here.</summary>
    OwnerOnly,

    /// <summary>An open alert nobody here dismissed: there is nothing to answer, only Dismiss.</summary>
    Alert,

    /// <summary>A reply made here — an answer, or an alert's acknowledgement — is still in the
    /// outbox.</summary>
    Sending,

    /// <summary>A reply made here has reached the sync service and waits for the owner to
    /// accept or reject it.</summary>
    AwaitingOwner,

    /// <summary>The owner rejected the last reply made here, with a reason, or cloud sync
    /// would not take it; the notification is still open, so the phone may reply, or dismiss,
    /// again.</summary>
    Rejected,

    /// <summary>The owner accepted a reply made on this phone.</summary>
    AnsweredHere,

    /// <summary>The owner accepted a reply made on another device.</summary>
    AnsweredElsewhere,

    /// <summary>The owner took this phone's acknowledgement of an alert.</summary>
    AcknowledgedHere,

    /// <summary>An alert acknowledged on another device: the owner's own screen, or another
    /// viewer.</summary>
    AcknowledgedElsewhere,

    /// <summary>The publisher closed it, or its subject ended.</summary>
    Closed
}

/// <summary>Whether the desktop that owns a notification is running, as far as the phone can
/// tell from the stamps of its open notifications.</summary>
public enum OwnerPresence
{
    /// <summary>Nothing to read it from: the notification is settled.</summary>
    Unknown,

    /// <summary>The owner pushed an open notification within
    /// <see cref="NotificationSyncSession.PresenceWindow"/>.</summary>
    Online,

    /// <summary>It has not, so a reply waits until the owner wakes.</summary>
    Offline
}

/// <summary>
/// One notification as the phone shows it: the owner's notification, who owns it and whether
/// that desktop is running, where it stands for this phone, and the words that go with that —
/// the winning answer, or why a reply was rejected or the notification closed.
/// </summary>
/// <param name="Notification">The notification as its owner pushed it.</param>
/// <param name="OwnerName">The owner desktop's name, or null from an owner that sends none.</param>
/// <param name="Presence">Whether the owner is running.</param>
/// <param name="OwnerSeenAt">The newest stamp of the owner's open notifications, or null.</param>
/// <param name="Standing">Where it stands for this phone.</param>
/// <param name="Verdict">The winning answer, the rejection's reason, or the close reason, in words.</param>
/// <param name="Waiting">The outbox entry still carrying this phone's reply, or null.</param>
/// <param name="Repository">The repository its owner published it as being about — an alias or
/// the Brain (local ADR 0039 §6) — or null when not known, so kept under every Repository choice.</param>
/// <param name="Attachments">The screenshots its owner attached, or null for none.</param>
/// <param name="StampedAt">The owner's stamp on the copy the phone holds, its last push.</param>
/// <param name="IsStale">Whether it is open and its owner last pushed it more than
/// <see cref="NotificationSyncSession.StaleAfter"/> ago.</param>
/// <param name="IsHidden">Whether it is an open question the person put away on this phone; its
/// owner still holds it open and unanswered.</param>
public sealed record PhoneNotification(
    NotificationSnapshot Notification,
    string? OwnerName,
    OwnerPresence Presence,
    DateTimeOffset? OwnerSeenAt,
    NotificationStanding Standing,
    string? Verdict,
    OutboxEntry? Waiting,
    PublishedRepository? Repository = null,
    IReadOnlyList<AttachmentMetadata>? Attachments = null,
    DateTimeOffset StampedAt = default,
    bool IsStale = false,
    bool IsHidden = false)
{
    public Guid Id => Notification.Id;

    /// <summary>Whether the answer controls are drawn: an open question nobody has to wait on,
    /// whose owner is still pushing it and the person has not hidden.</summary>
    public bool CanAnswer => !IsStale && !IsHidden && Standing is NotificationStanding.Answerable or NotificationStanding.Rejected;

    /// <summary>Whether Dismiss is drawn: an open alert with no acknowledgement of this phone's
    /// on its way — none sent, or the last one turned down (local ADR 0039 §2).</summary>
    public bool CanDismiss =>
        !IsStale
        && Notification.Kind == NotificationKind.Alert
        && Standing is NotificationStanding.Alert or NotificationStanding.Rejected;

    /// <summary>Whether Hide on this phone is offered: an open question that waits, one only its
    /// owner takes an answer to included.</summary>
    /// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-question-is-hidden-on-the-phone-alone</remarks>
    public bool CanHide =>
        !IsStale
        && !IsHidden
        && Notification.Kind == NotificationKind.Question
        && Standing is NotificationStanding.Answerable or NotificationStanding.Rejected or NotificationStanding.OwnerOnly;

    /// <summary>Whether Dismiss hides it on this phone alone, sending nothing: it is stale, and
    /// not already hidden.</summary>
    /// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-stale-card-is-dismissed-on-the-phone-alone</remarks>
    public bool CanDismissHere => IsStale && !IsHidden;

    public bool IsOpen => Notification.State == NotificationState.Open;
}

/// <summary>The rules that turn the owner's notification and this phone's replies into a
/// <see cref="NotificationStanding"/>. Pure, so the card states are tested without a screen.</summary>
public static class NotificationStandings
{
    /// <summary>
    /// Where <paramref name="payload"/> stands for the phone whose sync device is
    /// <paramref name="deviceId"/> and which made <paramref name="mine"/> (oldest first), with
    /// <paramref name="queued"/> answering the outbox entry still carrying one of those replies,
    /// or null once it has left.
    /// </summary>
    public static (NotificationStanding Standing, string? Verdict) Of(
        NotificationPayload<NotificationSnapshot> payload,
        Guid? deviceId,
        IReadOnlyList<NotificationReplyPost> mine,
        Func<Guid, OutboxEntry?> queued)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(mine);
        ArgumentNullException.ThrowIfNull(queued);

        var notification = payload.Notification;

        switch (notification.State)
        {
            case NotificationState.Answered:
                var answer = notification.Answer;
                var here = answer is not null
                    && (mine.Any(reply => reply.Id == answer.ReplyId) || (deviceId is { } me && answer.FromDeviceId == me));
                return (here ? NotificationStanding.AnsweredHere : NotificationStanding.AnsweredElsewhere,
                    answer is null ? null : AnswerText(notification.AnswerSpec, answer.ChoiceIds, answer.Text, answer.Note));

            case NotificationState.Acknowledged:
                // The owner records the device it took the acknowledgement from; an owner that
                // predates the field records none, and took no viewer's acknowledgement either.
                var acknowledgedHere = deviceId is { } phone && notification.AcknowledgedFromDeviceId == phone;
                return (acknowledgedHere ? NotificationStanding.AcknowledgedHere : NotificationStanding.AcknowledgedElsewhere, null);

            case NotificationState.Closed:
                return (NotificationStanding.Closed, string.IsNullOrWhiteSpace(notification.CloseReason) ? null : notification.CloseReason);
        }

        if (notification.Kind == NotificationKind.Question && notification.AnswerSpec?.AnswerOn == AnswerOn.Owner)
            return (NotificationStanding.OwnerOnly, null);

        // An alert's acknowledgement is a reply too, and stands the way an answer does.
        if (mine.LastOrDefault() is not { } last)
            return (notification.Kind == NotificationKind.Alert ? NotificationStanding.Alert : NotificationStanding.Answerable, null);

        if (queued(last.Id) is { } entry)
        {
            // Refused is the service's answer and will not change on a retry: the reply is set
            // aside, and the person answers again instead.
            return entry.Refused
                ? (NotificationStanding.Rejected, entry.LastError ?? "Cloud sync refused it.")
                : (NotificationStanding.Sending, null);
        }

        var rejection = payload.RejectedReplies?.LastOrDefault(rejected => rejected.ReplyId == last.Id);

        return rejection is not null
            ? (NotificationStanding.Rejected, rejection.Message)
            : (NotificationStanding.AwaitingOwner, null);
    }

    /// <summary>An answer as a person reads it: the chosen labels, then the text, then the
    /// note written beside it.</summary>
    public static string AnswerText(AnswerSpec? spec, IReadOnlyList<string>? choiceIds, string? text, string? note = null)
    {
        var labels = (choiceIds ?? [])
            .Select(id => spec?.Choices.FirstOrDefault(choice => choice.Id == id)?.Label ?? id)
            .ToList();

        if (!string.IsNullOrWhiteSpace(text)) labels.Add($"“{text.Trim()}”");

        var answer = labels.Count == 0 ? "No choice" : string.Join(", ", labels);
        return string.IsNullOrWhiteSpace(note) ? answer : $"{answer} · note: “{note.Trim()}”";
    }

    /// <summary>What every notification screen says when the phone could not keep a reply —
    /// its own file, not the network, which the outbox rides out.</summary>
    public const string CouldNotKeepAnswer = "This phone could not keep your answer. Try again.";

    /// <summary>What every notification screen says when the phone could not keep that a question
    /// was hidden or shown again.</summary>
    public const string CouldNotKeepHidden = "This phone could not keep that. Try again.";

    /// <summary>How many characters of a typed answer the pager's confirmation repeats.</summary>
    public const int ConfirmationTextLength = 40;

    /// <summary>
    /// The words the pager confirms an answer with before it moves on: the picked labels (a
    /// choice that takes text by its label alone), else the typed answer, quoted and cut to
    /// <see cref="ConfirmationTextLength"/> characters — whole text elements, so an emoji is
    /// never split — then a tick.
    /// </summary>
    public static string Confirmation(AnswerSpec? spec, NotificationAnswerPick pick)
    {
        ArgumentNullException.ThrowIfNull(pick);

        if (pick.ChoiceIds.Count > 0) return AnswerText(spec, pick.ChoiceIds, text: null) + " ✓";

        var words = pick.Text?.Trim() ?? string.Empty;
        var characters = new StringInfo(words);
        if (characters.LengthInTextElements > ConfirmationTextLength)
        {
            words = characters.SubstringByTextElements(0, ConfirmationTextLength).TrimEnd() + "…";
        }

        return AnswerText(spec, [], words) + " ✓";
    }

    /// <summary>Whether a reply of <paramref name="choiceIds"/> and <paramref name="text"/>, with
    /// <paramref name="note"/> beside it, fits <paramref name="spec"/> — what enables the send. The
    /// owner checks again; this only keeps the phone from sending what it already knows will be
    /// rejected. It mirrors the owner's <c>ReplyValidation</c>: text is the open answer instead of
    /// a choice, or the words of a picked choice that <see cref="AnswerChoice.TakesText"/>, which
    /// then must have them; a note only where the spec takes one, within its length.</summary>
    public static bool Fits(AnswerSpec? spec, IReadOnlyCollection<string> choiceIds, string? text, string? note = null)
    {
        if (spec is null) return false;

        ArgumentNullException.ThrowIfNull(choiceIds);

        if (!string.IsNullOrWhiteSpace(note) && (spec.Note is not { } noteSpec || note.Trim().Length > noteSpec.MaxLength))
            return false;

        var choices = spec.Choices ?? [];
        var words = string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        if (choiceIds.Count == 0 && words is not null)
        {
            return spec.Open is { } open && words.Length <= open.MaxLength;
        }

        if (choiceIds.Any(id => choices.All(choice => choice.Id != id))) return false;

        if (choiceIds.Count > 0)
        {
            var takesText = choices.Any(choice => choice.TakesText && choiceIds.Contains(choice.Id));
            if (takesText != (words is not null)) return false;
            if (words is not null && words.Length > (spec.Open?.MaxLength ?? OpenAnswer.DefaultMaxLength)) return false;
        }

        if (!spec.AllowMultiple) return choiceIds.Count == 1;

        // The owner's own bounds (ReplyValidation): one at least unless the question says
        // fewer, every choice at most unless it says fewer — so a minimum of zero takes an
        // empty reply.
        var least = spec.MinChoices ?? 1;
        var most = spec.MaxChoices ?? choices.Count;
        return choiceIds.Count >= least && choiceIds.Count <= most;
    }
}
