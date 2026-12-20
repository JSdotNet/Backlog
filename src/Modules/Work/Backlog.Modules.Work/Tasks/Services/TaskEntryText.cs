using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks.DomainModels;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// A task as the text it is — what <see cref="EntryTextParser.ToRawText"/> composes,
/// metadata line and sub-items included. For a reader outside the module that holds
/// the aggregate and not its published shape: the change journal, which shows a
/// task's text before a change set beside its text now (local ADR 0086 §7).
/// </summary>
public static class TaskEntryText
{
    public static string Of(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return EntryTextParser.ToRawText(task.ToDto());
    }
}
