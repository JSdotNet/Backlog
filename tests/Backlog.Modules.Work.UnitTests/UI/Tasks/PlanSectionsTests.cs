using Backlog.Modules.Work.UI.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.UI.Components.Goals;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The Plans view's main column with a plan selected (local ADR 0097 §13;
/// <c>.devbook/domain/work/requirements.task.md#requirement-the-selected-plan-reads-as-now-next-and-later</c>):
/// the selected plan's entries grouped into Now, Next and Later, Later's unlock and done
/// lines, and nothing else — the other plans and Unplanned stay on the rail; a plan task
/// row's settled Done badge, latest pull request and check-off box (local ADR 0097 §13).
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class PlanSectionsTests
{
    private const string Backlog = "JSdotNet/Backlog";

    private static async Task<TasksPaneHost> HostAsync()
    {
        var host = await TasksPaneHost.CreateAsync(Backlog);

        // +zta: one done, two in a session, two ready, three waiting — #20 on two
        // entries not themselves waiting, #21 on #20, #22 a draft.
        await host.WriteEntryAsync("# 13 - Seed the keys +zta\n`prompt` `!done` `completed:2026-09-22` `effort:3`\n");
        var tokens = await host.WriteEntryAsync("# 14 - Issue device-bound tokens +zta\n`prompt` `!in-progress` `effort:8`\n");
        var rotate = await host.WriteEntryAsync("# 15 - Rotate sync keys +zta\n`prompt` `!in-progress` `effort:5`\n");
        var revoke = await host.WriteEntryAsync("# 17 - Revoke a device +zta\n`prompt` `!ready` `effort:5`\n");
        await host.WriteEntryAsync("# 18 - Audit log for token use +zta\n`prompt` `!ready` `effort:3`\n");
        var signOut = await host.WriteEntryAsync($"# 20 - Sign out a revoked device +zta\n`prompt` `!ready` `after:{tokens.Id}` `after:{revoke.Id}` `effort:2`\n");
        await host.WriteEntryAsync($"# 21 - Report revoked devices +zta\n`prompt` `!ready` `after:{signOut.Id}` `effort:1`\n");
        await host.WriteEntryAsync("# 22 - Sketch the recovery flow +zta\n`prompt` `!draft`\n");
        // +beta: queued; +gamma: two ready, one waiting.
        await host.WriteEntryAsync("# Plan it +beta\n`task` `!ready`\n");
        var first = await host.WriteEntryAsync("# First +gamma\n`prompt` `!ready`\n");
        await host.WriteEntryAsync("# Second +gamma\n`prompt` `!ready`\n");
        await host.WriteEntryAsync($"# Third +gamma\n`prompt` `!ready` `after:{first.Id}`\n");
        // Unplanned: five open, one done.
        foreach (var title in new[] { "Write the runbook", "Renew the certificate", "Tidy the inbox", "Book the venue", "Call the bank" })
        {
            await host.WriteEntryAsync($"# {title}\n`task` `!ready`\n");
        }

        await host.WriteEntryAsync("# Filed it\n`task` `!done` `completed:2026-09-20`\n");

        tokens.SessionLinks = [new EntrySessionLink(Backlog, "zta-14-session")];
        rotate.SessionLinks = [new EntrySessionLink(Backlog, "zta-15-session")];
        await host.State.SelectAsync(null);

        var queue = new TasksPlanSessionRequestTests.FakePlanTagSessionRequests();
        queue.Open["beta"] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, DateTimeOffset.UnixEpoch, QueuePosition: 0);
        host.Context.Services.AddSingleton<IPlanTagSessionRequests>(queue);
        host.Context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DateTimeOffset.UtcNow));

        return host;
    }

    private static IRenderedComponent<TasksPane> RenderPlans(TasksPaneHost host, Action<string>? openedSession = null) =>
        host.Context.Render<TasksPane>(parameters => parameters
            .Add(pane => pane.GroupsByPlan, true)
            .Add(pane => pane.OnOpenSession, id => openedSession?.Invoke(id)));

    private static string Text(AngleSharp.Dom.IElement element) => element.TextContent.Trim();

    private static IRenderedComponent<TasksPane> SelectZta(IRenderedComponent<TasksPane> pane)
    {
        pane.Find("[data-testid='plan-rail-plan'][data-plan='zta']").Click();
        pane.WaitForAssertion(() => pane.Find("[data-testid='plan-expanded']"));

        return pane;
    }

    private static IReadOnlyList<string> Titles(IRenderedComponent<TasksPane> pane, string section) =>
        [.. pane.FindAll($"[data-testid='{section}'] [data-testid='plan-section-row'] .plan-sections__row-title").Select(Text)];

    [Fact]
    public async Task With_no_plan_selected_the_list_stays_one_list()
    {
        using var host = await HostAsync();
        var pane = RenderPlans(host);

        Assert.Empty(pane.FindAll("[data-testid='plan-sections']"));
        Assert.NotNull(pane.Find("[data-testid='entry-list']"));
    }

    [Fact]
    public async Task The_selected_plan_groups_its_entries_into_Now_Next_and_Later()
    {
        using var host = await HostAsync();
        var pane = SelectZta(RenderPlans(host));

        Assert.Empty(pane.FindAll("[data-testid='entry-list']"));
        Assert.Equal(["14 - Issue device-bound tokens +zta", "15 - Rotate sync keys +zta"], Titles(pane, "plan-section-now"));
        Assert.Equal(["17 - Revoke a device +zta", "18 - Audit log for token use +zta"], Titles(pane, "plan-section-next"));
        Assert.Equal(["prompt · 5 pt", "prompt · 3 pt"], pane.FindAll("[data-testid='plan-section-next'] [data-testid='plan-section-row-meta']").Select(Text));
        Assert.Equal(["Ready", "Ready"], pane.FindAll("[data-testid='plan-section-next'] [data-testid='plan-section-row-state']").Select(Text));

        // Later's waiting entries read open, by wave; its done list is shut.
        Assert.Equal("3 waiting — next to unlock: #20 when #14 and #17 land", Text(pane.Find("[data-testid='plan-later-waiting']")));
        Assert.Equal("true", pane.Find("[data-testid='plan-later-waiting']").GetAttribute("aria-expanded"));
        Assert.Equal(
            ["Wave 1 · 1 waiting", "Wave 2 · 1 waiting · 2 pts", "Wave 3 · 1 waiting · 1 pt"],
            pane.FindAll("[data-testid='plan-later-wave-heading']").Select(Text));
        Assert.Equal(
            ["22 - Sketch the recovery flow +zta", "20 - Sign out a revoked device +zta", "21 - Report revoked devices +zta"],
            Titles(pane, "plan-section-later"));
        Assert.Equal(
            ["prompt", "prompt · 2 pt · after #14, #17", "prompt · 1 pt · after #20"],
            pane.FindAll("[data-testid='plan-section-later'] [data-testid='plan-section-row-meta']").Select(Text));
        Assert.Empty(pane.FindAll("[data-testid='plan-section-later'] [data-testid='plan-section-row'][data-section='Done']"));
        Assert.Equal("1 done", Text(pane.Find("[data-testid='plan-later-done']")));
    }

    [Fact]
    public async Task The_heading_carries_the_name_progress_points_left_and_branch()
    {
        using var host = await HostAsync();
        var pane = SelectZta(RenderPlans(host));

        Assert.Equal("zta", Text(pane.Find("[data-testid='plan-expanded-name']")));
        Assert.Equal("1 of 8 · 24 pts left", Text(pane.Find("[data-testid='plan-expanded-progress']")));
        Assert.Equal("plan/zta", Text(pane.Find("[data-testid='plan-expanded-branch']")));
        Assert.Empty(pane.FindAll("[data-testid='plan-expanded-run']"));
        Assert.NotNull(pane.Find("[data-testid='plan-expanded-copy-button']"));

        var bar = pane.Find("[data-testid='plan-expanded-bar']");
        Assert.Contains("width: 13%", bar.QuerySelector(".plan-sections__bar-done")!.GetAttribute("style"));
        Assert.Contains("width: 25%", bar.QuerySelector(".plan-sections__bar-now")!.GetAttribute("style"));
        Assert.Contains("width: 25%", bar.QuerySelector(".plan-sections__bar-next")!.GetAttribute("style"));
    }

    [Theory]
    [InlineData(EntrySessionRequestState.Claimed, "Plan session running · unattended")]
    [InlineData(EntrySessionRequestState.Started, "Plan session running · unattended")]
    [InlineData(EntrySessionRequestState.Requested, "Queued")]
    public async Task The_heading_says_whether_the_plan_s_session_runs_or_waits(EntrySessionRequestState state, string expected)
    {
        using var host = await HostAsync();
        var queue = (TasksPlanSessionRequestTests.FakePlanTagSessionRequests)host.Context.Services.GetRequiredService<IPlanTagSessionRequests>();
        queue.Open["zta"] = new EntrySessionRequest(Guid.NewGuid(), state, Backlog, DateTimeOffset.UnixEpoch, QueuePosition: 1);

        var pane = SelectZta(RenderPlans(host));

        pane.WaitForAssertion(() => Assert.Equal(expected, Text(pane.Find("[data-testid='plan-expanded-run']"))));
    }

    [Fact]
    public async Task Roadmap_in_the_heading_opens_the_plan_on_the_Roadmap()
    {
        using var host = await HostAsync();
        var opened = new List<string>();
        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(component => component.GroupsByPlan, true)
            .Add(component => component.OnOpenRoadmap, name => opened.Add(name)));
        SelectZta(pane);

        pane.Find("[data-testid='plan-expanded-roadmap']").Click();

        Assert.Equal(["zta"], opened);
    }

    [Fact]
    public async Task A_Now_row_opens_its_session()
    {
        using var host = await HostAsync();
        var opened = new List<string>();
        var pane = SelectZta(RenderPlans(host, opened.Add));

        pane.FindAll("[data-testid='plan-section-now'] [data-testid='plan-section-row-session']")[0].Click();

        Assert.Equal(["zta-14-session"], opened);
    }

    [Fact]
    public async Task The_unlock_line_folds_the_waves_and_the_done_line_opens_its_list()
    {
        using var host = await HostAsync();
        var pane = SelectZta(RenderPlans(host));

        pane.Find("[data-testid='plan-later-waiting']").Click();

        pane.WaitForAssertion(() => Assert.Empty(Titles(pane, "plan-section-later")));
        Assert.Equal("false", pane.Find("[data-testid='plan-later-waiting']").GetAttribute("aria-expanded"));

        pane.Find("[data-testid='plan-later-done']").Click();

        pane.WaitForAssertion(() => Assert.Equal(["13 - Seed the keys +zta"], Titles(pane, "plan-section-later")));

        pane.Find("[data-testid='plan-later-waiting']").Click();

        pane.WaitForAssertion(() => Assert.Equal(4, Titles(pane, "plan-section-later").Count));
    }

    [Fact]
    public async Task The_rail_counts_ready_the_way_Next_does_leaving_out_the_entries_still_waiting()
    {
        using var host = await HostAsync();
        var pane = RenderPlans(host);

        pane.WaitForAssertion(() =>
        {
            string? State(string name) =>
                pane.Find($"[data-testid='plan-rail-plan'][data-plan='{name}']").GetAttribute("aria-label");

            // +zta has four entries marked ready, but #20 and #21 wait on open work:
            // Next reads #17 and #18 alone. +gamma's Third waits on First.
            Assert.EndsWith("2 to queue", State("zta"), StringComparison.Ordinal);
            Assert.EndsWith("2 to queue", State("gamma"), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task The_selected_plan_stands_alone_and_the_rail_still_lists_the_other_plans_and_Without_plan()
    {
        using var host = await HostAsync();
        var pane = SelectZta(RenderPlans(host));

        Assert.Equal(["plan-expanded"], pane.FindAll("[data-testid='plan-sections'] > *").Select(child => child.GetAttribute("data-testid")));
        Assert.DoesNotContain(pane.FindAll(".plan-sections__row-title").Select(Text), title => title.Contains("gamma", StringComparison.Ordinal) || title == "Write the runbook");

        Assert.NotNull(pane.Find("[data-testid='plan-rail-plan'][data-plan='gamma']"));
        Assert.NotNull(pane.Find("[data-testid='plan-rail-without-plan']"));
    }

    [Fact]
    public async Task Select_new_plan_from_Without_plan_turns_selection_on_over_the_unplanned_entries()
    {
        using var host = await HostAsync();
        var pane = RenderPlans(host);
        pane.Find("[data-testid='plan-rail-without-plan']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Contains(host.State.FilteredRows, row => row.PreviewTitle == "Write the runbook");
            Assert.DoesNotContain(host.State.FilteredRows, row => PlanEntryState.PlanTagOf(row) is not null);
        });
        Assert.False(host.State.SelectionMode);

        pane.Find("[data-testid='flat-select-new-plan']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.True(host.State.SelectionMode);
            Assert.Empty(pane.FindAll("[data-testid='flat-select-new-plan']"));
        });
        Assert.DoesNotContain(host.State.FilteredRows, row => PlanEntryState.PlanTagOf(row) is not null);
    }

    [Fact]
    public async Task A_plan_row_wears_the_list_rows_status_pill_in_its_queue_states_colour()
    {
        using var host = await HostAsync();
        var pane = SelectZta(RenderPlans(host));

        pane.Find("[data-testid='plan-later-done']").Click();

        pane.WaitForAssertion(() =>
        {
            var done = pane.Find("[data-testid='plan-section-later'] [data-section='Done'] [data-testid='plan-section-row-state']");
            Assert.Equal("Done", Text(done));
            Assert.Contains("badge--status-done", done.ClassList);
        });

        Assert.All(
            pane.FindAll("[data-testid='plan-section-next'] [data-testid='plan-section-row-state']"),
            ready => Assert.Contains("badge--status-ready", ready.ClassList));
    }

    [Fact]
    public async Task A_plan_row_shows_its_latest_pull_request_and_the_rest_as_a_count_beside_the_row_button()
    {
        using var host = await HostAsync();
        var revoke = host.State.Rows.Single(row => row.PreviewTitle.StartsWith("17 - ", StringComparison.Ordinal));
        revoke.PullRequestLinks =
        [
            new EntryPullRequestLink(Backlog, 2150),
            new EntryPullRequestLink(Backlog, 2155),
            new EntryPullRequestLink(Backlog, 2158),
        ];
        revoke.PullRequestStates = new Dictionary<EntryPullRequestLink, LinkedPullRequestState>
        {
            [revoke.PullRequestLinks[0]] = LinkedPullRequestState.Merged,
            [revoke.PullRequestLinks[2]] = LinkedPullRequestState.Open,
        };

        var pane = SelectZta(RenderPlans(host));

        var rows = pane.FindAll("[data-testid='plan-section-next'] [data-testid='plan-section-row']");
        var linked = rows.Single(row => row.QuerySelector("[data-testid='plan-row-pull-request']") is not null);
        var pr = Assert.Single(linked.QuerySelectorAll("[data-testid='plan-row-pull-request']"));
        Assert.Equal("https://github.com/JSdotNet/Backlog/pull/2158", pr.GetAttribute("href"));
        var more = linked.QuerySelector("[data-testid='plan-row-work-more']")!;
        Assert.Equal("+2", Text(more));
        Assert.Equal("#2155, #2150 merged", more.GetAttribute("title"));

        // Its state is the badge's own tone, its word inside the badge — no chip beside it.
        Assert.Equal("Open", Text(pr.QuerySelector("[data-testid='plan-row-pull-request-state']")!));
        Assert.Contains("integration-link--state-open", pr.ClassName, StringComparison.Ordinal);
        Assert.Empty(linked.QuerySelectorAll(".badge--integration"));

        // Every row keeps the pull request column's room, so the Done badges line up.
        Assert.All(rows, row => Assert.NotNull(row.QuerySelector(":scope > .plan-sections__work")));

        // Beside the row button, never inside it.
        Assert.Null(linked.QuerySelector("[data-testid='plan-section-row-open'] [data-testid='plan-row-pull-request']"));

        // The other rows, the heading and the rail show none.
        Assert.Single(pane.FindAll("[data-testid='plan-row-pull-request']"));
        Assert.Empty(pane.FindAll("[data-testid='plan-expanded'] header [data-testid$='pull-request']"));
        Assert.Empty(pane.FindAll("[data-testid='plan-rail'] [data-testid$='pull-request']"));
    }

    [Fact]
    public async Task The_heading_shows_the_plan_branchs_own_pull_request_with_its_state_and_checks()
    {
        using var host = await HostAsync();
        var revoke = host.State.Rows.Single(row => row.PreviewTitle.StartsWith("17 - ", StringComparison.Ordinal));
        revoke.PullRequestLinks = [new EntryPullRequestLink(Backlog, 2158)];
        var branches = new FakeBranchPullRequests();
        branches.Found["plan/zta"] = new BranchPullRequest(
            new LinkedPullRequestKey(Backlog, 2219),
            new LinkedPullRequest(LinkedPullRequestState.Draft) { Checks = LinkedPullRequestChecks.Failing });
        host.Context.Services.AddSingleton<IBranchPullRequests>(branches);

        var pane = SelectZta(RenderPlans(host));

        pane.WaitForAssertion(() =>
        {
            var heading = pane.Find("[data-testid='plan-expanded'] header");
            var pr = heading.QuerySelector("[data-testid='plan-expanded-pull-request']")!;
            Assert.NotNull(pr);
            Assert.Equal("https://github.com/JSdotNet/Backlog/pull/2219", pr.GetAttribute("href"));
            Assert.Contains("#2219", Text(pr));
            Assert.Equal("Draft", Text(pr.QuerySelector("[data-testid='plan-expanded-pull-request-state']")!));
            Assert.Contains("integration-link--state-draft", pr.ClassName, StringComparison.Ordinal);
            Assert.NotNull(heading.QuerySelector("[data-testid='plan-expanded-pull-request-checks']"));
        });

        // Beside the branch, and asked in the repository the plan's entries link.
        var line = pane.Find("[data-testid='plan-expanded'] .plan-sections__title-line");
        var testIds = line.Children.Select(child => child.GetAttribute("data-testid")).ToList();
        Assert.Equal(testIds.IndexOf("plan-expanded-branch") + 1, testIds.IndexOf("plan-expanded-pull-request-work"));
        var asked = Assert.Single(branches.Asked);
        Assert.Equal("plan/zta", asked.Branch);
        Assert.Equal([Backlog], asked.Repositories!);
    }

    [Fact]
    public async Task The_heading_shows_no_pull_request_when_the_plan_branch_has_none()
    {
        using var host = await HostAsync();
        var branches = new FakeBranchPullRequests();
        host.Context.Services.AddSingleton<IBranchPullRequests>(branches);

        var pane = SelectZta(RenderPlans(host));

        pane.WaitForAssertion(() => Assert.Single(branches.Asked));
        Assert.Null(branches.Asked[0].Repositories);
        Assert.Empty(pane.FindAll("[data-testid='plan-expanded-pull-request']"));
        Assert.Empty(pane.FindAll("[data-testid='plan-expanded-pull-request-work']"));
    }

    [Fact]
    public async Task A_merge_heard_anywhere_redraws_the_heading_with_the_new_state()
    {
        using var host = await HostAsync();
        var branches = new FakeBranchPullRequests();
        branches.Found["plan/zta"] = Found(2219, LinkedPullRequestState.Open);
        host.Context.Services.AddSingleton<IBranchPullRequests>(branches);
        var pane = SelectZta(RenderPlans(host));
        pane.WaitForAssertion(() => Assert.Equal("Open", Text(pane.Find("[data-testid='plan-expanded-pull-request-state']"))));

        branches.Found["plan/zta"] = Found(2219, LinkedPullRequestState.Merged);
        branches.RaiseChanged();

        pane.WaitForAssertion(() => Assert.Equal("Merged", Text(pane.Find("[data-testid='plan-expanded-pull-request-state']"))));
        // A merged one says nothing about its checks.
        Assert.Empty(pane.FindAll("[data-testid='plan-expanded-pull-request-checks']"));
    }

    [Fact]
    public async Task A_plan_pull_request_outside_the_linked_repositories_is_still_found()
    {
        using var host = await HostAsync();
        var revoke = host.State.Rows.Single(row => row.PreviewTitle.StartsWith("17 - ", StringComparison.Ordinal));
        revoke.PullRequestLinks = [new EntryPullRequestLink("JSdotNet/Other", 12)];
        var branches = new FakeBranchPullRequests { OnlyEverywhere = true };
        branches.Found["plan/zta"] = Found(2219, LinkedPullRequestState.Open);
        host.Context.Services.AddSingleton<IBranchPullRequests>(branches);

        var pane = SelectZta(RenderPlans(host));

        pane.WaitForAssertion(() => pane.Find("[data-testid='plan-expanded-pull-request']"));
        Assert.Equal([["JSdotNet/Other"], null], branches.Asked.Select(asked => asked.Repositories?.ToArray()));
    }

    [Fact]
    public async Task Switching_plans_shows_each_plans_own_pull_request_and_none_for_one_without()
    {
        using var host = await HostAsync();
        var branches = new FakeBranchPullRequests();
        branches.Found["plan/zta"] = Found(2219, LinkedPullRequestState.Open);
        host.Context.Services.AddSingleton<IBranchPullRequests>(branches);
        var pane = SelectZta(RenderPlans(host));
        pane.WaitForAssertion(() => pane.Find("[data-testid='plan-expanded-pull-request']"));

        pane.Find("[data-testid='plan-rail-plan'][data-plan='gamma']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("gamma", pane.Find("[data-testid='plan-expanded']").GetAttribute("data-plan"));
            Assert.Contains(branches.Asked, asked => asked.Branch == "plan/gamma");
            Assert.Empty(pane.FindAll("[data-testid='plan-expanded-pull-request']"));
        });

        SelectZta(pane);

        pane.WaitForAssertion(() => Assert.Contains("#2219", Text(pane.Find("[data-testid='plan-expanded-pull-request']"))));
        Assert.Equal(2, branches.Asked.Count(asked => asked.Branch == "plan/zta"));
    }

    private static BranchPullRequest Found(int number, LinkedPullRequestState state) =>
        new(new LinkedPullRequestKey(Backlog, number), new LinkedPullRequest(state) { Checks = LinkedPullRequestChecks.Passing });

    private sealed class FakeBranchPullRequests : IBranchPullRequests
    {
        public Dictionary<string, BranchPullRequest> Found { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<(string Branch, IReadOnlyCollection<string>? Repositories)> Asked { get; } = [];

        /// <summary>Answers only an ask over every repository, as a plan pull request in a
        /// repository no entry links is found.</summary>
        public bool OnlyEverywhere { get; init; }

        public event Action? Changed;

        public void RaiseChanged() => Changed?.Invoke();

        public Task<BranchPullRequest?> OfHeadBranchAsync(string headBranch, IReadOnlyCollection<string>? repositories = null, CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.Add((headBranch, repositories));
            return Task.FromResult(OnlyEverywhere && repositories is not null ? null : Found.GetValueOrDefault(headBranch));
        }
    }

    [Fact]
    public async Task Ticking_a_plan_row_finishes_it_without_opening_it()
    {
        using var host = await HostAsync();
        var pane = SelectZta(RenderPlans(host));
        var revoke = host.State.Rows.Single(row => row.PreviewTitle.StartsWith("17 - ", StringComparison.Ordinal));

        var check = pane.Find($"[data-testid='plan-section-next'] [data-testid='plan-section-row']:has([data-task-id='{revoke.TaskId}']) [data-testid='plan-section-row-check']");
        Assert.Equal("checkbox", check.GetAttribute("role"));
        Assert.Equal("false", check.GetAttribute("aria-checked"));
        Assert.Equal("Complete 17 - Revoke a device +zta", check.GetAttribute("aria-label"));

        check.Click();

        pane.WaitForAssertion(() => Assert.True(host.State.Rows.Single(row => row.TaskId == revoke.TaskId).IsPreviewCompleted));
        Assert.Null(host.State.SelectedRow);
    }

    [Theory]
    [InlineData("13 - ")]
    [InlineData("12 - ")]
    public async Task Unticking_a_finished_plan_row_reopens_it_without_opening_it(string number)
    {
        // #13 was ticked off on a day; #12 only reads Done — its status moved there when
        // its pull request merged, with no completion date.
        using var host = await HostAsync();
        await host.WriteEntryAsync("# 12 - Ship the key store +zta\n`prompt` `!done`\n");
        await host.State.SelectAsync(null);
        EntryRow Entry() => host.State.Rows.Single(row => row.PreviewTitle.StartsWith(number, StringComparison.Ordinal));
        var pane = SelectZta(RenderPlans(host));
        pane.Find("[data-testid='plan-later-done']").Click();

        string Check() => $"[data-testid='plan-section-later'] [data-testid='plan-section-row']:has([data-task-id='{Entry().TaskId}']) [data-testid='plan-section-row-check']";
        pane.WaitForAssertion(() => Assert.Equal("true", pane.Find(Check()).GetAttribute("aria-checked")));

        pane.Find(Check()).Click();

        pane.WaitForAssertion(() =>
        {
            Assert.False(Entry().IsPreviewFinished);
            Assert.NotEqual(EntryStatus.Done, Entry().PreviewStatus);
        });
        Assert.Null(host.State.SelectedRow);
    }

    [Fact]
    public async Task A_test_waiting_on_an_open_entry_reads_under_Later_not_Next()
    {
        using var host = await TasksPaneHost.CreateAsync(Backlog);
        var revoke = await host.WriteEntryAsync("# 4 - Revoke a device +zta\n`prompt` `!ready` `effort:3`\n");
        await host.WriteEntryAsync($"# 5 - Sign in on a revoked device +zta\n`test` `!ready` `after:{revoke.Id}`\n");
        await host.WriteEntryAsync("# 6 - Check the audit log +zta\n`task` `!ready`\n");
        await host.State.SelectAsync(null);
        host.Context.Services.AddSingleton<IPlanTagSessionRequests>(new TasksPlanSessionRequestTests.FakePlanTagSessionRequests());
        host.Context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DateTimeOffset.UtcNow));
        var pane = SelectZta(RenderPlans(host));

        Assert.Equal(["4 - Revoke a device +zta", "6 - Check the audit log +zta"], Titles(pane, "plan-section-next"));
        Assert.Equal("1 waiting — next to unlock: #5 when #4 lands", Text(pane.Find("[data-testid='plan-later-waiting']")));

        Assert.Equal(["5 - Sign in on a revoked device +zta"], Titles(pane, "plan-section-later"));
        Assert.Equal(["Left for you"], pane.FindAll("[data-testid='plan-section-later'] [data-testid='plan-section-row-state']").Select(Text));
    }

    [Theory]
    [InlineData(false, PlanSection.Next)]
    [InlineData(true, PlanSection.Waiting)]
    public void A_ready_test_left_for_you_reads_under_Next_only_while_it_waits_on_nothing(bool waits, PlanSection expected)
    {
        var row = new EntryRow { Id = Guid.NewGuid(), RawText = "# Check it\n`test` `!ready` `+p`\n" };

        Assert.Equal(expected, PlanSections.SectionOf(row, new PlanEntryState(PlanEntryQueueState.LeftForYou, WaitsOnOpen: waits)));
    }

    // --- The unlock line, pure -------------------------------------------------

    private static PlanSectionEntry Entry(string title, PlanSection section, Guid? id = null) =>
        new(new EntryRow { Id = id ?? Guid.NewGuid(), RawText = $"# {title}\n`prompt` `+p`\n" }, new PlanEntryState(PlanEntryQueueState.Ready), section, PlanSections.NumberOf(title));

    [Fact]
    public void The_unlock_line_names_only_waiting_entries_one_landing_away()
    {
        var a = Entry("14 - A", PlanSection.Now);
        var b = Entry("15 - B", PlanSection.Next);
        var c = Entry("16 - C", PlanSection.Done);
        var one = Entry("20 - One", PlanSection.Waiting);
        var two = Entry("21 - Two", PlanSection.Waiting);
        var deep = Entry("22 - Deep", PlanSection.Waiting);
        var draft = Entry("23 - Draft", PlanSection.Waiting);
        var deps = new Dictionary<EntryRow, IReadOnlyList<string>>
        {
            [one.Row] = [a.Row.TaskId, b.Row.TaskId, c.Row.TaskId],
            [two.Row] = [b.Row.TaskId],
            [deep.Row] = [one.Row.TaskId],
        };

        var line = PlanSections.UnlockLine([a, b, c, one, two, deep, draft], row => deps.GetValueOrDefault(row) ?? []);

        Assert.Equal("4 waiting — next to unlock: #20 when #14 and #15 land, #21 when #15 lands", line);
    }

    // --- Which repository an entry is for, pure --------------------------------

    private static PlanSectionEntry InRepositories(string title, params string[] repositories) =>
        new(
            new EntryRow { Id = Guid.NewGuid(), RawText = $"# {title}\n`prompt` `+p`{string.Concat(repositories.Select(repo => $" `repo:{repo}`"))}\n" },
            new PlanEntryState(PlanEntryQueueState.Ready),
            PlanSection.Next,
            PlanSections.NumberOf(title));

    [Fact]
    public void A_plan_across_repositories_names_each_entrys_repository_by_its_alias_or_short_name()
    {
        var app = InRepositories("1 - App", "acme/app");
        var site = InRepositories("2 - Site", "acme/site");
        var both = InRepositories("3 - Both", "acme/app", "acme/site");
        var none = InRepositories("4 - None");

        var labels = PlanSections.RepositoryLabels([app, site, both, none], repo => repo == "acme/app" ? "app-alias" : null);

        Assert.Equal("app-alias", labels[app.Row.TaskId]);
        Assert.Equal("site", labels[site.Row.TaskId]);
        Assert.Equal("app-alias, site", labels[both.Row.TaskId]);
        Assert.False(labels.ContainsKey(none.Row.TaskId));
    }

    [Fact]
    public void A_plan_in_one_repository_names_none()
    {
        var labels = PlanSections.RepositoryLabels(
            [InRepositories("1 - A", "acme/app"), InRepositories("2 - B", "acme/app"), InRepositories("3 - C")],
            _ => null);

        Assert.Empty(labels);
    }

    [Fact]
    public void Two_repositories_sharing_a_name_still_count_as_two()
    {
        var mine = InRepositories("1 - Mine", "acme/app");
        var theirs = InRepositories("2 - Theirs", "other/app");

        var labels = PlanSections.RepositoryLabels([mine, theirs], _ => null);

        Assert.Equal("app", labels[mine.Row.TaskId]);
        Assert.Equal("app", labels[theirs.Row.TaskId]);
    }

    [Fact]
    public async Task A_row_and_a_wave_card_of_a_plan_across_repositories_name_their_repository()
    {
        using var host = await HostAsync();
        var app = await host.WriteEntryAsync("# 1 - Build the app +multi\n`prompt` `!ready` `repo:acme/app`\n");
        await host.WriteEntryAsync($"# 2 - Ship the site +multi\n`prompt` `!ready` `after:{app.Id}` `repo:acme/site`\n");
        await host.State.SelectAsync(null);
        var pane = RenderPlans(host);

        pane.Find("[data-testid='plan-rail-plan'][data-plan='multi']").Click();
        pane.WaitForAssertion(() => Assert.Equal(
            "app",
            Text(pane.Find("[data-section='Next'] [data-testid='plan-section-row-repo']"))));
        pane.WaitForAssertion(() => Assert.Equal(
            "site",
            Text(pane.Find("[data-section='Waiting'] [data-testid='plan-section-row-repo']"))));
        Assert.Contains("badge--area", pane.Find("[data-section='Next'] [data-testid='plan-section-row-repo']").ClassList);

        pane.Find("[data-testid='plan-rail-plan'][data-plan='zta']").Click();
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='plan-section-row-repo']")));
    }

    [Fact]
    public void With_nothing_one_landing_away_the_unlock_line_is_the_count()
    {
        Assert.Equal("1 waiting", PlanSections.UnlockLine([Entry("Draft", PlanSection.Waiting)], _ => []));
        Assert.Equal("Nothing waiting", PlanSections.UnlockLine([Entry("A", PlanSection.Next)], _ => []));
    }

    [Fact]
    public void The_done_line_names_the_last_pull_request_merged_into_the_plan_branch()
    {
        var first = Entry("12 - First", PlanSection.Done);
        var last = Entry("13 - Last", PlanSection.Done);
        foreach (var (entry, number) in new[] { (first, 1830), (last, 1841) })
        {
            var link = new EntryPullRequestLink(Backlog, number);
            entry.Row.PullRequestLinks = [link];
            entry.Row.PullRequestStatuses = new Dictionary<EntryPullRequestLink, LinkedPullRequest>
            {
                [link] = new(LinkedPullRequestState.Merged) { BaseRefName = "plan/p" }
            };
        }

        var line = PlanSections.DoneLine([Entry("11 - Unmerged", PlanSection.Done), first, last], "plan/p");

        Assert.Equal("3 done — 2 merged into plan/p · last: #13, PR #1841", line);
    }

    [Fact]
    public async Task A_Now_row_shows_the_stage_its_plan_session_reports_and_follows_it()
    {
        using var host = await HostAsync();
        var tokens = host.State.Rows.Single(row => row.PreviewTitle.StartsWith("14 - ", StringComparison.Ordinal));
        var stages = new FakePlanEntryStages();
        stages.Answer = new Dictionary<Guid, string> { [tokens.Id!.Value] = "Review · 8 of 9" };
        host.Context.Services.AddSingleton<IPlanEntryStages>(stages);

        var pane = SelectZta(RenderPlans(host));

        // #14's session reports a stage; #15's reports none, so its slot stays empty.
        pane.WaitForAssertion(() => Assert.Equal(
            ["Review · 8 of 9"],
            pane.FindAll("[data-testid='plan-section-now'] [data-testid='plan-section-row-stage']").Select(Text)));
        Assert.All(
            pane.FindAll("[data-testid='plan-section-now'] [data-testid='plan-section-row-state']"),
            pill => Assert.Contains("badge--status-inprogress", pill.ClassList));

        stages.Answer = new Dictionary<Guid, string> { [tokens.Id!.Value] = "Build & Test · 5 of 12" };
        stages.Raise();

        pane.WaitForAssertion(() => Assert.Equal(
            ["Build & Test · 5 of 12"],
            pane.FindAll("[data-testid='plan-section-now'] [data-testid='plan-section-row-stage']").Select(Text)));
    }

    /// <summary>The stage source, in memory: what a test says each session reports.</summary>
    internal sealed class FakePlanEntryStages : IPlanEntryStages
    {
        public IReadOnlyDictionary<Guid, string> Answer { get; set; } = new Dictionary<Guid, string>();

        public event Action? Changed;

        public void Raise() => Changed?.Invoke();

        public Task<IReadOnlyDictionary<Guid, string>> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Answer);
    }

    // --- Picking plan rows under Select (interaction-guidelines.md#focus-and-selection) ---

    private static EntryRow RowTitled(TasksPaneHost host, string prefix) =>
        host.State.Rows.Single(row => row.PreviewTitle.StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>The element under <paramref name="wrap"/> holding the row's own button.</summary>
    private static AngleSharp.Dom.IElement? WrapOf(IRenderedComponent<TasksPane> pane, string wrap, EntryRow row) =>
        pane.FindAll($"[data-testid='{wrap}']")
            .FirstOrDefault(element => element.QuerySelector($"[data-task-id='{row.TaskId}']") is not null);

    private static AngleSharp.Dom.IElement? RowBox(IRenderedComponent<TasksPane> pane, EntryRow row) =>
        WrapOf(pane, "plan-section-row", row)?.QuerySelector("[data-testid='plan-section-row-select'] input");

    private static AngleSharp.Dom.IElement? CardBox(IRenderedComponent<TasksPane> pane, EntryRow row) =>
        WrapOf(pane, "plan-wave-card-wrap", row)?.QuerySelector("[data-testid='plan-wave-card-select'] input");

    private static Task TickAsync(AngleSharp.Dom.IElement? box)
    {
        Assert.NotNull(box);
        return box.ChangeAsync(new() { Value = box.GetAttribute("aria-checked") != "true" });
    }

    /// <summary>The plan selected and Select pressed: the boxes are the mode's.</summary>
    private static async Task<IRenderedComponent<TasksPane>> SelectingAsync(TasksPaneHost host)
    {
        var pane = SelectZta(RenderPlans(host));
        await pane.Find("[data-testid='flat-select-new-plan']").ClickAsync(new());
        pane.WaitForAssertion(() => Assert.True(host.State.SelectionMode));

        return pane;
    }

    [Fact]
    public async Task With_Select_off_no_plan_row_or_wave_card_has_a_selection_box()
    {
        using var host = await HostAsync();
        var pane = SelectZta(RenderPlans(host));

        Assert.NotEmpty(pane.FindAll("[data-testid='plan-section-row']"));
        Assert.Empty(pane.FindAll("[data-testid='plan-section-row-select']"));

        pane.Find("[data-testid='plan-expanded-open']").Click();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='plan-wave-card']")));
        Assert.Empty(pane.FindAll("[data-testid='plan-wave-card-select']"));
    }

    [Fact]
    public async Task Picking_a_plan_row_adds_it_to_the_selection_and_picking_it_again_takes_it_out()
    {
        using var host = await HostAsync();
        var revoke = RowTitled(host, "17 - ");
        var pane = await SelectingAsync(host);

        pane.WaitForAssertion(() => Assert.NotNull(RowBox(pane, revoke)));
        var box = RowBox(pane, revoke)!;
        Assert.Equal("false", box.GetAttribute("aria-checked"));
        Assert.Equal("Select 17 - Revoke a device +zta", box.GetAttribute("aria-label"));

        await TickAsync(box);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([revoke.TaskId], host.State.SelectedIds);
            Assert.Equal("true", RowBox(pane, revoke)!.GetAttribute("aria-checked"));
            Assert.Contains("plan-sections__row-wrap--picked", WrapOf(pane, "plan-section-row", revoke)!.ClassList);
        });

        await TickAsync(RowBox(pane, revoke));

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(host.State.SelectedIds);
            Assert.Equal("false", RowBox(pane, revoke)!.GetAttribute("aria-checked"));
            Assert.DoesNotContain("plan-sections__row-wrap--picked", WrapOf(pane, "plan-section-row", revoke)!.ClassList);
        });
    }

    [Fact]
    public async Task Select_all_ticks_every_plan_row_in_view_and_unticking_clears_them()
    {
        using var host = await HostAsync();
        var pane = await SelectingAsync(host);

        await pane.Find("[data-testid='bulk-bar-select-all'] input").ChangeAsync(new() { Value = true });

        pane.WaitForAssertion(() =>
        {
            var boxes = pane.FindAll("[data-testid='plan-section-row-select'] input");
            Assert.NotEmpty(boxes);
            Assert.All(boxes, box => Assert.Equal("true", box.GetAttribute("aria-checked")));
        });

        await pane.Find("[data-testid='bulk-bar-select-all'] input").ChangeAsync(new() { Value = false });

        pane.WaitForAssertion(() => Assert.All(
            pane.FindAll("[data-testid='plan-section-row-select'] input"),
            box => Assert.Equal("false", box.GetAttribute("aria-checked"))));
    }

    /// <summary>Escape on a row's box leaves the mode, as on the list's row and the chip
    /// (interaction-guidelines.md#focus-and-selection, <i>Leaving a multi-select</i>).</summary>
    [Fact]
    public async Task Escape_on_a_plan_rows_box_leaves_Select_and_lets_go_of_the_picked_rows()
    {
        using var host = await HostAsync();
        var revoke = RowTitled(host, "17 - ");
        var pane = await SelectingAsync(host);

        pane.WaitForAssertion(() => Assert.NotNull(RowBox(pane, revoke)));
        await TickAsync(RowBox(pane, revoke));
        pane.WaitForAssertion(() => Assert.Equal([revoke.TaskId], host.State.SelectedIds));

        await RowBox(pane, revoke)!.KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        pane.WaitForAssertion(() =>
        {
            Assert.False(host.State.SelectionMode);
            Assert.Empty(host.State.SelectedIds);
            Assert.Empty(pane.FindAll("[data-testid='plan-section-row-select']"));
        });
    }

    [Fact]
    public async Task A_wave_cards_box_picks_its_entry_beside_the_card_button()
    {
        using var host = await HostAsync();
        var revoke = RowTitled(host, "17 - ");
        var pane = await SelectingAsync(host);

        pane.Find("[data-testid='plan-expanded-open']").Click();
        pane.WaitForAssertion(() => Assert.NotNull(CardBox(pane, revoke)));

        // Never inside the card's button: a control nested in a button has no path of its own.
        Assert.Empty(pane.FindAll("[data-testid='plan-wave-card'] [data-testid='plan-wave-card-select']"));
        Assert.Equal("Select 17 - Revoke a device +zta", CardBox(pane, revoke)!.GetAttribute("aria-label"));

        await TickAsync(CardBox(pane, revoke));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([revoke.TaskId], host.State.SelectedIds);
            Assert.Equal("true", CardBox(pane, revoke)!.GetAttribute("aria-checked"));
            Assert.Contains("plan-waves__card-wrap--picked", WrapOf(pane, "plan-wave-card-wrap", revoke)!.ClassList);
        });

        await TickAsync(CardBox(pane, revoke));

        pane.WaitForAssertion(() => Assert.Empty(host.State.SelectedIds));
    }

    [Theory]
    [InlineData("14 - Issue tokens", "#14")]
    [InlineData("Issue tokens", "Issue tokens")]
    [InlineData("  7 - Seven", "#7")]
    public void An_entry_is_named_by_its_step_number(string title, string expected) =>
        Assert.Equal(expected, PlanSections.NumberOf(title));
}
