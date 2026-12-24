using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Work.Goals.Domain;

/// <summary>
/// A goal was set, edited, moved in the person's order, given or relieved of an item, or deleted:
/// whatever a reader shows of it may be stale. One per goal per save, however many of its
/// behaviours the command ran; it names the goal and carries none of its data, so a listener reads
/// the goal as it stands.
/// </summary>
/// <param name="GoalId">The goal that changed.</param>
/// <remarks>Term: .devbook/domain/work/domain.md#goalchanged
/// Decision: local ADR 0086 §6</remarks>
public sealed record GoalChanged(Guid GoalId) : IDomainEvent;
