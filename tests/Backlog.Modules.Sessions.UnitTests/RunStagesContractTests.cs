using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.SharedKernel.Markdown;
using Backlog.Tests;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The stages fence is written by Sessions (<see cref="ValidationQuestions"/>) and read by the
/// component library (<see cref="RunStagesFence"/>), which references no module. This is the one
/// place that sees both: what the one writes, the other reads.
/// </summary>
public sealed class RunStagesContractTests : IDisposable
{
    private const string Worktree = @"D:\n\9b960f5e";

    private readonly TemporaryDirectory _temp = new("backlog-run-stages-contract-tests");
    private readonly RecordingNotifications _notifications = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task The_stages_a_question_lists_are_the_steps_the_cards_draw()
    {
        var longName = new string('n', 1_000);
        var surface = new LocalDeliverySurfaceLifecycle(_temp.Path, "machine", "Workshop PC", notifications: () => _notifications);
        var started = await surface.StartRunAsync(
            Worktree, "flow-code", "Raise notifications",
            ["Scope", "Review", "Verify", "```", longName, "Personal Validation"],
            cancellationToken: Cancellation);
        var run = Assert.IsType<Ok<DeliveryRunStarted>>(started.Value).Value.RunId;

        await surface.UpdateStageAsync(Worktree, run, 0, "done", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 1, "blocked", output: "Waiting:\n```\non **you** · done: no.", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 2, "skipped", output: "No runtime change.", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 3, "done", output: "Fine.", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 4, "done", output: new string('€', 1_000), cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 5, "in_progress", output: "Held at the gate.", cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown;
        var fence = Assert.Single(MarkdownPreview.ParseDocument(body).OfType<MdCode>());
        var stages = RunStagesFence.Parse(fence.Language, fence.Text);

        Assert.Equal(5, stages.Count);
        Assert.Equal(
            [
                new RunStage("Scope", FlowStepTone.Done, "Done", ValidationQuestions.NoEvidence),
                new RunStage("Review", FlowStepTone.Blocked, "Blocked", "Waiting: ``` on **you** · done: no."),
                new RunStage("Verify", FlowStepTone.Skipped, "Skipped", "No runtime change."),
                new RunStage("Stage", FlowStepTone.Done, "Done", "Fine.")
            ],
            stages.Take(4));
        Assert.StartsWith("nnn", stages[4].Name, StringComparison.Ordinal);
        Assert.StartsWith("€€€", stages[4].Output, StringComparison.Ordinal);
        Assert.Equal([true, true, false, false, false], stages.Select(stage => stage.NeedsAttention));
    }
}
