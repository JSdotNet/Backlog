namespace Backlog.Modules.Work.Plans.DomainModels;

/// <summary>
/// One end of a dependency, item or milestone: an id, what it is called, the day it
/// opens, the day it closes, and what it waits for.
/// </summary>
/// <remarks>A value both kinds map to, so the graph questions are asked once; a shared
/// base class would imply a shared lifecycle they do not have.</remarks>
/// <param name="Opens">The first day the thing occupies.</param>
/// <param name="Closes">The last day it occupies — the same day as
/// <paramref name="Opens"/> for a milestone, which has no duration.</param>
public readonly record struct PlanNode(
    Guid Id,
    string Title,
    DateOnly Opens,
    DateOnly Closes,
    IReadOnlyList<Guid> DependsOn);

/// <summary>
/// Somewhere the plan disagrees with itself about dates: <paramref name="NodeId"/>
/// opens on or before <paramref name="DependsOnId"/> closes, even though it is
/// supposed to wait for it.
/// <para>
/// Not a cycle. A cycle is refused when it is proposed and never becomes part of a
/// plan; a contradiction is stored, reported, and left for the person to resolve —
/// discovering that a date does not fit is the point of drawing the plan.
/// </para>
/// </summary>
public sealed record PlanContradiction(Guid NodeId, Guid DependsOnId, string Reason);
