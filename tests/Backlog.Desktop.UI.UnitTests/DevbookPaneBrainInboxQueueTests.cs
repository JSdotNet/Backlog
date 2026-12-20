using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Brain's inbox tab as a clarify queue
/// (<c>.devbook/domain/brain/features.md#clarify-queue</c>, local ADRs 0054 and 0092
/// §14): rows titled by the note and grouped by type, the picked note's properties,
/// suggested home and outcomes, its action lines and its words — over a real Brain
/// folder, so a press is seen on disk.
/// </summary>
public sealed class DevbookPaneBrainInboxQueueTests
{
    private const string Meeting = "# Grootboek — Amsterdam\n\n```meta\ntype: meeting-note\ndate: 2026-10-01\nlife: work\nsuggested: areas/work\n```\n\nmail 26-08 · klik demo\nUitzoeken: betalingen feature\nNazorg nog ondersteunen!\n- [ ] Dossier sluiten\n";

    private const string Capture = "get new running shoes before december\n";

    private static (DevbookPaneBrainHarness Harness, IRenderedComponent<DevbookPane> Pane, RecordingPickup Pickup) Open(bool inbox = true, string meeting = Meeting, TimeSpan? slowReRead = null)
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("_inbox/amsterdam/meeting 01-10-2026.md", meeting);
        harness.WriteNote("_inbox/capture 05-11-2026.md", Capture);
        Directory.CreateDirectory(Path.Combine(harness.BrainFolder, "areas", "work"));
        Directory.CreateDirectory(Path.Combine(harness.BrainFolder, "someday"));

        var pickup = new RecordingPickup();
        harness.Context.Services.AddSingleton<IBrainPickup>(pickup);
        if (inbox)
        {
            IBrainInbox real = new BrainInbox(harness.Brain);
            harness.Context.Services.AddSingleton(slowReRead is { } delay ? new SlowReReadInbox(real, delay) : real);
        }

        var component = harness.RenderBrain();
        return (harness, component, pickup);
    }

    private static string Disk(DevbookPaneBrainHarness harness, string relativePath) =>
        Path.Combine(harness.BrainFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    public async Task The_inbox_tab_lists_notes_by_title_grouped_by_type_with_no_menu_beside_it()
    {
        var (harness, component, _) = Open();
        await using var _ = harness;

        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("[data-testid='brain-inbox-row']").Count));

        Assert.Empty(component.FindAll(".devbook-stack__menu-column"));
        Assert.Equal(
            ["Grootboek — Amsterdam", "get new running shoes before december"],
            component.FindAll("[data-testid='brain-inbox-row-title']").Select(title => title.TextContent.Trim()));
        Assert.Equal(
            ["Meetings to process · 1", "Captures · 1"],
            component.FindAll(".brain-inbox__group-name").Select(name => name.TextContent.Trim()));
        Assert.Equal("Meeting · 1 Oct · 3 action lines", component.Find("[data-testid='brain-inbox-row-meta']").TextContent.Trim());
        Assert.Equal("Work", component.Find("[data-testid='brain-inbox-row-life']").TextContent.Trim());
        Assert.StartsWith("2 to clarify · oldest ", component.Find("[data-testid='brain-inbox-count']").TextContent.Trim());
    }

    [Fact]
    public async Task The_picked_note_shows_its_path_properties_home_and_words_unchanged()
    {
        var (harness, component, _) = Open();
        await using var _ = harness;

        component.WaitForAssertion(() => Assert.Equal("Grootboek — Amsterdam", component.Find("[data-testid='brain-inbox-title']").TextContent.Trim()));

        Assert.Equal("_inbox/amsterdam/meeting 01-10-2026.md", component.Find("[data-testid='brain-inbox-path']").TextContent.Trim());
        Assert.Contains("meeting-note", component.Find("[data-testid='brain-inbox-property-type']").TextContent);
        Assert.Equal("areas/work", component.Find("[data-testid='brain-inbox-home-value']").TextContent.Trim());
        Assert.Equal(
            ["mail 26-08 · klik demo", "Uitzoeken: betalingen feature", "Nazorg nog ondersteunen!", "- [ ] Dossier sluiten"],
            component.FindAll(".brain-inbox__line").Select(line => line.TextContent));
        Assert.Equal(3, component.FindAll(".brain-inbox__line--action").Count);
        Assert.Equal(
            ["Task", "Project", "Reference", "Someday", "Journal", "Trash"],
            component.FindAll(".brain-inbox__outcome-name").Select(name => name.TextContent.Trim()));
    }

    [Fact]
    public async Task File_it_files_where_tend_brain_suggested_and_the_next_note_comes_up()
    {
        var (harness, component, _) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.False(component.Find("[data-testid='brain-inbox-file']").HasAttribute("disabled")));

        component.Find("[data-testid='brain-inbox-file']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.True(File.Exists(Disk(harness, "areas/work/meeting 01-10-2026.md")));
            Assert.True(File.Exists(Disk(harness, "archive/processed/meeting 01-10-2026.md")));
            Assert.False(File.Exists(Disk(harness, "_inbox/amsterdam/meeting 01-10-2026.md")));
            Assert.Single(component.FindAll("[data-testid='brain-inbox-row']"));
            Assert.Equal("get new running shoes before december", component.Find("[data-testid='brain-inbox-title']").TextContent.Trim());
        });
    }

    [Fact]
    public async Task Create_tasks_takes_the_ticked_action_lines_in_the_notes_life()
    {
        var (harness, component, pickup) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll("[data-testid='brain-inbox-action']").Count));

        component.FindAll("[data-testid='brain-inbox-action'] input")[1].Change(false);
        component.WaitForAssertion(() => Assert.Equal("Create 2 tasks · Work", component.Find("[data-testid='brain-inbox-create-tasks']").TextContent.Trim()));
        component.Find("[data-testid='brain-inbox-create-tasks']").Click();

        component.WaitForAssertion(() =>
        {
            var (path, lines, life) = Assert.Single(pickup.Batches);
            Assert.Equal("_inbox/amsterdam/meeting 01-10-2026.md", path);
            Assert.Equal(["Uitzoeken: betalingen feature", "Dossier sluiten"], lines);
            Assert.Equal("work", life);
        });
    }

    [Fact]
    public async Task Trash_sets_the_note_aside_in_the_processed_folder()
    {
        var (harness, component, _) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='brain-inbox-outcome-trash']")));

        component.Find("[data-testid='brain-inbox-outcome-trash']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Contains("filed: ", File.ReadAllText(Disk(harness, "archive/processed/meeting 01-10-2026.md")), StringComparison.Ordinal);
            Assert.Contains("Set aside in archive/processed/meeting 01-10-2026.md.", component.Find("[data-testid='brain-inbox-status']").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Task_sets_the_note_aside_then_makes_its_task_from_where_it_now_is()
    {
        var (harness, component, pickup) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='brain-inbox-outcome-task']")));

        component.Find("[data-testid='brain-inbox-outcome-task']").Click();

        component.WaitForAssertion(() =>
        {
            // The status first: a move the disk refused says why there, and no task is made.
            Assert.Contains("The original is in archive/processed/meeting 01-10-2026.md.", component.Find("[data-testid='brain-inbox-status']").TextContent, StringComparison.Ordinal);
            var (path, lines, life) = Assert.Single(pickup.Batches);
            Assert.Equal("archive/processed/meeting 01-10-2026.md", path);
            Assert.Equal(["Grootboek — Amsterdam"], lines);
            Assert.Equal("work", life);
            Assert.True(File.Exists(Disk(harness, path)));
        });
    }

    [Fact]
    public async Task Create_tasks_unticks_the_lines_it_made_so_a_second_press_makes_none()
    {
        var (harness, component, pickup) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll("[data-testid='brain-inbox-action']").Count));

        component.Find("[data-testid='brain-inbox-create-tasks']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Single(pickup.Batches);
            Assert.True(component.Find("[data-testid='brain-inbox-create-tasks']").HasAttribute("disabled"));
        });
    }

    [Fact]
    public async Task Someday_files_the_note_into_the_someday_area()
    {
        var (harness, component, _) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.False(component.Find("[data-testid='brain-inbox-outcome-someday']").HasAttribute("disabled")));

        component.Find("[data-testid='brain-inbox-outcome-someday']").Click();

        component.WaitForAssertion(() => Assert.True(File.Exists(Disk(harness, "someday/meeting 01-10-2026.md"))));
    }

    [Fact]
    public async Task Change_picks_another_home_and_File_it_files_there()
    {
        var (harness, component, _) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.False(component.Find("[data-testid='brain-inbox-change']").HasAttribute("disabled")));

        component.Find("[data-testid='brain-inbox-change']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='brain-inbox-picker'] [role='menuitem']")));
        component.FindAll("[data-testid='brain-inbox-picker'] [role='menuitem']")
            .First(item => item.TextContent.Contains("Resources", StringComparison.Ordinal))
            .Click();
        component.WaitForAssertion(() => Assert.Equal("Resources", component.Find("[data-testid='brain-inbox-home-value']").TextContent.Trim()));
        component.Find("[data-testid='brain-inbox-file']").Click();

        component.WaitForAssertion(() => Assert.True(File.Exists(Disk(harness, "resources/meeting 01-10-2026.md"))));
    }

    [Fact]
    public async Task A_refused_move_is_said_and_the_note_stays()
    {
        var (harness, component, _) = Open(meeting: Meeting.Replace("areas/work", "../outside", StringComparison.Ordinal));
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.Equal("../outside", component.Find("[data-testid='brain-inbox-home-value']").TextContent.Trim()));

        component.Find("[data-testid='brain-inbox-file']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Contains("is not a folder of the Brain's areas", component.Find("[data-testid='brain-inbox-status']").TextContent, StringComparison.Ordinal);
            Assert.True(File.Exists(Disk(harness, "_inbox/amsterdam/meeting 01-10-2026.md")));
        });
    }

    [Fact]
    public async Task Search_narrows_the_queue()
    {
        var (harness, component, _) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("[data-testid='brain-inbox-row']").Count));

        component.Find("[data-testid='brain-inbox-search'] input").Input("shoes");

        component.WaitForAssertion(() =>
        {
            var row = Assert.Single(component.FindAll("[data-testid='brain-inbox-row-title']"));
            Assert.Equal("get new running shoes before december", row.TextContent.Trim());
        });
    }

    /// <summary>Tasks made with Create n tasks while the note sat in the inbox
    /// follow it when it is filed: they are asked to point at the filed copy, and
    /// the status says so.</summary>
    [Fact]
    public async Task File_it_points_the_notes_tasks_at_the_filed_copy()
    {
        var id = Guid.NewGuid().ToString("D");
        var (harness, component, pickup) = Open(meeting: Meeting.Replace("suggested: areas/work", $"suggested: areas/work\ntasks: [{id}]", StringComparison.Ordinal));
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.False(component.Find("[data-testid='brain-inbox-file']").HasAttribute("disabled")));

        component.Find("[data-testid='brain-inbox-file']").Click();

        component.WaitForAssertion(() =>
        {
            var (ids, from, to) = Assert.Single(pickup.Repoints);
            Assert.Equal([id], ids);
            Assert.Equal("_inbox/amsterdam/meeting 01-10-2026.md", from);
            Assert.Equal("areas/work/meeting 01-10-2026.md", to);
            Assert.Contains("Its task now points there.", component.Find("[data-testid='brain-inbox-status']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// The move raises the Brain's change, so the pane reads its menu again and
    /// hands the queue the inbox's next note while the queue is still reading the
    /// inbox again. That hand-over picks the note the queue was about to pick; it
    /// must not wipe what the move said. The re-read is held back here so the
    /// hand-over always lands inside it, as it does by chance on a slow disk.
    /// </summary>
    [Fact]
    public async Task File_it_keeps_its_status_when_the_pane_hands_over_the_next_note_mid_move()
    {
        var (harness, component, _) = Open(slowReRead: TimeSpan.FromMilliseconds(500));
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.False(component.Find("[data-testid='brain-inbox-file']").HasAttribute("disabled")));

        component.Find("[data-testid='brain-inbox-file']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal("get new running shoes before december", component.Find("[data-testid='brain-inbox-title']").TextContent.Trim());
            Assert.Contains("Filed at areas/work/meeting 01-10-2026.md.", component.Find("[data-testid='brain-inbox-status']").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_note_with_no_tasks_repoints_none()
    {
        var (harness, component, pickup) = Open();
        await using var _ = harness;
        component.WaitForAssertion(() => Assert.False(component.Find("[data-testid='brain-inbox-file']").HasAttribute("disabled")));

        component.Find("[data-testid='brain-inbox-file']").Click();

        component.WaitForAssertion(() => Assert.True(File.Exists(Disk(harness, "areas/work/meeting 01-10-2026.md"))));
        Assert.Empty(pickup.Repoints);
    }

    /// <summary>The artboards put the to-clarify count on the Inbox tab itself.</summary>
    [Fact]
    public async Task The_inbox_tab_carries_its_to_clarify_count()
    {
        var (harness, component, _) = Open();
        await using var _ = harness;

        component.WaitForAssertion(() =>
        {
            var count = component.Find("[data-testid='brain-inbox-tab-count']");
            Assert.Equal("2", count.TextContent.Trim());
            Assert.Equal("2 notes to clarify", count.GetAttribute("title"));
        });
        Assert.Single(component.FindAll("[data-testid='brain-inbox-tab-count']"));

        // The count comes from the list; the outcomes render once the picked note
        // has loaded, which can land later.
        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='brain-inbox-outcome-trash']")));
        component.Find("[data-testid='brain-inbox-outcome-trash']").Click();

        component.WaitForAssertion(() => Assert.Equal("1", component.Find("[data-testid='brain-inbox-tab-count']").TextContent.Trim()));
    }

    /// <summary>An inbox area <c>CONVENTIONS.md</c> declares under another folder
    /// is the queue too, as the writer files captures there.</summary>
    [Fact]
    public async Task An_inbox_declared_under_another_folder_is_the_queue()
    {
        var harness = DevbookPaneBrainHarness.Create();
        await using var _ = harness;
        harness.WriteNote("CONVENTIONS.md", "## Areas\n\n| Area | Folder |\n|---|---|\n| Inbox | capture |\n| Projects | projects |\n");
        harness.WriteNote("capture/idea.md", Capture);
        harness.Context.Services.AddSingleton<IBrainInbox>(new BrainInbox(harness.Brain));

        var component = harness.RenderBrain();

        component.WaitForAssertion(() =>
        {
            Assert.Equal("get new running shoes before december", component.Find("[data-testid='brain-inbox-row-title']").TextContent.Trim());
            Assert.Equal("1", component.Find("[data-testid='brain-inbox-tab-count']").TextContent.Trim());
        });
        Assert.Empty(component.FindAll(".devbook-stack__menu-column"));
    }

    [Fact]
    public async Task A_host_without_the_inbox_keeps_the_tab_a_folder_of_notes()
    {
        var (harness, component, _) = Open(inbox: false);
        await using var _ = harness;

        component.WaitForAssertion(() => Assert.NotNull(component.Find(".devbook-stack__menu-column")));
        Assert.Empty(component.FindAll("[data-testid='brain-inbox']"));
    }

    /// <summary>The real inbox, with every list after the first move held back
    /// by <paramref name="delay"/>: a slow disk, on any machine.</summary>
    // Differs from BrainInbox: wraps it and only delays the re-read after a move.
    private sealed class SlowReReadInbox(IBrainInbox inner, TimeSpan delay) : IBrainInbox
    {
        private volatile bool _moved;

        public async Task<IReadOnlyList<BrainInboxNote>> ListAsync(CancellationToken cancellationToken = default)
        {
            if (_moved) await Task.Delay(delay, cancellationToken);
            return await inner.ListAsync(cancellationToken);
        }

        public Task<BrainInboxMove> FileAsync(string notePath, string folder, CancellationToken cancellationToken = default) =>
            Moved(inner.FileAsync(notePath, folder, cancellationToken));

        public Task<BrainInboxMove> JournalAsync(string notePath, CancellationToken cancellationToken = default) =>
            Moved(inner.JournalAsync(notePath, cancellationToken));

        public Task<BrainInboxMove> ProcessAsync(string notePath, CancellationToken cancellationToken = default) =>
            Moved(inner.ProcessAsync(notePath, cancellationToken));

        private async Task<BrainInboxMove> Moved(Task<BrainInboxMove> move)
        {
            var result = await move;
            _moved = true;
            return result;
        }
    }

    private sealed class RecordingPickup : IBrainPickup
    {
        public List<string> Tasks { get; } = [];

        public List<(string Path, IReadOnlyList<string> Lines, string? Life)> Batches { get; } = [];

        public string? CreateTaskUnavailableReason => null;

        public Task<BrainPickupResult> CreateTaskAsync(string notePath, string? line = null, CancellationToken cancellationToken = default)
        {
            Tasks.Add(notePath);
            return Task.FromResult(new BrainPickupResult(BrainPickupOutcome.Linked, [Guid.NewGuid()], "Task created, and the note lists it."));
        }

        public Task<BrainPickupResult> CreateTasksAsync(string notePath, IReadOnlyList<string> lines, string? life, CancellationToken cancellationToken = default)
        {
            Batches.Add((notePath, lines, life));
            return Task.FromResult(new BrainPickupResult(BrainPickupOutcome.Linked, [.. lines.Select(_ => Guid.NewGuid())], $"{lines.Count} tasks created, and the note lists them."));
        }

        public List<(IReadOnlyList<string> Ids, string From, string To)> Repoints { get; } = [];

        public Task<int> RepointTasksAsync(IReadOnlyList<string> taskIds, string fromPath, string toPath, CancellationToken cancellationToken = default)
        {
            Repoints.Add((taskIds, fromPath, toPath));
            return Task.FromResult(taskIds.Count);
        }
    }
}
