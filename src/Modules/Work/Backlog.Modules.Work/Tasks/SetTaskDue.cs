using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>SetTaskDue</c> use case, one file (local ADR 0085 §6).</summary>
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

    public sealed class Handler(ITaskRepository entries)
        : ICommandHandler<Command, Result<TaskItemDto>>
    {
        public static readonly Error NotFound = Error.NotFound(
            "entry.not_found",
            "That entry no longer exists.");

        public async Task<Result<TaskItemDto>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var entry = await entries.GetAsync(command.Id, cancellationToken);
            if (entry is null) return NotFound;

            entry.SetDueOn(command.DueOn);

            await entries.SaveAsync(entry, cancellationToken);
            return entry.ToDto();
        }
    }
}
