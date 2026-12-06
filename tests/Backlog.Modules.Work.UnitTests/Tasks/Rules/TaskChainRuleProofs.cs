using Backlog.UI.Components.Tasks;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.Tasks.UnitTests.Rules;

/// <summary>
/// One proving test per readiness rule <see cref="TaskChain"/> declares (local ADR 0079).
/// Readiness is worked out over the rows a list draws, in <c>Backlog.UI.Components</c>, and
/// never stored on the task, so the rules sit on the function that works it out.
/// </summary>
public sealed class TaskChainRuleProofs
{
    private static TaskReadiness ReadinessOf(string id, params TaskRow[] rows) =>
        TaskChain.Resolve(rows).Single(status => status.Id == id).Readiness;

    [ProofFact("work.task.readiness-is-derived")]
    public void A_task_waits_while_what_it_names_is_open_and_is_ready_once_it_is_done()
    {
        var waiting = ReadinessOf("draft", new("outline", "Draft the outline"), new("draft", "Write it", DependsOn: ["outline"]));
        var freed = ReadinessOf("draft", new("outline", "Draft the outline", Done: true), new("draft", "Write it", DependsOn: ["outline"]));

        Assert.Equal(TaskReadiness.Blocked, waiting);
        Assert.Equal(TaskReadiness.Ready, freed);
    }

    [ProofFact("work.task.ticked-task-reads-done")]
    public void A_ticked_task_reads_done_while_what_it_names_is_open()
    {
        var readiness = ReadinessOf("draft", new("outline", "Draft the outline"), new("draft", "Write it", Done: true, DependsOn: ["outline"]));

        Assert.Equal(TaskReadiness.Done, readiness);
    }

    [ProofFact("work.task.unknown-dependency-blocks")]
    public void An_id_that_names_no_task_leaves_the_task_blocked()
    {
        var readiness = ReadinessOf("draft", new TaskRow("draft", "Write it", DependsOn: ["gone"]));

        Assert.Equal(TaskReadiness.Blocked, readiness);
    }

    [ProofFact("work.task.dependency-loop-blocks")]
    public void Every_task_in_a_loop_reads_blocked_and_is_flagged()
    {
        var statuses = TaskChain.Resolve(
        [
            new("a", "Collect", DependsOn: ["c"]),
            new("b", "Rank", DependsOn: ["a"]),
            new("c", "Summarise", DependsOn: ["b"]),
            new("d", "Note itself", DependsOn: ["d"]),
        ]);

        Assert.All(statuses, status =>
        {
            Assert.Equal(TaskReadiness.Blocked, status.Readiness);
            Assert.True(status.InCycle);
        });
    }
}
