using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Work.Plans.Domain;

/// <summary>
/// The plan changed: an item, a milestone or a dependency was added, edited, placed, moved or
/// removed, or a repository alias it keeps data under was relabelled — whatever a reader shows of
/// the plan may be stale. One per plan per save, however many of its behaviours the command ran;
/// it carries nothing, so a listener reads the plan as it stands.
/// </summary>
/// <remarks>Decision: local ADR 0086 §6</remarks>
public sealed record PlanChanged : IDomainEvent;
