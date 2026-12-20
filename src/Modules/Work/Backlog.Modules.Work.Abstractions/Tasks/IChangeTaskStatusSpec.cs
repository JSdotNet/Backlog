namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// What a status change asks of a task: which task, and the status it should move to. The
/// command that carries the move implements it, so the task takes the command itself and
/// nothing is unpacked between them.
/// </summary>
/// <remarks>Decision: local ADR 0085 §7; rule: .devbook/domain/work/domain.task.invariants.md#invariant-status-changes-follow-the-lifecycle</remarks>
public interface IChangeTaskStatusSpec
{
    /// <summary>The task to move.</summary>
    Guid TaskId { get; }

    /// <summary>The status to move it to, along the lifecycle.</summary>
    EntryStatus To { get; }
}
