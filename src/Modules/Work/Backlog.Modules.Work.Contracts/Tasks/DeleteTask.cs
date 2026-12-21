namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>DeleteTask</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>DeleteTaskHandler</c> (local ADR 0085 §6, §7).</summary>
public static class DeleteTask
{
    /// <summary>Takes an entry out of the backlog. Deliberate and explicit — the app
    /// asks before it gets here.
    /// <para>
    /// "For good" as far as anybody using the app is concerned, but not by removing
    /// the row: the entry is tombstoned, because a row that is simply gone from this
    /// machine is indistinguishable from one the person's other machine has never
    /// seen, and the deletion would be undone by the next reconciliation. Every read
    /// hides it from the moment this runs.
    /// </para></summary>
    public sealed record Command(Guid Id);
}
