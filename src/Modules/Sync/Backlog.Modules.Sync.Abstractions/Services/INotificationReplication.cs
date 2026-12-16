using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>One notification open on the owner instance, as the exchange needs it to decide
/// what to push and whether to list the replies.</summary>
/// <param name="Id">The notification's id.</param>
/// <param name="IsQuestion">Whether it waits for an answer rather than an acknowledgement; the
/// replies are listed while either is open.</param>
public sealed record OpenNotification(Guid Id, bool IsQuestion);

/// <summary>One screenshot a notification opens with, as the owner names it: never its path,
/// which stays on the owner's disk.</summary>
/// <param name="Name">The file name a viewer shows when it cannot show the picture.</param>
/// <param name="ContentType">The image type it is uploaded as.</param>
public sealed record NotificationScreenshot(string Name, string ContentType);

/// <summary>What reading a screenshot off the owner's disk gave: its bytes; or none, and whether
/// that may pass (<see cref="Busy"/>) or the file is gone for good.</summary>
/// <param name="Bytes">The file's bytes, or null.</param>
/// <param name="Busy">Whether the file is there but could not be read now — another program
/// holds it open.</param>
public readonly record struct ScreenshotRead(byte[]? Bytes, bool Busy)
{
    /// <summary>No bytes, for good.</summary>
    public static ScreenshotRead Gone => new(null, Busy: false);

    /// <summary>No bytes now; a later read may get them.</summary>
    public static ScreenshotRead BusyNow => new(null, Busy: true);
}

/// <summary>
/// One notification as the owner holds it now, handed to the exchange to push
/// (local ADR 0039, local ADR 0078). The exchange reads only what it needs to track the push and
/// to check a reply; what the notification says, how it is written to the wire and where its
/// screenshots are is the owner's, behind <see cref="ToChange"/> and
/// <see cref="ReadScreenshotAsync"/>. The port is asked about one again by its
/// <see cref="Id"/> only, so a notification a decorator or a double makes reads the same.
/// </summary>
public abstract class OutgoingNotification
{
    /// <summary>Takes what the exchange reads.</summary>
    protected OutgoingNotification(
        Guid id,
        bool isOpen,
        DateTimeOffset createdAt,
        DateTimeOffset? settledAt,
        Guid? answerReplyId,
        IReadOnlyList<NotificationScreenshot> screenshots)
    {
        ArgumentNullException.ThrowIfNull(screenshots);

        Id = id;
        IsOpen = isOpen;
        CreatedAt = createdAt;
        SettledAt = settledAt;
        AnswerReplyId = answerReplyId;
        Screenshots = screenshots;
    }

    /// <summary>The notification's id.</summary>
    public Guid Id { get; }

    /// <summary>Whether it is still open — a reply to it is checked against the sender's device.</summary>
    public bool IsOpen { get; }

    /// <summary>When it was published; a busy screenshot holds it this long at most.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>When it left open, or null.</summary>
    public DateTimeOffset? SettledAt { get; }

    /// <summary>The reply accepted as its answer, or null.</summary>
    public Guid? AnswerReplyId { get; }

    /// <summary>The screenshots it opens with, in order; empty for none.</summary>
    public IReadOnlyList<NotificationScreenshot> Screenshots { get; }

    /// <summary>The bytes of screenshot <paramref name="index"/> as they are on the owner's disk
    /// now, or why there are none.</summary>
    public abstract Task<ScreenshotRead> ReadScreenshotAsync(int index, CancellationToken cancellationToken = default);

    /// <summary>The change to push, stamped <paramref name="updatedAt"/>: the notification in the
    /// owner's published words inside a <see cref="NotificationPayload{TNotification}"/>, with the
    /// rejections, the owner's name and the repository it is about, its body opening with one
    /// reference per uploaded screenshot in <paramref name="attachments"/>, and the push preview
    /// on its envelope.</summary>
    public abstract NotificationChange ToChange(
        IReadOnlyList<NotificationReplyRejection> rejected,
        DateTimeOffset updatedAt,
        string? ownerName,
        PublishedRepository? repository,
        IReadOnlyList<AttachmentMetadata>? attachments);
}

/// <summary>Whether the owner took a reply, or refused it.</summary>
public enum NotificationReplyOutcome
{
    /// <summary>The reply passed the owner's check, or was accepted as the answer.</summary>
    Accepted,

    /// <summary>The owner refused it, for <see cref="NotificationReplyResult.Refusal"/>.</summary>
    Refused,
}

/// <summary>Why the owner refused a reply, in its own words.</summary>
/// <param name="Reason">One of <see cref="NotificationReplyReasons"/>.</param>
/// <param name="Code">The owner's own error code.</param>
/// <param name="Message">What to tell the person. Never the reply's own text.</param>
public sealed record NotificationReplyRefusal(string Reason, string Code, string Message);

/// <summary>What the owner said about a reply. Built only by <see cref="Accepted"/> and
/// <see cref="Refused"/>, so a refused result always carries its refusal.</summary>
public sealed record NotificationReplyResult
{
    private NotificationReplyResult(NotificationReplyOutcome outcome, NotificationReplyRefusal? refusal)
    {
        Outcome = outcome;
        Refusal = refusal;
    }

    /// <summary>Taken or refused.</summary>
    public NotificationReplyOutcome Outcome { get; }

    /// <summary>Why, when <see cref="Outcome"/> is <see cref="NotificationReplyOutcome.Refused"/>;
    /// null otherwise.</summary>
    public NotificationReplyRefusal? Refusal { get; }

    /// <summary>Taken.</summary>
    public static NotificationReplyResult Accepted { get; } = new(NotificationReplyOutcome.Accepted, null);

    /// <summary>Refused, for <paramref name="refusal"/>.</summary>
    public static NotificationReplyResult Refused(NotificationReplyRefusal refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);

        return new(NotificationReplyOutcome.Refused, refusal);
    }
}

/// <summary>What the owner did with a notification the replica holds under another owner instance.</summary>
public enum OwnedElsewhereOutcome
{
    /// <summary>Closed here; the exchange marks it pushed as closed.</summary>
    Closed,

    /// <summary>The owner did not close it; it is not offered again either way.</summary>
    NotClosed,

    /// <summary>This head closes nothing (local ADR 0078, decision Q3).</summary>
    NotKept,
}

/// <summary>
/// The port the notification exchange reads the owner's notifications from and hands each reply
/// to (local ADR 0039, local ADR 0078). The Notifications context answers it in its adapters:
/// which notifications are open, how each is written to the wire, which screenshots belong to a
/// push and their bytes, the repository each is about, whether a reply's sender may act on it,
/// whether a reply is the answer, and closing what another desktop owns are the owner's
/// decisions. The exchange keeps the transport, the device roster and pairing check, the uploads,
/// the push tracking and deleting the replies it consumed; it never looks inside a notification.
/// <para>
/// Registered on an owner instance only. A viewer owns nothing to carry.
/// </para>
/// </summary>
public interface INotificationReplication
{
    /// <summary>Every open notification this instance owns, oldest first.</summary>
    Task<IReadOnlyList<OpenNotification>> ListOpenAsync(CancellationToken cancellationToken = default);

    /// <summary>One notification as it stands, or null when this instance holds none with that id.</summary>
    Task<OutgoingNotification?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default);

    /// <summary>The repository each of the notifications <paramref name="notificationIds"/> names
    /// is about, by id, as the owner works it out now (local ADR 0039 §6); one left out — or no
    /// longer held — is not known. Nothing at all when the owner composes no way to work it out.
    /// May throw: the exchange then pushes them as not known.</summary>
    Task<IReadOnlyDictionary<Guid, PublishedRepository>> RepositoriesOfAsync(
        IReadOnlyList<Guid> notificationIds,
        CancellationToken cancellationToken = default);

    /// <summary>Whether a reply stamped with <paramref name="replyOwnerId"/> may act on a
    /// notification of <paramref name="ownerId"/> — the owner's second check after the service's
    /// partition (ADR 0039 §2), asked before anything else of the reply.</summary>
    NotificationReplyResult CheckOwner(Guid replyOwnerId, Guid ownerId);

    /// <summary>The owner's refusal of a reply whose device the exchange found not paired now.</summary>
    NotificationReplyResult RefuseUnpairedDevice();

    /// <summary>Hands <paramref name="reply"/>, sent from <paramref name="fromDeviceId"/>, to the
    /// owner's one gate: the first valid reply is the answer, every later one is refused with its
    /// reason. A reply to an alert is its acknowledgement: the first settles it, a later one is
    /// taken and changes nothing, and one after it closed is refused as closed.</summary>
    Task<NotificationReplyResult> AcceptReplyAsync(
        NotificationReplyPost reply,
        Guid fromDeviceId,
        CancellationToken cancellationToken = default);

    /// <summary>Closes the local copy of <paramref name="notificationId"/>, which the replica holds
    /// under another owner instance, so this desktop stops asking the person.</summary>
    Task<OwnedElsewhereOutcome> CloseOwnedElsewhereAsync(Guid notificationId, CancellationToken cancellationToken = default);
}
