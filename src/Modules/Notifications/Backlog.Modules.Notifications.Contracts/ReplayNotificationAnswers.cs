using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Hands every stored answer no handler has taken yet to its handler now, rather than at the next start.
/// For a source whose handler could not take an answer for a reason it can see end — a sign-in that lapsed
/// and came back — so the answer the person gave meanwhile goes on its way. One a handler still refuses
/// stays waiting. On a viewer nothing waits, and it answers none.
/// </summary>
public static class ReplayNotificationAnswers
{
    [OutsideUnitOfWork(NotificationWrites.CommitUnderTheGate)]
    public sealed record Command;

    /// <param name="Taken">How many answers a handler took.</param>
    public sealed record Response(int Taken);
}
