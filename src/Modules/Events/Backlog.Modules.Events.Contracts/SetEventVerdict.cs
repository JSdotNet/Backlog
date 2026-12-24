namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventVerdict</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventVerdictHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventVerdict
{
    /// <summary>Writes the verdict, or clears it; only once the event is Attended or Harvested.</summary>
    public sealed record Command(Guid Id, string? Verdict);
}
