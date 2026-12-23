using System.Globalization;
using Microsoft.AspNetCore.Components.Web;
using Bunit;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The scheduling and dependency controls on an entry: due date, reminder, repeat,
/// My Day, what it waits on, and the entry that waits on it.
/// <para>
/// Every one of them writes by rewriting the metadata line, which is why almost
/// every assertion here is about <c>RawText</c>. That is not indirection: the text
/// <em>is</em> the entry, so a control that changed a field without changing the
/// text would have changed nothing that survives a save. Pressing the control and
/// typing the token are the same edit arriving by two routes, and these tests are
/// what says so.
/// </para>
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class EntryScheduleControlsTests
{
    /// <summary>Writing an entry leaves it open in the detail pane, which is where
    /// all of them live. Body text is no longer load-bearing — see
    /// <see cref="A_title_only_entry_reaches_the_controls_too"/> — but it keeps this
    /// entry recognisable as the one the other tests are about.</summary>
    private const string ExpandedEntry =
        "# Deploy SpecManager\n" +
        "`task` `*high` `!ready` `@backlog`\n\n" +
        "Ship it before the demo.\n";

    private static string TodayToken =>
        DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [Fact]
    public async Task The_open_entry_offers_all_of_them()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();

        foreach (var testId in new[]
                 {
                     "entry-action-myday",
                     "entry-action-due",
                     "entry-action-remind",
                     "entry-action-repeat",
                     "entry-action-depends",
                     "entry-action-followup",
                     "entry-action-blocked"
                 })
        {
            Assert.Single(pane.FindAll($"[data-testid='{testId}']"));
        }
    }

    /// <summary>
    /// An entry with nothing but a title and a metadata line reaches the controls.
    /// <para>
    /// This is the gap the move closed. The five rows used to live under an expanded
    /// entry in the list, and a one-line entry — the ordinary shape of a quick
    /// capture — had no expanded state to put them in, so the only way to give one a
    /// due date was to type the token. Which row is open is now a fact about the pane
    /// beside the list rather than about how much has been written in the row.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_title_only_entry_reaches_the_controls_too()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Ask about the trial length\n`task` `*medium` `!draft`\n");

        Assert.False(row.HasExpandableContent);

        var pane = host.Render();

        Assert.Single(pane.FindAll("[data-testid='entry-action-myday']"));
        Assert.Single(pane.FindAll("[data-testid='entry-action-due']"));
    }

    /// <summary>Nothing open, nothing offered. The controls belong to one entry, so
    /// a pane with no entry in it has none of them — and the list beside it stays a
    /// list rather than becoming a stack of control rows per entry.</summary>
    [Fact]
    public async Task A_closed_pane_offers_none_of_them()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(ExpandedEntry);
        await host.State.SelectAsync(null);

        var pane = host.Render();

        Assert.Empty(pane.FindAll("[data-testid='entry-action-myday']"));
        Assert.Empty(pane.FindAll("[data-testid='entry-action-due']"));

        // Not a placeholder either: the pane is gone rather than empty, which is
        // asserted in full by TasksDetailPaneTests.
        Assert.Empty(pane.FindAll("[data-testid='entry-detail']"));
    }

    // --- My Day ------------------------------------------------------------

    [Fact]
    public async Task My_day_stamps_today_and_pressing_again_clears_it()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-myday-set']").ClickAsync(new());

        Assert.Equal(DateOnly.FromDateTime(DateTime.Now), row.PreviewInMyDayOn);
        Assert.Contains($"`myday:{TodayToken}`", row.RawText, StringComparison.Ordinal);

        // Togglable, so no ✕ — pressing it again is how it comes off.
        Assert.Empty(pane.FindAll("[data-testid='entry-action-myday-clear']"));

        await pane.Find("[data-testid='entry-action-myday-set']").ClickAsync(new());

        Assert.Null(row.PreviewInMyDayOn);
        Assert.DoesNotContain("myday:", row.RawText, StringComparison.Ordinal);
    }

    // --- Marked blocked ------------------------------------------------------

    /// <summary>The detail pane's hand-set block is a toggle like My Day:
    /// pressing it marks the entry blocked as of today and says since when,
    /// pressing again unblocks it, and there is no ✕. Nothing else on the line
    /// moves either way.</summary>
    [Fact]
    public async Task Mark_as_blocked_stamps_today_and_pressing_again_unblocks()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        Assert.Contains("Mark as blocked", pane.Find("[data-testid='entry-action-blocked']").TextContent, StringComparison.Ordinal);

        await pane.Find("[data-testid='entry-action-blocked-set']").ClickAsync(new());

        var today = DateOnly.FromDateTime(DateTime.Now);
        Assert.Equal(today, row.PreviewBlockedSince);
        Assert.Contains($"`blocked:{TodayToken}`", row.RawText, StringComparison.Ordinal);
        var label = pane.Find("[data-testid='entry-action-blocked']").TextContent;
        Assert.Contains("Blocked since", label, StringComparison.Ordinal);
        Assert.Contains(today.ToString("d", CultureInfo.CurrentCulture), label, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("[data-testid='entry-action-blocked-clear']"));

        await pane.Find("[data-testid='entry-action-blocked-set']").ClickAsync(new());

        Assert.Null(row.PreviewBlockedSince);
        Assert.DoesNotContain("blocked:", row.RawText, StringComparison.Ordinal);
        Assert.Contains("`task` `*high` `!ready` `@backlog`", row.RawText, StringComparison.Ordinal);
    }

    /// <summary>
    /// Both places a task can be copied from refuse while a person has it marked
    /// blocked — the list row's copy and the open entry's heading copy — each
    /// staying in its slot, disabled, with the reason. Unblocking gives both back.
    /// </summary>
    [Fact]
    public async Task A_task_marked_blocked_cannot_be_copied_from_the_row_or_the_open_entry()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);
        await host.State.ChangeBlockedAsync(row, blocked: true, new DateOnly(2026, 10, 5));

        var pane = host.Render();

        var rowCopy = pane.Find($"[data-testid='entry-list-{row.TaskId}-copy']");
        var panelCopy = pane.Find("[data-testid='entry-panel-copy']");

        Assert.True(rowCopy.HasAttribute("disabled"));
        Assert.True(panelCopy.HasAttribute("disabled"));
        Assert.Equal("true", panelCopy.GetAttribute("aria-disabled"));
        Assert.Equal("Blocked — unblock to copy", pane.Find(".task-panel__copy").GetAttribute("title"));

        await host.State.ChangeBlockedAsync(row, blocked: false, new DateOnly(2026, 10, 5));
        pane.Render();

        Assert.False(pane.Find($"[data-testid='entry-list-{row.TaskId}-copy']").HasAttribute("disabled"));
        Assert.False(pane.Find("[data-testid='entry-panel-copy']").HasAttribute("disabled"));
    }

    /// <summary>
    /// A row copied and then marked blocked inside the minute its confirmation
    /// stands does not go on saying "Copied" with a check beside a refusal: the
    /// moment the copy is refused, the confirmation is gone.
    /// </summary>
    [Fact]
    public async Task Marking_a_just_copied_row_blocked_clears_its_confirmation()
    {
        using var host = await TasksPaneHost.CreateAsync();
        host.Context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true).SetResult(true);
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        await pane.Find($"[data-testid='entry-list-{row.TaskId}-copy']").ClickAsync(new());

        Assert.Equal("Copied", pane.Find($"[data-testid='entry-list-{row.TaskId}-copy-status']").TextContent);

        await host.State.ChangeBlockedAsync(row, blocked: true, new DateOnly(2026, 10, 5));
        pane.Render();

        Assert.True(pane.Find($"[data-testid='entry-list-{row.TaskId}-copy']").HasAttribute("disabled"));
        Assert.Equal(string.Empty, pane.Find($"[data-testid='entry-list-{row.TaskId}-copy-status']").TextContent);
        Assert.Equal(
            "false",
            pane.Find($"[data-task-id='{row.TaskId}'] .task-item__copy").GetAttribute("data-copied"));
    }

    /// <summary>The chain's Blocked is not the hand-set mark: an entry waiting on
    /// another entry still copies from both places.</summary>
    [Fact]
    public async Task A_task_waiting_on_another_can_still_be_copied()
    {
        using var host = await TasksPaneHost.CreateAsync();

        // An id that names nothing still blocks — dropping it would let the chain
        // claim to be ready — which makes it the shortest way to a waiting row.
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `!ready` `after:a1b2c3`\n");

        var pane = host.Render();

        Assert.Contains("task-item--blocked", pane.Find($"[data-task-id='{row.TaskId}']").ClassList);
        Assert.False(pane.Find($"[data-testid='entry-list-{row.TaskId}-copy']").HasAttribute("disabled"));
        Assert.False(pane.Find("[data-testid='entry-panel-copy']").HasAttribute("disabled"));
    }

    /// <summary>A stamp from another day is not "in My Day": the decision expires
    /// by arithmetic against today's date rather than by anything sweeping the
    /// list. The control reads as unset, and pressing it writes today.</summary>
    [Fact]
    public async Task A_stamp_from_another_day_reads_as_not_in_my_day()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Deploy SpecManager\n`task` `myday:2020-01-01`\n\nShip it.\n");

        var pane = host.Render();
        var myDay = pane.Find("[data-testid='entry-action-myday-set']");

        Assert.Equal("false", myDay.GetAttribute("aria-pressed"));
        Assert.Contains("Add to My Day", myDay.TextContent, StringComparison.Ordinal);

        await myDay.ClickAsync(new());

        Assert.Equal(DateOnly.FromDateTime(DateTime.Now), row.PreviewInMyDayOn);
    }

    // --- Agenda time ---------------------------------------------------------

    /// <summary>An entry in today's My Day, which is the only kind the agenda
    /// control is offered for.</summary>
    private static string InMyDayEntry(string agenda = "") =>
        $"# Deploy SpecManager\n`task` `myday:{TodayToken}`{agenda}\n\nShip it before the demo.\n";

    /// <summary>
    /// The agenda control exists only beside today's My Day. An entry that is not in
    /// My Day, and one stamped for another day, have no day for a time to fall in —
    /// and taking an entry out of My Day takes the control and the time with it.
    /// </summary>
    [Fact]
    public async Task The_agenda_time_is_hidden_unless_the_entry_is_in_todays_my_day()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        Assert.Empty(pane.FindAll("[data-testid='entry-action-agenda']"));

        await pane.Find("[data-testid='entry-action-myday-set']").ClickAsync(new());
        Assert.Single(pane.FindAll("[data-testid='entry-action-agenda']"));

        await host.State.ChangeAgendaTimeAsync(row, new AgendaTime(new TimeOnly(10, 45), 45));
        pane.Render();
        Assert.Contains("`at:10:45` `for:45m`", row.RawText, StringComparison.Ordinal);

        await pane.Find("[data-testid='entry-action-myday-set']").ClickAsync(new());

        Assert.Empty(pane.FindAll("[data-testid='entry-action-agenda']"));
        Assert.DoesNotContain("at:", row.RawText, StringComparison.Ordinal);
        Assert.DoesNotContain("for:", row.RawText, StringComparison.Ordinal);
        Assert.Null(row.PreviewAgendaTime);
    }

    /// <summary>Leaving My Day with the agenda picker open closes it, so coming
    /// back to My Day does not find the picker already open.</summary>
    [Fact]
    public async Task Leaving_my_day_closes_an_open_agenda_picker()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(InMyDayEntry());

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-agenda-set']").ClickAsync(new());
        Assert.Single(pane.FindAll("[data-testid='entry-agenda-start-select']"));

        await pane.Find("[data-testid='entry-action-myday-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-action-myday-set']").ClickAsync(new());

        Assert.Single(pane.FindAll("[data-testid='entry-action-agenda']"));
        Assert.Empty(pane.FindAll("[data-testid='entry-agenda-start-select']"));
    }

    [Fact]
    public async Task A_my_day_stamp_from_another_day_offers_no_agenda_time()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Deploy SpecManager\n`task` `myday:2020-01-01` `at:10:45`\n\nShip it.\n");

        var pane = host.Render();

        Assert.Empty(pane.FindAll("[data-testid='entry-action-agenda']"));
        Assert.DoesNotContain("10:45–11:15", pane.Find($"[data-task-id='{row.TaskId}']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>
    /// Setting a time: a start from the quarter-hour select, then a length. The
    /// start alone writes <c>at:</c> with no <c>for:</c>, because 30 minutes is what
    /// a bare start means; the picker stays open on the length, and picking 45
    /// minutes writes <c>for:45m</c> and closes it. The row in the list then says
    /// the block, start to end.
    /// </summary>
    [Fact]
    public async Task Setting_an_agenda_time_writes_the_start_then_the_length()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(InMyDayEntry());

        var pane = host.Render();
        Assert.Contains("Set a time", pane.Find("[data-testid='entry-action-agenda']").TextContent, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("[data-testid='entry-agenda-start-select']"));

        await pane.Find("[data-testid='entry-action-agenda-set']").ClickAsync(new());

        // Quarter hours and nothing between them, plus the empty "No time".
        var starts = pane.FindAll("[data-testid='entry-agenda-start-select'] option")
            .Select(option => option.GetAttribute("value"))
            .Where(value => !string.IsNullOrEmpty(value))
            .ToList();
        Assert.Equal(96, starts.Count);
        Assert.Equal("00:00", starts[0]);
        Assert.Equal("10:45", starts[43]);
        Assert.Equal("23:45", starts[^1]);

        // No length until there is a start to be the length of.
        Assert.Empty(pane.FindAll("[data-testid='entry-agenda-duration-select']"));

        await pane.Find("[data-testid='entry-agenda-start-select'] select").ChangeAsync(new() { Value = "10:45" });

        Assert.Equal(new AgendaTime(new TimeOnly(10, 45)), row.PreviewAgendaTime);
        Assert.Contains($"`myday:{TodayToken}` `at:10:45`", row.RawText, StringComparison.Ordinal);
        Assert.DoesNotContain("for:", row.RawText, StringComparison.Ordinal);

        var lengths = pane.FindAll("[data-testid='entry-agenda-duration-select'] option")
            .Select(option => option.GetAttribute("value"));
        Assert.Equal(["15", "30", "45", "60", "90", "120"], lengths);

        await pane.Find("[data-testid='entry-agenda-duration-select'] select").ChangeAsync(new() { Value = "45" });

        Assert.Equal(new AgendaTime(new TimeOnly(10, 45), 45), row.PreviewAgendaTime);
        Assert.Contains("`at:10:45` `for:45m`", row.RawText, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("[data-testid='entry-agenda-start-select']"));

        Assert.Contains("10:45–11:30", pane.Find("[data-testid='entry-action-agenda']").TextContent, StringComparison.Ordinal);
        var detail = pane.Find($"[data-task-id='{row.TaskId}'] .task-item__detail--agenda");
        Assert.Contains("10:45–11:30", detail.TextContent, StringComparison.Ordinal);
    }

    /// <summary>Requirement "Changing one half of an agenda time keeps the other",
    /// .devbook/domain/work/requirements.task.md: changing the start keeps the length,
    /// so moving a 45-minute block to the afternoon does not quietly make it a
    /// 30-minute one.</summary>
    [Fact]
    public async Task A_new_start()
    {
        // Given a task in today's My Day with the block 10:45–11:30
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(InMyDayEntry(" `at:10:45` `for:45m`"));
        var pane = host.Render();
        Assert.Contains("10:45–11:30", pane.Find("[data-testid='entry-action-agenda']").TextContent, StringComparison.Ordinal);
        await pane.Find("[data-testid='entry-action-agenda-set']").ClickAsync(new());
        Assert.Equal("10:45", pane.Find("[data-testid='entry-agenda-start-select'] select").GetAttribute("value"));

        // When the person picks 14:00 as its start
        await pane.Find("[data-testid='entry-agenda-start-select'] select").ChangeAsync(new() { Value = "14:00" });

        // Then the block reads 14:00–14:45
        Assert.Equal(new AgendaTime(new TimeOnly(14, 0), 45), row.PreviewAgendaTime);
        Assert.Contains("`at:14:00` `for:45m`", row.RawText, StringComparison.Ordinal);
        Assert.Contains("14:00–14:45", pane.Find("[data-testid='entry-action-agenda']").TextContent, StringComparison.Ordinal);
        Assert.Contains("14:00–14:45", pane.Find($"[data-task-id='{row.TaskId}'] .task-item__detail--agenda").TextContent, StringComparison.Ordinal);
    }

    /// <summary>Changing the length keeps the start: a block made two hours long
    /// still begins when it did.</summary>
    [Fact]
    public async Task A_new_length_keeps_the_start()
    {
        // Given a task in today's My Day with the block 14:00–14:45
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(InMyDayEntry(" `at:14:00` `for:45m`"));
        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-agenda-set']").ClickAsync(new());

        // When the person picks two hours as its length
        await pane.Find("[data-testid='entry-agenda-duration-select'] select").ChangeAsync(new() { Value = "120" });

        // Then the block reads 14:00–16:00
        Assert.Equal(new AgendaTime(new TimeOnly(14, 0), 120), row.PreviewAgendaTime);
        Assert.Contains("`at:14:00` `for:120m`", row.RawText, StringComparison.Ordinal);
        Assert.Contains("14:00–16:00", pane.Find($"[data-task-id='{row.TaskId}'] .task-item__detail--agenda").TextContent, StringComparison.Ordinal);
    }

    /// <summary>A start typed off the quarter hour is still what the select shows,
    /// rather than the select reading as "No time" over a time that is set.</summary>
    [Fact]
    public async Task An_off_grid_start_is_still_offered_as_the_current_value()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(InMyDayEntry(" `at:10:50` `for:20m`"));

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-agenda-set']").ClickAsync(new());

        Assert.Equal("10:50", pane.Find("[data-testid='entry-agenda-start-select'] select").GetAttribute("value"));
        Assert.Equal("20", pane.Find("[data-testid='entry-agenda-duration-select'] select").GetAttribute("value"));
    }

    /// <summary>Clearing takes both tokens off and leaves the entry in My Day: the
    /// time goes, the decision to do it today stays. Reachable from the ✕ and from
    /// the select's "No time".</summary>
    [Fact]
    public async Task Clearing_an_agenda_time_removes_both_tokens_and_keeps_my_day()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(InMyDayEntry(" `at:10:45` `for:45m`"));

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-agenda-clear']").ClickAsync(new());

        Assert.Null(row.PreviewAgendaTime);
        Assert.DoesNotContain("at:", row.RawText, StringComparison.Ordinal);
        Assert.DoesNotContain("for:", row.RawText, StringComparison.Ordinal);
        Assert.Contains($"`myday:{TodayToken}`", row.RawText, StringComparison.Ordinal);
        Assert.Contains("Set a time", pane.Find("[data-testid='entry-action-agenda']").TextContent, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll($"[data-task-id='{row.TaskId}'] .task-item__detail--agenda"));

        await host.State.ChangeAgendaTimeAsync(row, new AgendaTime(new TimeOnly(9, 0)));
        pane.Render();
        await pane.Find("[data-testid='entry-action-agenda-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-agenda-start-select'] select").ChangeAsync(new() { Value = string.Empty });

        Assert.Null(row.PreviewAgendaTime);
        Assert.DoesNotContain("at:", row.RawText, StringComparison.Ordinal);
        Assert.Contains($"`myday:{TodayToken}`", row.RawText, StringComparison.Ordinal);
    }

    // --- Due date ----------------------------------------------------------

    [Fact]
    public async Task The_due_row_opens_a_picker_that_writes_the_token()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();

        // Unset, so the row says what it would do and there is no picker yet.
        Assert.Empty(pane.FindAll("[data-testid='entry-due-input']"));

        await pane.Find("[data-testid='entry-action-due-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-due-input']").ChangeAsync(new() { Value = "2026-08-21" });

        Assert.Equal(new DateOnly(2026, 8, 21), row.PreviewDueOn);
        Assert.Contains("`due:2026-08-21`", row.RawText, StringComparison.Ordinal);

        // Picking closes it: the question the picker was asking is answered.
        Assert.Empty(pane.FindAll("[data-testid='entry-due-input']"));
    }

    [Fact]
    public async Task A_set_due_row_shows_its_value_and_offers_a_clear()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Deploy SpecManager\n`task` `due:2026-08-21`\n\nShip it.\n");

        var pane = host.Render();

        // The host formats, never the component: the value on the row is the
        // current culture's short date, while the token stays invariant.
        Assert.Contains(
            new DateOnly(2026, 8, 21).ToString("d", CultureInfo.CurrentCulture),
            pane.Find("[data-testid='entry-action-due']").TextContent,
            StringComparison.Ordinal);

        await pane.Find("[data-testid='entry-action-due-clear']").ClickAsync(new());

        Assert.Null(row.PreviewDueOn);
        Assert.DoesNotContain("due:", row.RawText, StringComparison.Ordinal);
    }

    // --- Reminder ----------------------------------------------------------

    [Fact]
    public async Task The_reminder_picker_writes_an_unzoned_wall_clock_time()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-remind-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-remind-input']").ChangeAsync(new() { Value = "2026-08-21T09:00" });

        Assert.Contains("`remind:2026-08-21T09:00`", row.RawText, StringComparison.Ordinal);

        // 09:00 wherever the reader is, not the instant 09:00 once meant
        // somewhere else — which is exactly what an Unspecified kind says.
        var remindAt = Assert.IsType<DateTime>(row.PreviewRemindAt);
        Assert.Equal(DateTimeKind.Unspecified, remindAt.Kind);
        Assert.Equal(new TimeOnly(9, 0), TimeOnly.FromDateTime(remindAt));
    }

    [Fact]
    public async Task Clearing_a_reminder_removes_the_token()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Deploy SpecManager\n`task` `remind:2026-08-21T09:00`\n\nShip it.\n");

        await host.Render().Find("[data-testid='entry-action-remind-clear']").ClickAsync(new());

        Assert.Null(row.PreviewRemindAt);
        Assert.DoesNotContain("remind:", row.RawText, StringComparison.Ordinal);
    }

    // --- Repeat ------------------------------------------------------------

    [Theory]
    [InlineData("weekly", 1, RecurrenceUnit.Week)]
    [InlineData("daily", 1, RecurrenceUnit.Day)]
    [InlineData("monthly", 1, RecurrenceUnit.Month)]
    [InlineData("yearly", 1, RecurrenceUnit.Year)]
    public async Task The_repeat_select_writes_the_shape_it_offered(string token, int interval, RecurrenceUnit unit)
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-repeat-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-repeat-select'] select").ChangeAsync(new() { Value = token });

        Assert.Equal(new Recurrence(interval, unit), row.PreviewRecurrence);
        Assert.Contains($"`repeat:{token}`", row.RawText, StringComparison.Ordinal);
    }

    /// <summary>"Every weekday" is the one weekday-restricted shape this grammar
    /// can spell, and it reads back as Monday to Friday rather than as a bare
    /// weekly repeat.</summary>
    [Fact]
    public async Task Every_weekday_is_expressible()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-repeat-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-repeat-select'] select").ChangeAsync(new() { Value = "weekdays" });

        Assert.Contains("`repeat:weekdays`", row.RawText, StringComparison.Ordinal);
        Assert.Equal(
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
            row.PreviewRecurrence!.Weekdays!.OrderBy(day => day));

        Assert.Contains("Every weekday", pane.Find("[data-testid='entry-action-repeat']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>Picking the empty option is how a repeat stops. It has to be
    /// reachable from the select as well as from the ✕, because a reader who opened
    /// the picker to change the shape may well decide the answer is "never".</summary>
    [Fact]
    public async Task Choosing_never_clears_the_repeat()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Weekly review\n`task` `repeat:weekly`\n\nRead the week.\n");

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-repeat-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-repeat-select'] select").ChangeAsync(new() { Value = string.Empty });

        Assert.Null(row.PreviewRecurrence);
        Assert.DoesNotContain("repeat:", row.RawText, StringComparison.Ordinal);
    }

    // --- Dependencies ------------------------------------------------------

    [Fact]
    public async Task The_dependency_picker_offers_the_other_entries_and_writes_their_ids()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var first = await host.WriteEntryAsync("# Provision the box\n`task`\n\nGet a machine.\n");
        var second = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();

        // One control, not two: the pane is open on one entry, and the one it is
        // open on is the entry that was just written.
        await pane.Find("[data-testid='entry-action-depends-set']").ClickAsync(new());

        // TagMultiSelect opens its listbox when the input takes focus, here as
        // everywhere else it is used — the row above only puts the picker on
        // screen.
        await pane.Find("[data-testid='entry-depends-select'] input").FocusAsync(new());

        // Its own row is not on offer: an entry that waits on itself is a cycle of
        // one, and there is no reason to make that a click away.
        var options = pane.FindAll("[data-testid='entry-depends-select'] [role='option']");
        Assert.Equal(["Provision the box"], options.Select(option => option.TextContent));

        await options[0].ClickAsync(new());

        Assert.Equal([first.Id!.Value.ToString()], second.PreviewDependsOn);
        Assert.Contains($"`after:{first.Id!.Value}`", second.RawText, StringComparison.Ordinal);
    }

    /// <summary>A finished entry is not offered as something to wait on. Waiting on
    /// work that is already done is not a dependency anyone can have — the picker
    /// would be offering a predecessor that can never block.</summary>
    [Fact]
    public async Task The_dependency_picker_excludes_completed_entries()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var done = await host.WriteEntryAsync("# Provision the box\n`task` `!done` `completed:2026-09-22`\n\nAlready shipped.\n");
        var open = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();

        await pane.Find("[data-testid='entry-action-depends-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-depends-select'] input").FocusAsync(new());

        var options = pane.FindAll("[data-testid='entry-depends-select'] [role='option']");

        Assert.DoesNotContain(options, option => option.TextContent == "Provision the box");
        Assert.True(done.IsPreviewCompleted);
        Assert.NotNull(open);
    }

    /// <summary>The picker is not filtered by the list's own repository filter.
    /// A chain is a fact about the work, not about what the reader happens to be
    /// looking at, so narrowing the list to one repository must not narrow what an
    /// entry can be said to wait on — it would silently make cross-repository
    /// chains unwritable.</summary>
    [Fact]
    public async Task The_dependency_picker_reaches_past_the_repository_filter()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        var elsewhere = await host.WriteEntryAsync("# Write the changelog\n`task` `repo:docs`\n\nSay what shipped.\n");
        var here = await host.WriteEntryAsync("# Provision the box\n`task` `repo:backlog`\n\nGet a machine.\n");
        var open = await host.WriteEntryAsync(ExpandedEntry);

        host.State.SetRepositoryFilter("backlog");
        await host.OpenAsync(open);

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-depends-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-depends-select'] input").FocusAsync(new());

        var options = pane.FindAll("[data-testid='entry-depends-select'] [role='option']");

        Assert.Contains(options, option => option.TextContent.Contains("Write the changelog", StringComparison.Ordinal));
        Assert.Contains(options, option => option.TextContent.Contains("Provision the box", StringComparison.Ordinal));

        // The repository being read is the one the reader is in, so its section
        // comes first; everything else follows in configured order.
        var sections = pane.FindAll("[data-testid='entry-depends-select'] .tag-select__group-label");
        Assert.Equal(["backlog", "docs"], sections.Select(section => section.TextContent));

        // The scope really is narrowing the list, so the picker reaching past it
        // is the thing under test rather than a filter that happened to keep both.
        Assert.DoesNotContain(elsewhere, host.State.FilteredRows);
        Assert.Contains(here, host.State.FilteredRows);
    }

    /// <summary>Each option in the open list sits under the repository it targets.
    /// With entries from more than one repository on offer at a time, two
    /// candidates that happen to share a title would otherwise be indistinguishable
    /// in the list — the section header is what tells them apart without adding a
    /// second control to read.
    /// <para>
    /// Three answers, in the order the name is looked for. A <c>repo:</c> target
    /// names a repository. An entry that targets none falls back to its area,
    /// because a pile is a weaker answer than a repository and a better one than
    /// none — and an area spelled like a configured repository is still only a pile
    /// (<c>TasksRepositoryScopeTests</c>), which is why the repository is asked
    /// first rather than the area being trusted to speak for it. An entry with
    /// neither lands under "Unfiled" rather than under an invented repository.
    /// </para></summary>
    [Fact]
    public async Task The_dependency_picker_names_each_options_repository()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        var targeted = await host.WriteEntryAsync("# Provision the box\n`task` `@chores` `repo:backlog`\n\nGet a machine.\n");
        var piled = await host.WriteEntryAsync("# Sort the shelf\n`task` `@chores`\n\nTidy up.\n");
        var unfiled = await host.WriteEntryAsync("# Write the changelog\n`task`\n\nSay what shipped.\n");
        var open = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();

        await pane.Find("[data-testid='entry-action-depends-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-depends-select'] input").FocusAsync(new());

        var sections = pane.FindAll("[data-testid='entry-depends-select'] .tag-select__group");

        string? SectionNaming(string title) => sections
            .Single(section => section.TextContent.Contains(title, StringComparison.Ordinal))
            .QuerySelector(".tag-select__group-label")?.TextContent;

        // The repository wins over the area the same entry also carries: the two
        // are unrelated facts, and the one this list is organised by is the first.
        Assert.Equal("backlog", SectionNaming("Provision the box"));
        Assert.Equal("chores", SectionNaming("Sort the shelf"));
        Assert.Equal("Unfiled", SectionNaming("Write the changelog"));

        // The aside an option used to carry is gone: the section says it once for
        // the whole run instead of once per row.
        Assert.Empty(pane.FindAll("[data-testid='entry-depends-select'] .tag-select__hint"));

        Assert.Equal("chores", targeted.PreviewArea);
        Assert.Equal("chores", piled.PreviewArea);
        Assert.Null(unfiled.PreviewArea);
        Assert.NotNull(open);
    }

    /// <summary>The scope's repository, the others as configured, the areas by name, then Unfiled.</summary>
    [Fact]
    public async Task The_dependency_picker_orders_its_sections()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs", "site = JSdotNet/Site");
        await host.WriteEntryAsync("# Unfiled one\n`task`\n\nBody.\n");
        await host.WriteEntryAsync("# Errand\n`task` `@errands`\n\nBody.\n");
        await host.WriteEntryAsync("# Chore\n`task` `@chores`\n\nBody.\n");
        await host.WriteEntryAsync("# In site\n`task` `repo:site`\n\nBody.\n");
        await host.WriteEntryAsync("# In docs\n`task` `repo:docs`\n\nBody.\n");
        await host.WriteEntryAsync("# In backlog\n`task` `repo:backlog`\n\nBody.\n");
        var open = await host.WriteEntryAsync(ExpandedEntry);

        host.State.SetRepositoryFilter("site");
        await host.OpenAsync(open);

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-depends-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-depends-select'] input").FocusAsync(new());

        Assert.Equal(
            ["site", "backlog", "docs", "chores", "errands", "Unfiled"],
            pane.FindAll("[data-testid='entry-depends-select'] .tag-select__group-label").Select(section => section.TextContent));
    }

    /// <summary>What it is waiting for, said by title rather than by id. An entry
    /// that only reported "blocked" would leave the reader to go and find out by
    /// what.</summary>
    [Fact]
    public async Task A_waiting_entry_names_what_it_waits_for()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var first = await host.WriteEntryAsync("# Provision the box\n`task`\n\nGet a machine.\n");
        var second = await host.WriteEntryAsync(ExpandedEntry);

        await host.State.ChangeDependsOnAsync(second, [first.Id!.Value.ToString()]);

        var pane = host.Render();
        var waiting = pane.Find("[data-testid='entry-action-depends']");

        Assert.Contains("Provision the box", waiting.TextContent, StringComparison.Ordinal);
    }

    /// <summary>An id naming nothing in view still blocks, and still shows. Quietly
    /// dropping it would make a chain report a shorter wait than it has, which is
    /// the one failure that looks exactly like success. It is shown as what it is,
    /// though — a bare slug reads like a name, and a reader was left asking which
    /// entry it was when the answer was none.</summary>
    [Fact]
    public async Task An_unresolvable_dependency_is_shown_as_its_id_and_marked_not_found()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Deploy SpecManager\n`task` `after:a1b2c3`\n\nShip it.\n");

        Assert.Equal(["a1b2c3"], row.PreviewDependsOn);
        Assert.Contains("a1b2c3 (not found)", host.Render().Find("[data-testid='entry-action-depends']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>An <c>after:</c> written as a plan's local id — what an import
    /// leaves behind when the step it names came in an earlier sitting — still
    /// names the entry that goes by that <c>id:</c>. The pane says its title, and
    /// the chain sees that it is done, so the wait is over rather than stuck on a
    /// slug nothing could look up.</summary>
    [Fact]
    public async Task A_dependency_written_as_a_local_id_names_the_entry_imported_under_it()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var step = await host.WriteEntryAsync("# Task sync endpoints\n`task` `id:sync-tasks` `!done` `completed:2026-09-22`\n\nShipped.\n");
        var waiting = await host.WriteEntryAsync("# First deployment\n`task` `after:sync-tasks`\n\nDeploy it.\n");

        // The text is left as written — resolution is a reading, not a rewrite.
        Assert.Equal(["sync-tasks"], waiting.PreviewDependsOn);
        Assert.Equal([step.Id!.Value.ToString()], host.State.ResolvedDependsOn(waiting));

        var pane = host.Render();
        var control = pane.Find("[data-testid='entry-action-depends']").TextContent;

        Assert.Contains("Task sync endpoints", control, StringComparison.Ordinal);
        Assert.DoesNotContain("not found", control, StringComparison.Ordinal);

        // The list row agrees: a done predecessor does not block, whichever way
        // it was spelled.
        Assert.Empty(pane.FindAll($"[data-task-id='{waiting.TaskId}'].task-item--blocked"));
    }

    /// <summary>The picker reads the resolved set and writes back what it read, so
    /// the first edit of a chain that was stored as slugs leaves real ids behind.</summary>
    [Fact]
    public async Task Editing_a_dependency_stored_as_a_local_id_writes_the_real_id_back()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var step = await host.WriteEntryAsync("# Task sync endpoints\n`task` `id:sync-tasks`\n\nShip it.\n");
        var other = await host.WriteEntryAsync("# Provision the box\n`task`\n\nGet a machine.\n");
        var waiting = await host.WriteEntryAsync("# First deployment\n`task` `after:sync-tasks`\n\nDeploy it.\n");

        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-depends-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-depends-select'] input").FocusAsync(new());

        var option = pane.FindAll("[data-testid='entry-depends-select'] [role='option']")
            .Single(candidate => candidate.TextContent == "Provision the box");
        await option.ClickAsync(new());

        Assert.Equal([step.Id!.Value.ToString(), other.Id!.Value.ToString()], waiting.PreviewDependsOn);
        Assert.DoesNotContain("after:sync-tasks", waiting.RawText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Clearing_dependencies_removes_every_after_token()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Deploy SpecManager\n`task` `after:a1b2c3` `after:d4e5f6`\n\nShip it.\n");

        await host.Render().Find("[data-testid='entry-action-depends-clear']").ClickAsync(new());

        Assert.Empty(row.PreviewDependsOn);
        Assert.DoesNotContain("after:", row.RawText, StringComparison.Ordinal);
    }

    // --- The raw-markdown escape hatch ------------------------------------

    /// <summary>
    /// Raw markdown survived the move, as an escape hatch rather than as the way in.
    /// <para>
    /// <c>.devbook/design/content-editing.md#editing-model</c> asks for edit-in-place and
    /// says explicitly that the primary mode must not be "a split write-raw /
    /// preview"; <c>#raw-markdown-escape-hatch</c> asks that a raw view be *always
    /// available* and toggleable. This pane used to have those the wrong way round.
    /// Both halves are asserted here: closed to begin with, and one press away.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_raw_markdown_surface_is_an_escape_hatch_rather_than_the_default()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();

        // Fields first, source behind the shortcut — not the other way round. The
        // body block here is the entry's markdown edited in place, which is a
        // different surface from the raw hatch: it has no metadata line in it, no
        // frontmatter, and no "reads as" line under it.
        Assert.Single(pane.FindAll("[data-testid='entry-body-editor']"));
        Assert.Empty(pane.FindAll("[data-testid='entry-raw-input']"));

        // And no control of its own. The row that used to open it read "Markdown"
        // under a body switch that already said "Markdown".
        Assert.Empty(pane.FindAll("[data-testid='entry-raw-toggle']"));

        await pane.Find("[data-testid='entry-detail']")
            .KeyDownAsync(new KeyboardEventArgs { Key = "M", CtrlKey = true, ShiftKey = true });

        Assert.True(host.State.RawHatchOpen);
        Assert.Single(pane.FindAll("[data-testid='entry-raw-input']"));
        Assert.Single(pane.FindAll("[data-testid='entry-meta-reading']"));
    }

    /// <summary>The hatch shows the entry entire — steps included — because what it
    /// promises is "the exact canonical Markdown that will be stored", and an
    /// entry's steps are stored in it. The editor beside the list used to scope
    /// itself to the parent chapter, which was right for a surface with sub-item
    /// cards laid out below it and wrong for one claiming to be the source.</summary>
    [Fact]
    public async Task The_hatch_shows_the_whole_entry_including_its_steps()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(
            "# Ship the sync spike\n`task`\n\nNotes on the parent.\n\n## Wire up the store\nHow it gets wired.\n");

        var pane = host.Render();
        await pane.Find("[data-testid='entry-detail']")
            .KeyDownAsync(new KeyboardEventArgs { Key = "M", CtrlKey = true, ShiftKey = true });

        var source = pane.Find("[data-testid='entry-raw-input']").GetAttribute("value") ?? string.Empty;

        Assert.Contains("## Wire up the store", source, StringComparison.Ordinal);
        Assert.Contains("Notes on the parent.", source, StringComparison.Ordinal);
    }

    /// <summary>The shortcut <c>#raw-markdown-escape-hatch</c> asks for, alongside
    /// the command. It is on the pane rather than on the button, because a shortcut
    /// that only worked while its own control had focus would be a shortcut for
    /// people who had already found the control.</summary>
    [Fact]
    public async Task Ctrl_shift_m_toggles_the_hatch()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        var detail = pane.Find("[data-testid='entry-detail']");

        await detail.KeyDownAsync(new KeyboardEventArgs { Key = "M", CtrlKey = true, ShiftKey = true });

        Assert.True(host.State.RawHatchOpen);
        Assert.Single(pane.FindAll("[data-testid='entry-raw-input']"));

        await pane.Find("[data-testid='entry-detail']").KeyDownAsync(new KeyboardEventArgs { Key = "M", CtrlKey = true, ShiftKey = true });

        Assert.False(host.State.RawHatchOpen);
        Assert.Empty(pane.FindAll("[data-testid='entry-raw-input']"));
    }

    /// <summary>Typed source is still the entry. The hatch writes through the same
    /// debounce-and-flush the editor beside the list used, so a token typed here and
    /// a control pressed above it are one edit arriving by two routes.</summary>
    [Fact]
    public async Task Typing_in_the_hatch_still_writes_the_entry()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(ExpandedEntry);

        var pane = host.Render();
        await pane.Find("[data-testid='entry-detail']")
            .KeyDownAsync(new KeyboardEventArgs { Key = "M", CtrlKey = true, ShiftKey = true });

        // Per keystroke, which is what the editing surface reports: the hatch is
        // debounced text, not a field that commits on change.
        await pane.Find("[data-testid='entry-raw-input']")
            .InputAsync(new() { Value = "# Deploy SpecManager\n`task` `due:2026-08-21`\n\nShip it.\n" });

        await host.State.ToggleRawHatchAsync();

        Assert.Equal(new DateOnly(2026, 8, 21), row.PreviewDueOn);
        Assert.False(host.State.RawHatchOpen);
    }
}
