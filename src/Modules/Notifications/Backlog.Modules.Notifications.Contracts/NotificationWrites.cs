namespace Backlog.Modules.Notifications.Contracts;

/// <summary>Why a Notifications write runs in no unit of work of its own: each save commits under the
/// one gate the first valid reply wins by, so a reply racing it reads it committed. A unit of work
/// would commit after the gate is released. Sent inside another command's unit of work, it joins that
/// one, as a write through the store always did.</summary>
public static class NotificationWrites
{
    public const string CommitUnderTheGate =
        "Each save commits under the first-valid-reply-wins gate, so a racing reply reads it committed; a unit of work would commit after the gate is released.";
}
