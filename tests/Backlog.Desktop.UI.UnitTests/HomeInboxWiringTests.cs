using Backlog.Desktop.Composition;
using Backlog.Modules.Repositories.GitHub;
using System.Net;
using System.Net.Http.Json;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.Capture.Extensions;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Inbox;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Mcp;
using Backlog.Modules.Inbox.Services;
using Backlog.Modules.Inbox.UI;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Sync;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// What the shell does with the Inbox: loads it when it first takes the screen,
/// and when an item is routed reloads the task list from the store while the Inbox
/// keeps the screen.
/// <para>
/// Driven through the rendered shell rather than the state, because the Inbox
/// raising <c>Routed</c> and the shell answering it is what is under test: the
/// Inbox knows nothing about a backlog row, and refreshing the pane that shows
/// one is the shell's job. The module's write into the backlog is stood in for
/// by the fake's <see cref="FakeInboxItems.OnRouted"/> hook writing an entry
/// through Tasks' own port — which is what the real adapter does.
/// </para>
/// </summary>
public sealed class HomeInboxWiringTests
{
    [Fact]
    public async Task Routing_an_item_reloads_the_tasks_from_the_store_and_keeps_the_inbox_on_screen()
    {
        using var harness = CreateHarness();
        var item = harness.Inbox.Seed("Route me");
        harness.Inbox.OnRouted = (routed, _) =>
        {
            // The adapter's job, done here: the entry exists in the store before
            // the Inbox says it routed.
            var order = harness.Entries.ListAsync().GetAwaiter().GetResult().Count;
            var saved = harness.Entries.SaveFromTextAsync(null, $"# {routed.Title}\n`task` `!draft`\n", order).GetAwaiter().GetResult();
            Assert.IsNotType<Failure>(saved.Value);
        };

        var component = Render(harness);
        await OpenInboxAsync(component);

        // The Inbox has the whole screen: the Tasks view is underneath, not beside it.
        Assert.Empty(component.FindAll("[data-testid='backlog-pane']"));
        var state = State(harness);
        Assert.Empty(state.Rows);

        await component.Find($"[data-testid='inbox-item-{item.Id:D}']").ClickAsync(new());
        await component.Find("[data-testid='inbox-move-to-backlog']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains(state.Rows, row => row.PreviewTitle == "Route me"));

        // The Inbox the item was routed from keeps the screen.
        Assert.NotEmpty(component.FindAll("[data-testid='inbox-surface'] [data-testid='inbox-pane']"));
        Assert.Empty(component.FindAll("[data-testid='backlog-pane']"));
        Assert.Equal("inbox", harness.ShellNavigation.LastSurface);
        Assert.Equal("tasks", harness.ShellNavigation.LastView);

        // The Inbox option returns to the list, which already holds the entry.
        await component.Find("[data-testid='inbox-pane-option']").ClickAsync(new());
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='backlog-pane']"));
            Assert.Empty(component.FindAll("[data-testid='inbox-pane']"));
        });
    }

    /// <summary>Routed while the Roadmap view is under the Inbox, the view is left as
    /// the reader chose it: only the data moves, and the Inbox option returns to the
    /// roadmap.</summary>
    [Fact]
    public async Task Routing_an_item_over_the_roadmap_leaves_the_view_and_keeps_the_inbox()
    {
        using var harness = CreateHarness(startOnRoadmap: true);
        var item = harness.Inbox.Seed("Route me from the roadmap");
        harness.Inbox.OnRouted = (routed, _) =>
        {
            var order = harness.Entries.ListAsync().GetAwaiter().GetResult().Count;
            var saved = harness.Entries.SaveFromTextAsync(null, $"# {routed.Title}\n`task` `!draft`\n", order).GetAwaiter().GetResult();
            Assert.IsNotType<Failure>(saved.Value);
        };

        var component = Render(harness);
        await OpenInboxAsync(component);

        await component.Find($"[data-testid='inbox-item-{item.Id:D}']").ClickAsync(new());
        await component.Find("[data-testid='inbox-move-to-backlog']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains(State(harness).Rows, row => row.PreviewTitle == "Route me from the roadmap"));

        Assert.NotEmpty(component.FindAll("[data-testid='inbox-pane']"));
        Assert.Equal("roadmap", harness.ShellNavigation.LastView);

        await component.Find("[data-testid='inbox-pane-option']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='roadmap-view']")));
    }

    /// <summary>Requirement "The roadmap stays open until another view replaces it",
    /// scenario "Escape in the roadmap": the Roadmap view is the workspace, not a
    /// takeover, so an Escape pressed in its chart with nothing grabbed and no trace
    /// pinned leaves it on screen.</summary>
    [Fact]
    public async Task Escape_in_the_roadmap()
    {
        // Given the roadmap is open with nothing grabbed and no trace pinned
        using var harness = CreateHarness(inboxOpenOnStart: false, startOnRoadmap: true);
        var added = await harness.Context.Services.GetRequiredService<PlanCalls>().AddItemAsync(
            "Ship sync", new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 9), cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<Failure>(added.Value);
        var component = Render(harness);
        component.WaitForElement("[data-testid='roadmap-view'] .roadmap-timeline__body");

        // When the person presses Escape
        await component.Find("[data-testid='roadmap-view'] .roadmap-timeline__body")
            .KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        // Then the roadmap stays open
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='workspace'] [data-testid='roadmap-view']"));
            Assert.Equal("true", component.Find("[data-testid='roadmap-view-option']").GetAttribute("aria-pressed"));
        });
        Assert.Equal("roadmap", harness.ShellNavigation.LastView);
    }

    /// <summary>Requirement "The roadmap stays open until another view replaces it",
    /// scenario "Closing the Inbox": the Inbox opened over the roadmap is a takeover,
    /// and closing it hands the screen back to the roadmap underneath.</summary>
    [Fact]
    public async Task Closing_the_Inbox()
    {
        // Given the person opened the Inbox from the roadmap
        using var harness = CreateHarness(inboxOpenOnStart: false, startOnRoadmap: true);
        var component = Render(harness);
        component.WaitForElement("[data-testid='roadmap-view']");
        await OpenInboxAsync(component);
        Assert.Empty(component.FindAll("[data-testid='roadmap-view']"));

        // When the person closes the Inbox
        await component.Find("[data-testid='inbox-pane-option']").ClickAsync(new());

        // Then the roadmap shows again
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='inbox-pane']"));
            Assert.NotEmpty(component.FindAll("[data-testid='workspace'] [data-testid='roadmap-view']"));
        });
    }

    /// <summary>A batch is one import, so the shell hears of it once — through
    /// <c>BatchRouted</c>, not a <c>Routed</c> per item — and one reload shows
    /// every entry it made.</summary>
    [Fact]
    public async Task Routing_a_batch_reloads_the_tasks_once_and_shows_every_entry()
    {
        using var harness = CreateHarness();
        harness.Inbox.Seed("First of the batch");
        harness.Inbox.Seed("Second of the batch");
        harness.Inbox.OnRouted = (routed, _) =>
        {
            var order = harness.Entries.ListAsync().GetAwaiter().GetResult().Count;
            var saved = harness.Entries.SaveFromTextAsync(null, $"# {routed.Title}\n`task` `!draft`\n", order).GetAwaiter().GetResult();
            Assert.IsNotType<Failure>(saved.Value);
        };

        var component = Render(harness);
        await OpenInboxAsync(component);
        var state = State(harness);
        var inbox = harness.Context.Services.GetRequiredService<InboxDesktopState>();
        var singles = 0;
        inbox.Routed += _ => singles++;

        await component.Find("[data-testid='inbox-select-toggle']").ClickAsync(new());
        await component.InvokeAsync(() => inbox.SetSelectAllVisible(true));
        await component.Find("[data-testid='inbox-bulk-backlog']").ClickAsync(new());
        await component.Find("[data-testid='inbox-route-panel-confirm']").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Contains(state.Rows, row => row.PreviewTitle == "First of the batch");
            Assert.Contains(state.Rows, row => row.PreviewTitle == "Second of the batch");
        });
        Assert.Equal(0, singles);
    }

    /// <summary>
    /// The other writer from outside the pane: a sync pull lands another
    /// device's task in the same database. The timestamp poll that used to
    /// notice it is gone, so the shell has to hear the worker and reload the
    /// pane — and only when a cycle applied something, since the worker raises
    /// at both ends of every cycle including the ones that changed nothing.
    /// </summary>
    [Fact]
    public async Task A_sync_pull_that_applies_a_task_reloads_the_tasks_pane()
    {
        var pulled = new TaskItem("Pulled from the other machine", string.Empty, EntryType.Task);
        using var harness = CreateHarness(inboxOpenOnStart: false, pull: pulled);

        var component = Render(harness);
        var state = State(harness);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='backlog-pane']")));
        Assert.Empty(state.Rows);

        var worker = harness.Context.Services.GetRequiredService<TaskSyncWorker>();
        worker.RequestSync();

        component.WaitForAssertion(
            () => Assert.Contains(state.Rows, row => row.PreviewTitle == "Pulled from the other machine"),
            TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// The Inbox is re-read after a sync only for a cycle that brought something:
    /// one that applied a change, read once however many times the worker raised
    /// for it. A cycle that applied nothing — the worker runs one every five
    /// minutes, and raises at both ends of each — reads nothing and draws nothing.
    /// </summary>
    [Fact]
    public async Task A_sync_cycle_rereads_the_inbox_once_when_it_applied_something_and_not_when_it_applied_nothing()
    {
        var pulled = new TaskItem("Pulled while the inbox was open", string.Empty, EntryType.Task);
        using var harness = CreateHarness(pull: pulled);
        var component = Render(harness);
        await OpenInboxAsync(component);

        var reads = 0;
        harness.Inbox.BeforeSnapshot = () =>
        {
            Interlocked.Increment(ref reads);
            return Task.CompletedTask;
        };
        var worker = harness.Context.Services.GetRequiredService<TaskSyncWorker>();

        await RunCycleAsync(component, worker);

        component.WaitForAssertion(
            () => Assert.Contains(State(harness).Rows, row => row.PreviewTitle == "Pulled while the inbox was open"),
            TimeSpan.FromSeconds(10));
        component.WaitForAssertion(() => Assert.Equal(1, Volatile.Read(ref reads)));
        Assert.Equal(1, worker.LastSummary?.Applied);

        var shellBefore = ShellRenderCount.Shell(component);

        await RunCycleAsync(component, worker);

        Assert.Equal(0, worker.LastSummary?.Applied);
        Assert.Equal(1, Volatile.Read(ref reads));
        Assert.Equal(shellBefore, ShellRenderCount.Shell(component));
    }

    /// <summary>A cycle that failed may have applied pages before it did, and says
    /// nothing about how many, so the Inbox is re-read after it.</summary>
    [Fact]
    public async Task A_sync_cycle_that_failed_rereads_the_inbox()
    {
        var pulled = new TaskItem("Pulled before the replica failed", string.Empty, EntryType.Task);
        using var harness = CreateHarness(pull: pulled);
        var component = Render(harness);
        await OpenInboxAsync(component);

        var worker = harness.Context.Services.GetRequiredService<TaskSyncWorker>();
        await RunCycleAsync(component, worker);
        component.WaitForAssertion(
            () => Assert.Contains(State(harness).Rows, row => row.PreviewTitle == "Pulled before the replica failed"),
            TimeSpan.FromSeconds(10));

        var reads = 0;
        harness.Inbox.BeforeSnapshot = () =>
        {
            Interlocked.Increment(ref reads);
            return Task.CompletedTask;
        };
        harness.Replica!.Failing = true;

        await RunCycleAsync(component, worker);

        Assert.NotNull(worker.LastError);
        component.WaitForAssertion(() => Assert.True(Volatile.Read(ref reads) >= 1));
    }

    [Fact]
    public async Task A_sync_cycle_that_applied_a_task_is_shown_once_when_an_idle_cycle_ends_before_the_renderer_is_free()
    {
        var pulled = new TaskItem("Pulled while the renderer was busy", string.Empty, EntryType.Task);
        using var harness = CreateHarness(pull: pulled);
        var component = Render(harness);
        await OpenInboxAsync(component);
        var reads = 0;
        harness.Inbox.BeforeSnapshot = () =>
        {
            Interlocked.Increment(ref reads);
            return Task.CompletedTask;
        };
        var worker = harness.Context.Services.GetRequiredService<TaskSyncWorker>();

        await using (HeldRenderer.Hold(component))
        {
            await RunCycleToItsLastRaiseAsync(worker);
            Assert.Equal(1, worker.LastSummary?.Applied);
            await RunCycleToItsLastRaiseAsync(worker);
            Assert.Equal(0, worker.LastSummary?.Applied);
        }

        await WaitForRowAsync(component, harness, "Pulled while the renderer was busy");
        await WaitForReadAsync(() => Volatile.Read(ref reads));
        await component.InvokeAsync(() => { });
        Assert.Equal(1, Volatile.Read(ref reads));
    }

    [Fact]
    public async Task A_sync_cycle_that_applied_a_task_is_shown_while_the_next_cycle_is_still_in_flight()
    {
        var pulled = new TaskItem("Pulled before the next cycle began", string.Empty, EntryType.Task);
        using var harness = CreateHarness(pull: pulled);
        var component = Render(harness);
        await OpenInboxAsync(component);
        var worker = harness.Context.Services.GetRequiredService<TaskSyncWorker>();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var nextCycle = Task.CompletedTask;

        try
        {
            await using (HeldRenderer.Hold(component))
            {
                await RunCycleToItsLastRaiseAsync(worker);
                Assert.Equal(1, worker.LastSummary?.Applied);

                harness.Replica!.BeforeAnswer = () =>
                {
                    asked.TrySetResult();
                    return answer.Task;
                };
                nextCycle = RunCycleToItsLastRaiseAsync(worker, TimeSpan.FromSeconds(30));
                await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            }

            await WaitForRowAsync(component, harness, "Pulled before the next cycle began");
            Assert.True(worker.IsSyncing);
        }
        finally
        {
            answer.TrySetResult();
            await nextCycle;
        }
    }

    [Fact]
    public async Task A_sync_cycle_that_failed_rereads_the_inbox_when_the_next_one_succeeds_before_the_renderer_is_free()
    {
        using var harness = CreateHarness(pull: new TaskItem("Already here", string.Empty, EntryType.Task));
        var component = Render(harness);
        await OpenInboxAsync(component);
        var worker = harness.Context.Services.GetRequiredService<TaskSyncWorker>();
        await RunCycleAsync(component, worker);
        component.WaitForAssertion(
            () => Assert.Contains(State(harness).Rows, row => row.PreviewTitle == "Already here"),
            TimeSpan.FromSeconds(10));
        var reads = 0;

        await using (HeldRenderer.Hold(component))
        {
            harness.Inbox.BeforeSnapshot = () =>
            {
                Interlocked.Increment(ref reads);
                return Task.CompletedTask;
            };
            harness.Replica!.Failing = true;
            await RunCycleToItsLastRaiseAsync(worker);
            Assert.NotNull(worker.LastError);

            harness.Replica.Failing = false;
            await RunCycleToItsLastRaiseAsync(worker);
            Assert.Null(worker.LastError);
            Assert.Equal(0, worker.LastSummary?.Applied);
        }

        await WaitForReadAsync(() => Volatile.Read(ref reads));
    }

    /// <summary>
    /// The third writer from outside the pane: the app's own MCP server, which an
    /// agent uses to move an entry along while the person watches the list. It
    /// writes through the same use cases the pane does, on a request thread, and
    /// the pane used to go on showing the old status until the app restarted —
    /// nothing told it, because only the sync worker listened to the signal.
    /// </summary>
    [Fact]
    public async Task A_task_written_outside_the_pane_reloads_the_tasks_pane()
    {
        using var harness = CreateHarness(inboxOpenOnStart: false);
        var saved = Assert.IsType<Ok<SaveTaskFromText.Response>>((await harness.Entries.SaveFromTextAsync(null, "# Moved along by an agent\n`task` `!ready`\n", 0, cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        var component = Render(harness);
        var state = State(harness);
        component.WaitForAssertion(() => Assert.Contains(
            state.Rows, row => row.PreviewTitle == "Moved along by an agent" && row.Status == EntryStatus.Ready));

        // Off the renderer's thread, as a request to the MCP endpoint is.
        var moved = await Task.Run(() => harness.Entries.SaveFromTextAsync(
            saved.Entry.Id, "# Moved along by an agent\n`task` `!done`\n", 0));
        Assert.IsNotType<Failure>(moved.Value);

        component.WaitForAssertion(
            () => Assert.Contains(
                state.Rows, row => row.PreviewTitle == "Moved along by an agent" && row.Status == EntryStatus.Done),
            TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// An assistant's "remind me to…" lands in the open Inbox, and its archive
    /// takes the row away again, without a reload by hand: the MCP tools write
    /// through the same handlers the pane sends to, on a request thread, and the
    /// write is announced on the Inbox's change notice. The row being read stays
    /// chosen and focus stays where it was.
    /// </summary>
    [Fact]
    public async Task An_item_captured_and_archived_over_mcp_reaches_the_open_inbox_without_moving_the_selection()
    {
        using var harness = CreateHarness();
        var reading = harness.Inbox.Seed("Being read");

        var component = Render(harness);
        await OpenInboxAsync(component);
        await component.Find($"[data-testid='inbox-item-{reading.Id:D}']").ClickAsync(new());

        var inbox = harness.Context.Services.GetRequiredService<InboxDesktopState>();
        Assert.Equal(reading.Id, inbox.SelectedItemId);
        Assert.Equal(1, inbox.QueueHealth.Unprocessed);
        var focusCalls = harness.Context.JSInterop.Invocations["backlogFocus"].Count;

        // The tools over the pane's own handlers, each write announced as the module's event
        // handler announces a committed one.
        var notice = harness.Context.Services.GetRequiredService<InboxChangeNotice>();
        var capture = new CaptureToInbox.Tool(new CaptureToInbox.Handler(Announced(harness.Inbox.Handlers.CaptureItem, notice)));
        var archive = new ArchiveInboxItem.Tool(new ArchiveInboxItem.Handler(Announced(harness.Inbox.Handlers.ArchiveItem, notice), new FakeInboxReads(harness.Inbox)));

        // Off the renderer's thread, as a request to the MCP endpoint is.
        var captured = await Task.Run(() => capture.CaptureAsync("Remind me to call the plumber"));

        component.WaitForAssertion(
            () => Assert.NotEmpty(component.FindAll($"[data-testid='inbox-item-{captured.Id:D}']")),
            TimeSpan.FromSeconds(10));
        Assert.Equal(2, inbox.QueueHealth.Unprocessed);
        Assert.Equal(reading.Id, inbox.SelectedItemId);

        await Task.Run(() => archive.ArchiveAsync(captured.Id));

        component.WaitForAssertion(
            () => Assert.Empty(component.FindAll($"[data-testid='inbox-item-{captured.Id:D}']")),
            TimeSpan.FromSeconds(10));
        Assert.Equal(1, inbox.QueueHealth.Unprocessed);
        Assert.Equal(reading.Id, inbox.SelectedItemId);

        // The row being read archived from elsewhere stays chosen, as an archive in
        // the pane leaves it: the queue count drops, the reader is not moved.
        await Task.Run(() => archive.ArchiveAsync(reading.Id));

        component.WaitForAssertion(() => Assert.Equal(0, inbox.QueueHealth.Unprocessed), TimeSpan.FromSeconds(10));
        Assert.Equal(reading.Id, inbox.SelectedItemId);
        Assert.Equal(focusCalls, harness.Context.JSInterop.Invocations["backlogFocus"].Count);
    }

    /// <summary>
    /// The recording write-back writes a note while it is open (local ADR 0095 §8):
    /// the transcript appended to the body and the recording taken off it in one save, then
    /// the Inbox's change signal raised off the renderer's thread. The open note shows the
    /// transcript and no recording row, and the reader is not moved.
    /// </summary>
    [Fact]
    public async Task A_transcript_written_in_the_background_reaches_the_open_note_and_its_recording_row_goes()
    {
        using var harness = CreateHarness();
        var note = harness.Inbox.Seed("Planning call", ContentKind.Note, channel: "mobile", bodyMd: "Agenda.");
        var recording = new InboxAttachmentDto(Guid.NewGuid(), "Recording · 47:12", "audio/aac", 18_400_000, IsImage: false, Downloaded: true, LastError: null);
        harness.Inbox.SeedAttachments(note.Id, recording);

        var component = Render(harness);
        await OpenInboxAsync(component);
        await component.Find($"[data-testid='inbox-item-{note.Id:D}']").ClickAsync(new());

        var inbox = harness.Context.Services.GetRequiredService<InboxDesktopState>();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll($"[data-testid='inbox-attachment-row-{recording.Id:N}']")));
        Assert.Equal(note.Id, inbox.SelectedItemId);

        // The store is written before the signal, as the worker's save is; the signal comes
        // off the renderer's thread, as the worker's does. Written here, not inside the task,
        // so the fake's list never changes while the renderer reads it.
        harness.Inbox.Rewrite(note.Id, item => item with
        {
            BodyMd = "Agenda.\n\n## Transcript\n\n[00:00:00] We agreed the budget.\n\n## Summary\n\nThe budget was agreed.",
            Attachments = [],
        });
        var signal = harness.Context.Services.GetRequiredService<InboxChangeNotice>();
        await Task.Run(signal.Raise, TestContext.Current.CancellationToken);

        component.WaitForAssertion(
            () => Assert.Contains("We agreed the budget.", component.Find("[data-testid='inbox-detail-body']").TextContent, StringComparison.Ordinal),
            TimeSpan.FromSeconds(10));
        Assert.Empty(component.FindAll($"[data-testid='inbox-attachment-row-{recording.Id:N}']"));
        Assert.Equal(note.Id, inbox.SelectedItemId);
    }

    [Fact]
    public async Task The_inbox_loads_when_it_first_shows_and_not_before()
    {
        using var harness = CreateHarness(inboxOpenOnStart: false);

        var component = Render(harness);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='inbox-pane-option']")));

        Assert.Equal(0, harness.Inbox.EnsureDefaultOrganizerCalls);

        await OpenInboxAsync(component);

        Assert.Equal(1, harness.Inbox.EnsureDefaultOrganizerCalls);
        Assert.NotEmpty(component.FindAll("[data-testid='inbox-nav-ungrouped']"));
    }

    /// <summary>The resurface sweep runs on every opening of the Inbox, not just
    /// the first: a deferred item that came due while it was closed is back in the
    /// queue when it opens again.</summary>
    [Fact]
    public async Task Every_opening_of_the_inbox_runs_the_resurface_sweep()
    {
        using var harness = CreateHarness(inboxOpenOnStart: false);

        var component = Render(harness);
        await OpenInboxAsync(component);
        Assert.Equal(1, harness.Inbox.ResurfaceDueCalls);

        harness.Inbox.Seed("Came due while closed", status: InboxStatus.Deferred, deferredUntil: DateOnly.FromDateTime(harness.Inbox.Now.DateTime));

        // A press on its own option leaves the Inbox for the view under it.
        await component.Find("[data-testid='inbox-pane-option']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Equal("false", component.Find("[data-testid='inbox-pane-option']").GetAttribute("aria-pressed")));
        Assert.Equal(1, harness.Inbox.ResurfaceDueCalls);

        await component.Find("[data-testid='inbox-pane-option']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Equal(2, harness.Inbox.ResurfaceDueCalls));
        component.WaitForAssertion(() => Assert.Contains(
            component.FindAll("[data-testid='inbox-pane-item']"), row => row.TextContent.Contains("Came due while closed", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_change_in_the_inbox_re_renders_the_shell()
    {
        using var harness = CreateHarness();

        var component = Render(harness);
        await OpenInboxAsync(component);

        Assert.Empty(component.FindAll("[data-testid='inbox-pane-item']"));

        // Something arrives behind the pane's back — a pull, say — and the state
        // is told to reload; the shell hears Changed and draws the row.
        harness.Inbox.Seed("Arrived by sync", channel: "mobile");
        await component.InvokeAsync(() => harness.Context.Services.GetRequiredService<InboxDesktopState>().ReloadAsync());

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='inbox-pane-item']")));
    }

    /// <summary>Escape is the Inbox's own key — it leaves triage for the list — so
    /// the shell's document-level Escape, which closes every other takeover, leaves
    /// the Inbox on screen.</summary>
    [Fact]
    public async Task Escape_heard_at_the_document_does_not_leave_the_inbox()
    {
        using var harness = CreateHarness();

        var component = Render(harness);
        await OpenInboxAsync(component);

        await component.InvokeAsync(() => component.Instance.CloseSurfaceOnEscapeAsync());

        Assert.NotEmpty(component.FindAll("[data-testid='inbox-surface']"));
        Assert.Equal("inbox", harness.ShellNavigation.LastSurface);
    }

    /// <summary>Opening the Inbox puts focus inside its pane, not on the surface
    /// around it: the Inbox's keys are heard only with focus in the pane, so j, k,
    /// t and Escape out of triage work without a click first.</summary>
    [Fact]
    public async Task Opening_the_inbox_moves_focus_into_its_pane()
    {
        using var harness = CreateHarness(inboxOpenOnStart: false);

        var component = Render(harness);
        await OpenInboxAsync(component);

        component.WaitForAssertion(() => Assert.Contains(
            harness.Context.JSInterop.Invocations["backlogFocus"],
            invocation => Equals(invocation.Arguments[0], "inbox-pane")));
        Assert.Empty(harness.Context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);
        Assert.Equal("-1", component.Find("[data-testid='inbox-pane']").GetAttribute("tabindex"));
    }

    // --- Driving it -------------------------------------------------------

    private static async Task OpenInboxAsync(IRenderedComponent<Home> component)
    {
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='inbox-pane-option']")));

        if (component.FindAll("[data-testid='inbox-pane']").Count == 0)
        {
            await component.Find("[data-testid='inbox-pane-option']").ClickAsync(new());
        }

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='inbox-pane-list'], [data-testid='inbox-pane-empty']")));
    }

    /// <summary>
    /// One whole sync cycle, and everything the shell queued on hearing it. A cycle
    /// that runs raises the worker's Changed twice, at its start and at its end;
    /// the shell subscribed first, so by the second raise here it has queued its
    /// answer to both, and the empty dispatch after it runs behind them.
    /// </summary>
    private static async Task RunCycleAsync(IRenderedComponent<Home> component, TaskSyncWorker worker)
    {
        await RunCycleToItsLastRaiseAsync(worker);
        await component.InvokeAsync(() => { });
    }

    /// <summary>One whole sync cycle without a dispatch to the shell, so it can run while
    /// the renderer is held.</summary>
    private static async Task RunCycleToItsLastRaiseAsync(TaskSyncWorker worker, TimeSpan? patience = null)
    {
        var raises = 0;
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged()
        {
            if (Interlocked.Increment(ref raises) == 2) finished.TrySetResult();
        }

        worker.Changed += OnChanged;
        try
        {
            worker.RequestSync();
            await finished.Task.WaitAsync(patience ?? TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            worker.Changed -= OnChanged;
        }
    }

    private static Task WaitForRowAsync(IRenderedComponent<Home> component, Harness harness, string title) =>
        Polling.WaitUntilAsync(
            () => component.InvokeAsync(() => State(harness).Rows.Any(row => row.PreviewTitle == title)),
            () => $"The Tasks pane never showed \"{title}\".");

    /// <summary>Polled, not awaited on a render: a re-read that finds nothing new may draw nothing.</summary>
    private static Task WaitForReadAsync(Func<int> reads) =>
        Polling.WaitUntilAsync(() => Task.FromResult(reads() >= 1), () => "The Inbox was never re-read.");

    /// <summary>
    /// The renderer kept busy until disposed, so whatever the shell dispatches meanwhile
    /// queues. An idle bUnit dispatcher may run a dispatch inline, on the raising thread.
    /// </summary>
    private sealed class HeldRenderer : IAsyncDisposable
    {
        private readonly ManualResetEventSlim _released = new();
        private readonly Task _holding;

        private HeldRenderer(IRenderedComponent<Home> component, ManualResetEventSlim occupied) =>
            // A thread of its own: a blocked pool thread could starve the cycles run meanwhile.
            _holding = Task.Factory.StartNew(
                () => component.InvokeAsync(() =>
                {
                    occupied.Set();
                    Assert.True(_released.Wait(TimeSpan.FromSeconds(60)), "The renderer was never released.");
                }),
                TestContext.Current.CancellationToken,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Unwrap();

        public static HeldRenderer Hold(IRenderedComponent<Home> component)
        {
            using var occupied = new ManualResetEventSlim();
            var held = new HeldRenderer(component, occupied);
            Assert.True(occupied.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), "The renderer was never free to be held.");
            return held;
        }

        public async ValueTask DisposeAsync()
        {
            _released.Set();
            await _holding.WaitAsync(TimeSpan.FromSeconds(10));
            _released.Dispose();
        }
    }

    private static TasksDesktopState State(Harness harness) =>
        harness.Context.Services.GetRequiredService<TasksDesktopState>();

    private static IRenderedComponent<Home> Render(Harness harness)
    {
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;
        return harness.Context.Render<Home>();
    }

    /// <summary>
    /// The shell with the Inbox, and everything that would put extra chrome or a
    /// network call in the way off. The Inbox has no flag; it is there whenever its
    /// surface is registered.
    /// </summary>
    private static Harness CreateHarness(bool inboxOpenOnStart = true, TaskItem? pull = null, bool startOnRoadmap = false)
    {
        var temp = new TemporaryDirectory("backlog-inbox-wiring-tests");
        var root = temp.Path;
        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var featureSettings = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        var shellNavigation = new ShellNavigationStore(Path.Combine(root, "shell", "shell-navigation.json"));

        // The Inbox on screen on start, over the Tasks view, unless the test is
        // about opening it — or over the Roadmap view, when the test is about
        // routing leaving the view alone.
        if (inboxOpenOnStart) shellNavigation.SetLastSurface("Inbox");
        if (startOnRoadmap) shellNavigation.SetLastView("Roadmap");

        _ = featureSettings.SetEnabled(SessionFeatures.Sessions, false);
        _ = featureSettings.SetEnabled(TasksFeatures.GitHubIntegration, false);

        var gitHub = new GitHubIntegration(gitHubSettings, new StubGitHubClient(), new StubProbe());

        var context = new BunitContext();
        context.Services.AddShellStorePorts();
        context.Services.AddSingleton(store);
        context.Services.AddSingleton<IAppFeatureSettings>(featureSettings);
        context.Services.AddShellSurfaces();
        context.Services.AddSingleton(shellNavigation);
        context.Services.AddSingleton(gitHubSettings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton(new FeedbackReporter(new GitHubIssueFiling(gitHub)));
        context.Services.AddSingleton<IAgentSessionSource>(new StubSessionSource());
        context.Services.AddSingleton<IAppUpdateService, UnsupportedAppUpdateService>();
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHubSettings, store));
        PlanCalls.AddTo(context.Services, sp =>
            TasksTestHost.PlanningFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        context.Services.AddSingleton<IRoadmapItemRollup>(sp =>
            new Backlog.Modules.Work.FileSystem.RoadmapItemRollupService(
                TasksTestHost.EntriesFor(sp.GetRequiredService<WorkspaceSettingsStore>()),
                () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory));
        context.Services.AddSingleton<IImportedPlanSource>(sp =>
            TasksTestHost.ImportedPlansFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        context.Services.AddSingleton<IRoadmapWorkChanges>(TasksTestHost.WorkChanges());
        context.Services.AddSingleton(TasksTestHost.UntouchedPace());
        context.Services.AddSingleton<IRoadmapActualHours>(new ScriptedActualHours());
        context.Services.AddSingleton<IRoadmapViewPreferences>(new Backlog.Modules.Work.FileSystem.RoadmapViewPreferences(null));
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<TechnologyDevbookService>();
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        _ = context.Services.AddUnavailableInsights("backlog", "backlog-ide");
        context.Services.AddScoped(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));

        // Home answers the Inbox's Capture button through the module's runner and
        // injects it hard, so a host that renders Home composes the module and
        // picks where its sources are kept, the same as the application hosts do.
        context.Services.AddSingleton<ICaptureSourceSettings>(
            new CaptureSourcesSettingsStore(Path.Combine(root, "capture", "capture-sources.json")));
        context.Services.AddSingleton<ICaptureRunLog>(
            new CaptureRunLogStore(Path.Combine(root, "capture", "capture-runs.json")));
        context.Services.AddSingleton<ICaptureTargetLedger>(
            new CaptureTargetLedgerStore(Path.Combine(root, "capture", "capture-targets.json")));
        context.Services.AddCaptureModule();
        InboxTestHost.AddCaptureDelivery(context.Services);

        // One change notice and one set of use cases for the pane and for the
        // test's writes outside it, which is how the hosts compose them: the
        // MCP server's tools and the pane both hold the singleton TaskHandlersDouble.
        var taskWrites = new TaskChangeNotice();
        var entries = TasksTestHost.EntriesFor(TasksTestHost.RepositoryFor(store), changes: taskWrites);

        TasksTestHost.AddToastChannel(context.Services);
        context.Services.AddScoped(sp => new TasksDesktopState(
            TasksTestHost.TaskStoreFor(sp.GetRequiredService<WorkspaceSettingsStore>()),
            entries.DesktopHandlers(),
            sp.GetRequiredService<GitHubIntegration>(),
            TasksCopilotCli.Unavailable,
            taskWrites: taskWrites));
        // One Inbox change signal for the process, as the hosts compose it: the
        // MCP tools raise it and every window's Inbox state hears it.
        context.Services.AddSingleton<InboxChangeNotice>();
        context.Services.AddSingleton<IInboxChangeNotice>(sp => sp.GetRequiredService<InboxChangeNotice>());
        var inbox = InboxTestHost.AddInboxState(context.Services);

        // A task sync worker over a scripted replica that hands back one task,
        // writing through the same repository the pane reads. The real session
        // and the real worker, for the reason SettingsDevicesTests composes
        // them: what is under test is the shell hearing what the exchange did.
        OnePullReplica? replica = null;
        if (pull is not null)
        {
            _ = featureSettings.SetEnabled(SyncFeatures.Sync, true);
            var credentials = new InMemoryDeviceCredentialStore(
                new DeviceCredential(Guid.NewGuid(), Guid.NewGuid(), "Workshop PC", "a-registration-credential"));
            replica = new OnePullReplica(pull);
            var http = new HttpClient(replica) { BaseAddress = new Uri("https://sync.test") };
            var tasks = TasksTestHost.RepositoryFor(store);
            var syncState = new SettingsDevicesTests.ForgetfulTaskSyncStateStore();

            context.Services.AddSingleton<IDeviceCredentialStore>(credentials);
            context.Services.AddSingleton<ITaskSyncStateStore>(syncState);
            context.Services.AddSingleton(_ => new TaskSyncSession(
                new TaskSyncClient(http), new TaskFeedMerge(new TaskReplication(tasks)), new TaskReplication(tasks), syncState, credentials, TimeProvider.System));
            context.Services.AddSingleton(sp => new TaskSyncWorker(
                sp, featureSettings, credentials, syncState, new FakeTimeProvider()));
            // Home reads the loop through Sync's published port, as AddTaskSyncClient registers it.
            context.Services.AddSingleton<ITaskSyncCycles>(sp => sp.GetRequiredService<TaskSyncWorker>());
        }

        return new Harness(temp, context, shellNavigation, entries, inbox, replica);
    }

    private sealed record Harness(
        TemporaryDirectory Temp,
        BunitContext Context,
        ShellNavigationStore ShellNavigation,
        TaskHandlersDouble Entries,
        FakeInboxItems Inbox,
        OnePullReplica? Replica = null) : IDisposable
    {
        public void Dispose()
        {
            Context.Dispose();
            TestDatabases.Release(Temp.Path);
            Temp.Dispose();
        }
    }

    /// <summary>A replica with one task to give: every push is accepted and
    /// the first pull hands the task back, on a cursor that then stays put —
    /// until it is told to fail, when every pull is refused. Every request waits
    /// for <see cref="BeforeAnswer"/> first, when it is set.</summary>
    private sealed class OnePullReplica(TaskItem task) : HttpMessageHandler
    {
        public bool Failing { get; set; }

        public Func<Task>? BeforeAnswer { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (BeforeAnswer is { } before) await before().WaitAsync(cancellationToken);

            if (Failing && request.Method != HttpMethod.Post)
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            if (request.Method == HttpMethod.Post)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { accepted = 0 })
                };
            }

            var firstPull = !request.RequestUri!.Query.Contains("since=cursor-1", StringComparison.Ordinal);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    tasks = firstPull
                        ? new[] { new { change = TaskReplicaDocuments.ToChange(task), deviceId = Guid.NewGuid(), serverTimestamp = 100L } }
                        : [],
                    since = "cursor-1",
                    hasMore = false
                })
            };
        }
    }

    /// <summary>A handler that announces its write on <paramref name="notice"/> once it lands, as the
    /// module's event handler does after a command over the real store commits.</summary>
    private static ICommandHandler<CaptureItem.Command, Result<InboxItemDto>> Announced(
        ICommandHandler<CaptureItem.Command, Result<InboxItemDto>> inner, InboxChangeNotice notice) =>
        new AnnouncingHandler<CaptureItem.Command, Result<InboxItemDto>>(inner, notice, result => result.Value is not Failure);

    private static ICommandHandler<ArchiveItem.Command, Result> Announced(
        ICommandHandler<ArchiveItem.Command, Result> inner, InboxChangeNotice notice) =>
        new AnnouncingHandler<ArchiveItem.Command, Result>(inner, notice, result => result.Value is not Failure);

    private sealed class AnnouncingHandler<TCommand, TResult>(
        ICommandHandler<TCommand, TResult> inner, InboxChangeNotice notice, Func<TResult, bool> landed)
        : ICommandHandler<TCommand, TResult>
    {
        public async Task<TResult> Handle(TCommand command, CancellationToken cancellationToken = default)
        {
            var result = await inner.Handle(command, cancellationToken);
            if (landed(result)) notice.Raise();
            return result;
        }
    }

    /// <summary>The fake's items, read as the tools read the module's.</summary>
    private sealed class FakeInboxReads(FakeInboxItems inbox) : IInboxReads
    {
        public async Task<IReadOnlyList<InboxItemDto>> ListItemsAsync(CancellationToken cancellationToken = default) =>
            (await inbox.GetSnapshotAsync(cancellationToken)).Items;

        public Task<IReadOnlyList<InboxListDto>> ListListsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<InboxGroupDto>> ListGroupsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<InboxNoteDto>> ListPendingNotesAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<string>> DownloadedAttachmentPathAsync(Guid itemId, Guid attachmentId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
