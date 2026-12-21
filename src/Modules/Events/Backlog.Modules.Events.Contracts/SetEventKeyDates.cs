namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventKeyDates</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventKeyDatesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventKeyDates
{
    /// <summary>Replaces the key dates, in the order given. Refused whole for a blank label.</summary>
    public sealed record Command(Guid Id, IReadOnlyList<KeyDateDto> KeyDates);
}
