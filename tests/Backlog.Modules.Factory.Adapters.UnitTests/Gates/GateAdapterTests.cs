using Backlog.Modules.Factory.Adapters.Gates;
using Backlog.Modules.Factory.Adapters.Sessions;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Gates;

/// <summary>
/// The adapters behind the gates Backlog holds at run time (local ADR 0094 §2 and §26): how each
/// fact reads from Work's and Repository Management's published shapes, how a waiting
/// question's reply maps onto the engine's decisions, what a gate's notification says, and
/// when a parked run's resume request is queued.
/// </summary>
public sealed class GateAdapterTests
{
    private static readonly Guid EntryId = Guid.Parse("409567ff-ce66-4c51-b6ed-6c022a9423e2");
    private static readonly Guid Predecessor = Guid.Parse("03fa6d39-a956-44ab-9868-49fe0102af9b");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static TaskItemDto Task(Guid id, string title, EntryStatus status, IReadOnlyList<string>? dependsOn = null, string? importItemId = null) =>
        new(id, title, string.Empty, EntryType.Prompt, Priority.Medium, status, null, ["factory-configuration"], 0, 0, 0, [],
            DependsOn: dependsOn, ImportPlanId: "factory-configuration", ImportItemId: importItemId);

    [Fact]
    public void Dependencies_clear_once_every_predecessor_is_done_whether_named_by_id_or_by_its_import_id()
    {
        var waiting = Task(EntryId, "13 - Gates", EntryStatus.InProgress, [Predecessor.ToString("D"), "configuration-store"]);
        var store = Task(Guid.NewGuid(), "11 - Store", EntryStatus.Done, importItemId: "configuration-store");

        var held = BacklogGateFacts.Dependencies(waiting, [waiting, store, Task(Predecessor, "12 - Tools", EntryStatus.InProgress)]);
        Assert.False(held.Cleared);
        Assert.Equal("It waits on '12 - Tools'.", held.Reason);

        var cleared = BacklogGateFacts.Dependencies(waiting, [waiting, store, Task(Predecessor, "12 - Tools", EntryStatus.Done)]);
        Assert.True(cleared.Cleared);
    }

    [Fact]
    public void Dependencies_hold_on_a_predecessor_that_names_no_entry_and_clear_on_none()
    {
        var waiting = Task(EntryId, "13 - Gates", EntryStatus.InProgress, ["no-such-step"]);

        Assert.False(BacklogGateFacts.Dependencies(waiting, [waiting]).Cleared);
        Assert.True(BacklogGateFacts.Dependencies(Task(EntryId, "13 - Gates", EntryStatus.InProgress), []).Cleared);
    }

    [Fact]
    public void An_open_impediment_on_the_entry_or_its_plan_holds_and_a_resolved_one_does_not()
    {
        var entry = Task(EntryId, "13 - Gates", EntryStatus.InProgress);
        static ImpedimentDto Impediment(string title, ImpedimentState state, HeldBackItemDto item) =>
            new(Guid.NewGuid(), title, state, null, null, null, null, [new ImpedimentStateChangeDto(ImpedimentState.New, new DateOnly(2026, 12, 1), null)], [item]);

        Assert.True(BacklogGateFacts.OpenImpediments(entry, []).Cleared);
        Assert.True(BacklogGateFacts.OpenImpediments(entry, [Impediment("Elsewhere", ImpedimentState.New, HeldBackItemDto.ForTask(Guid.NewGuid()))]).Cleared);
        Assert.True(BacklogGateFacts.OpenImpediments(entry, [Impediment("Gone", ImpedimentState.Resolved, HeldBackItemDto.ForTask(EntryId))]).Cleared);

        var onTask = BacklogGateFacts.OpenImpediments(entry, [Impediment("Waiting on GitHub", ImpedimentState.New, HeldBackItemDto.ForTask(EntryId))]);
        Assert.Equal((false, "Held back by 'Waiting on GitHub'."), (onTask.Cleared, onTask.Reason));

        Assert.False(BacklogGateFacts.OpenImpediments(entry, [Impediment("Plan blocked", ImpedimentState.New, HeldBackItemDto.ForPlan("factory-configuration"))]).Cleared);
    }

    [Theory]
    [InlineData("2026-12-18", true)]
    [InlineData("2026-12-11", true)]
    [InlineData("2026-12-19", false)]
    [InlineData(null, true)]
    public void A_goal_due_by_the_iterations_last_day_falls_in_it(string? due, bool cleared) =>
        Assert.Equal(cleared, BacklogGateFacts.InIteration("Factory", due is null ? null : DateOnly.Parse(due, System.Globalization.CultureInfo.InvariantCulture), new DateOnly(2026, 12, 18)).Cleared);

    [Theory]
    [InlineData(PullRequestCheckState.Passing, PullRequestReviewDecision.None, 0, false, true)]
    [InlineData(PullRequestCheckState.None, PullRequestReviewDecision.None, 0, false, false)]
    [InlineData(PullRequestCheckState.Pending, PullRequestReviewDecision.None, 0, false, false)]
    [InlineData(PullRequestCheckState.Failing, PullRequestReviewDecision.Approved, 1, false, false)]
    [InlineData(PullRequestCheckState.Passing, PullRequestReviewDecision.ReviewRequired, 0, true, false)]
    [InlineData(PullRequestCheckState.Passing, PullRequestReviewDecision.Approved, 1, true, true)]
    [InlineData(PullRequestCheckState.Passing, PullRequestReviewDecision.None, 1, true, true)]
    public void Pull_request_checks_clear_on_passing_checks_and_where_asked_an_approving_review(
        PullRequestCheckState checks, PullRequestReviewDecision decision, int approvals, bool approvingReview, bool cleared) =>
        Assert.Equal(cleared, BacklogGateFacts.Checks(2271, checks, decision, approvals, approvingReview).Cleared);

    /// <summary>Checks still running have not answered: the reading holds, as pending, so a project
    /// manager's approval is told to try again rather than that a check failed.</summary>
    [Theory]
    [InlineData(PullRequestCheckState.Pending, true)]
    [InlineData(PullRequestCheckState.Failing, false)]
    [InlineData(PullRequestCheckState.None, false)]
    public void Pull_request_checks_still_running_hold_as_pending(PullRequestCheckState checks, bool pending)
    {
        var reading = BacklogGateFacts.Checks(2271, checks, PullRequestReviewDecision.None, 0, approvingReview: false);

        Assert.Equal((false, pending), (reading.Cleared, reading.Pending));
    }

    [Fact]
    public void A_waiting_questions_reply_maps_onto_approve_decline_or_revise()
    {
        Assert.Equal(new GateReply(SequencerSteps.Approve, null), NotificationGateNotices.RelayReply(new RelayAnswer(["Continue"])));
        Assert.Equal(new GateReply(SequencerSteps.Decline, null), NotificationGateNotices.RelayReply(new RelayAnswer(["Stop"])));
        Assert.Equal(new GateReply(SequencerSteps.Revise, "Split it first."), NotificationGateNotices.RelayReply(RelayAnswer.Open("Split it first.")));
        Assert.Null(NotificationGateNotices.RelayReply(RelayAnswer.Open("  ")));
    }

    [Fact]
    public void A_gates_notification_names_the_run_and_gate_and_fits_its_bounds()
    {
        var notice = new GateNotice("run-1", @"D:\Repos\Example", "JSdotNet/Example", EntryId, "dependencies", "dependencies", new string('x', 400));

        var draft = NotificationGateNotices.Draft(notice, NotificationKind.Question, NotificationSeverity.Warning, notice.Text, new AnswerSpec([new AnswerChoice("continue", "Continue anyway"), new AnswerChoice("wait", "Keep waiting")]));

        Assert.Equal(new NotificationSource("factory", "run-1"), draft.Source);
        Assert.Equal(new NotificationSubject("factory", "run-gate", "run-1/dependencies"), draft.Subject);
        Assert.Equal("Run waits at dependencies", draft.Title);
        Assert.Equal(180, draft.Summary.Length);
        Assert.Contains("JSdotNet/Example", draft.BodyMarkdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_resume_is_queued_only_for_an_entry_a_session_request_started()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
        var queue = new InMemorySessionRequestStore(clock);
        var resumer = new SessionRequestResumer(() => queue, clock);

        var refused = await resumer.QueueResumeAsync("JSdotNet/Example", EntryId, Cancellation);
        Assert.Equal((false, false), (refused.Queued, refused.TryAgain));
        Assert.NotNull(refused.Note);
        Assert.Empty(await queue.ListAsync(cancellationToken: Cancellation));

        var first = SessionRequests.ForEntry(EntryId, "JSdotNet/Example", @"D:\Repos\Example", clock.GetUtcNow().AddDays(-3));
        queue.Add(first with { State = SessionRequestState.Linked, SessionId = "session-1" });

        Assert.True((await resumer.QueueResumeAsync("JSdotNet/Example", EntryId, Cancellation)).Queued);

        var resume = Assert.Single(await queue.ListAsync(SessionRequestState.Requested, Cancellation));
        Assert.Equal((SessionRequestKind.Entry, EntryId, @"D:\Repos\Example"), (resume.Kind, resume.EntryId, resume.CloneFolder));

        // Asked again while the resume waits, the queue answers the open request and adds none.
        Assert.True((await resumer.QueueResumeAsync("JSdotNet/Example", EntryId, Cancellation)).Queued);
        Assert.Single(await queue.ListAsync(SessionRequestState.Requested, Cancellation));
    }

    [Fact]
    public async Task A_resume_answered_by_a_session_still_starting_is_asked_again_later()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
        var queue = new InMemorySessionRequestStore(clock);
        var resumer = new SessionRequestResumer(() => queue, clock);

        var first = SessionRequests.ForEntry(EntryId, "JSdotNet/Example", @"D:\Repos\Example", clock.GetUtcNow().AddHours(-1));
        queue.Add(first with { State = SessionRequestState.Started, SessionId = "session-1" });

        var outcome = await resumer.QueueResumeAsync("JSdotNet/Example", EntryId, Cancellation);

        Assert.Equal((false, true), (outcome.Queued, outcome.TryAgain));
        Assert.Equal(first.Id, Assert.Single(await queue.ListAsync(cancellationToken: Cancellation)).Id);
    }

    [Fact]
    public async Task A_host_without_a_queue_refuses_the_resume()
    {
        var resumer = new SessionRequestResumer(() => null);

        var outcome = await resumer.QueueResumeAsync("JSdotNet/Example", EntryId, Cancellation);

        Assert.Equal((false, false), (outcome.Queued, outcome.TryAgain));
    }

    [Fact]
    public void A_gates_question_is_registered_once_per_visit()
    {
        var reached = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
        var first = new GateNotice("run-1", @"D:\Repos\Example", "JSdotNet/Example", EntryId, "spec-approval", "notification ask", "Go?", reached);

        Assert.Equal(NotificationGateNotices.ToolUseId(first), NotificationGateNotices.ToolUseId(first with { Text = "Other" }));
        Assert.NotEqual(NotificationGateNotices.ToolUseId(first), NotificationGateNotices.ToolUseId(first with { ReachedAt = reached.AddHours(1) }));
    }
}
