using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;

using Bunit;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Events collection tab as a view of its own
/// (<c>.devbook/domain/brain/features.md#events</c>, the canvas's Events artboard
/// without "Turn notes into tasks"): the Event picker, the header and its counts,
/// the chips, the slots by day, the selected session's photos, notes and links, the
/// life lens, Show hidden, and that browsing changes no file — over a real Brain
/// folder and its real database.
/// </summary>
// Builds and opens Brain databases: clearing the Sqlite pools is process-wide.
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class BrainEventsPaneTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-brain-events-tests");
    private readonly List<string> _opened = [];

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private static string Conference(string title, string slug, string start, string end, string? location = null, string? life = null) =>
        $"# {title}\n\n```meta\ntype: conference\nevent: {slug}\nstart: {start}\nend: {end}\n"
        + (location is null ? string.Empty : $"location: {location}\n")
        + (life is null ? string.Empty : $"life: {life}\n")
        + "```\n";

    private static string Session(
        string title,
        string? slug,
        string? date,
        string? time = null,
        string? notes = null,
        bool watchLater = false,
        string? speaker = null,
        string? room = null,
        string? life = null,
        string? more = null) =>
        $"# {title}\n\n```meta\ntype: conference-session\n"
        + (slug is null ? string.Empty : $"event: {slug}\n")
        + (date is null ? string.Empty : $"date: {date}\n")
        + (time is null ? string.Empty : $"time: {time}\n")
        + (room is null ? string.Empty : $"room: {room}\n")
        + (speaker is null ? string.Empty : $"speaker: {speaker}\n")
        + (watchLater ? "status: watch-later\n" : string.Empty)
        + (life is null ? string.Empty : $"life: {life}\n")
        + "```\n\n## Notes\n\n" + (notes ?? string.Empty) + "\n" + (more ?? string.Empty);

    /// <summary>A Brain with the Events store composed over this test's database,
    /// opening a photo by recording its path.</summary>
    private DevbookPaneBrainHarness Brain()
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.Context.Services.AddSingleton<IBrainEvents>(new BrainEventsStore(harness.Brain, DatabaseFor, path =>
        {
            _opened.Add(path);
            return null;
        }));
        return harness;
    }

    private string? DatabaseFor(string brainRoot) =>
        DevbookDatabaseLocation.PathFor(_temp.Combine("devbook-cache", DevbookDatabaseLocation.DatabasesFolderName), brainRoot);

    private void BuildDatabase(DevbookPaneBrainHarness harness)
    {
        var target = DatabaseFor(harness.BrainFolder)!;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Assert.True(DevbookDatabaseBuilder.Build(harness.BrainFolder, target, BrainCorpusProfile.Instance, TestContext.Current.CancellationToken));
    }

    private static IRenderedComponent<DevbookPane> OpenEvents(DevbookPaneBrainHarness harness)
    {
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Events", DevbookPaneBrainHarness.Tabs(component)));
        DevbookPaneBrainHarness.PressTab(component, "Events");
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='brain-events']"));
            Assert.Empty(component.FindAll("[data-testid='brain-events-reading']"));
        });
        return component;
    }

    private static string Text(IRenderedComponent<DevbookPane> component, string testId) =>
        Squash(component.Find($"[data-testid='{testId}']").TextContent);

    private static IReadOnlyList<string> Texts(IRenderedComponent<DevbookPane> component, string testId) =>
        [.. component.FindAll($"[data-testid='{testId}']").Select(element => Squash(element.TextContent))];

    private static string Squash(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static IReadOnlyList<string> Picker(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='brain-events-picker'] option").Select(option => Squash(option.TextContent))];

    private static string Counts(IRenderedComponent<DevbookPane> component) =>
        $"{Text(component, "brain-events-count-sessions")}, {Text(component, "brain-events-count-notes")}, {Text(component, "brain-events-count-later")}";

    private static Task PickAsync(IRenderedComponent<DevbookPane> component, string chip) =>
        component.ClickAsync($"[data-testid='brain-events-chip-{chip}']");

    [Fact]
    public async Task The_events_tab_opens_on_the_newest_event_listing_each_by_title_and_date_range()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/ndc/ndc-oslo-2026.md", Conference("NDC Oslo 2026", "ndc-oslo-2026", "2026-06-08", "2026-06-12"));
        harness.WriteNote("resources/techorama-2026/techorama-2026.md", Conference("Techorama 2026", "techorama-2026", "2026-10-26", "2026-10-28"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);

        Assert.Empty(component.FindAll(".devbook-stack__menu-column"));
        component.WaitForAssertion(() => Assert.Equal(["Techorama 2026 · 26–28 Oct 2026", "NDC Oslo 2026 · 8–12 Jun 2026"], Picker(component)));
        Assert.Equal("techorama-2026", component.Find("[data-testid='brain-events-picker'] select").GetAttribute("value"));
        Assert.Equal("Techorama 2026", Text(component, "brain-events-title"));
    }

    [Fact]
    public async Task A_brain_with_no_conference_or_session_says_no_events_yet()
    {
        await using var harness = Brain();
        harness.WriteNote("projects/portal.md", "# Portal\n");

        var component = OpenEvents(harness);

        Assert.Equal("No events yet", Text(component, "brain-events-none"));
    }

    [Fact]
    public async Task A_session_joins_the_event_its_slug_names_and_a_slug_with_no_conference_note_is_an_event_of_its_own()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/techorama-2026/techorama-2026.md", "# Techorama 2026\n\n```meta\ntype: conference\nstart: 2026-10-26\nend: 2026-10-28\n```\n");
        harness.WriteNote("resources/techorama-2026/aspire.md", Session("Aspire in production", "techorama-2026", "2026-10-26", "09:00"));
        harness.WriteNote("resources/devdays/a.md", Session("Day one", "devdays-2025", "2025-05-20"));
        harness.WriteNote("resources/devdays/b.md", Session("Day two", "devdays-2025", "2025-05-21"));
        harness.WriteNote("_inbox/loose.md", Session("Loose", null, "2026-11-02"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);

        component.WaitForAssertion(() => Assert.Equal(["Techorama 2026 · 26–28 Oct 2026", "devdays-2025 · 20–21 May 2025", "No event · 2 Nov 2026"], Picker(component)));
        Assert.Equal(["Aspire in production"], Texts(component, "brain-events-slot-title"));

        await component.ChangeAsync("[data-testid='brain-events-picker'] select", string.Empty);
        component.WaitForAssertion(() => Assert.Equal(["Loose"], Texts(component, "brain-events-slot-title")));
    }

    [Fact]
    public async Task The_header_names_the_event_where_and_when_and_counts_its_sessions_whatever_the_chip()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/techorama-2026/techorama-2026.md", Conference("Techorama 2026", "techorama-2026", "2026-10-26", "2026-10-28", "Utrecht"));
        harness.WriteNote("resources/techorama-2026/a.md", Session("A", "techorama-2026", "2026-10-26", "09:00", "Good."));
        harness.WriteNote("resources/techorama-2026/b.md", Session("B", "techorama-2026", "2026-10-26", "11:00", "Fine."));
        harness.WriteNote("resources/techorama-2026/c.md", Session("C", "techorama-2026", "2026-10-26", "13:00", watchLater: true));
        harness.WriteNote("resources/techorama-2026/d.md", Session("D", "techorama-2026", "2026-10-27", "09:00"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);
        component.WaitForAssertion(() => Assert.Equal(4, Texts(component, "brain-events-slot").Count));

        await PickAsync(component, "later");

        component.WaitForAssertion(() => Assert.Equal(["C"], Texts(component, "brain-events-slot-title")));
        Assert.Equal("Techorama 2026", Text(component, "brain-events-title"));
        Assert.Equal("Utrecht · 26, 27 Oct 2026", Text(component, "brain-events-where"));
        Assert.Equal("4 sessions, 2 with notes, 1 watch later", Counts(component));
    }

    [Fact]
    public async Task The_chips_count_and_narrow_the_slots_to_notes_or_watch_later()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/x/a.md", Session("A", "x", "2026-10-26", "09:00", "Good talk."));
        harness.WriteNote("resources/x/b.md", Session("B", "x", "2026-10-26", "10:00", "Rewatch the demo.", watchLater: true));
        harness.WriteNote("resources/x/c.md", Session("C", "x", "2026-10-26", "11:00"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);

        component.WaitForAssertion(() => Assert.Equal(["All 3", "With notes 2", "Watch later 1"], component.FindAll("[data-testid^='brain-events-chip-'][role='radio']").Select(chip => Squash(chip.TextContent))));
        Assert.Equal(["true", "false", "false"], component.FindAll("[data-testid^='brain-events-chip-'][role='radio']").Select(chip => chip.GetAttribute("aria-checked")));

        await PickAsync(component, "notes");

        component.WaitForAssertion(() => Assert.Equal(["A", "B"], Texts(component, "brain-events-slot-title")));
        Assert.Equal("true", component.Find("[data-testid='brain-events-chip-notes']").GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task The_slots_are_grouped_by_day_ordered_by_time_with_no_time_and_no_date_last()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/x/late.md", Session("Late", "x", "2026-10-27", "13:30"));
        harness.WriteNote("resources/x/early.md", Session("Early", "x", "2026-10-27", "09:00"));
        harness.WriteNote("resources/x/untimed.md", Session("Untimed", "x", "2026-10-27"));
        harness.WriteNote("resources/x/undated.md", Session("Undated", "x", null, "08:00"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);

        component.WaitForAssertion(() => Assert.Equal(["Tuesday 27 October 2026", "No date"], Texts(component, "brain-events-day-name")));
        Assert.Equal(["Early", "Late", "Untimed", "Undated"], Texts(component, "brain-events-slot-title"));

        await PickAsync(component, "later");
        component.WaitForAssertion(() => Assert.Equal("No sessions match", Text(component, "brain-events-no-sessions")));
        Assert.Empty(component.FindAll("[data-testid='brain-events-detail']"));
    }

    [Fact]
    public async Task A_slot_shows_its_time_title_speaker_and_pill()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/x/a.md", Session("Aspire in production", "x", "2026-10-26", "09:00", "Dashboards first.", speaker: "Anna de Vries"));
        harness.WriteNote("resources/x/b.md", Session("Later", "x", "2026-10-26", "10:00", "Some.", watchLater: true));
        harness.WriteNote("resources/x/c.md", Session("Nothing", "x", "2026-10-26", "11:00"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);

        component.WaitForAssertion(() => Assert.Equal(3, Texts(component, "brain-events-slot").Count));
        var first = component.FindAll("[data-testid='brain-events-slot']")[0];
        Assert.Equal("09:00", Squash(first.QuerySelector("[data-testid='brain-events-slot-time']")!.TextContent));
        Assert.Equal("Aspire in production", Squash(first.QuerySelector("[data-testid='brain-events-slot-title']")!.TextContent));
        Assert.Equal("Anna de Vries", Squash(first.QuerySelector("[data-testid='brain-events-slot-speaker']")!.TextContent));
        Assert.Equal(["Notes", "Watch later", "No notes"], Texts(component, "brain-events-slot-pill"));
    }

    [Fact]
    public async Task The_selected_session_shows_its_photos_notes_and_links_and_the_first_slot_is_selected()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/x/a.md", Session(
            "Aspire in production",
            "x",
            "2026-10-26",
            "09:00",
            "Dashboards first.\nThen traces.",
            speaker: "Anna de Vries",
            room: "Zaal 1",
            more: "\n## Slide photos\n\n![Slide 1](a/1.png)\n![Slide 2](a/2.png)\n![Slide 3](a/3.png)\n\n## Slides and links\n\n- [Recording (YouTube)](https://youtube.example/watch?v=1)\n- [Session page](https://techorama.example/aspire)\n"));
        harness.WriteNote("resources/x/b.md", Session("Bare", "x", "2026-10-26", "10:00", notes: null));
        foreach (var n in new[] { 1, 2, 3 }) harness.WriteNote($"resources/x/a/{n}.png", "png");
        BuildDatabase(harness);

        var component = OpenEvents(harness);

        component.WaitForAssertion(() => Assert.Equal("Monday 26 October 2026 · 09:00 · Zaal 1", Text(component, "brain-events-detail-when")));
        Assert.Equal(["true", "false"], component.FindAll("[data-testid='brain-events-slot']").Select(slot => slot.GetAttribute("aria-pressed")));
        Assert.Equal("Aspire in production", Text(component, "brain-events-detail-title"));
        Assert.Equal("Anna de Vries", Text(component, "brain-events-detail-speaker"));
        Assert.Equal("Slide photos · 3", Text(component, "brain-events-photos-heading"));
        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll("[data-testid='brain-events-photo'] img").Count));
        Assert.Equal("Dashboards first.\nThen traces.", component.Find("[data-testid='brain-events-notes']").TextContent);
        Assert.Equal("https://youtube.example/watch?v=1", component.Find("[data-testid='brain-events-recording']").GetAttribute("href"));
        Assert.Equal("https://techorama.example/aspire", component.Find("[data-testid='brain-events-session-page']").GetAttribute("href"));
        Assert.Equal("resources/x/a.md", Text(component, "brain-events-path"));

        await component.ClickAsync("[data-testid='brain-events-slot'][data-path='resources/x/b.md']");

        component.WaitForAssertion(() => Assert.Equal("Slide photos · 0", Text(component, "brain-events-photos-heading")));
        Assert.Equal("No notes yet", Text(component, "brain-events-no-notes"));
        Assert.Empty(component.FindAll("[data-testid='brain-events-recording']"));
        Assert.Empty(component.FindAll("[data-testid='brain-events-session-page']"));

        // A chip that leaves the selected one out selects the first slot again.
        await PickAsync(component, "notes");
        component.WaitForAssertion(() => Assert.Equal("Aspire in production", Text(component, "brain-events-detail-title")));
    }

    /// <summary>A chip that leaves the picked session out picks its first slot,
    /// and that one stays picked when All comes back.</summary>
    [Fact]
    public async Task A_chip_leaving_the_selected_session_out_selects_its_first_slot_which_all_keeps()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/x/a.md", Session("A", "x", "2026-10-26", "09:00"));
        harness.WriteNote("resources/x/b.md", Session("B", "x", "2026-10-26", "10:00", "Good."));
        harness.WriteNote("resources/x/c.md", Session("C", "x", "2026-10-26", "11:00"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);
        component.WaitForAssertion(() => Assert.Equal(3, Texts(component, "brain-events-slot").Count));
        await component.ClickAsync("[data-testid='brain-events-slot'][data-path='resources/x/c.md']");
        component.WaitForAssertion(() => Assert.Equal("C", Text(component, "brain-events-detail-title")));

        await PickAsync(component, "notes");
        component.WaitForAssertion(() => Assert.Equal("B", Text(component, "brain-events-detail-title")));

        await PickAsync(component, "all");
        component.WaitForAssertion(() => Assert.Equal(3, Texts(component, "brain-events-slot").Count));
        Assert.Equal("B", Text(component, "brain-events-detail-title"));
        Assert.Equal(["false", "true", "false"], component.FindAll("[data-testid='brain-events-slot']").Select(slot => slot.GetAttribute("aria-pressed")));
    }

    [Fact]
    public async Task A_photo_leaving_the_brain_draws_its_alt_text_and_one_inside_opens_outside_the_app()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/techorama-2026/aspire.md", Session(
            "Aspire in production",
            "techorama-2026",
            "2026-10-26",
            "09:00",
            more: "\n## Slide photos\n\n![Slide 1](techorama-2026/slide-01.jpg)\n![Slide 2](../../../outside.jpg)\n"));
        harness.WriteNote("resources/techorama-2026/techorama-2026/slide-01.jpg", "jpg");
        File.WriteAllText(Path.Combine(harness.Root, "outside.jpg"), "jpg");
        BuildDatabase(harness);

        var component = OpenEvents(harness);

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-events-photo']")));
        Assert.Equal("Slide photos · 2", Text(component, "brain-events-photos-heading"));
        Assert.Equal(["Slide 2"], Texts(component, "brain-events-photo-placeholder"));

        await component.ClickAsync("[data-testid='brain-events-photo']");

        component.WaitForAssertion(() => Assert.Equal(
            [Path.Combine(harness.BrainFolder, "resources", "techorama-2026", "techorama-2026", "slide-01.jpg")],
            _opened.Select(Path.GetFullPath)));
    }

    [Fact]
    public async Task The_life_lens_narrows_the_picker_and_counts_to_the_sessions_of_that_life()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/techorama-2026/techorama-2026.md", Conference("Techorama 2026", "techorama-2026", "2026-10-26", "2026-10-28", life: "work"));
        foreach (var n in new[] { 1, 2, 3 }) harness.WriteNote($"resources/techorama-2026/{n}.md", Session($"Work {n}", "techorama-2026", "2026-10-26", life: "work"));
        harness.WriteNote("resources/craft/craft-fair.md", Conference("Craft fair", "craft-fair", "2026-09-12", "2026-09-12", life: "personal"));
        harness.WriteNote("resources/craft/weaving.md", Session("Weaving", "craft-fair", "2026-09-12", life: "personal"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);
        component.WaitForAssertion(() => Assert.Equal(2, Picker(component).Count));

        harness.LifeLens.SetLens(BrainLifeLens.Personal);

        component.WaitForAssertion(() => Assert.Equal(["Craft fair · 12 Sep 2026"], Picker(component)));
        Assert.Equal("1 session", Text(component, "brain-events-count-sessions"));
        Assert.Equal(["Weaving"], Texts(component, "brain-events-slot-title"));
    }

    [Fact]
    public async Task A_hidden_session_counts_only_with_show_hidden()
    {
        await using var harness = Brain();
        harness.WriteNote("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        harness.WriteNote("resources/techorama-2026/techorama-2026.md", Conference("Techorama 2026", "techorama-2026", "2026-10-26", "2026-10-28"));
        harness.WriteNote("resources/techorama-2026/aspire.md", Session("Aspire in production", "techorama-2026", "2026-10-26"));
        harness.WriteNote("archive/processed/keynote.md", Session("Keynote", "techorama-2026", "2026-10-26"));
        BuildDatabase(harness);

        var component = OpenEvents(harness);
        component.WaitForAssertion(() => Assert.Equal("1 session", Text(component, "brain-events-count-sessions")));

        harness.ShowHidden.SetShown(true);

        component.WaitForAssertion(() => Assert.Equal("2 sessions", Text(component, "brain-events-count-sessions")));
    }

    [Fact]
    public async Task Browsing_an_event_changes_no_file_in_the_brain()
    {
        await using var harness = Brain();
        harness.WriteNote("resources/x/x.md", Conference("X", "x", "2026-10-26", "2026-10-27"));
        harness.WriteNote("resources/x/a.md", Session("A", "x", "2026-10-26", "09:00", "Notes.", more: "\n## Slide photos\n\n![Slide 1](a.png)\n\n## Slides and links\n\n- [Session page](https://example.org/a)\n"));
        harness.WriteNote("resources/x/b.md", Session("B", "x", "2026-10-27", "09:00", watchLater: true));
        harness.WriteNote("resources/x/a.png", "png");
        BuildDatabase(harness);
        var before = Snapshot(harness.BrainFolder);

        var component = OpenEvents(harness);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-events-photo']")));
        await component.ClickAsync("[data-testid='brain-events-photo']");
        // A link is the host's to open: an address handed to the system browser.
        Assert.Equal("_blank", component.Find("[data-testid='brain-events-session-page']").GetAttribute("target"));
        await PickAsync(component, "later");
        await component.ClickAsync("[data-testid='brain-events-slot'][data-path='resources/x/b.md']");
        await PickAsync(component, "all");
        component.WaitForAssertion(() => Assert.Equal(2, Texts(component, "brain-events-slot").Count));

        Assert.Single(_opened);
        Assert.Equal(before, Snapshot(harness.BrainFolder));
    }

    private static IReadOnlyList<string> Snapshot(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => $"{Path.GetRelativePath(folder, file)}:{File.GetLastWriteTimeUtc(file).Ticks}:{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))}")];
}
