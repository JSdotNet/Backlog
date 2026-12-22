namespace Backlog.Modules.Notifications.Contracts;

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
