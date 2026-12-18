
namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// The one port every context tells or asks the person something through (local ADR 0039 §1);
/// the publishing desktop becomes the owner instance. A rule's refusal is coded with its id
/// (<see cref="NotificationRuleIds"/>, local ADR 0079 §3); the codes named below are published
/// through <see cref="NotificationsPublishedCodes"/>. On a viewer every call is refused with
/// <c>notifications.viewer_only</c>.
/// </summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#notification</remarks>
public interface INotifications
{
    /// <summary>
    /// Publishes an alert or a question owned by this instance, and answers its id. Refused
    /// when the draft breaks a rule of <c>.devbook/domain/notifications/domain.invariants.md</c>
    /// — a question without a subject or an answer spec (<c>notification.question_incomplete</c>),
    /// content past its bounds (<c>notification.content_too_long</c>) — or when the
    /// <see cref="NotificationsFeatures.Notifications"/> flag is off on this device
    /// (<c>notifications.not_available</c>). Nothing is stored when it is refused.
    /// </summary>
    Task<Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes an open notification for the publisher, or on the person's request, with an optional reason. A reply that
    /// reaches the owner afterwards is rejected as closed. Refused for one already settled
    /// (<c>notification.already_settled</c>) or unknown (<c>notification.not_found</c>).
    /// </summary>
    Task<Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes every open notification this instance owns about <paramref name="subject"/>,
    /// with <paramref name="reason"/>, and answers how many it closed. The context that owns
    /// the subject calls it when the subject ends; a subject that comes back later does not
    /// reopen them.
    /// </summary>
    Task<Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// The accepted answer to a question, or null while it has none. Refused for an unknown id
    /// (<c>notification.not_found</c>). What an MCP <c>ask</c> polls.
    /// </summary>
    Task<Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Where a reply, or an acknowledgement, reaches the owner instance: from its own screen, and
/// later from the sync exchange that pulls viewers' replies
/// (<c>.devbook/arc42/06-runtime-view.md#notification-reply</c>). The owner checks the reply
/// against the question and accepts the first valid one; every later reply is rejected with
/// its reason, and the viewer can reply again.
/// </summary>
public interface INotificationReplies
{
    /// <summary>
    /// Accepts <paramref name="reply"/> as the question's answer, stores it, and hands it to the
    /// source's handler — or keeps it for a handler that registers later. Rejected with
    /// <c>reply.invalid</c>, <c>reply.closed</c>, <c>reply.owner_only</c>,
    /// <c>reply.wrong_instance</c> or <c>notification.already_answered</c>.
    /// </summary>
    Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default);

    /// <summary>Acknowledges an open alert. Refused for a question
    /// (<c>notification.wrong_kind</c>) or one already settled.</summary>
    Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a viewer's acknowledgement of an alert — a reply with no choice, no text and no
    /// note (local ADR 0039 §2): the first moves the open alert to Acknowledged and records the
    /// device it came from, and one that reaches an alert already acknowledged changes nothing.
    /// Rejected with <c>reply.closed</c> for an alert that closed first, <c>reply.invalid</c>
    /// for one that carries anything, <c>reply.wrong_instance</c>, or
    /// <c>notification.wrong_kind</c> for a question.
    /// </summary>
    Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default);
}

/// <summary>
/// Registered by each context that asks questions, for its source name
/// (<see cref="NotificationSource.Context"/>), with <c>AddNotificationAnswerHandler&lt;T&gt;()</c>.
/// Delivery is at least once, so <see cref="HandleAnswerAsync"/> is idempotent on
/// <see cref="NotificationAnswer.NotificationId"/>.
/// </summary>
/// <remarks>
/// Term: .devbook/domain/notifications/domain.md#answer
/// Answers are handed over one at a time: start follow-up notification work, never await it here.
/// </remarks>
public interface INotificationAnswerHandler
{
    /// <summary>The source context this handler answers for.</summary>
    string Source { get; }

    Task HandleAnswerAsync(NotificationAnswer answer, CancellationToken cancellationToken = default);
}

/// <summary>
/// Hands every stored answer no handler has taken yet to its handler now, rather than at the next
/// start. For a source whose handler could not take an answer for a reason it can see end — a
/// sign-in that lapsed and came back — so the answer the person gave meanwhile goes on its way.
/// Registered on an owner instance only.
/// </summary>
public interface INotificationAnswerReplay
{
    /// <summary>Hands the waiting answers over, and answers how many were taken. One a handler
    /// still refuses stays waiting.</summary>
    Task<int> ReplayAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Registered by each context that owns subjects, so the owner can catch a subject end it
/// missed: at startup it asks the probe for <see cref="Context"/> about every open
/// notification's subject, and closes the ones not live any more — with the reason
/// <see cref="EndReasonAsync"/> names, else a generic one. Notifications never reads the
/// context's data itself.
/// </summary>
public interface INotificationSubjectProbe
{
    /// <summary>The subject context this probe answers for.</summary>
    string Context { get; }

    Task<bool> IsLiveAsync(NotificationSubject subject, CancellationToken cancellationToken = default);

    /// <summary>
    /// Why a subject <see cref="IsLiveAsync"/> reported ended has ended, in words its
    /// notifications close with — "Answered in spec-manager by Kees: No" — or null when the
    /// context has nothing more to say than that it ended. Asked only after
    /// <see cref="IsLiveAsync"/> answered false. A probe that does not override it names none.
    /// </summary>
    Task<string?> EndReasonAsync(NotificationSubject subject, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}
