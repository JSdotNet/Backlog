using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A Brain note is always editable (requirement <em>A Brain note is always
/// editable</em>): the file view offers Edit, the shared chapter editor takes the
/// body, and what is typed lands in the note's own file in the Brain folder.
/// </summary>
public sealed class DevbookPaneBrainNoteEditTests
{
    [Fact]
    public async Task Editing_a_note_writes_the_file_in_the_brain_folder()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Projects — `projects`\n");
        var note = harness.WriteNote("projects/plan.md", "# Plan\n\nOld body.\n");

        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Old body.", component.Markup, StringComparison.Ordinal));

        await component.InvokeAsync(() => component.Find("[data-testid='brain-note-file-edit']").Click());
        var editor = component.WaitForElement("[data-testid='devbook-chapter-surface'] textarea");
        Assert.Equal("# Plan\n\nOld body.\n", editor.GetAttribute("value"));

        await TypeAndLeaveAsync(component, "# Plan\n\nNew body.\n");

        await WaitForFileAsync(note, "# Plan\n\nNew body.\n");
        Assert.Equal("# Plan\n\nNew body.\n", File.ReadAllText(note));
        Assert.Single(component.FindComponents<DevbookChapterEditor>());
    }

    /// <summary>
    /// The setting moved to a copy of the Brain holding the same note at the same
    /// path. The open note is read again from the new folder, and an edit lands
    /// there — never in the folder the setting no longer names.
    /// </summary>
    [Fact]
    public async Task A_brain_moved_to_another_folder_reads_and_writes_the_note_there()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        const string Conventions = "## Areas\n\n- Projects — `projects`\n";
        harness.WriteNote(BrainConventions.FileName, Conventions);
        var oldNote = harness.WriteNote("projects/plan.md", "# Plan\n\nIn the old folder.\n");

        var moved = Path.Combine(harness.Root, "OneDrive", "Brain");
        Directory.CreateDirectory(Path.Combine(moved, "projects"));
        File.WriteAllText(Path.Combine(moved, BrainConventions.FileName), Conventions);
        var newNote = Path.Combine(moved, "projects", "plan.md");
        File.WriteAllText(newNote, "# Plan\n\nIn the new folder.\n");

        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("In the old folder.", component.Markup, StringComparison.Ordinal));

        harness.Settings.TrySetBrainFolder(moved);
        await Task.Run(harness.Brain.NotifyContentChanged, TestContext.Current.CancellationToken);

        component.WaitForAssertion(() =>
        {
            Assert.Contains("In the new folder.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal);
            Assert.Equal(moved, component.Find("[data-testid='devbook-brain-path']").TextContent.Trim());
        });

        await component.InvokeAsync(() => component.Find("[data-testid='brain-note-file-edit']").Click());
        component.WaitForElement("[data-testid='devbook-chapter-surface'] textarea");
        await TypeAndLeaveAsync(component, "# Plan\n\nTyped after the move.\n");

        await WaitForFileAsync(newNote, "# Plan\n\nTyped after the move.\n");
        Assert.Equal("# Plan\n\nTyped after the move.\n", File.ReadAllText(newNote));
        Assert.Equal("# Plan\n\nIn the old folder.\n", File.ReadAllText(oldNote));
    }

    /// <summary>OneDrive brought down an edit made on another machine, and the
    /// watch said so: the open note shows the new text without being reselected.</summary>
    [Fact]
    public async Task A_note_changed_on_disk_is_read_again_when_the_brain_says_so()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Projects — `projects`\n");
        harness.WriteNote("projects/plan.md", "# Plan\n\nBefore the sync.\n");

        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Before the sync.", component.Markup, StringComparison.Ordinal));

        harness.WriteNote("projects/plan.md", "# Plan\n\nAfter the sync.\n");
        await Task.Run(harness.Brain.NotifyContentChanged, TestContext.Current.CancellationToken);

        component.WaitForAssertion(() =>
            Assert.Contains("After the sync.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal));
    }

    /// <summary>The panel can be drawn again while its window closes, when the window's services can
    /// no longer be asked for anything.</summary>
    [Fact]
    public async Task The_next_note_still_shows_once_the_windows_services_are_gone()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("projects/plan.md", "# Plan\n\nThe plan.\n");
        harness.WriteNote("projects/launch.md", "# Launch\n\nThe launch.\n");
        var window = new ClosingWindow();
        var component = RenderPanel(harness, window, "projects/plan.md");
        component.WaitForAssertion(() => Assert.Contains("The plan.", component.Markup, StringComparison.Ordinal));

        window.Close();
        component.Render(parameters => parameters.Add(panel => panel.SelectedPath, "projects/launch.md"));

        component.WaitForAssertion(() => Assert.Contains("The launch.", component.Markup, StringComparison.Ordinal));
        await ClosingWindow.AssertNoRedrawFailedAsync(harness.Context);
    }

    /// <summary>The Brain can change while the window closes. The open note shows the new text.</summary>
    [Fact]
    public async Task A_note_changed_on_disk_is_still_read_again_once_the_windows_services_are_gone()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("projects/plan.md", "# Plan\n\nBefore the sync.\n");
        var window = new ClosingWindow();
        var component = RenderPanel(harness, window, "projects/plan.md");
        component.WaitForAssertion(() => Assert.Contains("Before the sync.", component.Markup, StringComparison.Ordinal));

        window.Close();
        harness.WriteNote("projects/plan.md", "# Plan\n\nAfter the sync.\n");
        await Task.Run(harness.Brain.NotifyContentChanged, TestContext.Current.CancellationToken);

        component.WaitForAssertion(() => Assert.Contains("After the sync.", component.Markup, StringComparison.Ordinal));
        await ClosingWindow.AssertNoRedrawFailedAsync(harness.Context);
    }

    /// <summary>The note's panel alone, its files read through a reader that goes with
    /// <paramref name="window"/>.</summary>
    private static IRenderedComponent<BrainDevbookPanel> RenderPanel(DevbookPaneBrainHarness harness, ClosingWindow window, string note)
    {
        window.Add(harness.Context.Services, DevbookChapterFileReader.Disk);
        return harness.Context.Render<BrainDevbookPanel>(parameters => parameters
            .Add(panel => panel.Brain, harness.Brain)
            .Add(panel => panel.SelectedPath, note));
    }

    private const string Editor = "[data-testid='devbook-chapter-surface'] textarea";

    /// <summary>Types the body into the open editor and leaves the field — the leave
    /// lands on the textarea that took the text, not one a render in between replaced.</summary>
    private static async Task TypeAndLeaveAsync(IRenderedComponent<DevbookPane> component, string body)
    {
        await component.InputAsync(Editor, body);
        await component.BlurAsync(Editor);
    }

    /// <summary>Waits for the note on disk to read <paramref name="expected"/>.</summary>
    private static Task WaitForFileAsync(string path, string expected) =>
        Polling.WaitUntilAsync(
            () => Task.FromResult(RaceSafeTestHelpers.ReadOrNull(path) == expected),
            () => $"{path} never read the typed body; it reads:\n{RaceSafeTestHelpers.ReadOrNull(path)}");
}
