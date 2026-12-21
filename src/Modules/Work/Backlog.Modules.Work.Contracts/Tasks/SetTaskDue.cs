namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>SetTaskDue</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>SetTaskDueHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetTaskDue
{
    /// <summary>
    /// Sets the day a task is due on, or clears it for null, and nothing else (local ADR 0099
    /// §2).
    /// <para>
    /// The Due row writes the same field by rewriting the metadata line and saving the text.
    /// A caller that holds no text — the Calendar, moving a dropped chip to its day — sets it
    /// on the aggregate instead: the metadata line is rebuilt from the fields, so the next
    /// text read carries the new day, and no other field passes through a parse on the way.
    /// </para>
    /// </summary>
    public sealed record Command(Guid Id, DateOnly? DueOn);

    /// <summary>The task as it stands once its due day is set.</summary>
    public sealed record Response(TaskView Entry);
}
