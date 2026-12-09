namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Which tab a note a whole-tab view opens lands on (<see cref="BrainNoteTabs"/>):
/// the tab that lists its path most closely — a lens folder's note on the area it
/// merges into — and none when only a tab drawn whole lists it, or no tab does.
/// </summary>
public sealed class BrainNoteTabsTests
{
    private static readonly IReadOnlyList<DevbookTab> Tabs =
    [
        new("_inbox", "Inbox"),
        new("projects", "Projects") { MergedFolders = [new DevbookTabGroup("Work", "Work/projects", [])] },
        new("areas", "Areas") { Groups = [new DevbookTabGroup("Work", "Work", ["Work/projects"])] },
        new("archive", "Archive") { Excluded = ["archive/processed"] },
        new("people", "People") { NoteType = "person", Chapters = ["projects/bo-li.md"], StartsGroup = true },
    ];

    /// <summary>The inbox is the clarify queue and People its own view: both drawn whole.</summary>
    private static bool DrawsWhole(DevbookTab tab) => tab.Folder is "_inbox" or "people";

    [Theory]
    [InlineData("projects/portal.md", "projects")]
    [InlineData("Work/projects/kick-off.md", "projects")]
    [InlineData("Work/customers/acme.md", "areas")]
    [InlineData("areas/hiring.md", "areas")]
    [InlineData("archive/2025/old.md", "archive")]
    [InlineData("ARCHIVE/old.md", "archive")]
    public void A_note_opens_on_the_tab_that_lists_its_path_most_closely(string path, string tab) =>
        Assert.Equal(tab, BrainNoteTabs.TabFolderFor(Tabs, path, DrawsWhole));

    [Theory]
    [InlineData("_inbox/meeting 2026-12-03.md")]
    [InlineData("people/anna-de-vries.md")]
    [InlineData("archive/processed/meeting 2026-12-01.md")]
    [InlineData("elsewhere/note.md")]
    [InlineData("top.md")]
    public void A_note_only_a_tab_drawn_whole_lists_or_none_does_has_no_tab(string path) =>
        Assert.Null(BrainNoteTabs.TabFolderFor(Tabs, path, DrawsWhole));

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task Tabs_that_cannot_be_read_open_the_note_outside_every_tab(Type failure)
    {
        var opened = new List<string>();

        await BrainNoteTabs.OpenAsync(
            () => Task.FromException<IReadOnlyList<DevbookTab>>((Exception)Activator.CreateInstance(failure, "The folder went away.")!),
            "projects/portal.md",
            DrawsWhole,
            (tab, path) => { opened.Add($"tab {tab} {path}"); return Task.CompletedTask; },
            path => { opened.Add($"file {path}"); return Task.CompletedTask; });

        Assert.Equal(["file projects/portal.md"], opened);
    }

    [Fact]
    public async Task A_listed_note_opens_on_its_tab_and_an_unlisted_one_outside_every_tab()
    {
        var opened = new List<string>();
        Task OpenNote(string tab, string path) { opened.Add($"tab {tab} {path}"); return Task.CompletedTask; }
        Task OpenFile(string path) { opened.Add($"file {path}"); return Task.CompletedTask; }

        await BrainNoteTabs.OpenAsync(() => Task.FromResult(Tabs), "Work/projects/kick-off.md", DrawsWhole, OpenNote, OpenFile);
        await BrainNoteTabs.OpenAsync(() => Task.FromResult(Tabs), "_inbox/meeting.md", DrawsWhole, OpenNote, OpenFile);

        Assert.Equal(["tab projects Work/projects/kick-off.md", "file _inbox/meeting.md"], opened);
    }

    [Fact]
    public void A_collection_tab_not_drawn_whole_takes_the_notes_it_lists_by_name() =>
        Assert.Equal("people", BrainNoteTabs.TabFolderFor(Tabs, "projects/bo-li.md", _ => false));
}
