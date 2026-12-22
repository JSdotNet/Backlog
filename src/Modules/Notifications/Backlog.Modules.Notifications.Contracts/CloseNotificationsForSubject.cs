using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Closes every open notification this instance owns about <see cref="Command.Subject"/>, with
/// <see cref="Command.Reason"/>, and answers how many it closed. The context that owns the subject sends it
/// when the subject ends; a subject that comes back later does not reopen them. Refused on a viewer.
/// </summary>
public static class CloseNotificationsForSubject
{
    [OutsideUnitOfWork(NotificationWrites.CommitUnderTheGate)]
    public sealed record Command(NotificationSubject Subject, string Reason) : ISubjectCloseSpec;

    /// <param name="Closed">How many notifications it closed.</param>
    public sealed record Response(int Closed);
}
