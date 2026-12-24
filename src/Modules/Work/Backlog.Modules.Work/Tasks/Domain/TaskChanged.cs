using Backlog.Modules.Work.Contracts.Tasks;

using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Work.Tasks.Domain;

/// <summary>
/// The task was created, edited, used, restored or deleted, and no status move already says so: whatever a reader shows
/// of it may be stale. A task raises one per save, however many behaviours the command ran, and none
/// beside a <see cref="TaskStatusChanged"/> it already raised.
/// </summary>
/// <param name="TaskId">The task that changed; a listener reads the task as it stands.</param>
/// <remarks>Term: .devbook/domain/work/domain.md#taskchanged
/// Decision: local ADR 0086 §6</remarks>
public sealed record TaskChanged(Guid TaskId) : IDomainEvent;

/// <summary>The task moved to another status. One per move; a listener to every task change hears
/// this as well as <see cref="TaskChanged"/>.</summary>
/// <param name="TaskId">The task that moved.</param>
/// <param name="From">The status it left.</param>
/// <param name="To">The status it took.</param>
/// <remarks>Term: .devbook/domain/work/domain.md#taskstatuschanged
/// Decision: local ADR 0086 §6</remarks>
public sealed record TaskStatusChanged(Guid TaskId, EntryStatus From, EntryStatus To) : IDomainEvent;
