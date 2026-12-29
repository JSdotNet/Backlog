using Backlog.Desktop.Composition.Shell;
using System.Text.Json;

using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Notifications.UI;
using Backlog.Modules.Devbook.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The store decides which surface the shell reopens on. The answer has to
/// survive a restart, and a missing or corrupt file must never stop the app
/// from opening — it just means there is nothing to restore yet.
/// </summary>
public sealed class ShellNavigationStoreTests
{
    [Fact]
    public void Nothing_is_remembered_before_anything_is_set()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);

        Assert.Null(store.LastSurface);
        Assert.Equal("tasks", store.LastView);
        Assert.Equal(path, store.SettingsPath);
    }

    /// <summary>
    /// The header used to hold a pin on each pane, and the file carried the pinned
    /// subset under its own key. Pins are gone, and so are the side panes (local ADR
    /// 0098 §3, amendment of 2026-10-15), so a file from before still reads — the
    /// Devbook it had open beside the view comes back as the Devbook surface — and
    /// the next save writes it with neither key rather than carrying dead state
    /// forward.
    /// </summary>
    [Fact]
    public void A_file_from_before_pins_left_still_reads_and_is_rewritten_without_them()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """
            {
              "lastSurface": "Workspace",
              "lastPinnedPanes": ["Backlog"]
            }
            """);

        var store = new ShellNavigationStore(path);

        Assert.Null(store.LastSurface);

        store.SetLastView("Board");

        using var document = JsonDocument.Parse(Written(path));
        Assert.False(document.RootElement.TryGetProperty("lastPinnedPanes", out _));
    }

    /// <summary>
    /// The regression this pins: an earlier version of this store wrote the
    /// surface and the side panes through two separate serializations, each holding
    /// only its own field — so setting one silently erased whatever the other
    /// had just remembered. The panes are gone; the surface and the view it sits
    /// over have to survive being set in either order.
    /// </summary>
    [Fact]
    public void Setting_the_surface_does_not_erase_the_remembered_view_or_the_reverse()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);

        store.SetLastView("Board");
        store.SetLastSurface("Sessions");

        Assert.Equal("sessions", store.LastSurface);
        Assert.Equal("board", store.LastView);

        var restarted = new ShellNavigationStore(path);

        Assert.Equal("sessions", restarted.LastSurface);
        Assert.Equal("board", restarted.LastView);

        restarted.SetLastSurface("Workspace");

        Assert.Equal("board", restarted.LastView);

        var restartedAgain = new ShellNavigationStore(path);

        Assert.Null(restartedAgain.LastSurface);
        Assert.Equal("board", restartedAgain.LastView);
    }

    /// <summary>The C4 zoom tab's hint, once dismissed, stays dismissed on this device —
    /// and a file written before the hint existed reads as never dismissed, with no key
    /// written for it until it is.</summary>
    [Fact]
    public void A_dismissed_C4_zoom_hint_survives_a_restart_and_writes_its_key_only_then()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        store.SetLastSurface("Sessions");

        Assert.False(store.C4ZoomHintDismissed);
        Assert.DoesNotContain("c4ZoomHintDismissed", Written(path), StringComparison.Ordinal);

        var preferences = new DevbookViewPreferences(store);
        preferences.DismissC4ZoomHint();

        Assert.Contains("\"c4ZoomHintDismissed\": true", Written(path), StringComparison.Ordinal);
        Assert.True(new DevbookViewPreferences(new ShellNavigationStore(path)).C4ZoomHintDismissed);
    }

    [Fact]
    public void Without_a_store_the_dismissed_hint_is_held_for_the_instance()
    {
        var preferences = new DevbookViewPreferences(null);

        Assert.False(preferences.C4ZoomHintDismissed);
        preferences.DismissC4ZoomHint();
        Assert.True(preferences.C4ZoomHintDismissed);
    }

    [Fact]
    public void The_last_surface_survives_a_restart()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);

        store.SetLastSurface("Sessions");

        var restarted = new ShellNavigationStore(path);

        Assert.Equal("sessions", restarted.LastSurface);
    }

    [Fact]
    public void Setting_the_same_surface_again_is_a_no_op()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        store.SetLastSurface("Tools");

        var changes = 0;
        store.Changed += () => changes++;
        store.SetLastSurface("Tools");

        Assert.Equal(0, changes);
    }

    [Fact]
    public void Changing_the_surface_says_so()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        var changes = 0;
        store.Changed += () => changes++;

        store.SetLastSurface("Sessions");
        store.SetLastSurface("Workspace");

        Assert.Equal(2, changes);
    }

    /// <summary>A file nobody can read must never stop the app from opening, and
    /// the shell falls back to its own default rather than a stale or broken
    /// surface name.</summary>
    [Fact]
    public void A_corrupt_file_falls_back_to_nothing_remembered()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ this is not json");

        var store = new ShellNavigationStore(path);

        Assert.Null(store.LastSurface);
        Assert.Equal("tasks", store.LastView);
    }

    [Fact]
    public void A_missing_file_is_read_back_as_nothing_remembered()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Assert.False(File.Exists(path));
        Assert.Null(new ShellNavigationStore(path).LastSurface);
    }

    [Fact]
    public void The_file_holds_the_surface_under_its_own_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        store.SetLastSurface("Tools");

        using var document = JsonDocument.Parse(Written(path));

        Assert.Equal("tools", document.RootElement.GetProperty("lastSurface").GetString());
    }

    /// <summary>
    /// The roadmap's Hours switch (local ADR 0096 §11) is on until somebody turns it off,
    /// and off survives a restart. The key is written only while it is off, so a file
    /// from before the switch, and one with it on, keep the shape they had.
    /// </summary>
    [Fact]
    public void The_roadmap_hours_switch_is_on_until_turned_off_and_off_survives_a_restart()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.True(store.RoadmapHoursShown);

        store.SetLastSurface("Tools");
        using (var on = JsonDocument.Parse(Written(path)))
        {
            Assert.False(on.RootElement.TryGetProperty("roadmapHoursShown", out _));
        }

        store.SetRoadmapHoursShown(false);

        var restarted = new ShellNavigationStore(path);
        Assert.False(restarted.RoadmapHoursShown);
        Assert.Equal("tools", restarted.LastSurface);

        restarted.SetRoadmapHoursShown(true);
        Assert.True(new ShellNavigationStore(path).RoadmapHoursShown);
    }

    /// <summary>
    /// The roadmap's Completed switch shows finished work until somebody turns it off,
    /// and off survives a restart. Like Hours, the key is written only while it is off.
    /// </summary>
    [Fact]
    public void The_roadmap_completed_switch_is_on_until_turned_off_and_off_survives_a_restart()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.True(store.RoadmapCompletedShown);

        store.SetLastSurface("Tools");
        using (var on = JsonDocument.Parse(Written(path)))
        {
            Assert.False(on.RootElement.TryGetProperty("roadmapCompletedShown", out _));
        }

        store.SetRoadmapCompletedShown(false);
        Assert.False(new ShellNavigationStore(path).RoadmapCompletedShown);

        store.SetRoadmapCompletedShown(true);
        Assert.True(new ShellNavigationStore(path).RoadmapCompletedShown);
    }

    /// <summary>
    /// The Calendar's "Show plans" box is off on a device that never chose, and the key
    /// is written only while it is on — so a missing setting reads as off.
    /// </summary>
    [Fact]
    public void Calendar_plans_are_off_until_turned_on_and_only_on_writes_a_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.False(store.CalendarPlansShown);

        store.SetLastSurface("Tools");
        using (var off = JsonDocument.Parse(Written(path)))
        {
            Assert.False(off.RootElement.TryGetProperty("calendarPlansShown", out _));
        }

        store.SetCalendarPlansShown(true);
        using (var on = JsonDocument.Parse(Written(path)))
        {
            Assert.True(on.RootElement.GetProperty("calendarPlansShown").GetBoolean());
        }

        var restarted = new ShellNavigationStore(path);
        Assert.True(restarted.CalendarPlansShown);
        Assert.Equal("tools", restarted.LastSurface);

        restarted.SetCalendarPlansShown(false);
        Assert.False(new ShellNavigationStore(path).CalendarPlansShown);
    }

    /// <summary>
    /// The Calendar's "Show events" box is off on a device that never chose, and the key
    /// is written only while it is on — so a missing setting reads as off, and turning it
    /// off takes the key out again.
    /// </summary>
    [Fact]
    public void Calendar_events_are_off_until_turned_on_and_only_on_writes_a_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.False(store.CalendarEventsShown);

        store.SetLastSurface("Tools");
        using (var off = JsonDocument.Parse(Written(path)))
        {
            Assert.False(off.RootElement.TryGetProperty("calendarEventsShown", out _));
        }

        store.SetCalendarEventsShown(true);
        using (var on = JsonDocument.Parse(Written(path)))
        {
            Assert.True(on.RootElement.GetProperty("calendarEventsShown").GetBoolean());
        }

        var restarted = new ShellNavigationStore(path);
        Assert.True(restarted.CalendarEventsShown);
        Assert.Equal("tools", restarted.LastSurface);

        restarted.SetCalendarEventsShown(false);
        using (var removed = JsonDocument.Parse(Written(path)))
        {
            Assert.False(removed.RootElement.TryGetProperty("calendarEventsShown", out _));
        }

        Assert.False(new ShellNavigationStore(path).CalendarEventsShown);
    }

    /// <summary>
    /// The Calendar's Show tasks box (local ADR 0099 §4) is on until turned off, and its
    /// key is written only while it is off — so a file from before the box, which carries
    /// none, reads as on, and turning it back on takes the key out again. The other keys
    /// are left as they were.
    /// </summary>
    [Fact]
    public void Calendar_tasks_are_on_until_turned_off_and_only_off_writes_a_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.True(store.CalendarTasksShown);

        store.SetCalendarPlansShown(true);
        using (var on = JsonDocument.Parse(Written(path)))
        {
            Assert.False(on.RootElement.TryGetProperty("calendarTasksShown", out _));
        }

        store.SetCalendarTasksShown(false);
        using (var off = JsonDocument.Parse(Written(path)))
        {
            Assert.False(off.RootElement.GetProperty("calendarTasksShown").GetBoolean());
            Assert.True(off.RootElement.GetProperty("calendarPlansShown").GetBoolean());
        }

        var restarted = new ShellNavigationStore(path);
        Assert.False(restarted.CalendarTasksShown);
        Assert.True(restarted.CalendarPlansShown);

        restarted.SetCalendarTasksShown(true);
        using (var removed = JsonDocument.Parse(Written(path)))
        {
            Assert.False(removed.RootElement.TryGetProperty("calendarTasksShown", out _));
            Assert.True(removed.RootElement.GetProperty("calendarPlansShown").GetBoolean());
        }

        Assert.True(new ShellNavigationStore(path).CalendarTasksShown);
    }

    /// <summary>
    /// "Show events" and "Show plans" are two boxes: ticking one leaves the other as it was,
    /// in the file and after a restart.
    /// </summary>
    [Fact]
    public void Calendar_events_and_calendar_plans_are_kept_apart()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);

        store.SetCalendarEventsShown(true);
        using (var events = JsonDocument.Parse(Written(path)))
        {
            Assert.False(events.RootElement.TryGetProperty("calendarPlansShown", out _));
        }

        Assert.False(store.CalendarPlansShown);

        store.SetCalendarPlansShown(true);
        store.SetCalendarEventsShown(false);

        var restarted = new ShellNavigationStore(path);
        Assert.True(restarted.CalendarPlansShown);
        Assert.False(restarted.CalendarEventsShown);
    }

    /// <summary>
    /// A file from when the box was on by default says <c>false</c> once the reader
    /// turned it off; that choice stays off.
    /// </summary>
    [Fact]
    public void A_stored_calendar_plans_off_from_the_old_default_stays_off()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{"lastView":"Calendar","calendarPlansShown":false}""");

        var store = new ShellNavigationStore(path);

        Assert.False(store.CalendarPlansShown);
    }

    /// <summary>The Calendar's own choices beside the view are left as they were.</summary>
    /// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-a-remembered-calendar-view-opens-tasks</remarks>
    [Theory]
    [InlineData("calendar")]
    [InlineData("Calendar")]
    public void A_calendar_view_an_earlier_build_stored_reads_as_tasks(string stored)
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");
        File.WriteAllText(path, $$"""
            {"lastView":"{{stored}}","calendarRange":"Week","calendarTasksShown":false,"calendarPlansShown":true,"calendarEventsShown":true}
            """);

        var store = new ShellNavigationStore(path);
        Assert.Equal("tasks", store.LastView);

        store.SetLastView(stored);
        Assert.Equal("tasks", store.LastView);

        store.SetRepositoryScope(["docs"]);
        using var written = JsonDocument.Parse(Written(path));
        Assert.Equal("tasks", written.RootElement.GetProperty("lastView").GetString());
        Assert.Equal("Week", written.RootElement.GetProperty("calendarRange").GetString());
        Assert.False(written.RootElement.GetProperty("calendarTasksShown").GetBoolean());
        Assert.True(written.RootElement.GetProperty("calendarPlansShown").GetBoolean());
        Assert.True(written.RootElement.GetProperty("calendarEventsShown").GetBoolean());
    }

    /// <summary>
    /// The roadmap bands folded to one lane survive a restart. The key is written only
    /// while some band is folded, so a file from before folds were kept keeps its shape.
    /// </summary>
    [Fact]
    public void Folded_roadmap_bands_survive_a_restart_and_none_folded_writes_no_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.Empty(store.RoadmapCollapsedGroups);

        store.SetLastSurface("Tools");
        using (var none = JsonDocument.Parse(Written(path)))
        {
            Assert.False(none.RootElement.TryGetProperty("roadmapCollapsedGroups", out _));
        }

        store.SetRoadmapCollapsedGroups(["JSdotNet/Backlog", "docs"]);

        var restarted = new ShellNavigationStore(path);
        Assert.Equal(["JSdotNet/Backlog", "docs"], restarted.RoadmapCollapsedGroups);
        Assert.Equal("tools", restarted.LastSurface);

        restarted.SetRoadmapCollapsedGroups([]);
        Assert.Empty(new ShellNavigationStore(path).RoadmapCollapsedGroups);
        using var cleared = JsonDocument.Parse(Written(path));
        Assert.False(cleared.RootElement.TryGetProperty("roadmapCollapsedGroups", out _));
    }

    [Fact]
    public void The_last_view_survives_a_restart_under_its_own_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);

        store.SetLastView("Roadmap");

        Assert.Equal("roadmap", new ShellNavigationStore(path).LastView);
        using var document = JsonDocument.Parse(Written(path));
        Assert.Equal("roadmap", document.RootElement.GetProperty("lastView").GetString());
    }

    /// <summary>
    /// The Board's Columns choice survives a restart beside the view. The key is
    /// written only while it is not the default, so a file from before the Board
    /// keeps its shape.
    /// </summary>
    [Fact]
    public void The_board_columns_survive_a_restart_and_the_default_writes_no_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.Equal("Status", store.BoardColumns);

        store.SetLastView("Board");
        using (var none = JsonDocument.Parse(Written(path)))
        {
            Assert.False(none.RootElement.TryGetProperty("boardColumns", out _));
        }

        store.SetBoardColumns("Plan");

        var restarted = new ShellNavigationStore(path);
        Assert.Equal("Plan", restarted.BoardColumns);
        Assert.Equal("board", restarted.LastView);

        restarted.SetBoardColumns("Status");
        Assert.Equal("Status", new ShellNavigationStore(path).BoardColumns);
        using var cleared = JsonDocument.Parse(Written(path));
        Assert.False(cleared.RootElement.TryGetProperty("boardColumns", out _));
    }

    /// <summary>
    /// The Calendar's Month | Week range survives a restart. Month is the default and
    /// writes no key, so a file from before the Week view keeps its shape.
    /// </summary>
    [Fact]
    public void The_calendar_range_survives_a_restart_and_month_writes_no_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.Equal("Month", store.CalendarRange);

        store.SetLastView("Board");
        using (var none = JsonDocument.Parse(Written(path)))
        {
            Assert.False(none.RootElement.TryGetProperty("calendarRange", out _));
        }

        store.SetCalendarRange("Week");
        using (var week = JsonDocument.Parse(Written(path)))
        {
            Assert.Equal("Week", week.RootElement.GetProperty("calendarRange").GetString());
        }

        var restarted = new ShellNavigationStore(path);
        Assert.Equal("Week", restarted.CalendarRange);
        Assert.Equal("board", restarted.LastView);

        restarted.SetCalendarRange("Month");
        Assert.Equal("Month", new ShellNavigationStore(path).CalendarRange);
        using var cleared = JsonDocument.Parse(Written(path));
        Assert.False(cleared.RootElement.TryGetProperty("calendarRange", out _));
    }

    /// <summary>
    /// The header's repository scope survives a restart in the order it was chosen, so
    /// its anchor — the first alias — stays first. An empty scope is every repository
    /// and writes no key.
    /// </summary>
    [Fact]
    public void The_repository_scope_survives_a_restart_in_order_and_empty_writes_no_key()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.Empty(store.RepositoryScope);

        store.SetLastSurface("Tools");
        using (var none = JsonDocument.Parse(Written(path)))
        {
            Assert.False(none.RootElement.TryGetProperty("repositoryScope", out _));
        }

        store.SetRepositoryScope(["docs", "backlog"]);
        using (var scoped = JsonDocument.Parse(Written(path)))
        {
            Assert.Equal(
                ["docs", "backlog"],
                scoped.RootElement.GetProperty("repositoryScope").EnumerateArray().Select(e => e.GetString()));
        }

        var restarted = new ShellNavigationStore(path);
        Assert.Equal(["docs", "backlog"], restarted.RepositoryScope);

        restarted.SetRepositoryScope([]);
        Assert.Empty(new ShellNavigationStore(path).RepositoryScope);
        using var cleared = JsonDocument.Parse(Written(path));
        Assert.False(cleared.RootElement.TryGetProperty("repositoryScope", out _));
    }

    /// <summary>
    /// The Brain rides the scope as its reserved empty value, in its place, through a
    /// restart (local ADR 0092 §9): the store keeps it as written and never drops it.
    /// </summary>
    [Fact]
    public void The_brain_survives_a_restart_as_the_empty_value_in_its_place()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        store.SetRepositoryScope([BrainScope.Value, "backlog"]);

        using (var scoped = JsonDocument.Parse(Written(path)))
        {
            Assert.Equal(
                ["", "backlog"],
                scoped.RootElement.GetProperty("repositoryScope").EnumerateArray().Select(e => e.GetString()));
        }

        Assert.Equal([BrainScope.Value, "backlog"], new ShellNavigationStore(path).RepositoryScope);
    }

    /// <summary>
    /// A file written before any of this release's keys reads as their defaults —
    /// Month, Needs you first on, finished today off, every repository — and the next
    /// save adds none of them.
    /// </summary>
    [Fact]
    public void A_file_without_the_new_keys_reads_as_their_defaults_and_is_saved_without_them()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """
            {
              "lastSurface": "Workspace",
              "lastView": "Board",
              "boardColumns": "Plan"
            }
            """);

        var store = new ShellNavigationStore(path);

        Assert.Equal("Month", store.CalendarRange);
        Assert.Empty(store.RepositoryScope);
        Assert.Equal("Plan", store.BoardColumns);

        store.SetLastView("Tasks");

        using var document = JsonDocument.Parse(Written(path));
        Assert.False(document.RootElement.TryGetProperty("calendarRange", out _));
        Assert.False(document.RootElement.TryGetProperty("repositoryScope", out _));
        Assert.Equal("Plan", document.RootElement.GetProperty("boardColumns").GetString());
    }

    /// <summary>A blank stored range is no range at all and reads as Month; a name the
    /// shell does not know is kept for the shell to read as Month.</summary>
    [Fact]
    public void A_blank_calendar_range_reads_as_month()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{"calendarRange":"  "}""");

        Assert.Equal("Month", new ShellNavigationStore(path).CalendarRange);
    }

    /// <summary>Each new choice is announced when it changes and is silent when set to
    /// what it already is, so the shell is not woken by a write that changed nothing.</summary>
    [Fact]
    public void Setting_a_new_choice_to_its_current_value_is_a_no_op_and_changing_it_says_so()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        var changes = 0;
        store.Changed += () => changes++;

        store.SetCalendarRange("Month");
        store.SetRepositoryScope([]);
        Assert.Equal(0, changes);
        Assert.False(File.Exists(path));

        store.SetCalendarRange("Week");
        store.SetRepositoryScope(["backlog", "docs"]);
        Assert.Equal(2, changes);

        store.SetRepositoryScope(["backlog", "docs"]);
        Assert.Equal(2, changes);

        // The order is the anchor, so the same aliases in another order are a change.
        store.SetRepositoryScope(["docs", "backlog"]);
        Assert.Equal(3, changes);
    }

    [Fact]
    public void Setting_the_same_view_again_is_a_no_op()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        store.SetLastView("Roadmap");

        var changes = 0;
        store.Changed += () => changes++;
        store.SetLastView("Roadmap");

        Assert.Equal(0, changes);
    }

    /// <summary>
    /// A file written before the view switch carries no <c>lastView</c>: the reader
    /// was looking at the panes, and the panes' main view was the task list.
    /// </summary>
    [Fact]
    public void A_file_without_a_last_view_reads_as_the_tasks_view()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """
            {
              "lastSurface": "Sessions"
            }
            """);

        var store = new ShellNavigationStore(path);

        Assert.Equal("tasks", store.LastView);
        Assert.Equal("sessions", store.LastSurface);
    }

    /// <summary>Insights by each name an earlier build stored it under, as the screen and as the
    /// Atlas's way back; the next save writes none of them.</summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-a-remembered-insights-screen-opens-the-last-main-view</remarks>
    [Theory]
    [InlineData("insights")]
    [InlineData("dashboard")]
    [InlineData("Dashboard")]
    public void An_insights_surface_an_earlier_build_stored_reads_as_none(string stored)
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $$"""
            {
              "lastSurface": "{{stored}}",
              "lastView": "board",
              "atlasReturnSurface": "{{stored}}"
            }
            """);

        var store = new ShellNavigationStore(path);

        Assert.Null(store.LastSurface);
        Assert.Null(store.AtlasReturnSurface);
        Assert.Equal("board", store.LastView);

        store.SetLastView("tasks");

        Assert.DoesNotContain($"\"{stored}\"", Written(path), StringComparison.Ordinal);
    }

    /// <summary>
    /// The roadmap was a takeover before it was a view, and a file from then names it
    /// as the surface. It reopens as the Roadmap view over the workspace, and the next
    /// save writes the view — never the old surface name.
    /// </summary>
    [Fact]
    public void A_roadmap_surface_from_before_the_view_switch_reads_as_the_roadmap_view()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """
            {
              "lastSurface": "Roadmap"
            }
            """);

        var store = new ShellNavigationStore(path);

        Assert.Equal("roadmap", store.LastView);
        Assert.Null(store.LastSurface);

        store.SetBoardColumns("Plan");

        using var document = JsonDocument.Parse(Written(path));
        Assert.False(document.RootElement.TryGetProperty("lastSurface", out var lastSurface) && lastSurface.ValueKind != JsonValueKind.Null);
        Assert.Equal("roadmap", document.RootElement.GetProperty("lastView").GetString());
    }

    /// <summary>Roadmap stays readable as a surface name and is never written as one:
    /// a caller that still hands it over is heard as the view.</summary>
    [Fact]
    public void Roadmap_handed_over_as_a_surface_is_remembered_as_the_view()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);

        store.SetLastSurface("Roadmap");

        Assert.Null(store.LastSurface);
        Assert.Equal("roadmap", store.LastView);
        using var document = JsonDocument.Parse(Written(path));
        Assert.False(document.RootElement.TryGetProperty("lastSurface", out var lastSurface) && lastSurface.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public void The_inbox_surface_survives_a_restart()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);

        store.SetLastSurface("Inbox");

        Assert.Equal("inbox", new ShellNavigationStore(path).LastSurface);
    }

    /// <summary>The main window never shows the Devbook, so neither spelling an earlier build
    /// wrote is a screen to reopen on (local ADR 0098 §4).</summary>
    [Theory]
    [InlineData("Devbook")]
    [InlineData("devbook")]
    public void A_devbook_surface_an_earlier_build_stored_reads_as_none(string stored)
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");
        File.WriteAllText(path, $$"""{ "lastSurface": "{{stored}}", "lastView": "board" }""");

        var store = new ShellNavigationStore(path);

        Assert.Null(store.LastSurface);
        Assert.Equal("board", store.LastView);
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-a-remembered-events-screen-opens-the-last-main-view</summary>
    [Fact]
    public void An_events_surface_an_earlier_build_stored_reads_as_none()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");
        File.WriteAllText(path, """{ "lastSurface": "events", "lastView": "board" }""");

        var store = new ShellNavigationStore(path);

        Assert.Null(store.LastSurface);
        Assert.Equal("board", store.LastView);
    }

    /// <summary>
    /// The tools pane's tab and host filter are Dev PC Management's to keep, in its own file
    /// (local ADR 0103): this file holds neither, and a file that still carries them drops
    /// them on its next write.
    /// </summary>
    [Fact]
    public void The_tools_tab_and_host_filter_are_not_kept_here_and_are_dropped_on_the_next_write()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");
        File.WriteAllText(path, """{ "lastSurface": "tools", "toolsTab": "checklist", "toolsHostFilter": "claude" }""");

        var store = new ShellNavigationStore(path);
        store.SetLastSurface("Sessions");

        using var written = JsonDocument.Parse(Written(path));
        Assert.False(written.RootElement.TryGetProperty("toolsTab", out _));
        Assert.False(written.RootElement.TryGetProperty("toolsHostFilter", out _));
        Assert.True(written.RootElement.TryGetProperty("lastSurface", out _));
    }

    /// <summary>
    /// The notification centre's Group by and filters survive a restart, through the port
    /// the centre reads; no key is written until one is chosen, and choosing the defaults
    /// again writes them out.
    /// </summary>
    [Fact]
    public void The_notification_centre_choices_survive_a_restart_and_write_no_key_until_chosen()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var preferences = new ShellNotificationCentrePreferences(new ShellNavigationStore(path));
        Assert.Equal(new NotificationCentreChoices(), preferences.Choices);

        new ShellNavigationStore(path).SetLastSurface("notifications");
        using (var none = JsonDocument.Parse(Written(path)))
        {
            Assert.False(none.RootElement.TryGetProperty("notificationsGroupBy", out _));
            Assert.False(none.RootElement.TryGetProperty("notificationsFrom", out _));
        }

        var store = new ShellNavigationStore(path);
        new ShellNotificationCentrePreferences(store).Remember(new NotificationCentreChoices("asked-by", "ai-agent", "questions", "Claude Code"));
        store.Flush();

        Assert.Equal(
            new NotificationCentreChoices("asked-by", "ai-agent", "questions", "Claude Code"),
            new ShellNotificationCentrePreferences(new ShellNavigationStore(path)).Choices);

        new ShellNotificationCentrePreferences(store).Remember(new NotificationCentreChoices("asked-by"));
        using var cleared = JsonDocument.Parse(Written(path));
        Assert.False(cleared.RootElement.TryGetProperty("notificationsFrom", out _));
        Assert.Equal("asked-by", cleared.RootElement.GetProperty("notificationsGroupBy").GetString());
    }

    /// <summary>
    /// Whether the centre lists settled notifications survives a restart. A file with no
    /// <c>notificationsShowSettled</c> — every file written before the switch — reads as
    /// hidden, and the key is written only while settled ones are shown.
    /// </summary>
    [Fact]
    public void The_notification_centre_show_settled_survives_a_restart_and_writes_no_key_while_off()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{ "lastSurface": "notifications", "notificationsKind": "alerts" }""");
        var store = new ShellNavigationStore(path);
        Assert.False(store.NotificationsShowSettled);

        store.SetNotificationsView(null, null, "alerts", null, showSettled: true);
        using (var shown = JsonDocument.Parse(Written(path)))
        {
            Assert.True(shown.RootElement.GetProperty("notificationsShowSettled").GetBoolean());
        }

        Assert.True(new ShellNavigationStore(path).NotificationsShowSettled);

        store.SetNotificationsView(null, null, "alerts", null, showSettled: false);
        using var hidden = JsonDocument.Parse(Written(path));
        Assert.False(hidden.RootElement.TryGetProperty("notificationsShowSettled", out _));
        Assert.False(new ShellNavigationStore(path).NotificationsShowSettled);
    }

    /// <summary>Setting the centre's view to what it already is, show settled included,
    /// neither saves nor announces a change.</summary>
    [Fact]
    public void Setting_the_notification_centre_view_to_its_current_value_is_a_no_op()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        var changes = 0;
        store.Changed += () => changes++;

        store.SetNotificationsView(null, null, null, null, showSettled: false);
        Assert.Equal(0, changes);
        Assert.False(File.Exists(path));

        store.SetNotificationsView(null, null, null, null, showSettled: true);
        Assert.Equal(1, changes);

        store.SetNotificationsView(null, null, null, null, showSettled: true);
        Assert.Equal(1, changes);
    }

    /// <summary>The centre's port carries show settled both ways: shown is remembered as
    /// shown, and hidden — the default — reads back as no choice at all.</summary>
    [Fact]
    public void The_notification_centre_preferences_carry_show_settled_both_ways()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        new ShellNotificationCentrePreferences(store).Remember(new NotificationCentreChoices(Kind: "questions", ShowSettled: true));
        store.Flush();

        Assert.Equal(
            new NotificationCentreChoices(Kind: "questions", ShowSettled: true),
            new ShellNotificationCentrePreferences(new ShellNavigationStore(path)).Choices);

        new ShellNotificationCentrePreferences(store).Remember(new NotificationCentreChoices(Kind: "questions", ShowSettled: false));
        store.Flush();

        Assert.Equal(
            new NotificationCentreChoices(Kind: "questions"),
            new ShellNotificationCentrePreferences(new ShellNavigationStore(path)).Choices);
    }

    /// <summary>
    /// The atlas's place — the takeover it was opened over, by its surface id, and the
    /// scope it is on — survives a restart, so leaving it for Settings and coming back
    /// keeps both; neither key is written until the atlas has been opened. A name the
    /// retired enum stored reads as its id, and the workspace as none.
    /// </summary>
    [Fact]
    public void The_atlas_place_survives_a_restart_and_writes_no_key_until_the_atlas_opens()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        var store = new ShellNavigationStore(path);
        Assert.Null(store.AtlasReturnSurface);
        Assert.Null(store.AtlasScope);

        store.SetLastSurface("Sessions");
        using (var none = JsonDocument.Parse(Written(path)))
        {
            Assert.False(none.RootElement.TryGetProperty("atlasReturnSurface", out _));
            Assert.False(none.RootElement.TryGetProperty("atlasScope", out _));
        }

        store.SetLastSurface("atlas");
        store.SetAtlasPlace("sessions", "ghost:devbook-stack");

        var restarted = new ShellNavigationStore(path);
        Assert.Equal("atlas", restarted.LastSurface);
        Assert.Equal("sessions", restarted.AtlasReturnSurface);
        Assert.Equal("ghost:devbook-stack", restarted.AtlasScope);

        // All, from the header, is no scope at all; the workspace is no takeover.
        restarted.SetAtlasPlace(null, null);
        var again = new ShellNavigationStore(path);
        Assert.Null(again.AtlasReturnSurface);
        Assert.Null(again.AtlasScope);
    }

    /// <summary>
    /// A file from before the atlas was a registered surface names it, and the
    /// takeover it was opened over, by the retired enum's members: each reads as its
    /// surface id, the workspace, the Roadmap, the Devbook and Events as no takeover at all.
    /// </summary>
    [Theory]
    [InlineData("Devbook", null)]
    [InlineData("devbook", null)]
    [InlineData("events", null)]
    [InlineData("PullRequests", "pull-requests")]
    [InlineData("Workspace", null)]
    [InlineData("Roadmap", null)]
    public void A_retired_atlas_place_reads_as_surface_ids(string storedReturn, string? returnId)
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $$"""
            {
              "lastSurface": "Atlas",
              "atlasReturnSurface": "{{storedReturn}}",
              "atlasScope": "repo:backlog"
            }
            """);

        var store = new ShellNavigationStore(path);

        Assert.Equal("atlas", store.LastSurface);
        Assert.Equal(returnId, store.AtlasReturnSurface);
        Assert.Equal("repo:backlog", store.AtlasScope);
    }

    /// <summary>
    /// The setters are on the click path, so the file is written off it, and a
    /// burst of presses — the view options pressed in quick succession — still
    /// leaves the last one on disk, never an earlier one that finished later.
    /// </summary>
    [Fact]
    public void A_burst_of_choices_leaves_the_last_one_written()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");
        var store = new ShellNavigationStore(path);
        string[] views = ["board", "changes", "roadmap", "goals", "tasks", "board", "changes"];

        foreach (var view in views)
        {
            store.SetLastView(view);
            Assert.Equal(view, store.LastView);
        }

        store.Flush();

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("changes", document.RootElement.GetProperty("lastView").GetString());
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }

    /// <summary>A shell that remounts — Settings and back — or a second store on
    /// the same file reads the choice just made, even while its write is still
    /// in the pool's hands.</summary>
    [Fact]
    public void A_store_opened_on_the_path_reads_the_choice_just_made()
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");
        var store = new ShellNavigationStore(path);

        for (var press = 0; press < 20; press++)
        {
            var surface = press % 2 == 0 ? "sessions" : "inbox";
            store.SetLastSurface(surface);

            Assert.Equal(surface, new ShellNavigationStore(path).LastSurface);
        }
    }

    /// <summary>The file as written once every queued write has landed. The
    /// setters return before the write, so a test that reads the file rather than
    /// the properties waits for it first.</summary>
    internal static string Written(string path)
    {
        ShellNavigationStore.WaitForPendingWrites(path);
        return File.ReadAllText(path);
    }

    /// <summary>
    /// Every surface name the retired <c>WorkspaceSurface</c> enum wrote still restores
    /// (local ADR 0098 §4): each takeover as its surface id, <c>Workspace</c> as no
    /// takeover at all, <c>Devbook</c> and <c>Dashboard</c>, which open in windows, the same, and
    /// <c>Roadmap</c>, a takeover once, as the Roadmap view over the workspace. Every member is listed, so a name left out of the map cannot pass.
    /// </summary>
    [Theory]
    [InlineData("Workspace", null, "tasks")]
    [InlineData("Tools", "tools", "tasks")]
    [InlineData("Dashboard", null, "tasks")]
    [InlineData("Roadmap", null, "roadmap")]
    [InlineData("Sessions", "sessions", "tasks")]
    [InlineData("PullRequests", "pull-requests", "tasks")]
    [InlineData("Inbox", "inbox", "tasks")]
    [InlineData("Devbook", null, "tasks")]
    [InlineData("Notifications", "notifications", "tasks")]
    [InlineData("Atlas", "atlas", "tasks")]
    public void Every_retired_surface_name_restores_as_its_surface_id(string storedSurface, string? surface, string view)
    {
        using var temp = new TemporaryDirectory("backlog-shell-navigation-tests");
        var path = temp.Combine("shell-navigation.json");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $$"""
            {
              "lastSurface": "{{storedSurface}}",
              "lastView": "Tasks"
            }
            """);

        var store = new ShellNavigationStore(path);

        Assert.Equal(surface, store.LastSurface);
        Assert.Equal(view, store.LastView);

        // The next save writes the id, never the old name back.
        store.SetRepositoryScope(["backlog"]);
        store.Flush();
        Assert.Equal(surface, new ShellNavigationStore(path).LastSurface);
    }

    /// <summary>The map names exactly the retired enum's members but <c>Roadmap</c>,
    /// which the store reads as a view, plus the ids that name no takeover because their
    /// surfaces open only in windows: <c>devbook</c>, <c>events</c>, <c>insights</c>, and
    /// <c>dashboard</c>, its id before local ADR 0085 §4 renamed it.</summary>
    [Fact]
    public void The_retired_surface_names_are_the_retired_enum_members()
    {
        string[] members = ["Workspace", "Tools", "Dashboard", "Sessions", "PullRequests", "Inbox", "Devbook", "Notifications", "Atlas", "dashboard", "devbook", "events", "insights"];

        Assert.Equal(members.Order(StringComparer.Ordinal), ShellNavigationStore.RetiredSurfaceNames.Keys.Order(StringComparer.Ordinal));
    }
}
