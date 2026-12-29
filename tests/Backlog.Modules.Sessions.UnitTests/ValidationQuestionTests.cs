using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Text;
using System.Text.Json.Nodes;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Markdown;
using Backlog.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// Sessions asking the person, in a notification, to approve a delivery run's Personal
/// Validation with the gate's handoff as its body, and recording the answer on the run as
/// its gate decision — filing a follow-up entry for Approve + follow-up
/// (<c>.devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved</c>).
/// </summary>
public sealed class ValidationQuestionTests : IDisposable
{
    private const string Worktree = @"D:\n\9b960f5e";
    private const int Gate = 2;
    private const string GatedEntry = "3f2504e0-4f89-41d3-9a0c-0305e82c3301";
    private static readonly string[] Stages = ["Implement", "Ready", "Personal Validation", "Create Pull Request"];
    private static readonly DateTimeOffset Noon = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly DeliveryStageLink[] AppLink = [new("App", "http://localhost:5000", "The running application")];

    private readonly TemporaryDirectory _temp = new("backlog-validation-question-tests");
    private string _home => _temp.Path;
    private readonly RecordingNotifications _notifications = new();
    private readonly FakeTaskFollowUps _followUps = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_gate_that_goes_in_progress_with_no_links_and_no_handoff_asks_nothing_until_a_report_carries_one()
    {
        var surface = Surface();
        var run = await Start(surface);

        await surface.UpdateStageAsync(Worktree, run, 1, "done", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "  ", links: [], cancellationToken: Cancellation);

        Assert.Empty(_notifications.Published);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task The_first_gate_report_with_a_handoff_asks_to_approve_the_run_with_the_handoff_as_its_body()
    {
        var surface = Surface();
        var run = await Start(surface, repository: "JSdotNet/Backlog");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", cancellationToken: Cancellation);

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            output: "Check the toast. Criteria: AC 1-3. Evidence: .qa-workspace/toast.png",
            links: [new("Docs", "https://learn.microsoft.com/dotnet", "The notification API")],
            cancellationToken: Cancellation);

        var (id, draft) = Assert.Single(_notifications.Published);
        Assert.Equal(NotificationKind.Question, draft.Kind);
        Assert.Equal("notifications:11 - Raise notifications · Approve or revise", draft.Title);
        Assert.Equal(new NotificationSubject("sessions", "run", run), draft.Subject);
        Assert.Equal(new NotificationSource("sessions", $"{run}@{Worktree}"), draft.Source);

        foreach (var part in new[] { "Docs", "https://learn.microsoft.com/dotnet", "The notification API", "Check the toast. Criteria: AC 1-3. Evidence: .qa-workspace/toast.png" })
        {
            Assert.Contains(part, draft.BodyMarkdown, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(Worktree, draft.BodyMarkdown, StringComparison.Ordinal);
        Assert.Equal(
            new NotificationOrigin("Claude Code", "JSdotNet/Backlog", Via: "Agent session"),
            draft.Origin);

        foreach (var outside in new[] { draft.Title, draft.Summary ?? string.Empty })
        {
            Assert.DoesNotContain("localhost", outside, StringComparison.Ordinal);
            Assert.DoesNotContain("toast", outside, StringComparison.OrdinalIgnoreCase);
        }

        var asked = (await File(run))["validationQuestion"]!.AsObject();
        Assert.Equal(id.ToString("D"), asked["notificationId"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_link_only_the_desktop_can_open_is_left_out_and_a_web_link_is_listed_after_the_pull_request()
    {
        var surface = Surface();
        var run = await Start(surface);

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            links:
            [
                new("App", "http://localhost:5000", "The running application"),
                new("Evidence", "file:///D:/n/9b960f5e/.qa-workspace/toast.png", null),
                new("Docs", "https://learn.microsoft.com/dotnet", null),
                new("Draft PR", "https://github.com/JSdotNet/Backlog/pull/1700", null)
            ],
            cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.DoesNotContain("localhost", body, StringComparison.Ordinal);
        Assert.DoesNotContain("file:", body, StringComparison.Ordinal);
        Assert.DoesNotContain("desktop only", body, StringComparison.Ordinal);
        Assert.Contains("\n## Review links\n\n- [Docs](https://learn.microsoft.com/dotnet)\n", body, StringComparison.Ordinal);
        Assert.True(
            body.IndexOf("- [Draft PR](https://github.com/JSdotNet/Backlog/pull/1700)\n", StringComparison.Ordinal)
            < body.IndexOf("## Review links", StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_only_desktop_only_links_the_body_has_no_review_links_heading()
    {
        var surface = Surface();
        var run = await Start(surface);

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            output: "Check the toast.",
            links:
            [
                new("App", "http://127.0.0.1:5000", null),
                new("Storybook", "http://storybook.localhost:6006", null),
                new("Evidence", "file:///D:/n/9b960f5e/.qa-workspace/toast.png", null)
            ],
            cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.DoesNotContain("## Review links", body, StringComparison.Ordinal);
        Assert.EndsWith("## Handoff\n\nCheck the toast.\n", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_report_with_only_desktop_only_links_and_no_handoff_still_asks_once()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(
            Worktree, run, 1, "done",
            links: [new("Draft PR", "https://github.com/JSdotNet/Backlog/pull/1703", null)],
            cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.Contains("## Pull request\n\n- [Draft PR](https://github.com/JSdotNet/Backlog/pull/1703)\n", body, StringComparison.Ordinal);
        Assert.DoesNotContain("## Review links", body, StringComparison.Ordinal);
        Assert.DoesNotContain("## Handoff", body, StringComparison.Ordinal);
        Assert.DoesNotContain("localhost", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_pull_request_the_gate_passes_comes_first_under_its_own_heading_in_the_order_sent()
    {
        var surface = Surface();
        var run = await Start(surface);

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            output: "Check the toast.",
            links:
            [
                new("Docs", "https://learn.microsoft.com/dotnet", null),
                new("Draft PR", "https://github.com/JSdotNet/Backlog/pull/1700", "Ready once approved"),
                new(null, "https://github.com/JSdotNet/Backlog-Desktop/pull/12/files", null)
            ],
            cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        var section = body.IndexOf("## Pull request\n", StringComparison.Ordinal);
        var first = body.IndexOf("- [Draft PR](https://github.com/JSdotNet/Backlog/pull/1700) — Ready once approved\n", StringComparison.Ordinal);
        var second = body.IndexOf("- [PR #12](https://github.com/JSdotNet/Backlog-Desktop/pull/12/files)\n", StringComparison.Ordinal);

        Assert.True(section < first && first < second);
        Assert.Equal(0, section);
        // Lifted out, not repeated: the address appears once, and not under Review links.
        Assert.Equal(2, body.Split("/pull/1700").Length);
        Assert.DoesNotContain("pull/1700", body[body.IndexOf("## Review links", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pull_request_the_run_recorded_earlier_is_shown_when_the_gate_passes_none()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(
            Worktree, run, 1, "done",
            links: [new("Draft pull request", "https://github.com/JSdotNet/Backlog/pull/1701", null)],
            cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.Contains("## Pull request\n\n- [Draft pull request](https://github.com/JSdotNet/Backlog/pull/1701)\n", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_a_pull_request_approving_reads_as_marking_it_ready_and_without_one_it_is_still_opened_at_the_desktop()
    {
        var surface = Surface();
        var withPull = await Start(surface);
        var without = await Start(surface, skill: "flow-spec");

        await surface.UpdateStageAsync(
            Worktree, withPull, Gate, "in_progress",
            links: [new("PR", "https://github.com/JSdotNet/Backlog/pull/1702", null)],
            cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, without, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var (pulled, plain) = (_notifications.Published[0].Draft, _notifications.Published[1].Draft);

        Assert.EndsWith("Approving marks the pull request ready; it may then merge by itself.", pulled.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("still", pulled.Summary, StringComparison.Ordinal);
        Assert.InRange(pulled.Summary!.Length, 1, 180);

        Assert.Equal("Ready not reported · 0 stages · no screenshots. The pull request is still opened at the desktop.", plain.Summary);
        Assert.DoesNotContain("## Pull request", plain.BodyMarkdown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SessionPullRequestState.Merged)]
    [InlineData(SessionPullRequestState.Closed)]
    public async Task A_run_whose_pull_request_already_merged_or_closed_asks_nothing_at_its_gate(SessionPullRequestState state)
    {
        var pulls = new FixedPullRequestState(state);
        var surface = Surface(pullRequests: pulls);
        var run = await Start(surface);
        await surface.UpdateStageAsync(
            Worktree, run, 1, "done",
            links: [new("PR", "https://github.com/JSdotNet/Backlog/pull/1652", null)],
            cancellationToken: Cancellation);

        var updated = await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation).OkAsync();

        Assert.Equal("in_progress", updated.Status);
        Assert.Empty(_notifications.Published);
        Assert.Equal(("JSdotNet/Backlog", 1652), Assert.Single(pulls.Asked.Distinct()));
    }

    [Theory]
    [InlineData(SessionPullRequestState.Open)]
    [InlineData(SessionPullRequestState.Draft)]
    [InlineData(null)]
    public async Task A_run_whose_pull_request_is_open_a_draft_or_unread_asks_as_before(SessionPullRequestState? state)
    {
        var surface = Surface(pullRequests: new FixedPullRequestState(state));
        var run = await Start(surface);

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            links: [new("PR", "https://github.com/JSdotNet/Backlog/pull/1700", null)],
            cancellationToken: Cancellation);

        Assert.Single(_notifications.Published);
    }

    [Theory]
    [InlineData(SessionPullRequestState.Open)]
    [InlineData(null)]
    public async Task A_run_whose_pull_request_ended_stays_armed_and_asks_once_a_later_report_reads_it_open_or_unread(SessionPullRequestState? later)
    {
        var pulls = new HeldPullRequestStates { State = SessionPullRequestState.Merged };
        var surface = Surface(pullRequests: pulls);
        var run = await Start(surface);
        DeliveryStageLink[] withPull = [new("PR", "https://github.com/JSdotNet/Backlog/pull/1652", null)];

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: withPull, cancellationToken: Cancellation);
        Assert.Empty(_notifications.Published);
        Assert.True((await File(run))["validationQuestion"]!["armed"]!.GetValue<bool>());

        pulls.State = later;
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: withPull, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: withPull, cancellationToken: Cancellation);

        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task A_pull_request_read_that_outlasts_the_gates_budget_asks_as_before()
    {
        var clock = new FakeTimeProvider(Noon);
        var pulls = new HeldPullRequestStates { Hang = true };
        var surface = Surface(pullRequests: pulls, clock: clock);
        var run = await Start(surface);

        var update = surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            links: [new("PR", "https://github.com/JSdotNet/Backlog/pull/1652", null)],
            cancellationToken: Cancellation);
        await pulls.Entered.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        clock.Advance(ValidationQuestions.PullRequestReadBudget);

        Assert.Equal("in_progress", (await update.WaitAsync(TimeSpan.FromSeconds(10), Cancellation).OkAsync()).Status);
        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task The_gates_budget_is_for_every_pull_request_the_run_recorded_together_not_for_each()
    {
        var clock = new FakeTimeProvider(Noon);
        var pulls = new HeldPullRequestStates { Hang = true };
        var surface = Surface(pullRequests: pulls, clock: clock);
        var run = await Start(surface);

        var update = surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            links:
            [
                new("PR", "https://github.com/JSdotNet/Backlog/pull/1652", null),
                new("PR", "https://github.com/JSdotNet/Backlog-Desktop/pull/12", null)
            ],
            cancellationToken: Cancellation);

        // The first read answers merged after most of the budget; the second never answers.
        await pulls.Entered.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        clock.Advance(ValidationQuestions.PullRequestReadBudget * 0.6);
        pulls.Calls[0].SetResult(SessionPullRequestState.Merged);
        await pulls.Entered.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        clock.Advance(ValidationQuestions.PullRequestReadBudget * 0.4);

        await update.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task A_pull_request_read_that_fails_asks_as_before_and_a_run_with_none_reads_nothing()
    {
        var failing = new FixedPullRequestState(SessionPullRequestState.Merged) { Fails = new HttpRequestException("offline") };
        var surface = Surface(pullRequests: failing);
        var withPull = await Start(surface);
        var without = await Start(surface, skill: "flow-spec");

        await surface.UpdateStageAsync(
            Worktree, withPull, Gate, "in_progress",
            links: [new("PR", "https://github.com/JSdotNet/Backlog/pull/1700", null)],
            cancellationToken: Cancellation);
        var asked = failing.Asked.Count;
        await surface.UpdateStageAsync(Worktree, without, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        Assert.Equal(2, _notifications.Published.Count);
        Assert.Equal(asked, failing.Asked.Count);
    }

    [Fact]
    public async Task A_long_run_title_is_cut_on_a_whole_character_to_fit_the_question()
    {
        var surface = Surface();
        var run = await Start(surface, title: new string('x', 58) + "\U0001F600" + " and the rest of the run title");

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var title = Assert.Single(_notifications.Published).Draft.Title;
        Assert.Equal(new string('x', 58) + "… · Approve or revise", title);
        Assert.True(title.Length <= 80);
    }

    [Fact]
    public async Task A_run_that_sends_no_repository_takes_it_from_the_worktrees_registered_clone()
    {
        var surface = Surface(new FixedRepository("JSdotNet/Backlog"));
        var run = await Start(surface);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var draft = Assert.Single(_notifications.Published).Draft;
        Assert.Equal("notifications:11 - Raise notifications · Approve or revise", draft.Title);
        Assert.Equal(new NotificationOrigin("Claude Code", "JSdotNet/Backlog", Via: "Agent session"), draft.Origin);
    }

    [Fact]
    public async Task The_repository_the_run_sends_wins_over_the_registered_clone()
    {
        var surface = Surface(new FixedRepository("JSdotNet/Elsewhere"));
        var run = await Start(surface, repository: "JSdotNet/Backlog");

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var draft = Assert.Single(_notifications.Published).Draft;
        Assert.Equal("JSdotNet/Backlog", draft.Origin!.Place);
    }

    [Fact]
    public async Task A_run_in_no_known_repository_is_titled_by_its_change_and_names_no_place()
    {
        var surface = Surface(new FixedRepository(null));
        var run = await Start(surface);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var draft = Assert.Single(_notifications.Published).Draft;
        Assert.Equal("notifications:11 - Raise notifications · Approve or revise", draft.Title);
        Assert.Equal(new NotificationOrigin("Claude Code", Via: "Agent session"), draft.Origin);
    }

    [Fact]
    public async Task A_handoffs_criteria_read_as_a_checklist_and_its_evidence_and_open_points_as_bullet_lists()
    {
        var surface = Surface();
        var run = await Start(surface);

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            output: "Check the toast on the phone.\n\n"
                + "Acceptance criteria: the toast shows; it closes after 5 s, unless hovered\n\n"
                + "Evidence: .qa-workspace/toast.png; draft PR not opened (classifier denied gh pr create; retry); 1 unverified fixed. Open: cosmetic spacing",
            cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.EndsWith(
            "## Handoff\n\n"
            + "Check the toast on the phone.\n\n"
            + "**Acceptance criteria**\n\n"
            + "- [ ] the toast shows\n"
            + "- [ ] it closes after 5 s, unless hovered\n\n"
            + "**Evidence**\n\n"
            + "- .qa-workspace/toast.png\n"
            + "- draft PR not opened (classifier denied gh pr create; retry)\n"
            + "- 1 unverified fixed\n\n"
            + "**Open**\n\n"
            + "- cosmetic spacing\n",
            body,
            StringComparison.Ordinal);

        // Both cards render the body through MarkdownPreview: the criteria are read-only
        // checkboxes, the evidence and the open points plain bullets.
        var lists = MarkdownPreview.ParseDocument(body).OfType<MdList>().Select(Items).ToList();
        Assert.Contains([("the toast shows", (bool?)false), ("it closes after 5 s, unless hovered", false)], lists);
        Assert.Contains(
            [(".qa-workspace/toast.png", (bool?)null), ("draft PR not opened (classifier denied gh pr create; retry)", null), ("1 unverified fixed", null)],
            lists);
        Assert.Contains([("cosmetic spacing", (bool?)null)], lists);

        static List<(string Text, bool? Done)> Items(MdList list) =>
            [.. list.Items.Select(item => (string.Concat(item.Content.OfType<MdText>().Select(text => text.Text)), item.Done))];
    }

    [Fact]
    public async Task A_handoff_longer_than_the_body_holds_is_cut_to_fit_and_ends_with_a_line_that_says_so()
    {
        var surface = Surface();
        var run = await Start(surface);

        // Three bytes a character in UTF-8, so a character count would let it through.
        var handoff = new string('€', 20_000);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: handoff, cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.InRange(Encoding.UTF8.GetByteCount(body), 30 * 1024, 32 * 1024);
        Assert.Contains("€€€", body, StringComparison.Ordinal);
        var last = body.Split('\n')[^1];
        Assert.Contains("truncated", last, StringComparison.OrdinalIgnoreCase);
        // MarkdownPreview renders only *…* as emphasis; _…_ would show its underscores.
        Assert.StartsWith("*", last, StringComparison.Ordinal);
        Assert.EndsWith("*", last, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData($"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications")]
    [InlineData("Backlog plan item `11` of plan `notifications`: raise them.")]
    public async Task A_run_that_names_its_entry_is_offered_approve_approve_with_a_follow_up_revise_and_a_quiet_dismiss(string prompt)
    {
        var surface = Surface();
        var run = await Start(surface, prompt: prompt);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var spec = Assert.IsType<AnswerSpec>(Assert.Single(_notifications.Published).Draft.Answer);
        Assert.Equal(["approve", "approve-follow-up", "revise", "dismiss"], spec.Choices.Select(choice => choice.Id));
        Assert.Equal([false, true, true, false], spec.Choices.Select(choice => choice.TakesText));
        Assert.Equal([false, false, false, true], spec.Choices.Select(choice => choice.Quiet));
        Assert.Equal("Dismiss", spec.Choices[^1].Label);
        Assert.False(spec.AllowMultiple);
        Assert.Null(spec.Open);
        Assert.Equal(AnswerOn.AnyInstance, spec.AnswerOn);
    }

    [Fact]
    public async Task A_run_that_names_no_entry_is_offered_approve_revise_and_a_quiet_dismiss_with_no_follow_up()
    {
        var surface = Surface();
        var run = await Start(surface, prompt: "Fix the flaky toast test.");

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        var spec = Assert.IsType<AnswerSpec>(Assert.Single(_notifications.Published).Draft.Answer);
        Assert.Equal(["approve", "revise", "dismiss"], spec.Choices.Select(choice => choice.Id));
        Assert.Equal([false, true, false], spec.Choices.Select(choice => choice.TakesText));
        Assert.Equal([false, false, true], spec.Choices.Select(choice => choice.Quiet));
        Assert.Equal("What should change?", spec.Choices[1].Placeholder);
    }

    [Fact]
    public async Task The_body_carries_neither_the_repository_nor_what_each_answer_does()
    {
        var surface = Surface();
        var run = await Start(surface, repository: "JSdotNet/Backlog", prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            output: "Check the toast.",
            links: [new("Docs", "https://learn.microsoft.com/dotnet", null)],
            cancellationToken: Cancellation);

        var draft = Assert.Single(_notifications.Published).Draft;
        foreach (var gone in new[] { "JSdotNet/Backlog", "**Approve**", "**Revise**", "**Reject**", "**Dismiss**", "reached Personal Validation", "still happens at the desktop" })
        {
            Assert.DoesNotContain(gone, draft.BodyMarkdown, StringComparison.Ordinal);
        }

        Assert.StartsWith("## Review links\n", draft.BodyMarkdown, StringComparison.Ordinal);
    }

    private static readonly string[] FullStages = ["Scope", "Review", "Verify", "Build & Test", "Ready", "Personal Validation", "Create Pull Request"];
    private const int FullGate = 5;

    [Fact]
    public async Task The_body_carries_the_ready_output_and_a_line_per_earlier_reported_stage_before_the_handoff()
    {
        var surface = Surface();
        var run = await Start(surface, stages: FullStages);
        await surface.UpdateStageAsync(Worktree, run, 0, "done", output: "Two defects,\none change.", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 1, "done", output: "No findings.", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 2, "skipped", output: "No runtime change.", cancellationToken: Cancellation);
        // Build & Test is never reported: a pending stage takes no line.
        await surface.UpdateStageAsync(Worktree, run, 4, "done", output: "Open items for the gate: AC 6 not demonstrated.", cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, FullGate, "in_progress", output: "Held at the gate.", cancellationToken: Cancellation);

        Assert.Equal(
            "## Ready\n\n"
            + "Open items for the gate: AC 6 not demonstrated.\n\n"
            + "## Stages\n\n"
            + "```run-stages\n"
            + "Scope · done: Two defects, one change.\n"
            + "Review · done: No findings.\n"
            + "Verify · skipped: No runtime change.\n"
            + "```\n\n"
            + "*No screenshots were reported: nothing on this run was verified on screen.*\n\n"
            + "## Handoff\n\n"
            + "Held at the gate.\n",
            Assert.Single(_notifications.Published).Draft.BodyMarkdown);
    }

    [Fact]
    public async Task A_stage_after_the_gate_takes_no_line_and_one_reported_without_output_says_no_evidence_was_reported()
    {
        var surface = Surface();
        var run = await Start(surface, stages: FullStages);
        await surface.UpdateStageAsync(Worktree, run, 0, "done", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 1, "blocked", output: "Waiting on the coordinator.", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 6, "skipped", output: "Not yet.", cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, FullGate, "in_progress", output: "Held at the gate.", cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.StartsWith(
            "## Stages\n\n```run-stages\nScope · done: No evidence was reported.\nReview · blocked: Waiting on the coordinator.\n```\n\n"
            + "*No screenshots were reported: nothing on this run was verified on screen.*\n\n## Handoff\n",
            body,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Not yet.", body, StringComparison.Ordinal);
        Assert.DoesNotContain("## Ready", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_summary_states_ready_the_stages_without_evidence_verify_and_the_screenshots()
    {
        var surface = Surface();
        var run = await Start(surface, stages: FullStages);
        await surface.UpdateStageAsync(Worktree, run, 0, "done", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 1, "done", output: "No findings.", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 2, "skipped", output: "No runtime change.", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, 4, "done", output: "Open assumption: the size port answers.", cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, FullGate, "in_progress", output: "Held at the gate.", cancellationToken: Cancellation);

        Assert.Equal(
            "Ready reported · 3 stages, 1 without evidence · Verify skipped · no screenshots. The pull request is still opened at the desktop.",
            Assert.Single(_notifications.Published).Draft.Summary);
    }

    [Fact]
    public async Task The_pull_request_size_read_within_the_budget_is_listed_under_changes_and_in_the_summary()
    {
        var pulls = new FixedPullRequestState(SessionPullRequestState.Draft);
        pulls.Sizes[("JSdotNet/Backlog", 1710)] = new SessionPullRequestSize(120, 14);
        var surface = Surface(pullRequests: pulls);
        var run = await Start(surface);

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            output: "Check the toast.",
            links: [new("Draft PR", "https://github.com/JSdotNet/Backlog/pull/1710", null)],
            cancellationToken: Cancellation);

        var draft = Assert.Single(_notifications.Published).Draft;
        Assert.StartsWith(
            "## Pull request\n\n- [Draft PR](https://github.com/JSdotNet/Backlog/pull/1710)\n\n## Changes\n\n- Draft PR: +120 −14 lines\n",
            draft.BodyMarkdown,
            StringComparison.Ordinal);
        Assert.Contains("+120 −14 lines", draft.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pull_request_whose_size_is_not_read_says_so_under_changes()
    {
        var surface = Surface();
        var run = await Start(surface);

        await surface.UpdateStageAsync(
            Worktree, run, Gate, "in_progress",
            links: [new("Draft PR", "https://github.com/JSdotNet/Backlog/pull/1711", null)],
            cancellationToken: Cancellation);

        var draft = Assert.Single(_notifications.Published).Draft;
        Assert.Contains("## Changes\n\n- Draft PR: size not read; its files are on the pull request.\n", draft.BodyMarkdown, StringComparison.Ordinal);
        Assert.DoesNotContain("lines", draft.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_web_link_an_earlier_stage_recorded_is_listed_after_the_gates_own_once_and_a_desktop_only_one_is_not()
    {
        var surface = Surface();
        var run = await Start(surface, stages: FullStages);
        await surface.UpdateStageAsync(
            Worktree, run, 3, "done",
            output: "Green.",
            links:
            [
                new("Report", "https://ci.example.com/run/7", "The test report"),
                new("App", "http://localhost:5000", null),
                new("Docs", "https://learn.microsoft.com/dotnet", null)
            ],
            cancellationToken: Cancellation);

        await surface.UpdateStageAsync(
            Worktree, run, FullGate, "in_progress",
            output: "Held at the gate.",
            links: [new("Docs", "https://learn.microsoft.com/dotnet", null)],
            cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.StartsWith(
            "## Review links\n\n"
            + "- [Docs](https://learn.microsoft.com/dotnet)\n"
            + "- [Report](https://ci.example.com/run/7) — The test report\n\n"
            + "## Stages\n",
            body,
            StringComparison.Ordinal);
        Assert.DoesNotContain("localhost", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stages_line_is_capped_and_ends_with_an_ellipsis()
    {
        var surface = Surface();
        var run = await Start(surface, stages: FullStages);
        await surface.UpdateStageAsync(Worktree, run, 2, "done", output: new string('€', 1_000), cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, FullGate, "in_progress", output: "Held at the gate.", cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        var line = body.Split('\n').Single(part => part.StartsWith("Verify · done: ", StringComparison.Ordinal));
        Assert.EndsWith("€…", line, StringComparison.Ordinal);
        Assert.InRange(Encoding.UTF8.GetByteCount(line), 500, 600);
        Assert.EndsWith("## Handoff\n\nHeld at the gate.\n", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_the_ready_output_and_the_stages_the_body_still_fits_and_ends_with_the_truncation_line()
    {
        var surface = Surface();
        var run = await Start(surface, stages: FullStages);
        for (var stage = 0; stage < 4; stage++)
        {
            await surface.UpdateStageAsync(Worktree, run, stage, "done", output: new string('x', 2_000), cancellationToken: Cancellation);
        }

        await surface.UpdateStageAsync(Worktree, run, 4, "done", output: new string('r', 20_000), cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, FullGate, "in_progress", output: new string('€', 20_000), cancellationToken: Cancellation);

        var body = Assert.Single(_notifications.Published).Draft.BodyMarkdown!;
        Assert.InRange(Encoding.UTF8.GetByteCount(body), 30 * 1024, 32 * 1024);
        Assert.StartsWith("## Ready\n\n", body, StringComparison.Ordinal);
        Assert.Contains("\n## Stages\n", body, StringComparison.Ordinal);
        // The Ready section is capped too, so the handoff still shows.
        Assert.Contains("## Handoff\n\n€€€", body, StringComparison.Ordinal);
        Assert.Contains("truncated", body.Split('\n')[^1], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task With_no_reported_stage_the_stages_section_holds_no_fence()
    {
        var surface = Surface();
        var run = await Start(surface, stages: FullStages);

        await surface.UpdateStageAsync(Worktree, run, FullGate, "in_progress", output: "Held at the gate.", cancellationToken: Cancellation);

        Assert.Equal(
            "## Stages\n\n*No screenshots were reported: nothing on this run was verified on screen.*\n\n## Handoff\n\nHeld at the gate.\n",
            Assert.Single(_notifications.Published).Draft.BodyMarkdown);
    }

    /// <summary>The stages reach the bound only behind long review links. Every length of the link
    /// in a run of one stage line's length moves the cut through a whole line, its line break and
    /// the fence's own two lines.</summary>
    [Fact]
    public async Task A_body_cut_among_the_stages_closes_their_fence_after_a_whole_line_and_stays_within_the_bound()
    {
        const int bound = 32 * 1024;
        const string line = "Scope · done: 0123456789";
        var kept = new HashSet<int>();

        for (var length = bound - 270; length < bound - 150; length++)
        {
            var surface = Surface();
            // A worktree per length: a second run in one worktree answers with the run already there.
            var worktree = $@"D:\n\{length}";
            var run = (await surface.StartRunAsync(worktree, "flow-code", "Raise notifications", ["Scope", "Scope", "Scope", "Personal Validation"], cancellationToken: Cancellation).OkAsync()).RunId;
            for (var stage = 0; stage < 3; stage++)
            {
                await surface.UpdateStageAsync(worktree, run, stage, "done", output: "0123456789", cancellationToken: Cancellation);
            }

            await surface.UpdateStageAsync(
                worktree, run, 3, "in_progress",
                output: new string('h', 500),
                links: [new("Report", "https://ci.example.com/run/7", new string('d', length))],
                cancellationToken: Cancellation);

            var body = _notifications.Published[^1].Draft.BodyMarkdown!;
            Assert.InRange(Encoding.UTF8.GetByteCount(body), 1, bound);

            var lines = body.Split('\n');
            Assert.StartsWith("*This was truncated", lines[^1], StringComparison.Ordinal);

            // Whatever was cut, the line that says so is prose and every stage line left is whole.
            var blocks = MarkdownPreview.ParseDocument(body);
            Assert.IsType<MdParagraph>(blocks[^1]);
            var fences = blocks.OfType<MdCode>().ToList();
            Assert.True(fences.Count <= 1);
            foreach (var fence in fences)
            {
                Assert.Equal("run-stages", fence.Language);
                Assert.All(fence.Text.Split('\n'), stage => Assert.Equal(line, stage));
            }

            kept.Add(fences.Count == 0 ? 0 : fences[0].Text.Split('\n').Length);
        }

        // The sweep did reach the cut before, between and after the lines.
        Assert.Equal([0, 1, 2, 3], kept.Order());
    }

    [Theory]
    [InlineData("```", "Stage")]
    [InlineData("~~~ Verify", "Verify")]
    [InlineData("```run-stages", "run-stages")]
    public async Task A_stage_name_that_starts_like_a_code_fence_loses_those_marks(string name, string written)
    {
        var surface = Surface();
        var run = await Start(surface, stages: [name, "Personal Validation"]);
        await surface.UpdateStageAsync(Worktree, run, 0, "done", output: "Fine.", cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, 1, "in_progress", output: "Held at the gate.", cancellationToken: Cancellation);

        Assert.StartsWith(
            $"## Stages\n\n```run-stages\n{written} · done: Fine.\n```\n\n",
            Assert.Single(_notifications.Published).Draft.BodyMarkdown,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dismiss_records_nothing_on_the_runs_approval_and_marks_the_question_dismissed()
    {
        var surface = Surface();
        var run = await Start(surface, prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var before = (await File(run))["approval"]?.ToJsonString();

        await Answers(surface).HandleAnswerAsync(Answer(run, "dismiss", null), Cancellation);

        var file = await File(run);
        Assert.Equal(before, file["approval"]?.ToJsonString());
        var asked = file["validationQuestion"]!.AsObject();
        Assert.True(asked["dismissed"]!.GetValue<bool>());
        Assert.False(asked["answered"]!.GetValue<bool>());
        Assert.Empty(_followUps.Requests);
    }

    /// <summary>When the question went out and when it was withdrawn are read from the
    /// injected clock (app-defaults ADR 0007), so re-asking compares real moments.</summary>
    [Fact]
    public async Task The_question_is_stamped_asked_and_dismissed_from_the_injected_clock()
    {
        var clock = new FakeTimeProvider(Noon);
        var surface = Surface(clock: clock);
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        clock.Advance(TimeSpan.FromHours(1));
        await Answers(surface).HandleAnswerAsync(Answer(run, "dismiss", null), Cancellation);

        var asked = (await File(run))["validationQuestion"]!.AsObject();
        Assert.Equal("2026-10-22T12:00:00.000Z", asked["askedAt"]!.GetValue<string>());
        Assert.Equal("2026-10-22T13:00:00.000Z", asked["dismissedAt"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_replayed_dismiss_leaves_the_run_unchanged()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var answers = Answers(surface);
        var dismiss = Answer(run, "dismiss", null);

        await answers.HandleAnswerAsync(dismiss, Cancellation);
        var once = (await File(run)).ToJsonString();
        await answers.HandleAnswerAsync(dismiss, Cancellation);

        Assert.Equal(once, (await File(run)).ToJsonString());
    }

    [Fact]
    public async Task A_dismiss_after_a_desktop_decision_leaves_that_decision_standing()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await Task.Delay(5, Cancellation);
        await surface.SetRunContextAsync(Worktree, run, approval: "approved", approvalNote: "Looks right.", cancellationToken: Cancellation);

        await Answers(surface).HandleAnswerAsync(Answer(run, "dismiss", null), Cancellation);

        var approval = (await File(run))["approval"]!.AsObject();
        Assert.Equal("approved", approval["personalValidation"]!.GetValue<string>());
        Assert.Equal("Looks right.", approval["note"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_dismissed_question_is_not_asked_again_or_closed_for_the_same_attempt()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await Answers(surface).HandleAnswerAsync(Answer(run, "dismiss", null), Cancellation);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Still here.", links: AppLink, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "done", cancellationToken: Cancellation);

        Assert.Single(_notifications.Published);
        Assert.Empty(_notifications.ClosedById);
    }

    [Fact]
    public async Task A_revise_round_decided_at_the_desktop_after_a_dismiss_asks_again()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "First attempt.", links: AppLink, cancellationToken: Cancellation);
        await Answers(surface).HandleAnswerAsync(Answer(run, "dismiss", null), Cancellation);
        await Task.Delay(5, Cancellation);
        await surface.SetRunContextAsync(Worktree, run, approval: "rejected", approvalNote: "Split the migration.", cancellationToken: Cancellation);
        await surface.SetRunContextAsync(Worktree, run, approval: "pending", cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Second attempt.", cancellationToken: Cancellation);

        Assert.Equal(2, _notifications.Published.Count);
        Assert.Contains("Second attempt.", _notifications.Published[^1].Draft.BodyMarkdown!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_attempt_after_a_dismiss_asks_again()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await Answers(surface).HandleAnswerAsync(Answer(run, "dismiss", null), Cancellation);

        await surface.UpdateStageAsync(Worktree, run, Gate, "blocked", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Second attempt.", cancellationToken: Cancellation);

        Assert.Equal(2, _notifications.Published.Count);
        Assert.Contains("Second attempt.", _notifications.Published[^1].Draft.BodyMarkdown!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_gate_reported_twice_with_its_handoff_asks_once()
    {
        var surface = Surface();
        var run = await Start(surface);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "What to check.", links: AppLink, cancellationToken: Cancellation);

        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task Re_reporting_the_gate_after_it_was_approved_asks_nothing_more()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await Answers(surface).HandleAnswerAsync(Answer(run, "approve", null), Cancellation);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Again.", links: AppLink, cancellationToken: Cancellation);

        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task After_a_revise_round_the_gate_asks_again_with_only_the_new_attempts_handoff()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "First attempt handoff.", links: AppLink, cancellationToken: Cancellation);
        await Answers(surface).HandleAnswerAsync(Answer(run, "revise", "The toast overlaps the header"), Cancellation);
        await surface.SetRunContextAsync(Worktree, run, approval: "pending", cancellationToken: Cancellation);

        // The earlier attempt's links and output still sit on the stage: a bare report asks nothing.
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", cancellationToken: Cancellation);
        Assert.Single(_notifications.Published);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Second attempt handoff.", cancellationToken: Cancellation);

        Assert.Equal(2, _notifications.Published.Count);
        var body = _notifications.Published[^1].Draft.BodyMarkdown!;
        Assert.Contains("Second attempt handoff.", body, StringComparison.Ordinal);
        Assert.DoesNotContain("First attempt handoff.", body, StringComparison.Ordinal);
        Assert.DoesNotContain("localhost", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("approve", null, "approved", "Approved from a Backlog notification.", "approve")]
    [InlineData("revise", "The toast overlaps the header", "rejected", "The toast overlaps the header", "revise")]
    [InlineData("reject", null, "rejected", "Rejected from a Backlog notification.", "reject")]
    // An answer to a question the previous build published: open text, no choice.
    [InlineData(null, "Rename the setting first.", "rejected", "Rename the setting first.", "revise")]
    public async Task The_answer_is_recorded_on_the_run_as_its_gate_decision(string? choice, string? text, string decision, string note, string chosen)
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var answers = Answers(surface);

        await answers.HandleAnswerAsync(Answer(run, choice, text), Cancellation);

        var approval = (await File(run))["approval"]!.AsObject();
        Assert.Equal(decision, approval["personalValidation"]!.GetValue<string>());
        Assert.Equal(note, approval["note"]!.GetValue<string>());
        Assert.Equal(chosen, approval["choice"]!.GetValue<string>());
        Assert.Null(approval["followUpEntryId"]);
        Assert.Equal("2026-10-22T12:00:00.000Z", approval["decidedAt"]!.GetValue<string>());
        Assert.Equal("sessions", answers.Source);
        Assert.Empty(_followUps.Requests);
    }

    [Theory]
    [InlineData($"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications", GatedEntry, null, null)]
    [InlineData("Backlog plan item `11` of plan `notifications`: raise them.", null, "notifications", "11")]
    public async Task Approve_with_a_follow_up_files_one_entry_after_the_gated_entry_and_records_its_id(string prompt, string? entry, string? plan, string? item)
    {
        var surface = Surface();
        var run = await Start(surface, prompt: prompt);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var answer = Answer(run, "approve-follow-up", "Add the empty-state screenshot to the docs");

        await Answers(surface).HandleAnswerAsync(answer, Cancellation);

        var request = Assert.Single(_followUps.Requests);
        Assert.Equal(new GatedEntry(entry is null ? null : Guid.Parse(entry), plan, item), request.Gated);
        Assert.Equal("Add the empty-state screenshot to the docs", request.Text);
        Assert.Equal(answer.NotificationId, request.NotificationId);

        var approval = (await File(run))["approval"]!.AsObject();
        Assert.Equal("approved", approval["personalValidation"]!.GetValue<string>());
        Assert.Equal("Add the empty-state screenshot to the docs", approval["note"]!.GetValue<string>());
        Assert.Equal("approve-follow-up", approval["choice"]!.GetValue<string>());
        Assert.Equal(_followUps.Filed[answer.NotificationId].ToString("D"), approval["followUpEntryId"]!.GetValue<string>());
    }

    /// <summary>
    /// An answer recorded on the run is a run write like any tool call's, so an open
    /// Sessions pane hears it once — whether it is recorded at once or after its follow-up
    /// is filed — and a replay that changes nothing raises nothing.
    /// </summary>
    [Fact]
    public async Task A_recorded_answer_raises_the_run_change_signal_once_and_a_replay_raises_nothing()
    {
        var signal = new DeliveryRunChangeSignal();
        var raised = 0;
        signal.Changed += () => raised++;
        var surface = Surface(changes: signal);
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var answers = Answers(surface);
        var approve = Answer(run, "approve", null);
        raised = 0;

        await answers.HandleAnswerAsync(approve, Cancellation);
        Assert.Equal(1, raised);

        await answers.HandleAnswerAsync(approve, Cancellation);
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task An_answer_recorded_after_its_follow_up_raises_the_run_change_signal_once()
    {
        var signal = new DeliveryRunChangeSignal();
        var raised = 0;
        signal.Changed += () => raised++;
        var surface = Surface(changes: signal);
        var run = await Start(surface, prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        raised = 0;

        await Answers(surface).HandleAnswerAsync(Answer(run, "approve-follow-up", "Add the screenshot"), Cancellation);

        Assert.Single(_followUps.Requests);
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task A_follow_up_answer_delivered_twice_leaves_the_run_unchanged_and_files_no_second_entry()
    {
        var surface = Surface();
        var run = await Start(surface, prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var answers = Answers(surface);
        var answer = Answer(run, "approve-follow-up", "Add the screenshot");

        await answers.HandleAnswerAsync(answer, Cancellation);
        var once = (await File(run)).ToJsonString();
        await answers.HandleAnswerAsync(answer, Cancellation);

        Assert.Equal(once, (await File(run)).ToJsonString());
        Assert.Single(_followUps.Filed);
    }

    [Fact]
    public async Task A_decision_the_desktop_recorded_after_the_question_wins_over_a_late_answer_and_files_nothing()
    {
        var surface = Surface();
        var run = await Start(surface, prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await Task.Delay(5, Cancellation);
        await surface.SetRunContextAsync(Worktree, run, approval: "approved", approvalNote: "Looks right.", cancellationToken: Cancellation);

        await Answers(surface).HandleAnswerAsync(Answer(run, "approve-follow-up", "Add the screenshot"), Cancellation);

        var approval = (await File(run))["approval"]!.AsObject();
        Assert.Equal("approved", approval["personalValidation"]!.GetValue<string>());
        Assert.Equal("Looks right.", approval["note"]!.GetValue<string>());
        Assert.Null(approval["followUpEntryId"]);
        Assert.Empty(_followUps.Requests);
    }

    [Fact]
    public async Task A_desktop_decision_taken_while_the_follow_up_is_filed_stands()
    {
        var surface = Surface();
        var run = await Start(surface, prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        // The run's gate is not held while Tasks files: the desktop can decide meanwhile.
        _followUps.WhileFiling = async () =>
        {
            await Task.Delay(5, timeout.Token);
            await surface.SetRunContextAsync(Worktree, run, approval: "rejected", approvalNote: "Not yet.", cancellationToken: timeout.Token);
        };

        await Answers(surface).HandleAnswerAsync(Answer(run, "approve-follow-up", "Add the screenshot"), timeout.Token);

        var approval = (await File(run))["approval"]!.AsObject();
        Assert.Equal("rejected", approval["personalValidation"]!.GetValue<string>());
        Assert.Equal("Not yet.", approval["note"]!.GetValue<string>());
        Assert.Null(approval["followUpEntryId"]);
    }

    [Fact]
    public async Task A_follow_up_whose_gated_entry_is_gone_records_the_approval_with_the_words_and_no_follow_up()
    {
        var surface = Surface();
        var run = await Start(surface, prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        _followUps.Answer = Error.NotFound("task.not_found", "No such entry.");

        await Answers(surface).HandleAnswerAsync(Answer(run, "approve-follow-up", "Add the screenshot"), Cancellation);

        var approval = (await File(run))["approval"]!.AsObject();
        Assert.Equal("approved", approval["personalValidation"]!.GetValue<string>());
        Assert.Equal("Add the screenshot", approval["note"]!.GetValue<string>());
        Assert.Null(approval["followUpEntryId"]);
    }

    [Fact]
    public async Task A_follow_up_the_store_could_not_file_throws_so_the_answer_is_delivered_again()
    {
        var surface = Surface();
        var run = await Start(surface, prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var answers = Answers(surface);
        var answer = Answer(run, "approve-follow-up", "Add the screenshot");
        _followUps.Fails = new IOException("database is locked");

        await Assert.ThrowsAsync<IOException>(() => answers.HandleAnswerAsync(answer, Cancellation));
        Assert.Null((await File(run))["approval"]!["personalValidation"]);

        _followUps.Fails = null;
        await answers.HandleAnswerAsync(answer, Cancellation);

        Assert.Equal(_followUps.Filed[answer.NotificationId].ToString("D"), (await File(run))["approval"]!["followUpEntryId"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_run_reads_back_with_its_decision_the_answer_chosen_and_the_follow_up()
    {
        var surface = Surface();
        var run = await Start(surface, prompt: $"/backlog-tools:run-plan-item entry `{GatedEntry}`:\n# Raise notifications");
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var answer = Answer(run, "approve-follow-up", "Add the screenshot");
        await Answers(surface).HandleAnswerAsync(answer, Cancellation);

        var read = await surface.GetRunAsync(Worktree, run, Cancellation);

        Assert.Equal(
            new DeliveryRunApproval("approved", "Add the screenshot", Noon, "approve-follow-up", _followUps.Filed[answer.NotificationId]),
            read!.Approval);
    }

    [Fact]
    public async Task A_decision_the_desktop_records_later_drops_the_answer_chosen_from_the_notification()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await Answers(surface).HandleAnswerAsync(Answer(run, "revise", "Split the migration."), Cancellation);

        await surface.SetRunContextAsync(Worktree, run, approval: "pending", cancellationToken: Cancellation);

        var approval = (await surface.GetRunAsync(Worktree, run, Cancellation))!.Approval!;
        Assert.Equal("pending", approval.Decision);
        Assert.Null(approval.Choice);
        Assert.Null(approval.FollowUpEntryId);
    }

    [Fact]
    public async Task A_replayed_answer_changes_nothing_and_the_next_gate_asks_again()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var answers = Answers(surface);
        var rejected = Answer(run, "revise", "Split the migration.");

        await answers.HandleAnswerAsync(rejected, Cancellation);
        await surface.SetRunContextAsync(Worktree, run, approval: "pending", cancellationToken: Cancellation);
        await answers.HandleAnswerAsync(rejected, Cancellation);

        Assert.Equal("pending", (await File(run))["approval"]!["personalValidation"]!.GetValue<string>());

        // Back at the gate after the revision: asked again, once.
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        Assert.Equal(2, _notifications.Published.Count);
    }

    [Fact]
    public async Task An_answer_for_a_run_that_is_gone_or_a_key_that_names_none_is_dropped()
    {
        var answers = Answers(Surface());

        await answers.HandleAnswerAsync(Answer("run-gone", "approve", null), Cancellation);
        await answers.HandleAnswerAsync(
            new NotificationAnswer(Guid.NewGuid(), new NotificationSource("sessions", "not-a-key"), Guid.NewGuid(), Guid.NewGuid(), ["approve"], null, Noon),
            Cancellation);

        Assert.Empty(_followUps.Requests);
    }

    [Fact]
    public async Task The_gate_moving_on_at_the_desktop_closes_the_unanswered_question()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        var (id, _) = Assert.Single(_notifications.Published);

        await surface.UpdateStageAsync(Worktree, run, Gate, "done", cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate + 1, "in_progress", cancellationToken: Cancellation);

        var closed = Assert.Single(_notifications.ClosedById);
        Assert.Equal(id, closed.Id);
        Assert.Equal("Validation decided at the desktop", closed.Reason);
    }

    [Theory]
    [InlineData("by: project-manager — project manager, under your queue approval (entry)", "Validation decided by the project manager")]
    [InlineData("by: stand-in, delegated — project-manager, queued entry", "Validation decided by the project manager")]
    [InlineData("by: stand-in — openai gpt-6", "Validation decided by the stand-in")]
    [InlineData("Looks right.", "Validation decided at the desktop")]
    public async Task The_question_closes_naming_who_decided(string note, string reason)
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        await surface.SetRunContextAsync(Worktree, run, approval: "approved", approvalNote: note, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "done", cancellationToken: Cancellation);

        Assert.Equal(reason, Assert.Single(_notifications.ClosedById).Reason);
    }

    [Fact]
    public async Task An_answered_question_is_not_closed_when_the_gate_moves_on()
    {
        var surface = Surface();
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);
        await Answers(surface).HandleAnswerAsync(Answer(run, "approve", null), Cancellation);

        await surface.UpdateStageAsync(Worktree, run, Gate, "done", cancellationToken: Cancellation);

        Assert.Empty(_notifications.ClosedById);
    }

    [Fact]
    public async Task The_stage_update_stands_when_asking_fails_or_no_notifications_are_composed()
    {
        _notifications.Fails = new InvalidOperationException("locked");
        var failing = Surface();
        var absent = new LocalDeliverySurfaceLifecycle(_home, "machine", "Workshop PC");
        var one = await Start(failing);
        var two = await Start(absent, skill: "flow-spec");

        var updated = await failing.UpdateStageAsync(Worktree, one, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation).OkAsync();
        await absent.UpdateStageAsync(Worktree, two, Gate, "in_progress", links: AppLink, cancellationToken: Cancellation);

        Assert.Equal("in_progress", updated.Status);
        Assert.Null((await File(one))["validationQuestion"]?["notificationId"]);
        Assert.Null((await File(two))["validationQuestion"]);
    }

    /// <summary>While the sequencer holds the gate for the project manager (local ADR
    /// 0094 §17), the report that carries the handoff asks the person nothing, and the attempt
    /// stays armed for when the hold ends.</summary>
    [Fact]
    public async Task A_gate_held_for_the_project_manager_asks_the_person_nothing_while_it_holds()
    {
        var sequencer = new HoldingSequencer { Until = Noon + TimeSpan.FromMinutes(5) };
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Still checking.", links: AppLink, cancellationToken: Cancellation);

        Assert.Empty(_notifications.Published);
        Assert.True((await File(run))["validationQuestion"]!["armed"]!.GetValue<bool>());
    }

    /// <summary>Only the gate's report reads the hold: every other stage reports as before.</summary>
    [Fact]
    public async Task Only_the_gates_report_reads_the_project_managers_hold()
    {
        var sequencer = new HoldingSequencer { Until = Noon + TimeSpan.FromMinutes(5) };
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);

        await surface.UpdateStageAsync(Worktree, run, 1, "in_progress", output: "Ready.", cancellationToken: Cancellation);

        Assert.Empty(sequencer.Asked);
    }

    [Fact]
    public async Task A_held_question_is_asked_once_with_its_handoff_when_the_hold_ends_undecided()
    {
        var sequencer = new HoldingSequencer { Until = Noon + TimeSpan.FromMinutes(5) };
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast and the badge.", links: AppLink, cancellationToken: Cancellation);

        sequencer.Until = null;
        await surface.AskHeldValidationAsync(Worktree, run, Cancellation);
        await surface.AskHeldValidationAsync(Worktree, run, Cancellation);

        var (id, draft) = Assert.Single(_notifications.Published);
        Assert.Equal("notifications:11 - Raise notifications · Approve or revise", draft.Title);
        Assert.EndsWith("## Handoff\n\nCheck the toast and the badge.\n", draft.BodyMarkdown, StringComparison.Ordinal);
        Assert.Equal(id.ToString("D"), (await File(run))["validationQuestion"]!["notificationId"]!.GetValue<string>());
    }

    /// <summary>A gate the project manager decided inside its hold is never put to the person.</summary>
    [Theory]
    [InlineData("approved")]
    [InlineData("rejected")]
    public async Task A_held_question_whose_approval_the_project_manager_decided_is_never_asked(string approval)
    {
        var sequencer = new HoldingSequencer { Until = Noon + TimeSpan.FromMinutes(5) };
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation);

        await surface.SetRunContextAsync(Worktree, run, approval: approval, approvalNote: "by: project-manager — project manager, under your queue approval (entry).", cancellationToken: Cancellation);
        sequencer.Until = null;
        await surface.AskHeldValidationAsync(Worktree, run, Cancellation);

        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task A_held_question_whose_gate_moved_on_is_never_asked()
    {
        var sequencer = new HoldingSequencer { Until = Noon + TimeSpan.FromMinutes(5) };
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation);

        await surface.UpdateStageAsync(Worktree, run, Gate, "done", cancellationToken: Cancellation);
        sequencer.Until = null;
        await surface.AskHeldValidationAsync(Worktree, run, Cancellation);

        Assert.Empty(_notifications.Published);
    }

    /// <summary>A held question whose publish failed stays held and says so, and the next ask
    /// publishes it.</summary>
    [Fact]
    public async Task A_held_question_whose_publish_failed_stays_held_and_is_asked_by_the_next_call()
    {
        var sequencer = new HoldingSequencer { Until = Noon + TimeSpan.FromMinutes(5) };
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation);
        sequencer.Until = null;

        _notifications.Fails = new HttpRequestException("The notification store could not be reached.");
        var failed = await surface.AskHeldValidationAsync(Worktree, run, Cancellation);
        _notifications.Fails = null;
        var asked = await surface.AskHeldValidationAsync(Worktree, run, Cancellation);

        Assert.Equal((false, true), (failed, asked));
        Assert.Single(_notifications.Published);
    }

    /// <summary>A question already asked is settled: there is nothing left to ask.</summary>
    [Fact]
    public async Task With_nothing_held_the_ask_is_settled()
    {
        var surface = Surface(clock: new FakeTimeProvider(Noon));
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation);

        Assert.True(await surface.AskHeldValidationAsync(Worktree, run, Cancellation));
    }

    /// <summary>The gate's report reads the hold, the hold is released before the report is
    /// written, and only then does the report hold its question back. The release found nothing to
    /// ask, so it is not settled, and the next look asks — on a later visit of the gate too, whose
    /// record still carries the earlier visit's question.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_report_in_flight_when_its_hold_is_released_is_asked_by_the_next_call(bool laterVisit)
    {
        var sequencer = new HoldingSequencer();
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);
        if (laterVisit)
        {
            await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "First attempt.", links: AppLink, cancellationToken: Cancellation);
            await surface.UpdateStageAsync(Worktree, run, Gate, "done", cancellationToken: Cancellation);
        }

        var before = _notifications.Published.Count;
        bool? released = null;
        sequencer.Until = Noon + TimeSpan.FromMinutes(5);
        sequencer.OnRead = async () => released = await surface.AskHeldValidationAsync(Worktree, run, Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation);

        Assert.False(released);
        Assert.Equal(before, _notifications.Published.Count);

        Assert.True(await surface.AskHeldValidationAsync(Worktree, run, Cancellation));
        Assert.Equal(before + 1, _notifications.Published.Count);
        Assert.EndsWith("## Handoff\n\nCheck the toast.\n", _notifications.Published[^1].Draft.BodyMarkdown, StringComparison.Ordinal);
    }

    /// <summary>A project manager's revise sends the run back; its next visit of the gate asks
    /// the person afresh once nothing holds it.</summary>
    [Fact]
    public async Task The_next_visit_after_a_held_attempt_asks_afresh()
    {
        var sequencer = new HoldingSequencer { Until = Noon + TimeSpan.FromMinutes(5) };
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "First attempt.", links: AppLink, cancellationToken: Cancellation);
        await surface.UpdateStageAsync(Worktree, run, Gate, "done", cancellationToken: Cancellation);

        sequencer.Until = null;
        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Second attempt.", links: AppLink, cancellationToken: Cancellation);

        Assert.EndsWith("## Handoff\n\nSecond attempt.\n", Assert.Single(_notifications.Published).Draft.BodyMarkdown, StringComparison.Ordinal);
    }

    /// <summary>A hold already over when the gate reports, or none, asks at once, as before.</summary>
    [Fact]
    public async Task A_hold_already_over_when_the_gate_reports_asks_at_once()
    {
        var sequencer = new HoldingSequencer { Until = Noon - TimeSpan.FromSeconds(1) };
        var surface = Surface(clock: new FakeTimeProvider(Noon), sequencer: sequencer);
        var run = await Start(surface);

        await surface.UpdateStageAsync(Worktree, run, Gate, "in_progress", output: "Check the toast.", links: AppLink, cancellationToken: Cancellation);
        await surface.AskHeldValidationAsync(Worktree, run, Cancellation);

        Assert.Single(_notifications.Published);
        Assert.Equal((Worktree, run), Assert.Single(sequencer.Asked));
    }

    public void Dispose() => _temp.Dispose();

    private LocalDeliverySurfaceLifecycle Surface(
        ISessionRepositoryResolver? repositories = null,
        ISessionPullRequestStates? pullRequests = null,
        TimeProvider? clock = null,
        IDeliveryRunChangeSignal? changes = null,
        IDeliveryRunSequencer? sequencer = null) =>
        new(_home, "machine", "Workshop PC", notifications: () => _notifications, repositories: repositories, pullRequests: () => pullRequests, clock: clock, changes: changes, sequencer: () => sequencer);

    private SessionValidationAnswers Answers(LocalDeliverySurfaceLifecycle surface) =>
        new(surface, followUps: _followUps);

    private static async Task<string> Start(LocalDeliverySurfaceLifecycle surface, string? repository = null, string skill = "flow-code", string? prompt = null, string title = "notifications:11 - Raise notifications", string[]? stages = null)
    {
        var run = (await surface.StartRunAsync(Worktree, skill, title, stages ?? Stages, repository: repository, cancellationToken: Cancellation).OkAsync()).RunId;

        if (prompt is not null) await surface.RecordPromptAsync(Worktree, run, prompt, cancellationToken: Cancellation);

        return run;
    }

    private async Task<JsonObject> File(string runId) =>
        (await new DeliveryRunStore(_home).ReadAsync(Worktree, runId, Cancellation))!;

    private NotificationAnswer Answer(string runId, string? choice, string? text)
    {
        var asked = _notifications.Published.LastOrDefault();
        var id = asked.Draft is null ? Guid.NewGuid() : asked.Id;

        return new NotificationAnswer(
            id,
            new NotificationSource("sessions", SessionNotificationSubjects.ValidationSourceKey(runId, Worktree)),
            Guid.NewGuid(),
            Guid.NewGuid(),
            choice is null ? [] : [choice],
            text,
            Noon);
    }

    /// <summary>GitHub at its boundary: every pull request reads in one state, or the read
    /// fails.</summary>
    private sealed class FixedPullRequestState(SessionPullRequestState? state) : ISessionPullRequestStates
    {
        public List<(string Repository, int Number)> Asked { get; } = [];

        public Exception? Fails { get; init; }

        public Task<SessionPullRequestState?> StateAsync(string repository, int number, CancellationToken cancellationToken = default)
        {
            Asked.Add((repository, number));

            return Fails is { } failure ? Task.FromException<SessionPullRequestState?>(failure) : Task.FromResult(state);
        }

        public Dictionary<(string Repository, int Number), SessionPullRequestSize> Sizes { get; } = [];

        public Task<SessionPullRequestSize?> SizeAsync(string repository, int number, CancellationToken cancellationToken = default) =>
            Task.FromResult(Sizes.GetValueOrDefault((repository, number)));
    }

    /// <summary>GitHub at its boundary, slow: every read answers <see cref="State"/> at once,
    /// or — while <see cref="Hang"/> — waits until the test answers it, whatever the token
    /// says, the way a reader that ignores cancellation would.</summary>
    private sealed class HeldPullRequestStates : ISessionPullRequestStates
    {
        private readonly List<TaskCompletionSource<SessionPullRequestState?>> _calls = [];
        private readonly Lock _gate = new();

        public SessionPullRequestState? State { get; set; }

        public bool Hang { get; init; }

        public SemaphoreSlim Entered { get; } = new(0);

        public IReadOnlyList<TaskCompletionSource<SessionPullRequestState?>> Calls
        {
            get
            {
                lock (_gate) return [.. _calls];
            }
        }

        public Task<SessionPullRequestState?> StateAsync(string repository, int number, CancellationToken cancellationToken = default)
        {
            var call = new TaskCompletionSource<SessionPullRequestState?>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate) _calls.Add(call);
            if (!Hang) call.SetResult(State);
            Entered.Release();

            return call.Task;
        }
    }

    /// <summary>The Factory's sequencer at its boundary: every run's gate is held until
    /// <see cref="Until"/>, or by nothing; it never sequences a start here.</summary>
    private sealed class HoldingSequencer : IDeliveryRunSequencer
    {
        public DateTimeOffset? Until { get; set; }

        public List<(string Worktree, string RunId)> Asked { get; } = [];

        public Task<DeliveryRunSequenced?> StartAsync(string worktree, string runId, string? repository, string skillId, string configuration, string? version, Guid? entryId, string? level, CancellationToken cancellationToken = default) =>
            Task.FromResult<DeliveryRunSequenced?>(null);

        /// <summary>Runs once the hold is read and before the caller has it.</summary>
        public Func<Task>? OnRead { get; set; }

        public async Task<DateTimeOffset?> ProjectManagerHoldAsync(string worktree, string runId, CancellationToken cancellationToken = default)
        {
            Asked.Add((worktree, runId));
            var read = Until;
            if (OnRead is { } then) await then();
            return read;
        }
    }

    /// <summary>The repository port at its boundary: every folder lies in one repository, or
    /// in none.</summary>
    private sealed class FixedRepository(string? repository) : ISessionRepositoryResolver
    {
        public string? RepositoryOf(string workingFolder) => repository;
    }

    /// <summary>
    /// The Tasks port at its boundary, answering as its contract says: idempotent on the
    /// notification id, a set failure when told to, and a throw for a store that cannot be
    /// reached.
    /// </summary>
    private sealed class FakeTaskFollowUps : ITaskFollowUps
    {
        private readonly List<TaskFollowUpRequest> _requests = [];

        public IReadOnlyList<TaskFollowUpRequest> Requests => _requests;

        public Dictionary<Guid, Guid> Filed { get; } = [];

        public Error? Answer { get; set; }

        public Exception? Fails { get; set; }

        public Func<Task>? WhileFiling { get; set; }

        public async Task<Result<Guid>> FileAfterAsync(TaskFollowUpRequest request, CancellationToken cancellationToken = default)
        {
            _requests.Add(request);

            if (WhileFiling is { } meanwhile) await meanwhile().ConfigureAwait(false);
            if (Fails is { } failure) throw failure;
            if (Answer is { } error) return error;

            if (!Filed.TryGetValue(request.NotificationId, out var id))
            {
                id = Guid.NewGuid();
                Filed[request.NotificationId] = id;
            }

            return id;
        }
    }
}
