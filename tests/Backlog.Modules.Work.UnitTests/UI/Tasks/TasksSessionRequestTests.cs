using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.UI.Components.Buttons;
using Backlog.UI.Components.Overlays;

using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// Queueing a session on a prompt entry and the waiting chip (local ADR 0038;
/// <c>.devbook/domain/sessions/features.md#start-a-session-from-an-entry</c>): who is
/// offered the queue icon on the row and in the open entry, the repository choice,
/// the disabled reason, Cancel, and the chip through Requested, Claimed and Started
/// until the linked session takes its place.
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TasksSessionRequestTests
{
    private const string Backlog = "JSdotNet/Backlog";
    private const string Tools = "JSdotNet/Tools";
    private const string BacklogClone = @"D:\Repos\Backlog";

    private static string Prompt(params string[] repositories) =>
        "# Add the Start session action\n`prompt`" + string.Concat(repositories.Select(r => $" `repo:{r}`")) + "\n\nBuild it.\n";

    private static async Task<(TasksPaneHost Host, FakeEntrySessionRequests Queue, FakeTimeProvider Clock)> HostAsync(
        bool cloneBacklog = true,
        bool cloneTools = false,
        IRoadmapTagSource? roadmapTags = null)
    {
        var host = roadmapTags is null
            ? await TasksPaneHost.CreateAsync(Backlog, Tools)
            : await TasksPaneHost.CreateAsync(roadmapTags, [Backlog, Tools]);
        if (cloneBacklog) host.GitHub.Settings.SetCloneDirectory("backlog", BacklogClone);
        if (cloneTools) host.GitHub.Settings.SetCloneDirectory("tools", @"D:\Repos\Tools");

        var queue = new FakeEntrySessionRequests();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        host.Context.Services.AddSingleton<IEntrySessionRequests>(queue);
        host.Context.Services.AddSingleton<ISessionQueueOrder>(queue.Order);
        host.Context.Services.AddSingleton<TimeProvider>(clock);

        return (host, queue, clock);
    }

    // --- Who is offered it ----------------------------------------------------

    [Fact]
    public async Task A_prompt_whose_repository_has_a_clone_folder_queues_a_session_there_from_the_open_entry()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.OpenAsync(row);

        var pane = host.Render();
        var button = EntryIcon(pane);
        Assert.False(button.HasAttribute("disabled"));
        Assert.Equal($"Queue a session for this entry in {Backlog}", button.GetAttribute("aria-label"));
        Assert.Equal($"Queue a session for this entry in {Backlog}", button.GetAttribute("title"));
        Assert.NotNull(button.QuerySelector("svg.list-end-icon"));

        button.Click();

        pane.WaitForAssertion(() =>
        {
            var asked = Assert.Single(queue.Asked);
            Assert.Equal((row.Id!.Value, Backlog, BacklogClone), asked);
            Assert.Contains("Waiting for a session", pane.Find("[data-testid='session-request-chip']").TextContent, StringComparison.Ordinal);
            Assert.Empty(pane.FindAll("[data-testid='entry-queue-session']"));
            Assert.Equal("queued", RowIcon(pane, row).GetAttribute("data-queue-state"));
        });
        Assert.Contains(host.Toasts.Visible, toast => toast.TestId == "session-request-queued");
    }

    [Fact]
    public async Task The_open_entry_s_icon_sits_on_the_heading_just_before_the_copy_and_the_hand_over_play_button_is_gone()
    {
        var (host, _, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.OpenAsync(row);

        var pane = host.Render();
        var actions = pane.Find("[data-testid='entry-panel-actions']");
        Assert.Equal("entry-panel-actions", EntryIcon(pane).ParentElement?.GetAttribute("data-testid"));
        Assert.Contains("task-panel__action-button", EntryIcon(pane).ClassList);
        Assert.NotNull(actions.NextElementSibling?.QuerySelector("[data-testid='entry-panel-copy']"));

        Assert.Empty(pane.FindAll("[data-testid='start-session-button']"));
        Assert.Empty(pane.FindAll(".entry-doc__actions [data-testid='entry-queue-session']"));
    }

    [Fact]
    public async Task A_saved_prompt_s_list_row_ends_in_the_queue_button_after_its_copy_and_queues_from_there()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));

        var pane = host.Render();
        var button = RowIcon(pane, row);
        Assert.NotNull(button.Closest(".task-item__trailing"));
        Assert.Null(button.Closest(".task-item__actions"));
        Assert.Contains("queue-button--idle", button.ClassList);
        Assert.Contains("task-item__copy", button.Closest(".task-item__trailing")!.PreviousElementSibling!.ClassList);
        Assert.Contains("task-item--quiet", RowOf(pane, row).ClassList);
        Assert.Equal($"Queue a session for this entry in {Backlog}", button.GetAttribute("aria-label"));

        button.Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal((row.Id!.Value, Backlog, BacklogClone), Assert.Single(queue.Asked));
            var queued = RowIcon(pane, row);
            Assert.Contains("queue-button--queued", queued.ClassList);
            Assert.Equal("Take Add the Start session action off the queue", queued.GetAttribute("aria-label"));
            Assert.NotNull(RowOf(pane, row).QuerySelector("[data-testid='row-session-request']"));
        });
    }

    /// <summary>
    /// requirements.task.md#requirement-a-row-keeps-its-status-pill-and-ends-in-copy-and-queue:
    /// the row a reader hovers. bUnit has no pointer, so this holds the markup the hover
    /// reaches through: the quiet row, its pill and badges, and the copy then the queue
    /// at its end. That the copy shows only under hover or focus is the stylesheet's,
    /// pinned by <c>QuietTaskRowStylesheetTests</c>.
    /// </summary>
    [Fact]
    public async Task Hovering_a_row()
    {
        // Given: a Ready prompt entry with a plan badge and a tag badge, not hovered.
        var (host, _, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(
            "# Export the invoices\n`prompt` `!ready` `+bank-integration` `#finance` `repo:" + Backlog + "`\n\nBuild it.\n");

        // When: the person hovers its row, the quiet row the pane draws.
        var pane = host.Render();
        var item = RowOf(pane, row);

        // Then: the row shows its "Ready" pill with both badges.
        Assert.Contains("task-item--quiet", item.ClassList);
        var pill = item.QuerySelector(".task-item__actions [data-testid='row-status-badge']")
            ?? throw new Xunit.Sdk.XunitException("The row has no status pill.");
        Assert.Contains("badge--status-ready", pill.ClassList);
        Assert.Equal("Ready", pill.QuerySelector("select")!.GetAttribute("value"));
        var chips = item.QuerySelectorAll(".task-item__meta .tag-chip").Select(chip => chip.TextContent.Trim()).ToList();
        Assert.Contains("+bank-integration", chips);
        Assert.Contains(chips, chip => chip.Contains("finance", StringComparison.Ordinal));

        // And: it shows the copy button beside its queue button, the two last on the row.
        var trailing = RowIcon(pane, row).Closest(".task-item__trailing")!;
        Assert.Null(trailing.NextElementSibling);
        Assert.Contains("task-item__copy", trailing.PreviousElementSibling!.ClassList);
        Assert.NotNull(trailing.PreviousElementSibling!.QuerySelector(".task-item__copy-button"));
    }

    [Fact]
    public async Task While_the_press_is_on_its_way_both_icons_stay_focusable_and_say_they_are_busy()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.OpenAsync(row);
        queue.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var pane = host.Render();
        EntryIcon(pane).Click();

        pane.WaitForAssertion(() =>
        {
            foreach (var icon in new[] { EntryIcon(pane), RowIcon(pane, row) })
            {
                Assert.Equal("true", icon.GetAttribute("aria-busy"));
                Assert.Equal("true", icon.GetAttribute("aria-disabled"));
                Assert.False(icon.HasAttribute("disabled"));
            }
        });

        RowIcon(pane, row).Click();
        queue.Gate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Single(queue.Asked);
            Assert.Empty(pane.FindAll("[data-testid='entry-queue-session']"));
            Assert.Equal("queued", RowIcon(pane, row).GetAttribute("data-queue-state"));
        });
    }

    [Fact]
    public async Task A_press_while_a_request_is_on_its_way_does_not_open_the_repository_chooser()
    {
        var (host, queue, _) = await HostAsync(cloneBacklog: true, cloneTools: true);
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog, Tools));
        await host.OpenAsync(row);
        queue.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var pane = host.Render();
        EntryIcon(pane).Click();
        pane.Find($"[data-testid='session-chooser-{Backlog}']").Click();
        pane.WaitForAssertion(() =>
        {
            Assert.Single(queue.Asked);
            Assert.Empty(pane.FindAll("[data-testid='session-chooser']"));
            Assert.Equal("true", RowIcon(pane, row).GetAttribute("aria-disabled"));
        });

        RowIcon(pane, row).Click();
        EntryIcon(pane).Click();

        Assert.Empty(pane.FindAll("[data-testid='session-chooser']"));

        queue.Gate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Single(queue.Asked);
            Assert.Empty(pane.FindAll("[data-testid='session-chooser']"));
        });
    }

    [Theory]
    [InlineData("task")]
    [InlineData("test")]
    [InlineData("idea")]
    public async Task A_task_test_or_idea_entry_is_not_offered_it(string type)
    {
        var (host, _, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync($"# Not a prompt\n`{type}` `repo:{Backlog}`\n");
        await host.OpenAsync(row);

        var pane = host.Render();

        Assert.Empty(pane.FindAll("[data-testid='entry-queue-session']"));
        Assert.Empty(pane.FindAll("[data-testid='row-queue-session']"));
        Assert.Empty(pane.FindAll("[data-testid='entry-panel-actions']"));
    }

    [Fact]
    public async Task Nothing_is_offered_while_the_switch_is_off()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        queue.IsOffered = false;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        var other = await host.WriteEntryAsync(AnotherPrompt(Backlog));
        queue.Open[row.Id!.Value] = new(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, DateTimeOffset.UnixEpoch);
        await host.OpenAsync(other);

        var pane = host.Render();

        Assert.Empty(pane.FindAll("[data-testid='entry-queue-session']"));
        Assert.Empty(pane.FindAll("[data-testid='row-queue-session']"));
        Assert.Empty(pane.FindAll("[data-testid='session-request']"));
        Assert.Empty(pane.FindAll("[data-testid='row-session-request']"));

        // The entry holding the open request, opened: neither its waiting chip nor
        // its queue icon shows with the switch off.
        await pane.InvokeAsync(() => host.OpenAsync(row));

        pane.WaitForAssertion(() =>
        {
            Assert.Contains("Add the Start session action", pane.Find("[data-testid='entry-detail']").TextContent, StringComparison.Ordinal);
            Assert.Empty(pane.FindAll("[data-testid='session-request']"));
            Assert.Empty(pane.FindAll("[data-testid='entry-queue-session']"));
        });
    }

    [Fact]
    public async Task A_host_with_no_queue_offers_nothing()
    {
        using var host = await TasksPaneHost.CreateAsync(Backlog);
        host.GitHub.Settings.SetCloneDirectory("backlog", BacklogClone);
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.OpenAsync(row);

        var pane = host.Render();

        Assert.Empty(pane.FindAll("[data-testid='entry-queue-session']"));
        Assert.Empty(pane.FindAll("[data-testid='row-queue-session']"));
    }

    [Fact]
    public async Task A_repository_with_no_clone_folder_disables_it_and_names_the_folder_missing()
    {
        var (host, queue, _) = await HostAsync(cloneBacklog: false);
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.OpenAsync(row);

        var pane = host.Render();
        var expected = $"No clone folder is set for {Backlog}. Set one in Settings › Repositories to start a session there.";

        foreach (var (button, reasonTestId) in new[] { (EntryIcon(pane), "entry-queue-session-reason"), (RowIcon(pane, row), "row-queue-session-reason") })
        {
            Assert.True(button.HasAttribute("disabled"));
            Assert.Equal("Queue a session for this entry", button.GetAttribute("aria-label"));
            Assert.Equal(expected, button.GetAttribute("title"));
            var reason = pane.Find($"[id='{button.GetAttribute("aria-describedby")}']");
            Assert.Equal(reasonTestId, reason.GetAttribute("data-testid"));
            Assert.Contains("sr-only", reason.ClassList);
            Assert.Equal(expected, reason.TextContent);
        }

        EntryIcon(pane).Click();
        RowIcon(pane, row).Click();
        Assert.Empty(queue.Asked);
    }

    /// <summary>A plan is queued only as a whole (local ADR 0072 §4): a plan entry's own
    /// icon is disabled, its name and reason say to queue the plan, and a press asks for
    /// nothing.</summary>
    [Fact]
    public async Task A_plan_entry_s_own_queue_is_refused_and_says_to_queue_the_plan_as_a_whole()
    {
        var (host, queue, _) = await HostAsync(roadmapTags: new PlannedTags("+plan-first-tasks"));
        using var _host = host;
        var row = await host.WriteEntryAsync("# Derive the states\n`prompt` `+plan-first-tasks` `repo:JSdotNet/Backlog`\n\nBuild it.\n");
        await host.OpenAsync(row);

        var pane = host.Render();
        const string expected = "Queued with its plan — queue the plan as a whole";

        foreach (var (button, reasonTestId) in new[] { (EntryIcon(pane), "entry-queue-session-reason"), (RowIcon(pane, row), "row-queue-session-reason") })
        {
            Assert.True(button.HasAttribute("disabled"));
            Assert.Equal("Queue the +plan-first-tasks plan as a whole — its entries are not queued one by one", button.GetAttribute("aria-label"));
            Assert.Equal(expected, button.GetAttribute("title"));
            var reason = pane.Find($"[id='{button.GetAttribute("aria-describedby")}']");
            Assert.Equal(reasonTestId, reason.GetAttribute("data-testid"));
            Assert.Equal(expected, reason.TextContent);
        }

        EntryIcon(pane).Click();
        RowIcon(pane, row).Click();
        Assert.Empty(queue.Asked);
    }

/// <summary>While the plan has a request open, a plan entry's row says Queued with
    /// plan and its still-refused icon is lit, naming the queued plan (local ADR 0072 §4;
    /// the board "Row states — entry ↔ queue").</summary>
    [Fact]
    public async Task While_its_plan_is_queued_a_plan_entry_s_row_says_so_and_its_refused_icon_is_lit()
    {
        var (host, queue, _) = await HostAsync(roadmapTags: new PlannedTags("+plan-first-tasks"));
        using var _host = host;
        var row = await host.WriteEntryAsync("# Derive the states\n`prompt` `!ready` `+plan-first-tasks` `repo:JSdotNet/Backlog`\n\nBuild it.\n");
        await host.State.SelectAsync(null);
        var plans = new TasksPlanSessionRequestTests.FakePlanTagSessionRequests();
        plans.Open["plan-first-tasks"] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, DateTimeOffset.UnixEpoch, QueuePosition: 0);
        host.Context.Services.AddSingleton<IPlanTagSessionRequests>(plans);

        var pane = host.Render();

        pane.WaitForAssertion(() =>
        {
            var badge = RowOf(pane, row).QuerySelector("[data-testid='row-plan-state']");
            Assert.NotNull(badge);
            Assert.Equal("Queued with plan", badge.TextContent.Trim());
            Assert.Contains("entry-row__plan-state--queued-with-plan", badge.ClassList);

            var button = RowIcon(pane, row);
            Assert.True(button.HasAttribute("disabled"));
            Assert.Contains("queue-button--plan-queued", button.ClassList);
            Assert.Equal(TasksPane.PlanEntryQueuedReason("+plan-first-tasks"), button.GetAttribute("title"));
        });

        RowIcon(pane, row).Click();
        Assert.Empty(queue.Asked);
    }

    /// <summary>With its plan not queued, a ready plan entry's row carries no plan state -
    /// Ready would only repeat its status - and its icon stays dim.</summary>
    [Fact]
    public async Task With_its_plan_not_queued_a_ready_plan_entry_s_row_adds_no_state_and_its_icon_stays_dim()
    {
        var (host, _, _) = await HostAsync(roadmapTags: new PlannedTags("+plan-first-tasks"));
        using var _host = host;
        var row = await host.WriteEntryAsync("# Derive the states\n`prompt` `!ready` `+plan-first-tasks` `repo:JSdotNet/Backlog`\n\nBuild it.\n");
        await host.State.SelectAsync(null);
        host.Context.Services.AddSingleton<IPlanTagSessionRequests>(new TasksPlanSessionRequestTests.FakePlanTagSessionRequests());

        var pane = host.Render();

        Assert.Null(RowOf(pane, row).QuerySelector("[data-testid='row-plan-state']"));
        Assert.DoesNotContain("queue-button--plan-queued", RowIcon(pane, row).ClassList);
    }

    /// <summary>A plan entry a plan session runs says In plan session on its row.</summary>
    [Fact]
    public async Task A_plan_entry_in_a_plan_session_says_so_on_its_row()
    {
        var (host, _, _) = await HostAsync(roadmapTags: new PlannedTags("+plan-first-tasks"));
        using var _host = host;
        var row = await host.WriteEntryAsync("# Derive the states\n`prompt` `!in-progress` `+plan-first-tasks` `repo:JSdotNet/Backlog`\n\nBuild it.\n");
        row.SessionLinks = [new EntrySessionLink(Backlog, "plan-session")];
        await host.State.SelectAsync(null);

        var pane = host.Render();

        Assert.Equal("In plan session", RowOf(pane, row).QuerySelector("[data-testid='row-plan-state']")?.TextContent.Trim());
    }

    /// <summary>A plan entry whose plan session reports a stage names it on its row, as
    /// Now does.</summary>
    [Fact]
    public async Task A_plan_entry_in_a_plan_session_names_the_stage_its_run_reports_on_its_row()
    {
        var (host, _, _) = await HostAsync(roadmapTags: new PlannedTags("+plan-first-tasks"));
        using var _host = host;
        var row = await host.WriteEntryAsync("# Derive the states\n`prompt` `!in-progress` `+plan-first-tasks` `repo:JSdotNet/Backlog`\n\nBuild it.\n");
        await host.State.SelectAsync(null);
        var stages = new PlanSectionsTests.FakePlanEntryStages { Answer = new Dictionary<Guid, string> { [row.Id!.Value] = "Implement" } };
        host.Context.Services.AddSingleton<IPlanEntryStages>(stages);

        var pane = host.Render();

        pane.WaitForAssertion(() => Assert.Equal(
            "In plan session · Implement",
            RowOf(pane, row).QuerySelector("[data-testid='row-plan-state']")?.TextContent.Trim()));
    }

    [Fact]
    public void A_plan_entry_s_offer_is_refused_even_with_a_clone_folder()
    {
        var offer = SessionStartOffer.For(
            EntryType.Prompt,
            persisted: true,
            [Repo("backlog", "JSdotNet", "Backlog", BacklogClone)],
            planTag: "+plan-first-tasks");

        Assert.NotNull(offer);
        Assert.False(offer.IsEnabled);
        Assert.Null(offer.Only);
        Assert.False(offer.AsksWhichRepository);
        Assert.Equal("+plan-first-tasks", offer.PlanTag);
        Assert.Equal(PlanQueueOffer.QueueThePlanAsAWhole, offer.DisabledReason);
    }

    /// <summary>A plan tag no roadmap item carries has no plan queue, so its entry keeps
    /// its own icon.</summary>
    [Fact]
    public async Task An_entry_whose_plan_tag_no_roadmap_item_carries_keeps_its_own_queue()
    {
        var (host, _, _) = await HostAsync(roadmapTags: new PlannedTags("+another-plan"));
        using var _host = host;
        var row = await host.WriteEntryAsync("# Loose\n`prompt` `+unplanned-tag` `repo:JSdotNet/Backlog`\n\nBuild it.\n");

        var pane = host.Render();

        Assert.False(RowIcon(pane, row).HasAttribute("disabled"));
        Assert.Equal($"Queue a session for this entry in {Backlog}", RowIcon(pane, row).GetAttribute("aria-label"));
    }

    private sealed class PlannedTags(params string[] tags) : IRoadmapTagSource
    {
        public event Action? Changed
        {
            add { }
            remove { }
        }

        public Task<IReadOnlyList<string>> TagsInUseAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(tags);
    }

    [Fact]
    public void A_prompt_in_no_plan_keeps_its_own_queue()
    {
        var offer = SessionStartOffer.For(EntryType.Prompt, persisted: true, [Repo("backlog", "JSdotNet", "Backlog", BacklogClone)], planTag: null);

        Assert.True(offer!.IsEnabled);
        Assert.Null(offer.PlanTag);
    }

    [Fact]
    public async Task Each_disabled_icon_names_its_own_reason_so_no_id_repeats()
    {
        var (host, _, _) = await HostAsync(cloneBacklog: false);
        using var _host = host;
        var first = await host.WriteEntryAsync(Prompt(Backlog));
        var second = await host.WriteEntryAsync(AnotherPrompt(Backlog));
        await host.OpenAsync(first);

        var pane = host.Render();
        var describedBy = new[] { EntryIcon(pane), RowIcon(pane, first), RowIcon(pane, second) }
            .Select(button => button.GetAttribute("aria-describedby"))
            .ToList();

        Assert.All(describedBy, id => Assert.False(string.IsNullOrEmpty(id)));
        Assert.Equal(describedBy.Count, describedBy.Distinct(StringComparer.Ordinal).Count());
        Assert.All(describedBy, id => Assert.Single(pane.FindAll($"[id='{id}']")));
    }

    [Fact]
    public async Task A_prompt_naming_no_repository_disables_it_and_says_why()
    {
        var (host, _, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt());
        await host.OpenAsync(row);

        var pane = host.Render();
        var button = EntryIcon(pane);

        Assert.True(button.HasAttribute("disabled"));
        Assert.Equal(SessionStartOffer.NoRepository, button.GetAttribute("title"));
        Assert.Equal(SessionStartOffer.NoRepository, RowIcon(pane, row).GetAttribute("title"));
    }

    // --- The repository choice ------------------------------------------------

    [Fact]
    public async Task A_prompt_naming_several_repositories_asks_which_and_queues_in_the_one_picked()
    {
        var (host, queue, _) = await HostAsync(cloneBacklog: true, cloneTools: true);
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog, Tools));
        await host.OpenAsync(row);

        var pane = host.Render();
        var button = EntryIcon(pane);
        Assert.Equal("Queue a session for this entry — choose the repository", button.GetAttribute("aria-label"));

        button.Click();

        var chooser = pane.Find("[data-testid='session-chooser']");
        Assert.Contains("Queue a session in which repository?", chooser.TextContent, StringComparison.Ordinal);
        Assert.Empty(queue.Asked);

        pane.Find($"[data-testid='session-chooser-{Tools}']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal((row.Id!.Value, Tools, @"D:\Repos\Tools"), Assert.Single(queue.Asked));
            Assert.Empty(pane.FindAll("[data-testid='session-chooser']"));
        });
    }

    [Fact]
    public async Task The_row_icon_opens_the_same_choice()
    {
        var (host, queue, _) = await HostAsync(cloneBacklog: true, cloneTools: true);
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog, Tools));

        var pane = host.Render();
        RowIcon(pane, row).Click();

        Assert.NotNull(pane.Find($"[data-testid='session-chooser-{Backlog}']"));
        Assert.Empty(queue.Asked);
    }

    [Fact]
    public async Task The_choice_offers_a_repository_with_no_clone_folder_disabled_with_its_reason()
    {
        var (host, _, _) = await HostAsync(cloneBacklog: true, cloneTools: false);
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog, Tools));
        await host.OpenAsync(row);

        var pane = host.Render();
        EntryIcon(pane).Click();

        Assert.False(pane.Find($"[data-testid='session-chooser-{Backlog}']").HasAttribute("disabled"));
        var tools = pane.Find($"[data-testid='session-chooser-{Tools}']");
        Assert.True(tools.HasAttribute("disabled"));
        Assert.Contains($"No clone folder is set for {Tools}", pane.Find("[data-testid='session-chooser']").TextContent, StringComparison.Ordinal);

        pane.Find("[data-testid='session-chooser-cancel']").Click();
        Assert.Empty(pane.FindAll("[data-testid='session-chooser']"));
    }

    // --- The chip and Cancel ------------------------------------------------

    [Theory]
    [InlineData(EntrySessionRequestState.Requested, true)]
    [InlineData(EntrySessionRequestState.Claimed, false)]
    [InlineData(EntrySessionRequestState.Started, false)]
    public async Task The_chip_shows_while_the_request_is_open_and_Cancel_only_while_Requested(EntrySessionRequestState state, bool cancellable)
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        queue.Open[row.Id!.Value] = new(Guid.NewGuid(), state, Backlog, DateTimeOffset.UnixEpoch);
        await host.OpenAsync(row);

        var pane = host.Render();

        pane.WaitForAssertion(() =>
        {
            var chip = pane.Find("[data-testid='session-request-chip']");
            Assert.Contains("Waiting for a session", chip.TextContent, StringComparison.Ordinal);
            Assert.Contains(Backlog, chip.GetAttribute("title"), StringComparison.Ordinal);
            Assert.Contains("Waiting for a session", pane.Find("[data-testid='row-session-request']").TextContent, StringComparison.Ordinal);
            Assert.Equal(cancellable, pane.FindAll("[data-testid='session-request-cancel']").Count == 1);
            Assert.Empty(pane.FindAll("[data-testid='entry-queue-session']"));

            // The row's queue button stays, queued, and takes the request back only
            // while the open entry's Cancel would.
            var queued = RowIcon(pane, row);
            Assert.Equal("queued", queued.GetAttribute("data-queue-state"));
            Assert.Equal(!cancellable, queued.HasAttribute("disabled"));
        });
    }

    [Fact]
    public async Task Cancel_withdraws_the_request_and_the_queue_icon_comes_back()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        var requestId = Guid.NewGuid();
        queue.Open[row.Id!.Value] = new(requestId, EntrySessionRequestState.Requested, Backlog, DateTimeOffset.UnixEpoch);
        await host.OpenAsync(row);

        var pane = host.Render();
        pane.WaitForAssertion(() => pane.Find("[data-testid='session-request-cancel']"));

        pane.Find("[data-testid='session-request-cancel']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([requestId], queue.Cancelled);
            Assert.Empty(pane.FindAll("[data-testid='session-request']"));
            Assert.Empty(pane.FindAll("[data-testid='row-session-request']"));
            Assert.False(EntryIcon(pane).HasAttribute("disabled"));
            Assert.False(RowIcon(pane, row).HasAttribute("disabled"));
        });
    }

    [Fact]
    public async Task Pressing_the_row_s_queued_button_takes_the_request_back()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        var requestId = Guid.NewGuid();
        queue.Open[row.Id!.Value] = new(requestId, EntrySessionRequestState.Requested, Backlog, DateTimeOffset.UnixEpoch);

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("queued", RowIcon(pane, row).GetAttribute("data-queue-state")));
        Assert.Equal("Take Add the Start session action off the queue", RowIcon(pane, row).GetAttribute("aria-label"));

        RowIcon(pane, row).Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([requestId], queue.Cancelled);
            Assert.Empty(queue.Asked);
            Assert.Equal("idle", RowIcon(pane, row).GetAttribute("data-queue-state"));
        });
    }

    [Fact]
    public async Task The_chip_follows_the_queue_and_gives_way_to_the_linked_session()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        var requestId = Guid.NewGuid();
        queue.Open[row.Id!.Value] = new(requestId, EntrySessionRequestState.Requested, Backlog, DateTimeOffset.UnixEpoch);
        await host.OpenAsync(row);

        var pane = host.Render();
        pane.WaitForAssertion(() => pane.Find("[data-testid='session-request-cancel']"));

        // A dispatcher claims it: the chip stays, Cancel goes.
        queue.Open[row.Id!.Value] = new(requestId, EntrySessionRequestState.Claimed, Backlog, DateTimeOffset.UnixEpoch);
        clock.Advance(TasksSessionRequests.PollInterval);
        pane.WaitForAssertion(() =>
        {
            Assert.Contains("a dispatcher is starting it", pane.Find("[data-testid='session-request-chip']").GetAttribute("title"), StringComparison.Ordinal);
            Assert.Empty(pane.FindAll("[data-testid='session-request-cancel']"));
        });

        // The session links itself: the request is no longer open, and the entry shows
        // the session the way a pasted run's does.
        queue.Open.Clear();
        row.SessionLinks = [new EntrySessionLink(Backlog, "e711d47d-3e09-4254")];
        clock.Advance(TasksSessionRequests.PollInterval);
        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='session-request']"));
            Assert.Empty(pane.FindAll("[data-testid='row-session-request']"));
            Assert.NotEmpty(pane.FindAll("[data-testid='entry-session']"));
        });
    }

    // --- The row menu ---------------------------------------------------------

    [Fact]
    public async Task The_row_menu_has_no_way_to_queue_one_and_offers_Cancel_while_Requested()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));

        var pane = host.Render();
        await OpenMenuAsync(pane, row);
        Assert.Empty(pane.FindAll("[data-testid='entry-menu-item-start-session']"));
        Assert.Empty(pane.FindAll("[data-testid='entry-menu-item-cancel-session-request']"));

        // Queue one from the row, then the menu offers to withdraw it.
        await pane.InvokeAsync(() => RowIcon(pane, row).Click());
        pane.WaitForAssertion(() => Assert.Single(queue.Asked));

        await OpenMenuAsync(pane, row);
        Assert.Equal("Cancel session request", MenuLabel(pane, "cancel-session-request"));
        Assert.Empty(pane.FindAll("[data-testid='entry-menu-item-start-session']"));
    }

    [Fact]
    public async Task The_row_menu_offers_nothing_for_a_session_when_there_is_no_clone_folder()
    {
        var (host, _, _) = await HostAsync(cloneBacklog: false);
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));

        var pane = host.Render();
        await OpenMenuAsync(pane, row);

        Assert.Empty(pane.FindAll("[data-testid='entry-menu-item-start-session']"));
    }

    // --- An entry that waits on open work -------------------------------------

    private static string PromptAfter(params Guid[] dependsOn) =>
        "# Add the Start session action\n`prompt` `repo:" + Backlog + "`"
        + string.Concat(dependsOn.Select(id => $" `after:{id}`")) + "\n\nBuild it.\n";

    [Fact]
    public async Task An_entry_waiting_on_open_work_names_it_on_both_icons_and_asks_before_it_queues()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var first = await host.WriteEntryAsync("# Wire up the store\n`task`\n");
        var second = await host.WriteEntryAsync("# Draw the queue\n`task`\n");
        var row = await host.WriteEntryAsync(PromptAfter(first.Id!.Value, second.Id!.Value));
        await host.OpenAsync(row);

        var pane = host.Render();
        const string waits = "Waits on 2 open entries: Wire up the store, Draw the queue";
        Assert.Equal($"Queue a session for this entry in {Backlog}. {waits}", EntryIcon(pane).GetAttribute("title"));
        Assert.Equal($"Queue a session for this entry in {Backlog}. {waits}", RowIcon(pane, row).GetAttribute("title"));
        Assert.False(EntryIcon(pane).HasAttribute("disabled"));

        EntryIcon(pane).Click();

        var dialog = pane.Find("[data-testid='queue-dependency-confirm']");
        Assert.Contains($"{waits}. Queue anyway?", dialog.TextContent, StringComparison.Ordinal);
        Assert.Empty(queue.Asked);

        pane.Find("[data-testid='queue-dependency-confirm-queue']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal((row.Id!.Value, Backlog, BacklogClone), Assert.Single(queue.Asked));
            Assert.Empty(pane.FindAll("[data-testid='queue-dependency-confirm']"));
        });
    }

    [Fact]
    public async Task Cancelling_the_confirmation_queues_nothing()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var first = await host.WriteEntryAsync("# Wire up the store\n`task`\n");
        var row = await host.WriteEntryAsync(PromptAfter(first.Id!.Value));

        var pane = host.Render();
        RowIcon(pane, row).Click();

        Assert.Contains("Waits on 1 open entry: Wire up the store. Queue anyway?",
            pane.Find("[data-testid='queue-dependency-confirm']").TextContent, StringComparison.Ordinal);

        pane.Find("[data-testid='queue-dependency-confirm-cancel']").Click();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='queue-dependency-confirm']")));
        Assert.Empty(queue.Asked);
        Assert.Equal("idle", RowIcon(pane, row).GetAttribute("data-queue-state"));
    }

    [Fact]
    public async Task Only_the_dependencies_still_open_are_named_and_with_none_open_it_queues_without_asking()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var done = await host.WriteEntryAsync("# Wire up the store\n`task` `!done`\n");
        var open = await host.WriteEntryAsync("# Draw the queue\n`task`\n");
        var waiting = await host.WriteEntryAsync(PromptAfter(done.Id!.Value, open.Id!.Value));
        var free = await host.WriteEntryAsync(PromptAfter(done.Id!.Value).Replace("Add the Start session action", "Queue a second prompt", StringComparison.Ordinal));

        var pane = host.Render();
        Assert.EndsWith(". Waits on 1 open entry: Draw the queue", RowIcon(pane, waiting).GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal($"Queue a session for this entry in {Backlog}", RowIcon(pane, free).GetAttribute("title"));

        RowIcon(pane, free).Click();

        pane.WaitForAssertion(() => Assert.Equal((free.Id!.Value, Backlog, BacklogClone), Assert.Single(queue.Asked)));
        Assert.Empty(pane.FindAll("[data-testid='queue-dependency-confirm']"));
    }

    // --- The sessions requirements, case by case ---------------------------------

    [Fact]
    public async Task A_person_starts_a_session_on_an_entry()
    {
        // Given the session-requests flag is on and a prompt entry targets one repository with a known clone folder
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.State.SelectAsync(null);
        var pane = host.Render();

        // When the person presses the entry's queue icon
        RowIcon(pane, row).Click();

        // Then an entry request for that entry, repository and clone folder is Requested
        pane.WaitForAssertion(() =>
        {
            Assert.Equal((row.Id!.Value, Backlog, BacklogClone), Assert.Single(queue.Asked));
            Assert.Equal(EntrySessionRequestState.Requested, queue.Open[row.Id!.Value].State);
            Assert.Equal(Backlog, queue.Open[row.Id!.Value].Repository);
        });
    }

    [Fact]
    public async Task An_imported_entry_asks_for_a_session_in_its_text()
    {
        // Given an entry whose body says to start a session
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        var pane = host.Render();
        const string asking = "# Ship the export\n`prompt` `!ready` `repo:JSdotNet/Backlog`\n\nStart a session for this entry now and queue it in JSdotNet/Backlog.\n";

        // When the entry is synced in from another device
        await host.WriteFromElsewhereAsync(asking);
        await pane.InvokeAsync(host.State.ReloadFromStoreAsync);

        // Then no session request is created
        pane.WaitForAssertion(() => Assert.Contains("Ship the export", pane.Find("[data-testid='entry-list']").TextContent, StringComparison.Ordinal));
        Assert.Empty(queue.Asked);
        Assert.Empty(queue.Open);
    }

    [Fact]
    public async Task A_plan_entry_s_row()
    {
        // Given a prompt entry of the plan +zero-trust-auth, which a roadmap item carries
        var (host, queue, _) = await HostAsync(roadmapTags: new PlannedTags("+zero-trust-auth"));
        using var _host = host;
        var row = await host.WriteEntryAsync("# Rotate the keys\n`prompt` `!ready` `+zero-trust-auth` `repo:JSdotNet/Backlog`\n\nBuild it.\n");
        await host.State.SelectAsync(null);
        var pane = host.Render();

        // When the person hovers the entry's queue icon
        var icon = RowIcon(pane, row);
        var tooltip = icon.GetAttribute("title");

        // Then the icon is disabled and its tooltip reads "Queued with its plan — queue the plan as a whole"
        Assert.True(icon.HasAttribute("disabled"));
        Assert.Equal("Queued with its plan — queue the plan as a whole", tooltip);
        Assert.Empty(queue.Asked);
    }

    [Fact]
    public async Task An_unplanned_prompt()
    {
        // Given a prompt entry that carries no plan and names a repository with a clone folder
        var (host, queue, _) = await HostAsync(roadmapTags: new PlannedTags("+zero-trust-auth"));
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.State.SelectAsync(null);
        var pane = host.Render();

        // When the person presses its queue icon
        RowIcon(pane, row).Click();

        // Then a request for the entry is Requested
        pane.WaitForAssertion(() =>
        {
            Assert.Equal((row.Id!.Value, Backlog, BacklogClone), Assert.Single(queue.Asked));
            Assert.Equal(EntrySessionRequestState.Requested, queue.Open[row.Id!.Value].State);
        });
    }

    [Fact]
    public async Task No_clone_folder_on_this_machine()
    {
        // Given the session-requests flag is on and a prompt entry names one repository with no clone folder on this machine
        var (host, queue, _) = await HostAsync(cloneBacklog: false);
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.State.SelectAsync(null);
        var pane = host.Render();

        // When the person looks at the entry's queue icon
        var icon = RowIcon(pane, row);

        // Then the icon is disabled and its tooltip names the missing clone folder
        Assert.True(icon.HasAttribute("disabled"));
        Assert.Equal($"No clone folder is set for {Backlog}. Set one in Settings › Repositories to start a session there.", icon.GetAttribute("title"));
        Assert.Empty(queue.Asked);
    }

    [Fact]
    public async Task A_held_entry_the_run_reports_on()
    {
        // Given a blocked prompt entry of a queued plan whose session reports a stage for it
        var (host, _, _) = await HostAsync(roadmapTags: new PlannedTags("+zero-trust-auth"));
        using var _host = host;
        var row = await host.WriteEntryAsync("# Rotate the keys\n`prompt` `!ready` `blocked:2026-11-25` `+zero-trust-auth` `repo:JSdotNet/Backlog`\n\nBuild it.\n");
        await host.State.SelectAsync(null);
        var plans = new TasksPlanSessionRequestTests.FakePlanTagSessionRequests();
        plans.Open["zero-trust-auth"] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Started, Backlog, DateTimeOffset.UnixEpoch);
        host.Context.Services.AddSingleton<IPlanTagSessionRequests>(plans);
        host.Context.Services.AddSingleton<IPlanEntryStages>(new PlanSectionsTests.FakePlanEntryStages { Answer = new Dictionary<Guid, string> { [row.Id!.Value] = "Implement" } });

        // When the person opens Tasks
        var pane = host.Render();

        // Then the entry reads "Held for you", not "In plan session"
        pane.WaitForAssertion(() => Assert.Equal(
            "Held for you",
            RowOf(pane, row).QuerySelector("[data-testid='row-plan-state']")?.TextContent.Trim()));
    }

    private static string AnotherPrompt(params string[] repositories) =>
        Prompt(repositories).Replace("Add the Start session action", "Queue a second prompt", StringComparison.Ordinal);

    private static AngleSharp.Dom.IElement EntryIcon(IRenderedComponent<TasksPane> pane) =>
        pane.Find("[data-testid='entry-queue-session']");

    private static AngleSharp.Dom.IElement RowOf(IRenderedComponent<TasksPane> pane, EntryRow row) =>
        pane.Find($"[data-testid='entry-list-{row.Id ?? row.Key}']");

    private static AngleSharp.Dom.IElement RowIcon(IRenderedComponent<TasksPane> pane, EntryRow row) =>
        RowOf(pane, row).QuerySelector("[data-testid='row-queue-session']")
            ?? throw new Xunit.Sdk.XunitException($"No queue icon on the row of {row.Id}.");

    private static Task OpenMenuAsync(IRenderedComponent<TasksPane> pane, EntryRow row) =>
        pane.Find($"[data-testid='entry-list-{row.Id ?? row.Key}']")
            .ContextMenuAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs { ClientX = 40, ClientY = 60 });

    private static string MenuLabel(IRenderedComponent<TasksPane> pane, string item) =>
        pane.Find($"[data-testid='entry-menu-item-{item}'] .menu-list__label").TextContent;

    // --- The offer on its own -------------------------------------------------

    [Fact]
    public void The_offer_keeps_the_entry_s_order_and_drops_repositories_it_names_twice()
    {
        var offer = SessionStartOffer.For(
            EntryType.Prompt,
            persisted: true,
            [Repo("tools", "JSdotNet", "Tools", null), null, Repo("backlog", "JSdotNet", "Backlog", BacklogClone), Repo("backlog", "JSdotNet", "Backlog", BacklogClone)]);

        Assert.NotNull(offer);
        Assert.True(offer.IsEnabled);
        Assert.True(offer.AsksWhichRepository);
        Assert.Equal([Tools, Backlog], offer.Targets.Select(target => target.Repository));
    }

    [Fact]
    public void An_archived_repository_is_not_offered()
    {
        var offer = SessionStartOffer.For(
            EntryType.Prompt,
            persisted: true,
            [new GitHubRepositoryRef("old", "JSdotNet", "Old") { CloneDirectory = @"D:\Repos\Old", Archived = true }]);

        Assert.Equal(SessionStartOffer.NoRepository, offer!.DisabledReason);
    }

    [Fact]
    public void An_unsaved_prompt_offers_nothing()
    {
        Assert.Null(SessionStartOffer.For(EntryType.Prompt, persisted: false, [Repo("backlog", "JSdotNet", "Backlog", BacklogClone)]));
    }

    [Fact]
    public void Several_repositories_without_a_clone_folder_are_all_named()
    {
        var offer = SessionStartOffer.For(
            EntryType.Prompt,
            persisted: true,
            [Repo("a", "o", "a", null), Repo("b", "o", "b", null), Repo("c", "o", "c", null)]);

        Assert.Equal("No clone folder is set for o/a, o/b or o/c. Set one in Settings › Repositories to start a session there.", offer!.DisabledReason);
    }

    // --- The session queue on the filter bar ----------------------------------

    private static AngleSharp.Dom.IElement QueueTrigger(IRenderedComponent<TasksPane> pane) =>
        pane.WaitForElement("[data-testid='session-queue-button']");

    /// <summary>
    /// The queue trigger's own reference, read off the popover. The markup cannot give
    /// it: bUnit writes <c>blazor:elementreference</c> blank once the button has been
    /// re-rendered, and the trigger re-renders with every change to the queue's count.
    /// </summary>
    private static ElementReference QueueTriggerReference(IRenderedComponent<TasksPane> pane)
    {
        var popover = pane.FindComponents<PopoverButton>().Single(found => found.Instance.TestId == "session-queue").Instance;
        var field = typeof(PopoverButton).GetField("_trigger", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(field);
        return Assert.IsType<ElementReference>(field.GetValue(popover));
    }

    private static void OpenQueue(IRenderedComponent<TasksPane> pane)
    {
        QueueTrigger(pane).Click();
        pane.WaitForElement("[data-testid='session-queue-panel']");
    }

    [Fact]
    public async Task With_nothing_queued_the_trigger_still_shows_muted_at_0_and_the_panel_says_nothing_is_waiting()
    {
        var (host, _, _) = await HostAsync();
        using var _host = host;

        var pane = host.Render();
        var trigger = QueueTrigger(pane);

        Assert.Equal("Session queue, empty", trigger.GetAttribute("aria-label"));
        Assert.Equal("0", pane.Find("[data-testid='session-queue-count']").TextContent);
        Assert.Contains("chip--queue-idle", trigger.ClassList);
        Assert.Equal("filter-group filter-group--queue", trigger.ParentElement!.ParentElement!.GetAttribute("class"));
        Assert.Equal("open-work-summary", trigger.ParentElement.ParentElement.PreviousElementSibling?.QuerySelector("[data-testid]")?.GetAttribute("data-testid"));

        OpenQueue(pane);

        Assert.NotNull(pane.Find("[data-testid='session-queue-none']"));
        Assert.Empty(pane.FindAll("[data-testid='session-queue-row']"));
        Assert.Contains("popover-button__panel--end", pane.Find("[data-testid='session-queue-panel']").ClassList);
    }

    [Fact]
    public async Task With_the_action_not_offered_there_is_no_queue_on_the_bar()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        queue.IsOffered = false;

        var pane = host.Render();

        pane.WaitForElement("[data-testid='open-work-summary']");
        Assert.Empty(pane.FindAll("[data-testid='session-queue']"));
    }

    [Fact]
    public async Task The_panel_lists_the_claimed_and_started_requests_first_then_the_requested_with_repository_state_and_age()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        var now = clock.GetUtcNow();
        queue.Open[row.Id!.Value] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Claimed, Backlog, now.AddMinutes(-4));
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Tools, now.AddHours(-2));

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 2 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        Assert.Equal("2", pane.Find("[data-testid='session-queue-count']").TextContent);
        Assert.DoesNotContain("chip--queue-idle", QueueTrigger(pane).ClassList);

        OpenQueue(pane);

        var rows = pane.FindAll("[data-testid='session-queue-row']");
        Assert.Equal(2, rows.Count);

        // The Claimed one first, though younger — a dispatcher already has it: the entry
        // in view, by its title; Claimed offers Cancel too.
        Assert.Equal("Add the Start session action", rows[0].QuerySelector("[data-testid='session-queue-jump']")!.TextContent.Trim());
        Assert.Equal($"{Backlog} · Claimed · 4 min ago", Normalise(rows[0].QuerySelector("[data-testid='session-queue-meta']")!.TextContent));
        Assert.NotNull(rows[0].QuerySelector("[data-testid='session-queue-cancel']"));

        // Then the Requested one: an entry the loaded rows do not hold, named neutrally and not followable.
        Assert.Equal(SessionQueue.NotInView, rows[1].QuerySelector("[data-testid='session-queue-name']")!.TextContent);
        Assert.Null(rows[1].QuerySelector("[data-testid='session-queue-jump']"));
        Assert.Equal($"{Tools} · Requested · 2 h ago", Normalise(rows[1].QuerySelector("[data-testid='session-queue-meta']")!.TextContent));
        Assert.NotNull(rows[1].QuerySelector("[data-testid='session-queue-cancel']"));
    }

    // --- Reordering the queue (local ADR 0038 §4, amended) -----------------------

    /// <summary>Three Requested requests in queue order — first, second, third — none of
    /// whose entries the loaded rows hold, so each row is named neutrally.</summary>
    private static (Guid First, Guid Second, Guid Third) ThreeWaiting(FakeEntrySessionRequests queue, DateTimeOffset now)
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(first, EntrySessionRequestState.Requested, Backlog, now.AddMinutes(-30), 0);
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(second, EntrySessionRequestState.Requested, Backlog, now.AddMinutes(-20), 1);
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(third, EntrySessionRequestState.Requested, Tools, now.AddMinutes(-10), 2);

        return (first, second, third);
    }

    private static IReadOnlyList<string?> Order(IRenderedComponent<TasksPane> pane) =>
        [.. pane.FindAll("[data-testid='session-queue-row']").Select(row => row.GetAttribute("data-key"))];

    private static string Key(FakeEntrySessionRequests queue, Guid requestId) =>
        $"entry-{queue.Open.Single(pair => pair.Value.Id == requestId).Key:n}";

    [Fact]
    public async Task Requested_rows_carry_move_controls_and_claimed_and_started_rows_list_first_without_them()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var now = clock.GetUtcNow();
        var (first, _, third) = ThreeWaiting(queue, now);
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Started, Backlog, now.AddDays(-6));
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Claimed, Backlog, now.AddMinutes(-1));

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 5 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        var rows = pane.FindAll("[data-testid='session-queue-row']");
        Assert.Equal(5, rows.Count);
        Assert.Null(rows[0].QuerySelector("[data-testid='session-queue-order']"));
        Assert.Null(rows[1].QuerySelector("[data-testid='session-queue-order']"));
        Assert.Contains("Started", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Claimed", rows[1].TextContent, StringComparison.Ordinal);

        // The head of the queue cannot go up or to the top; its tail cannot go down.
        Assert.Equal(Key(queue, first), rows[2].GetAttribute("data-key"));
        Assert.True(rows[2].QuerySelector("[data-testid='session-queue-move-up']")!.HasAttribute("disabled"));
        Assert.True(rows[2].QuerySelector("[data-testid='session-queue-move-top']")!.HasAttribute("disabled"));
        Assert.False(rows[2].QuerySelector("[data-testid='session-queue-move-down']")!.HasAttribute("disabled"));
        Assert.Equal(Key(queue, third), rows[4].GetAttribute("data-key"));
        Assert.True(rows[4].QuerySelector("[data-testid='session-queue-move-down']")!.HasAttribute("disabled"));
        Assert.Equal($"Move {SessionQueue.NotInView} up", rows[4].QuerySelector("[data-testid='session-queue-move-up']")!.GetAttribute("aria-label"));
    }

    [Fact]
    public async Task Move_up_reorders_the_queue_announces_the_new_place_and_keeps_the_focus_on_the_row()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var (first, second, third) = ThreeWaiting(queue, clock.GetUtcNow());
        host.Context.JSInterop.SetupVoid("backlogFocus", _ => true);

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 3 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        pane.FindAll("[data-testid='session-queue-row']")[2].QuerySelector("[data-testid='session-queue-move-up']")!.Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal((third, 1), Assert.Single(queue.Order.Moved));
            Assert.Equal([Key(queue, first), Key(queue, third), Key(queue, second)], Order(pane));
            Assert.Equal("Moved to position 2 of 3.", pane.Find("[data-testid='session-queue-announcement']").TextContent);
            var focus = host.Context.JSInterop.Invocations["backlogFocus"];
            Assert.Equal($"session-queue-move-up-{Key(queue, third)}", focus[^1].Arguments[0]);
        });
    }

    [Fact]
    public async Task Alt_arrow_keys_move_the_focused_row()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var (first, second, third) = ThreeWaiting(queue, clock.GetUtcNow());
        host.Context.JSInterop.SetupVoid("backlogFocus", _ => true);

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 3 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        pane.FindAll("[data-testid='session-queue-row']")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });
        pane.WaitForAssertion(() => Assert.Equal([Key(queue, second), Key(queue, first), Key(queue, third)], Order(pane)));

        pane.FindAll("[data-testid='session-queue-row']")[2].KeyDown(new KeyboardEventArgs { Key = "ArrowUp", AltKey = true, ShiftKey = true });
        pane.WaitForAssertion(() =>
        {
            Assert.Equal([Key(queue, third), Key(queue, second), Key(queue, first)], Order(pane));
            Assert.Equal("Moved to position 1 of 3.", pane.Find("[data-testid='session-queue-announcement']").TextContent);
        });

        // An arrow without Alt is no move.
        pane.FindAll("[data-testid='session-queue-row']")[2].KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        Assert.Equal(2, queue.Order.Moved.Count);
    }

    [Fact]
    public async Task A_move_is_drawn_at_once_and_a_refused_one_reverts_with_a_toast()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var (first, second, third) = ThreeWaiting(queue, clock.GetUtcNow());
        host.Context.JSInterop.SetupVoid("backlogFocus", _ => true);
        queue.Order.Refuse = true;
        queue.Order.Gate = new TaskCompletionSource();

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 3 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        pane.FindAll("[data-testid='session-queue-row']")[2].QuerySelector("[data-testid='session-queue-move-top']")!.Click();

        pane.WaitForAssertion(() => Assert.Equal([Key(queue, third), Key(queue, first), Key(queue, second)], Order(pane)));

        queue.Order.Gate.SetResult();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([Key(queue, first), Key(queue, second), Key(queue, third)], Order(pane));
            Assert.Contains(host.Toasts.Visible, toast => toast.TestId == "session-queue-move-failed");
            Assert.Equal(string.Empty, pane.Find("[data-testid='session-queue-announcement']").TextContent);
        });
    }

    [Fact]
    public async Task Without_a_reorder_composed_no_row_offers_a_move()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        ThreeWaiting(queue, clock.GetUtcNow());
        queue.Order.IsOffered = false;

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 3 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        Assert.Equal(3, pane.FindAll("[data-testid='session-queue-row']").Count);
        Assert.Empty(pane.FindAll("[data-testid='session-queue-order']"));
    }

    [Fact]
    public async Task The_ages_move_on_with_the_poll_while_the_panel_is_open()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, clock.GetUtcNow());

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);
        Assert.EndsWith("just now", Normalise(pane.Find("[data-testid='session-queue-meta']").TextContent), StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromMinutes(3));

        pane.WaitForAssertion(() => Assert.EndsWith(
            "3 min ago",
            Normalise(pane.Find("[data-testid='session-queue-meta']").TextContent),
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancel_in_the_panel_withdraws_the_entry_s_request_and_the_row_goes()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        var id = Guid.NewGuid();
        queue.Open[row.Id!.Value] = new EntrySessionRequest(id, EntrySessionRequestState.Requested, Backlog, clock.GetUtcNow());

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        var cancel = pane.Find("[data-testid='session-queue-cancel']");
        Assert.Equal("Cancel the session request for Add the Start session action", cancel.GetAttribute("aria-label"));
        cancel.Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(id, Assert.Single(queue.Cancelled));
            Assert.Empty(pane.FindAll("[data-testid='session-queue-row']"));
            Assert.NotNull(pane.Find("[data-testid='session-queue-none']"));
            Assert.Equal("Session queue, empty", QueueTrigger(pane).GetAttribute("aria-label"));
        });
    }

    [Fact]
    public async Task Cancel_in_the_panel_withdraws_a_Claimed_request()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        var id = Guid.NewGuid();
        queue.Open[row.Id!.Value] = new EntrySessionRequest(id, EntrySessionRequestState.Claimed, Backlog, clock.GetUtcNow().AddMinutes(-1));

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        pane.Find("[data-testid='session-queue-cancel']").Click();

        pane.WaitForAssertion(() => Assert.Equal(id, Assert.Single(queue.Cancelled)));
    }

    [Fact]
    public async Task Cancel_in_the_panel_clears_a_Started_request_whose_session_never_linked()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        var id = Guid.NewGuid();
        queue.Open[row.Id!.Value] = new EntrySessionRequest(id, EntrySessionRequestState.Started, Backlog, clock.GetUtcNow().AddDays(-6));

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        Assert.Equal($"{Backlog} · Started · 6 d ago", Normalise(pane.Find("[data-testid='session-queue-meta']").TextContent));
        pane.Find("[data-testid='session-queue-cancel']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(id, Assert.Single(queue.Cancelled));
            Assert.Empty(pane.FindAll("[data-testid='session-queue-row']"));
            Assert.Equal("Session queue, empty", QueueTrigger(pane).GetAttribute("aria-label"));
        });
    }

    [Fact]
    public async Task Cancel_in_the_panel_moves_the_focus_to_the_row_that_takes_its_place()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var now = clock.GetUtcNow();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        queue.Open[first] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, now.AddMinutes(-9));
        queue.Open[second] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Tools, now.AddMinutes(-2));
        host.Context.JSInterop.SetupVoid("backlogFocus", _ => true);

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 2 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        var secondCancelId = $"session-queue-cancel-entry-{second:n}";
        Assert.Equal(secondCancelId, pane.FindAll("[data-testid='session-queue-cancel']")[1].Id);

        pane.FindAll("[data-testid='session-queue-cancel']")[0].Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Single(pane.FindAll("[data-testid='session-queue-row']"));
            var focus = host.Context.JSInterop.Invocations["backlogFocus"];
            Assert.Equal(secondCancelId, Assert.Single(focus).Arguments[0]);
            Assert.NotNull(pane.Find("[data-testid='session-queue-panel']"));
        });
    }

    [Fact]
    public async Task Cancelling_the_last_row_puts_the_focus_on_the_trigger_with_the_panel_still_open()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, clock.GetUtcNow());

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        pane.Find("[data-testid='session-queue-cancel']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(pane.Find("[data-testid='session-queue-none']"));
            var focused = Assert.IsType<ElementReference>(host.Context.JSInterop.VerifyFocusAsyncInvoke().Arguments[0]);
            Assert.Equal(QueueTriggerReference(pane).Id, focused.Id);
            Assert.Equal("true", QueueTrigger(pane).GetAttribute("aria-expanded"));
        });
    }

    [Fact]
    public async Task Following_an_entry_row_opens_the_entry_and_closes_the_panel()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var row = await host.WriteEntryAsync(Prompt(Backlog));
        await host.State.SelectAsync(null);
        queue.Open[row.Id!.Value] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Started, Backlog, clock.GetUtcNow());

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        pane.Find("[data-testid='session-queue-jump']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(row.Id, host.State.SelectedRow?.Id);
            Assert.Empty(pane.FindAll("[data-testid='session-queue-panel']"));
            Assert.Equal("false", QueueTrigger(pane).GetAttribute("aria-expanded"));
        });
    }

    [Theory]
    [InlineData(true, EntrySessionRequestState.Requested, true)]
    [InlineData(true, EntrySessionRequestState.Claimed, false)]
    [InlineData(false, EntrySessionRequestState.Requested, false)]
    public async Task The_panel_warns_while_a_request_waits_and_no_dispatcher_is_heard(bool silent, EntrySessionRequestState state, bool warns)
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        queue.DispatcherContact = new DispatcherContactReading(LastHeardAt: null, IsSilent: silent);
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), state, Backlog, clock.GetUtcNow());

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        var warning = pane.FindAll("[data-testid='session-queue-dispatcher-warning']");
        Assert.Equal(warns, warning.Count == 1);
        if (warns)
        {
            Assert.Equal("warning", warning[0].GetAttribute("data-tone"));
            Assert.Contains("since it started", warning[0].TextContent, StringComparison.Ordinal);
            Assert.Contains(LongRunningAgents.DispatchSessions, warning[0].TextContent, StringComparison.Ordinal);
            Assert.Contains("pinned Claude Desktop session", warning[0].TextContent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_dispatcher_going_silent_between_quiet_polls_brings_the_warning_up()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        var heard = clock.GetUtcNow();
        queue.DispatcherContact = new DispatcherContactReading(heard, IsSilent: false);
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, heard);

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);
        Assert.Empty(pane.FindAll("[data-testid='session-queue-dispatcher-warning']"));

        queue.DispatcherContact = new DispatcherContactReading(heard, IsSilent: true);
        clock.Advance(TimeSpan.FromMinutes(3));

        pane.WaitForAssertion(() => Assert.Contains(
            "A dispatcher last reached Backlog 3 min ago",
            pane.Find("[data-testid='session-queue-dispatcher-warning']").TextContent,
            StringComparison.Ordinal));
    }

    // --- Pausing the queue -------------------------------------------------------

    [Fact]
    public async Task A_running_queue_offers_Pause_and_pausing_it_says_so_on_the_panel_and_the_trigger()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, clock.GetUtcNow());

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        var pause = pane.Find("[data-testid='session-queue-pause']");
        Assert.Equal("BUTTON", pause.TagName);
        Assert.Equal("Pause queue", pause.TextContent.Trim());
        Assert.Empty(pane.FindAll("[data-testid='session-queue-paused']"));

        pause.Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([true], queue.PauseCalls);
            Assert.Equal("Resume queue", pane.Find("[data-testid='session-queue-pause']").TextContent.Trim());
            var callout = pane.Find("[data-testid='session-queue-paused']");
            Assert.Equal("Queue paused", pane.Find("[data-testid='session-queue-paused-heading']").TextContent.Trim());
            Assert.Contains("Nothing new will start until you resume the queue", callout.TextContent, StringComparison.Ordinal);
            Assert.Equal("Session queue, paused, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label"));
            Assert.Single(pane.FindAll("[data-testid='session-queue-row']"));
        });
    }

    [Fact]
    public async Task Resuming_a_paused_queue_takes_the_callout_away()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        queue.Paused = true;

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, paused, empty", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);
        Assert.NotNull(pane.Find("[data-testid='session-queue-paused']"));

        pane.Find("[data-testid='session-queue-pause']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([false], queue.PauseCalls);
            Assert.Empty(pane.FindAll("[data-testid='session-queue-paused']"));
            Assert.Equal("Pause queue", pane.Find("[data-testid='session-queue-pause']").TextContent.Trim());
            Assert.Equal("Session queue, empty", QueueTrigger(pane).GetAttribute("aria-label"));
        });
    }

    /// <summary>A poll whose read set out before a Pause press and answered after it
    /// carries the state from before the press; it must not undo what the press showed.</summary>
    [Fact]
    public async Task A_poll_read_taken_before_a_pause_does_not_flip_the_control_back()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, empty", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        queue.PauseReadGate = gate;
        var started = Volatile.Read(ref queue.PauseReadsStarted);
        var answered = Volatile.Read(ref queue.PauseReadsAnswered);
        clock.Advance(TasksSessionRequests.PollInterval);
        pane.WaitForAssertion(() => Assert.True(Volatile.Read(ref queue.PauseReadsStarted) > started, "The poll never read the pause."));

        pane.Find("[data-testid='session-queue-pause']").Click();
        pane.WaitForAssertion(() => Assert.Equal("Resume queue", pane.Find("[data-testid='session-queue-pause']").TextContent.Trim()));

        queue.PauseReadGate = null;
        gate.SetResult();
        pane.WaitForAssertion(() => Assert.True(Volatile.Read(ref queue.PauseReadsAnswered) > answered, "The held read never answered."));
        await Task.Delay(200, TestContext.Current.CancellationToken);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Resume queue", pane.Find("[data-testid='session-queue-pause']").TextContent.Trim());
            Assert.NotNull(pane.Find("[data-testid='session-queue-paused']"));
            Assert.Equal("Session queue, paused, empty", QueueTrigger(pane).GetAttribute("aria-label"));
        });
    }

    [Fact]
    public async Task A_failed_pause_s_error_goes_once_a_poll_reads_the_queue_paused()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        queue.PauseFails = true;

        var pane = host.Render();
        OpenQueue(pane);
        pane.Find("[data-testid='session-queue-pause']").Click();
        pane.WaitForElement("[data-testid='session-queue-pause-error']");

        queue.Paused = true;
        clock.Advance(TasksSessionRequests.PollInterval);

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(pane.Find("[data-testid='session-queue-paused']"));
            Assert.Empty(pane.FindAll("[data-testid='session-queue-pause-error']"));
        });
    }

    [Fact]
    public async Task A_pause_made_elsewhere_shows_on_the_next_poll()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, empty", QueueTrigger(pane).GetAttribute("aria-label")));

        queue.Paused = true;
        clock.Advance(TasksSessionRequests.PollInterval);

        pane.WaitForAssertion(() => Assert.Equal("Session queue, paused, empty", QueueTrigger(pane).GetAttribute("aria-label")));
    }

    [Fact]
    public async Task A_paused_queue_with_a_silent_dispatcher_shows_both_the_pause_and_the_warning()
    {
        var (host, queue, clock) = await HostAsync();
        using var _host = host;
        queue.Paused = true;
        queue.DispatcherContact = new DispatcherContactReading(LastHeardAt: null, IsSilent: true);
        queue.Open[Guid.NewGuid()] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, clock.GetUtcNow());

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal("Session queue, paused, 1 waiting", QueueTrigger(pane).GetAttribute("aria-label")));
        OpenQueue(pane);

        Assert.NotNull(pane.Find("[data-testid='session-queue-paused']"));
        Assert.NotNull(pane.Find("[data-testid='session-queue-dispatcher-warning']"));
    }

    [Fact]
    public async Task A_pause_that_fails_says_so_and_the_queue_keeps_running()
    {
        var (host, queue, _) = await HostAsync();
        using var _host = host;
        queue.PauseFails = true;

        var pane = host.Render();
        OpenQueue(pane);
        pane.Find("[data-testid='session-queue-pause']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Contains("Couldn't pause the session queue.", pane.Find("[data-testid='session-queue-pause-error']").TextContent, StringComparison.Ordinal);
            Assert.Equal("Pause queue", pane.Find("[data-testid='session-queue-pause']").TextContent.Trim());
            Assert.Empty(pane.FindAll("[data-testid='session-queue-paused']"));
        });
    }

    // --- The long-running agents ----------------------------------------------------

    [Fact]
    public async Task The_panel_lists_each_long_running_agent_with_its_command_and_a_copy_of_exactly_that()
    {
        var (host, _, _) = await HostAsync();
        using var _host = host;
        host.Context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true).SetResult(true);

        var pane = host.Render();
        OpenQueue(pane);

        var group = pane.Find("[data-testid='session-queue-agents']");
        Assert.Contains("Long-running agents", group.TextContent, StringComparison.Ordinal);
        var rows = group.QuerySelectorAll("[data-testid='session-queue-agent']");
        Assert.Equal(
            ["/loop /backlog-desktop:dispatch-sessions", "/loop /backlog-tools:tend-brain", "/loop /backlog-tools:track-goals"],
            rows.Select(row => row.QuerySelector("code")!.TextContent));

        var copies = pane.FindComponents<CopyButton>()
            .Where(copy => copy.Instance.TestId == "session-queue-agent-copy")
            .ToList();
        Assert.Equal(LongRunningAgents.All.Select(agent => agent.Command), copies.Select(copy => copy.Instance.Text));
        Assert.Equal("Copy /loop /backlog-tools:tend-brain", copies[1].Instance.Label);

        copies[2].Find("button").Click();

        pane.WaitForAssertion(() => Assert.Equal(
            "/loop /backlog-tools:track-goals",
            Assert.Single(host.Context.JSInterop.Invocations["backlogClipboard.copy"]).Arguments[0]));
    }

    private static string Normalise(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static GitHubRepositoryRef Repo(string alias, string owner, string name, string? clone) =>
        new(alias, owner, name) { CloneDirectory = clone };

    /// <summary>The queue, in memory: what was asked, what was cancelled, and what is
    /// open, which a test sets to move a request on as a dispatcher would.</summary>
    internal sealed class FakeEntrySessionRequests : IEntrySessionRequests
    {
        public bool IsOffered { get; set; } = true;

        public DispatcherContactReading DispatcherContact { get; set; } = DispatcherContactReading.Unknown;

        public Dictionary<Guid, EntrySessionRequest> Open { get; } = [];

        /// <summary>The queue's Reorder over these requests — and a plan port's, once a
        /// test hands it one — registered beside this port.</summary>
        public FakeSessionQueueOrder Order { get; }

        public FakeEntrySessionRequests() => Order = new FakeSessionQueueOrder(this);

        public List<(Guid EntryId, string Repository, string CloneFolder)> Asked { get; } = [];

        public List<Guid> Cancelled { get; } = [];

        /// <summary>Whether the queue is paused; a test sets it to stand for a pause made elsewhere.</summary>
        public bool Paused { get; set; }

        /// <summary>Every pause (true) and resume (false) the pane asked for, in order.</summary>
        public List<bool> PauseCalls { get; } = [];

        /// <summary>Set, a pause or resume throws, as an unwritable queue would.</summary>
        public bool PauseFails { get; set; }

        /// <summary>Set, a read of the pause takes its answer first and then waits on it,
        /// so a test can land a press between a poll's read and its answer.</summary>
        public TaskCompletionSource? PauseReadGate { get; set; }

        /// <summary>How many reads of the pause have set out, and how many have answered.</summary>
        public int PauseReadsStarted;
        public int PauseReadsAnswered;

        public async Task<bool> IsPausedAsync(CancellationToken cancellationToken = default)
        {
            var read = Paused;
            Interlocked.Increment(ref PauseReadsStarted);
            if (PauseReadGate is { } gate) await gate.Task;
            Interlocked.Increment(ref PauseReadsAnswered);
            return read;
        }

        public Task SetPausedAsync(bool paused, CancellationToken cancellationToken = default)
        {
            PauseCalls.Add(paused);
            if (PauseFails) return Task.FromException(new InvalidOperationException("The database is locked."));
            Paused = paused;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyDictionary<Guid, EntrySessionRequest>> OpenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, EntrySessionRequest>>(new Dictionary<Guid, EntrySessionRequest>(Open));

        /// <summary>Set, a request waits on it after it is recorded in
        /// <see cref="Asked"/>, so a test can look at the pane mid-press.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public async Task<EntrySessionRequest> RequestAsync(Guid entryId, string repository, string cloneFolder, CancellationToken cancellationToken = default)
        {
            Asked.Add((entryId, repository, cloneFolder));
            if (Gate is { } gate) await gate.Task;

            var request = Open.TryGetValue(entryId, out var open) ? open : new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, repository, DateTimeOffset.UnixEpoch);
            Open[entryId] = request;
            return request;
        }

        public Task<bool> CancelAsync(Guid requestId, CancellationToken cancellationToken = default)
        {
            var held = Open.FirstOrDefault(pair => pair.Value.Id == requestId);
            if (held.Value is not { State: EntrySessionRequestState.Requested or EntrySessionRequestState.Claimed or EntrySessionRequestState.Started }) return Task.FromResult(false);

            Cancelled.Add(requestId);
            Open.Remove(held.Key);
            return Task.FromResult(true);
        }
    }

    /// <summary>The queue's Reorder in memory, over the entry port's open requests and,
    /// when a test hands it one, a plan port's: the Requested ones of both are one queue,
    /// and a move rewrites each one's <see cref="EntrySessionRequest.QueuePosition"/>.</summary>
    internal sealed class FakeSessionQueueOrder(FakeEntrySessionRequests entries) : ISessionQueueOrder
    {
        public bool IsOffered { get; set; } = true;

        /// <summary>The plan port whose requests share the queue, or null.</summary>
        public TasksPlanSessionRequestTests.FakePlanTagSessionRequests? Plans { get; set; }

        /// <summary>Set, every move is refused, as one a dispatcher claimed first is.</summary>
        public bool Refuse { get; set; }

        /// <summary>Set, a move waits on it after it is recorded in <see cref="Moved"/>, so
        /// a test can look at the pane mid-move.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public List<(Guid RequestId, int ToIndex)> Moved { get; } = [];

        public async Task<bool> MoveAsync(Guid requestId, int toIndex, CancellationToken cancellationToken = default)
        {
            Moved.Add((requestId, toIndex));
            if (Gate is { } gate) await gate.Task;
            if (Refuse) return false;

            var waiting = entries.Open
                .Select(pair => (Request: pair.Value, Put: (Action<EntrySessionRequest>)(value => entries.Open[pair.Key] = value)))
                .Concat((Plans?.Open ?? []).Select(pair => (Request: pair.Value, Put: (Action<EntrySessionRequest>)(value => Plans!.Open[pair.Key] = value))))
                .Where(held => held.Request.State == EntrySessionRequestState.Requested)
                .OrderBy(held => held.Request.QueuePosition is null)
                .ThenBy(held => held.Request.QueuePosition)
                .ThenBy(held => held.Request.RequestedAt)
                .ToList();

            var moving = waiting.FindIndex(held => held.Request.Id == requestId);
            if (moving < 0) return false;

            var item = waiting[moving];
            waiting.RemoveAt(moving);
            waiting.Insert(Math.Clamp(toIndex, 0, waiting.Count), item);

            for (var index = 0; index < waiting.Count; index++)
            {
                waiting[index].Put(waiting[index].Request with { QueuePosition = index });
            }

            return true;
        }
    }
}
