namespace Backlog.Modules.Calendar.Contracts;

/// <summary>What the Calendar's writes have in common: it owns no data (local ADR 0099 §3), so
/// each is answered by a command of the context that owns it.</summary>
public static class CalendarWrites
{
    /// <summary>Why a Calendar command begins no unit of work of its own: the write is the
    /// owning context's command, which begins its own, as when that context's pane sends it.</summary>
    public const string WorksOwnCommand =
        "The Calendar owns no data: the write is the owning context's own command, which runs in its own unit of work as when its pane sends it.";
}
