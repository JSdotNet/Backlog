using Backlog.Modules.Work.Plans.DomainModels;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Plans.Services;

/// <summary>
/// The questions about the plan that are about the graph rather than about any one
/// node: would this edge close a cycle, and where does the plan disagree with itself.
/// Static and pure, which is what makes it safe for <see cref="RoadmapPlan"/> to consult
/// while deciding whether to accept a change.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#plan-sequencing</remarks>
public static class PlanSequencing
{
    /// <summary>
    /// Work opens after what it waits on closes; where it does not, the plan is reported
    /// as contradicting itself, never refused or repaired (local ADR 0079).
    /// </summary>
    public static readonly Guard<(PlanNode Waiting, PlanNode DependsOn)> AContradictionIsReportedNeverCorrected =
        Rule.Guard<(PlanNode Waiting, PlanNode DependsOn)>(
            "work.plan-sequencing.a-contradiction-is-reported-never-corrected",
            edge => edge.Waiting.Opens > edge.DependsOn.Closes,
            edge => Explain(edge.Waiting, edge.DependsOn));

    /// <summary>
    /// Whether making <paramref name="waitingId"/> wait for
    /// <paramref name="dependsOnId"/> would mean something ends up waiting for
    /// itself.
    /// <para>
    /// Breadth-first from the proposed dependency, visiting each node once, so a hand-edited
    /// plan that already holds a cycle terminates rather than spinning.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/domain.plan.invariants.md#invariant-a-cycle-is-refused</remarks>
    public static bool WouldCycle(IEnumerable<PlanNode> nodes, Guid waitingId, Guid dependsOnId)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        if (waitingId == dependsOnId) return true;

        var dependenciesById = nodes.ToDictionary(node => node.Id, node => node.DependsOn);
        var seen = new HashSet<Guid>();
        var queue = new Queue<Guid>();
        queue.Enqueue(dependsOnId);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == waitingId) return true;
            if (!seen.Add(current)) continue;
            if (!dependenciesById.TryGetValue(current, out var dependsOn)) continue;

            foreach (var next in dependsOn) queue.Enqueue(next);
        }

        return false;
    }

    /// <summary>
    /// Every place the plan's dates contradict its dependencies — a node that opens
    /// on or before the close of something it is supposed to wait for. An edge whose other
    /// end is missing is skipped: a dangling edge is a different problem from a misfit date.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/domain.invariants.md#invariant-a-contradiction-is-reported-never-corrected</remarks>
    public static IReadOnlyList<PlanContradiction> Contradictions(IEnumerable<PlanNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        var byId = nodes.ToDictionary(node => node.Id);

        return
        [
            .. from node in byId.Values
               from dependsOnId in node.DependsOn
               where byId.ContainsKey(dependsOnId)
               let dependsOn = byId[dependsOnId]
               where !AContradictionIsReportedNeverCorrected.Check((node, dependsOn))
               orderby node.Title, dependsOn.Title
               select new PlanContradiction(node.Id, dependsOnId, Explain(node, dependsOn))
        ];
    }

    private static string Explain(PlanNode waiting, PlanNode dependsOn) =>
        $"'{waiting.Title}' starts {waiting.Opens:d MMM yyyy}, "
        + $"but waits for '{dependsOn.Title}' which runs until {dependsOn.Closes:d MMM yyyy}.";
}
