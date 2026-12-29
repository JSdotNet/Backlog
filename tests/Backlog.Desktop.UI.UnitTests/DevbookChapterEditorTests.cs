using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The shared knowledge editing surface: when it offers a way in, and every
/// trigger that gets a pending save onto disk.
/// <para>
/// The triggers are the point. A debounce that only ever fires on its own timer
/// loses whatever was typed in the last 750 ms before a blur, a Done, or a jump
/// to another chapter — and it loses it silently, which is why the flush paths
/// are tested one by one rather than trusted to the timer.
/// </para>
/// <para>
/// The timer runs on a <see cref="FiringClock"/> the tests move by hand, so
/// a test about the debounce says which side of the 750 ms it is on rather than
/// sleeping past it.
/// </para>
/// </summary>
public sealed class DevbookChapterEditorTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly FiringClock _clock = new();
    private readonly PendingEdits _edits = new();
    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task A_chapter_that_could_not_be_resolved_offers_no_way_in()
    {
        await using var context = NewContext();

        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, null)
            .Add(editor => editor.InitialText, "# Notes\n\nProse.\n")
            .Add(editor => editor.Title, "Notes"));

        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-edit']"));
    }

    [Fact]
    public async Task A_resolved_chapter_offers_a_way_in()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");

        var component = Render(context, chapter, "# Notes\n\nProse.\n");

        Assert.Single(component.FindAll("[data-testid='devbook-chapter-edit']"));
    }

    [Fact]
    public async Task Blur_flushes_the_pending_body_without_leaving_the_editor()
    {
        await using var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nTyped while blurring.\n");
        component.Find("textarea").Blur();

        await WaitForTextAsync(Path.Combine(root, "notes.md"), text => text.Contains("Typed while blurring.", StringComparison.Ordinal));

        // OnBlur means "flush now", never "leave the editor" — the caret comes
        // back to a textarea, not to a rendered body it has to click into again.
        Assert.NotEmpty(component.FindAll("textarea"));
    }

    [Fact]
    public async Task A_status_removed_while_the_body_is_being_typed_stays_removed()
    {
        // The status selector cleared the chapter — or picked `active`, which in
        // arc42/ is the same write — while the editor held the old line. Under
        // contract 9 the merge assumed nothing removed the field, so the next
        // save wrote the line straight back.
        await using var context = NewContext();
        const string loaded = "# Notes\n\n```meta\nstatus: draft\n```\n\nProse.\n";
        var (root, chapter) = Chapter("notes.md", loaded);
        var component = Render(context, chapter, loaded);

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        File.WriteAllText(Path.Combine(root, "notes.md"), "# Notes\n\n```meta\n```\n\nProse.\n");
        component.Find("textarea").Input("# Notes\n\n```meta\nstatus: draft\n```\n\nTyped after the status was cleared.\n");
        component.Find("textarea").Blur();

        await WaitForTextAsync(Path.Combine(root, "notes.md"), text => text == "# Notes\n\n```meta\n```\n\nTyped after the status was cleared.\n");
    }

    [Fact]
    public async Task Done_flushes_the_pending_body_and_returns_to_reading()
    {
        await using var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nTyped before Done.\n");
        component.Find("[data-testid='devbook-chapter-done']").Click();

        await WaitForTextAsync(Path.Combine(root, "notes.md"), text => text.Contains("Typed before Done.", StringComparison.Ordinal));
        Assert.Empty(component.FindAll("textarea"));
    }

    [Fact]
    public async Task Typing_and_waiting_saves_on_its_own()
    {
        await using var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nTyped and left alone.\n");

        _clock.Advance(TimeSpan.FromMilliseconds(749));
        Assert.Equal("# Notes\n\nProse.\n", File.ReadAllText(Path.Combine(root, "notes.md")));

        // No gesture at all: the debounce is the save, which is what makes the
        // absence of a save button honest rather than merely a missing button.
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await WaitForTextAsync(Path.Combine(root, "notes.md"), text => text.Contains("Typed and left alone.", StringComparison.Ordinal));
    }

    /// <summary>
    /// Closing the editor flushes what was typed — once. The debounce it armed
    /// on the way is a timed callback with nothing left to render into, and a
    /// write it made afterwards would land on a chapter nobody is editing any
    /// more. It is also work still queued when the test host has finished, which
    /// is what left the desktop UI assembly refusing to exit (issue #211).
    /// </summary>
    [Fact]
    public async Task A_closed_editor_flushes_once_and_never_writes_again()
    {
        var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");
        var path = Path.Combine(root, "notes.md");

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nTyped as the pane closed.\n");

        await context.DisposeAsync();

        var flushed = File.ReadAllText(path);
        var flushedAt = File.GetLastWriteTimeUtc(path);
        Assert.Contains("Typed as the pane closed.", flushed, StringComparison.Ordinal);
        var firedAfterClosing = _clock.Fired;

        // Well past the 750 ms the closing keystroke armed.
        _clock.Advance(TimeSpan.FromSeconds(2));

        // The debounce never fired at all. A write it started would land after
        // the file checks below had already passed; the callback runs inside
        // Advance, so this count cannot miss it.
        Assert.Equal(firedAfterClosing, _clock.Fired);
        Assert.Equal(flushed, File.ReadAllText(path));
        Assert.Equal(flushedAt, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task Quitting_writes_the_text_still_waiting_on_its_debounce()
    {
        await using var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");
        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nTyped as the app quit.\n");

        await _edits.FlushAllAsync(Patience).WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Equal("# Notes\n\nTyped as the app quit.\n", await File.ReadAllTextAsync(Path.Combine(root, "notes.md"), TestContext.Current.CancellationToken));
    }

    /// <summary>At a sign-out the renderer cannot run while Windows waits for the answer, so a
    /// chapter that is only open must not be asked through it.</summary>
    [Fact]
    public async Task A_chapter_with_nothing_typed_does_not_hold_up_the_quit()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");
        using var answered = new ManualResetEventSlim();
        using var occupied = new ManualResetEventSlim();
        var busy = Task.Run(() => component.InvokeAsync(() =>
        {
            occupied.Set();
            answered.Wait(Patience, TestContext.Current.CancellationToken);
        }), TestContext.Current.CancellationToken);
        Assert.True(occupied.Wait(Patience, TestContext.Current.CancellationToken));

        await _edits.FlushAllAsync(Patience).WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.False(busy.IsCompleted);
        answered.Set();
        await busy;
    }

    /// <summary>The first save is long enough that the second is still behind it.</summary>
    [Fact]
    public async Task A_flush_waits_for_a_save_that_waits_its_turn()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");
        await QueueTwoSavesAsync(component);

        await component.InvokeAsync(component.Instance.FlushAsync).WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.EndsWith("Typed second.\n", File.ReadAllText(chapter.FullPath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_folder_is_written_once_the_last_save_of_an_editor_that_closed_is()
    {
        await using var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");
        await QueueTwoSavesAsync(component);
        var closing = context.DisposeComponentsAsync();

        await _edits.SavedAsync(root).WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.EndsWith("Typed second.\n", File.ReadAllText(chapter.FullPath), StringComparison.Ordinal);
        await closing;
    }

    private static Task QueueTwoSavesAsync(IRenderedComponent<DevbookChapterEditor> component) =>
        component.InvokeAsync(() =>
        {
            component.Find("[data-testid='devbook-chapter-edit']").Click();
            foreach (var last in new[] { "first", "second" })
            {
                component.Find("textarea").Input($"# Notes\n\n{new string('x', 8_000_000)}\n\nTyped {last}.\n");
                _ = component.Find("textarea").BlurAsync(new FocusEventArgs());
            }
        });

    [Fact]
    public async Task Moving_to_another_chapter_flushes_the_one_being_left()
    {
        await using var context = NewContext();
        var (root, first) = Chapter("first.md", "# First\n\nProse.\n");
        var second = new DevbookChapterRef("arc42", root, "second.md");
        File.WriteAllText(Path.Combine(root, "second.md"), "# Second\n\nOther prose.\n");

        var component = Render(context, first, "# First\n\nProse.\n");
        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# First\n\nTyped before navigating.\n");

        component.Render(parameters => parameters
            .Add(editor => editor.Chapter, second)
            .Add(editor => editor.InitialText, "# Second\n\nOther prose.\n"));

        await WaitForTextAsync(Path.Combine(root, "first.md"), text => text.Contains("Typed before navigating.", StringComparison.Ordinal));
        Assert.Equal("# Second\n\nOther prose.\n", File.ReadAllText(Path.Combine(root, "second.md")));
    }

    [Fact]
    public async Task A_write_that_fails_says_so_rather_than_looking_saved()
    {
        await using var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        File.Delete(Path.Combine(root, "notes.md"));
        component.Find("textarea").Input("# Notes\n\nTyped into a file that went away.\n");
        component.Find("textarea").Blur();

        component.WaitForAssertion(
            () => Assert.Contains("Could not save", component.Find("[data-testid='devbook-chapter-save-state']").TextContent, StringComparison.Ordinal),
            TimeSpan.FromSeconds(5));
        Assert.NotEmpty(component.FindAll("[data-testid='devbook-chapter-save-error']"));
    }

    [Fact]
    public async Task A_blur_writes_the_text_a_failed_write_left_unsaved()
    {
        await using var context = NewContext();
        var (component, chapter) = await FailOneWriteAsync(context);
        File.WriteAllText(chapter.FullPath, Original);

        await component.Find("textarea").BlurAsync(new FocusEventArgs());

        await WaitForTextAsync(chapter.FullPath, text => text == Second);
        Assert.Equal("Saved", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
    }

    [Fact]
    public async Task Done_writes_the_text_a_failed_write_left_unsaved()
    {
        await using var context = NewContext();
        var (component, chapter) = await FailOneWriteAsync(context);
        File.WriteAllText(chapter.FullPath, Original);

        component.Find("[data-testid='devbook-chapter-done']").Click();

        await WaitForTextAsync(chapter.FullPath, text => text == Second);
    }

    [Fact]
    public async Task Moving_to_another_chapter_writes_the_text_a_failed_write_left_unsaved()
    {
        await using var context = NewContext();
        var (component, chapter) = await FailOneWriteAsync(context);
        var (_, other) = Chapter("other.md", Outside);
        File.WriteAllText(chapter.FullPath, Original);

        component.Render(parameters => parameters
            .Add(editor => editor.Chapter, other)
            .Add(editor => editor.InitialText, Outside));

        await WaitForTextAsync(chapter.FullPath, text => text == Second);
        Assert.Equal(Outside, File.ReadAllText(other.FullPath));
    }

    [Fact]
    public async Task Closing_writes_the_text_a_failed_write_left_unsaved()
    {
        await using var context = NewContext();
        var (_, chapter) = await FailOneWriteAsync(context);
        File.WriteAllText(chapter.FullPath, Original);

        await context.DisposeComponentsAsync();

        Assert.Equal(Second, File.ReadAllText(chapter.FullPath));
    }

    [Fact]
    public async Task Quitting_writes_the_text_a_failed_write_left_unsaved()
    {
        await using var context = NewContext();
        var (_, chapter) = await FailOneWriteAsync(context);
        File.WriteAllText(chapter.FullPath, Original);

        await _edits.FlushAllAsync(Patience).WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Equal(Second, File.ReadAllText(chapter.FullPath));
    }

    /// <summary>The quit's bound is on a clock that stands still, so only the editor's own answer
    /// can end the quit.</summary>
    [Fact]
    public async Task Quitting_ends_before_its_bound_while_a_chapter_cannot_be_written()
    {
        await using var context = NewContext();
        var edits = new PendingEdits(_clock);
        context.Services.AddSingleton(edits);
        var (component, _) = await FailOneWriteAsync(context);

        try
        {
            await edits.FlushAllAsync(Patience).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        finally
        {
            // Ends the quit of a failing run, which would otherwise go on asking.
            _clock.Advance(Patience);
        }

        Assert.Equal(Second, component.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public async Task A_failed_write_is_not_tried_again_on_a_timer()
    {
        await using var context = NewContext();
        await FailOneWriteAsync(context);
        var firedBefore = _clock.Fired;

        // Well past the 750 ms debounce.
        _clock.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(firedBefore, _clock.Fired);
    }

    /// <summary>.devbook/design/interaction-guidelines.md#error-states</summary>
    [Fact]
    public async Task A_landed_write_is_not_written_again_when_the_host_fails_after_it()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", Original);
        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, Original)
            .Add(editor => editor.Bare, true)
            .Add(editor => editor.OnSaved, () => throw new InvalidOperationException("The panel refused to reload.")));
        await SaveAsync(component, First);
        Assert.Equal(First, File.ReadAllText(chapter.FullPath));
        File.WriteAllText(chapter.FullPath, Outside);

        await component.Find("textarea").BlurAsync(new FocusEventArgs());

        Assert.Equal(Outside, File.ReadAllText(chapter.FullPath));
    }

    /// <summary>Types <see cref="Second"/> into a chapter whose file is gone, and blurs. The file is
    /// still gone afterwards.</summary>
    private async Task<(IRenderedComponent<DevbookChapterEditor> Component, DevbookChapterRef Chapter)> FailOneWriteAsync(BunitContext context)
    {
        var (_, chapter) = Chapter("notes.md", Original);
        var component = Render(context, chapter, Original);
        component.Find("[data-testid='devbook-chapter-edit']").Click();
        File.Delete(chapter.FullPath);
        await SaveAsync(component, Second);
        Assert.Equal("Could not save", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());

        return (component, chapter);
    }

    [Fact]
    public async Task A_saved_chapter_says_so()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nTyped.\n");
        component.Find("textarea").Blur();

        // Saving... first, then Saved: the indicator is the only thing that ever
        // reports persistence, so it has to arrive at the resting state on its
        // own rather than being left mid-transition.
        component.WaitForAssertion(
            () => Assert.Equal("Saved", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim()),
            TimeSpan.FromSeconds(5));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#save-state-indicator-vocabulary</summary>
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task A_landed_write_is_saved_when_the_host_cannot_read_the_folder_again(Type failure)
    {
        const string Typed = "# Notes\n\nTyped.\n";
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, "# Notes\n\nProse.\n")
            .Add(editor => editor.OnSaved, () => throw (Exception)Activator.CreateInstance(failure)!));

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input(Typed);
        await component.Find("textarea").BlurAsync(new FocusEventArgs());

        Assert.Equal(Typed, await File.ReadAllTextAsync(chapter.FullPath, TestContext.Current.CancellationToken));
        Assert.Equal("Saved", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-save-error']"));
    }

    [Fact]
    public async Task Typing_after_a_failed_re_read_adds_to_the_saved_text()
    {
        const string Typed = "# Notes\n\nTyped.\n";
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = context.Render<HostThatCannotReadAgain>(parameters => parameters
            .Add(host => host.Chapter, chapter)
            .Add(host => host.Text, "# Notes\n\nProse.\n"));

        component.Find("textarea").Input(Typed);
        await component.Find("textarea").BlurAsync(new FocusEventArgs());

        var shown = component.Find("textarea").GetAttribute("value");
        Assert.Equal(Typed, shown);

        component.Find("textarea").Input(shown + "More.\n");
        await component.Find("textarea").BlurAsync(new FocusEventArgs());

        Assert.Equal(Typed + "More.\n", await File.ReadAllTextAsync(chapter.FullPath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_earlier_save_read_again_during_the_next_write_leaves_the_newer_text()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", Original);
        var component = RenderBare(context, chapter);
        await SaveAsync(component, First);

        component.Find("textarea").Input(Second);
        // One dispatcher turn: the write is out, and its continuation waits behind the hand-in.
        await component.InvokeAsync(async () =>
        {
            var writing = component.Instance.FlushAsync();
            await HandInAsync(component, First);
            await writing;
        });

        Assert.Equal(Second, component.Find("textarea").GetAttribute("value"));
        await SaveAsync(component, component.Find("textarea").GetAttribute("value") + "More.\n");
        Assert.Equal(Second + "More.\n", await File.ReadAllTextAsync(chapter.FullPath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_earlier_save_read_again_after_a_failed_write_leaves_the_failure_and_its_text()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", Original);
        var component = RenderBare(context, chapter);
        await SaveAsync(component, First);

        File.Delete(chapter.FullPath);
        await SaveAsync(component, Second);
        await component.InvokeAsync(() => HandInAsync(component, First));

        Assert.Equal("Could not save", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
        Assert.Equal(Second, component.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public async Task An_earlier_save_read_again_after_a_later_one_leaves_the_later_text()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", Original);
        var component = RenderBare(context, chapter);
        await SaveAsync(component, First);
        await SaveAsync(component, Second);

        await component.InvokeAsync(() => HandInAsync(component, First));

        Assert.Equal(Second, component.Find("textarea").GetAttribute("value"));
        Assert.Equal("Saved", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
    }

    [Fact]
    public async Task A_chapter_changed_outside_the_editor_after_a_save_is_taken_over()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", Original);
        var component = RenderBare(context, chapter);
        await SaveAsync(component, First);

        await component.InvokeAsync(() => HandInAsync(component, Outside));

        Assert.Equal(Outside, component.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public async Task A_chapter_changed_outside_the_editor_during_a_write_leaves_the_text_being_written()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", Original);
        var component = RenderBare(context, chapter);

        component.Find("textarea").Input(Second);
        // One dispatcher turn: the write is out, and its continuation waits behind the hand-in.
        await component.InvokeAsync(async () =>
        {
            var writing = component.Instance.FlushAsync();
            await HandInAsync(component, Outside);
            await writing;
            await HandInAsync(component, Second);
        });

        Assert.Equal(Second, component.Find("textarea").GetAttribute("value"));
        await SaveAsync(component, component.Find("textarea").GetAttribute("value") + "More.\n");
        Assert.Equal(Second + "More.\n", await File.ReadAllTextAsync(chapter.FullPath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_chapter_changed_outside_the_editor_leaves_a_write_that_waited_its_turn()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", Original);
        IRenderedComponent<DevbookChapterEditor>? component = null;
        // The first save's re-read reads the outside change while the second write is out.
        var reread = new Queue<string>([Outside, Second]);
        component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, Original)
            .Add(editor => editor.Bare, true)
            .Add(editor => editor.OnSaved, () => HandInAsync(component!, reread.Dequeue())));

        await component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(First);
            var first = component.Instance.FlushAsync();
            component.Find("textarea").Input(Second);
            await Task.WhenAll(first, component.Instance.FlushAsync());
        });

        Assert.Empty(reread);
        Assert.Equal(Second, component.Find("textarea").GetAttribute("value"));
        Assert.Equal("Saved", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
    }

    private const string Outside = "# Notes\n\nWritten elsewhere.\n";
    private const string Original = "# Notes\n\nProse.\n";
    private const string First = "# Notes\n\nTyped first.\n";
    private const string Second = "# Notes\n\nTyped second.\n";

    /// <summary>Typed where a test acts while the write is out. A short text can be written before
    /// the save first yields.</summary>
    private static readonly string LongText = $"# Notes\n\n{new string('x', 2_000_000)}\n";

    private static IRenderedComponent<DevbookChapterEditor> RenderBare(BunitContext context, DevbookChapterRef chapter) =>
        context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, Original)
            .Add(editor => editor.Bare, true));

    private static async Task SaveAsync(IRenderedComponent<DevbookChapterEditor> component, string text)
    {
        component.Find("textarea").Input(text);
        await component.Find("textarea").BlurAsync(new FocusEventArgs());
    }

    /// <summary>What a host's re-read does once it is in.</summary>
    private static Task HandInAsync(IRenderedComponent<DevbookChapterEditor> component, string text) =>
        component.Instance.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(DevbookChapterEditor.InitialText)] = text
        }));

    [Fact]
    public async Task A_host_handing_the_saved_text_back_leaves_the_chapter_saying_saved()
    {
        const string Typed = "# Notes\n\nTyped.\n";
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, "# Notes\n\nProse.\n")
            .Add(editor => editor.Bare, true));

        component.Find("textarea").Input(Typed);
        await component.Find("textarea").BlurAsync(new FocusEventArgs());
        component.Render(parameters => parameters.Add(editor => editor.InitialText, Typed));

        Assert.Equal("Saved", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
    }

    [Fact]
    public async Task A_reload_of_the_same_chapter_does_not_take_the_text_being_typed()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nHalf a sentence");

        // A panel reloading after a status change hands the same chapter back
        // with the text as the file had it. Adopting that mid-sentence is how an
        // editor eats a keystroke.
        component.Render(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, "# Notes\n\n```meta\nstatus: active\n```\n\nProse.\n"));

        Assert.Equal("# Notes\n\nHalf a sentence", component.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public async Task A_write_that_lands_after_the_next_keystroke_leaves_the_newer_text_alone()
    {
        await using var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");
        var component = Render(context, chapter, "# Notes\n\nProse.\n");

        const string First = "# Notes\n\nFirst pass.\n";
        const string Second = "# Notes\n\nTyped while the first write was still in flight.\n";

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input(First);

        // Both halves run on the renderer's dispatcher, which makes this a
        // sequence rather than a race: the flush reaches its first await and
        // queues the rest of itself behind whatever the dispatcher is doing, the
        // author types on, and only then can the write's continuation run. That is
        // the shape of the real thing — a save whose write is in flight while
        // somebody keeps typing.
        var saving = component.InvokeAsync(() =>
        {
            var flush = component.Instance.FlushAsync();
            component.Find("textarea").Input(Second);
            return flush;
        });

        await saving.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // The write that just landed was about the first pass, and the buffer has
        // moved on: adopting its text here would take the newer sentence off the
        // screen, and the save that follows would then persist the reverted body.
        Assert.Equal(Second, component.Find("textarea").GetAttribute("value"));

        // The second pass is written by the debounce its keystroke armed.
        _clock.Advance(TimeSpan.FromMilliseconds(750));
        await WaitForTextAsync(Path.Combine(root, "notes.md"), text => text == Second);
    }

    [Fact]
    public async Task A_debounced_save_that_fails_unexpectedly_says_so_rather_than_saving_forever()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");

        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, "# Notes\n\nProse.\n")
            .Add(editor => editor.Title, "Notes")
            // A failure of a type the save's filter never listed. The debounce is
            // the one save trigger nobody awaits, so this used to be observed by
            // nothing at all: the indicator stayed on "Saving..." and the reason
            // was collected by the garbage collector.
            .Add(editor => editor.OnSaved, () => throw new NotSupportedException("The panel refused to reload.")));

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nTyped and left alone.\n");
        _clock.Advance(TimeSpan.FromMilliseconds(750));

        component.WaitForAssertion(
            () => Assert.Equal("Could not save", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim()),
            TimeSpan.FromSeconds(5));
        Assert.Contains(
            "The panel refused to reload.",
            component.Find("[data-testid='devbook-chapter-save-error']").TextContent,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_save_that_fails_on_the_way_out_is_reported_to_the_host()
    {
        await using var context = NewContext();
        var (root, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");

        var reported = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, "# Notes\n\nProse.\n")
            .Add(editor => editor.Title, "Notes")
            .Add(editor => editor.OnSaveFailed, message => reported.TrySetResult(message)));

        component.Find("[data-testid='devbook-chapter-edit']").Click();
        component.Find("textarea").Input("# Notes\n\nTyped, and then the file went away.\n");

        // Disposal writes the last 750 ms of typing, and it is the one save whose
        // failure this surface cannot show anybody — the indicator and the alert
        // go away with it. So it says so to whoever is left instead of closing
        // quietly on a chapter that never reached disk.
        File.Delete(Path.Combine(root, "notes.md"));
        await context.DisposeComponentsAsync();

        var message = await reported.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Contains("notes.md", message, StringComparison.Ordinal);
    }

    /// <summary>.devbook/design/interaction-guidelines.md#optimistic-ui</summary>
    [Fact]
    public async Task Moving_to_another_chapter_tells_the_host_once_of_the_text_that_could_not_be_saved()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        var (_, other) = Chapter("other.md", Outside);
        File.Delete(chapter.FullPath);

        await component.Find("textarea").InputAsync(new() { Value = First });
        await component.InvokeAsync(() => MoveAsync(component, other));

        Assert.Equal([$"Could not save {chapter.FullPath}. Devbook chapter file was not found: notes.md"], told);
    }

    [Fact]
    public async Task A_reason_that_names_the_file_is_not_told_with_the_path_twice()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        // Not even readable, which the file system refuses by naming the path.
        using var locked = new FileStream(chapter.FullPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await SaveAsync(component, First);

        await context.DisposeComponentsAsync();

        Assert.Equal(2, Assert.Single(told).Split(chapter.FullPath).Length);
    }

    [Fact]
    public async Task A_write_already_out_that_fails_after_the_move_is_told_to_the_host_once()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        var (_, other) = Chapter("other.md", Outside);
        using var held = Hold(chapter);

        await MoveDuringAWriteAsync(component, other);

        Assert.StartsWith($"Could not save {chapter.FullPath}. ", Assert.Single(told), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_chapter_moved_to_shows_no_failure_of_the_one_that_was_left()
    {
        await using var context = NewContext();
        var (component, chapter) = RenderTelling(context, []);
        var (_, other) = Chapter("other.md", Outside);
        using var held = Hold(chapter);

        await MoveDuringAWriteAsync(component, other);

        AssertNoFailureShown(component);
        Assert.Equal(Outside, component.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public async Task Text_typed_into_the_next_chapter_is_saved_after_a_write_of_the_last_one_fails()
    {
        await using var context = NewContext();
        var (component, chapter) = RenderTelling(context, []);
        var (_, other) = Chapter("other.md", Outside);
        using var held = Hold(chapter);

        await component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(LongText);
            var writing = component.Instance.FlushAsync();
            await MoveAsync(component, other);
            component.Find("textarea").Input(Second);
            await writing;
        });
        await component.InvokeAsync(component.Instance.FlushAsync);

        Assert.Equal(Second, File.ReadAllText(other.FullPath));
    }

    [Fact]
    public async Task Coming_back_to_a_chapter_before_its_write_fails_keeps_its_text_and_shows_the_failure()
    {
        await using var context = NewContext();
        var (component, chapter) = RenderTelling(context, []);
        var (_, other) = Chapter("other.md", Outside);
        using var held = Hold(chapter);

        await component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(LongText);
            var moving = MoveAsync(component, other);
            await Task.WhenAll(moving, MoveAsync(component, chapter));
        });

        Assert.Equal(LongText, component.Find("textarea").GetAttribute("value"));
        Assert.Equal("Could not save", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
    }

    [Fact]
    public async Task Coming_back_while_the_next_chapter_is_saved_still_tells_the_host_of_the_first_ones_lost_text()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        var (_, other) = Chapter("other.md", Outside);
        using var held = Hold(chapter);

        await component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(LongText);
            var writing = component.Instance.FlushAsync();
            await MoveAsync(component, other);
            component.Find("textarea").Input(Second);
            await Task.WhenAll(writing, MoveAsync(component, chapter));
        });

        Assert.StartsWith($"Could not save {chapter.FullPath}. ", Assert.Single(told), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Coming_back_to_the_text_on_disk_tells_the_host_of_the_newer_text_that_was_lost()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        var (_, other) = Chapter("other.md", Outside);
        using var held = Hold(chapter);

        await LeaveAndReturnDuringAWriteAsync(component, chapter, other);

        Assert.StartsWith($"Could not save {chapter.FullPath}. ", Assert.Single(told), StringComparison.Ordinal);
        AssertNoFailureShown(component);
    }

    [Fact]
    public async Task Coming_back_before_a_write_lands_takes_the_written_text_over_once_it_is_read()
    {
        await using var context = NewContext();
        var (component, chapter) = RenderTelling(context, []);
        var (_, other) = Chapter("other.md", Outside);

        await LeaveAndReturnDuringAWriteAsync(component, chapter, other);
        await component.InvokeAsync(() => HandInAsync(component, LongText));

        Assert.Equal(LongText, component.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public async Task Text_typed_while_a_move_saves_the_chapter_is_saved_too()
    {
        await using var context = NewContext();
        var (component, chapter) = RenderTelling(context, []);
        var (_, other) = Chapter("other.md", Outside);

        await TypeDuringAMoveAsync(component, other);

        Assert.Equal(Second, File.ReadAllText(chapter.FullPath));
    }

    [Fact]
    public async Task Text_typed_while_a_move_fails_to_save_the_chapter_is_told_as_lost_once()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        var (_, other) = Chapter("other.md", Outside);
        using var held = Hold(chapter);

        await TypeDuringAMoveAsync(component, other);

        Assert.StartsWith($"Could not save {chapter.FullPath}. ", Assert.Single(told), StringComparison.Ordinal);
    }

    /// <summary>A reference without an area fails the writer with a type no save lists.</summary>
    [Fact]
    public async Task A_write_that_fails_for_an_unforeseen_reason_says_so()
    {
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", Original);
        var component = RenderBare(context, chapter with { AreaKey = null! });

        await SaveAsync(component, First);

        Assert.Equal("Could not save", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
    }

    [Fact]
    public async Task Two_failed_writes_of_one_chapter_are_told_once_after_the_move()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        var (_, other) = Chapter("other.md", Outside);
        using var held = Hold(chapter);

        await component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(LongText);
            var first = component.Instance.FlushAsync();
            component.Find("textarea").Input(Second);
            await Task.WhenAll(first, component.Instance.FlushAsync(), MoveAsync(component, other));
        });

        Assert.Single(told);
    }

    [Fact]
    public async Task A_failure_the_editor_shows_is_not_told_to_the_host()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        File.Delete(chapter.FullPath);

        await SaveAsync(component, First);

        Assert.Equal("Could not save", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
        Assert.Empty(told);
    }

    [Fact]
    public async Task Closing_after_a_shown_failure_tells_the_host_once_which_chapter_was_not_saved()
    {
        await using var context = NewContext();
        var told = new List<string>();
        var (component, chapter) = RenderTelling(context, told);
        using var held = Hold(chapter);
        await SaveAsync(component, First);

        await context.DisposeComponentsAsync();

        Assert.StartsWith($"Could not save {chapter.FullPath}. ", Assert.Single(told), StringComparison.Ordinal);
    }

    /// <summary>A host keeps the reference to an editor that closed, and flushes it on a repository switch.</summary>
    [Fact]
    public async Task Text_told_as_lost_is_not_written_by_a_later_flush_of_the_closed_editor()
    {
        await using var context = NewContext();
        var (component, chapter) = RenderTelling(context, []);
        var editor = component.Instance;
        File.Delete(chapter.FullPath);
        await SaveAsync(component, First);
        await context.DisposeComponentsAsync();
        File.WriteAllText(chapter.FullPath, Outside);

        await editor.FlushAsync();

        Assert.Equal(Outside, File.ReadAllText(chapter.FullPath));
    }

    /// <summary>The debounce is the trigger, because it alone catches a failure type no save lists.</summary>
    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(NotSupportedException))]
    public async Task A_host_that_fails_after_a_landed_write_is_neither_told_nor_shown_on_the_next_chapter(Type failure)
    {
        await using var context = NewContext();
        var told = new List<string>();
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (_, chapter) = Chapter("notes.md", Original);
        var (_, other) = Chapter("other.md", Outside);
        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, Original)
            .Add(editor => editor.Bare, true)
            .Add(editor => editor.OnSaveFailed, told.Add)
            .Add(editor => editor.OnSaved, () =>
            {
                raised.SetResult();
                throw (Exception)Activator.CreateInstance(failure)!;
            }));

        await component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(LongText);
            _clock.Advance(TimeSpan.FromMilliseconds(750));
            await MoveAsync(component, other);
        });
        await raised.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
        // The save's own end, which follows the raise on the dispatcher.
        await component.InvokeAsync(component.Instance.FlushAsync);

        Assert.Equal(LongText, File.ReadAllText(chapter.FullPath));
        Assert.Empty(told);
        AssertNoFailureShown(component);
    }

    private (IRenderedComponent<DevbookChapterEditor> Component, DevbookChapterRef Chapter) RenderTelling(BunitContext context, List<string> told)
    {
        var (_, chapter) = Chapter("notes.md", Original);
        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, Original)
            .Add(editor => editor.Bare, true)
            .Add(editor => editor.OnSaveFailed, told.Add));

        return (component, chapter);
    }

    /// <summary>One dispatcher turn: the write is out, and its continuation waits behind the move.</summary>
    private static Task MoveDuringAWriteAsync(IRenderedComponent<DevbookChapterEditor> component, DevbookChapterRef other) =>
        component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(LongText);
            var writing = component.Instance.FlushAsync();
            await MoveAsync(component, other);
            await writing;
        });

    /// <summary>One dispatcher turn: the write is out until the chapter is back, loaded from disk.</summary>
    private static Task LeaveAndReturnDuringAWriteAsync(IRenderedComponent<DevbookChapterEditor> component, DevbookChapterRef chapter, DevbookChapterRef other) =>
        component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(LongText);
            var writing = component.Instance.FlushAsync();
            await MoveAsync(component, other);
            await MoveAsync(component, chapter);
            await writing;
        });

    /// <summary>One dispatcher turn: the move's own save of the first text is out while the second is typed.</summary>
    private static Task TypeDuringAMoveAsync(IRenderedComponent<DevbookChapterEditor> component, DevbookChapterRef other) =>
        component.InvokeAsync(async () =>
        {
            component.Find("textarea").Input(LongText);
            var moving = MoveAsync(component, other);
            component.Find("textarea").Input(Second);
            await moving;
        });

    /// <summary>Hands the editor another chapter, as a host that reuses it does.</summary>
    private static Task MoveAsync(IRenderedComponent<DevbookChapterEditor> component, DevbookChapterRef chapter) =>
        component.Instance.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(DevbookChapterEditor.Chapter)] = chapter,
            [nameof(DevbookChapterEditor.InitialText)] = File.ReadAllText(chapter.FullPath)
        }));

    /// <summary>Lets the chapter be read and not replaced, until disposed.</summary>
    private static FileStream Hold(DevbookChapterRef chapter) =>
        new(chapter.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);

    private static void AssertNoFailureShown(IRenderedComponent<DevbookChapterEditor> component)
    {
        Assert.DoesNotContain(component.FindAll("[data-testid='devbook-chapter-save-state']"), state => state.TextContent.Contains("Could not save", StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-save-error']"));
    }

    [Fact]
    public async Task A_surface_asked_to_fill_stops_being_sized_by_its_own_content()
    {
        // The wrapper is a grid, and a grid is as tall as its rows unless it is
        // told otherwise. Inside a pane whose header already offered the Edit
        // that put this on screen, that leaves the editor a short box with the
        // rest of the pane empty under it — which is what the modifier and the
        // Fill it hands on to the document are for.
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");

        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, "# Notes\n\nProse.\n")
            .Add(editor => editor.Bare, true)
            .Add(editor => editor.Fill, true));

        var surface = component.Find("[data-testid='devbook-chapter-surface']");

        Assert.Contains("devbook-chapter-editor--fill", surface.ClassList);

        // All the way down: the wrapper giving up its content height buys
        // nothing if the textarea inside it is still fourteen rows tall.
        Assert.Contains("markdown-editor--fill", component.Find(".markdown-editor").ClassList);
    }

    [Fact]
    public async Task A_surface_nobody_sized_renders_exactly_as_it_did()
    {
        // Off by default, because the areas that render this under something
        // other than a file view header still want the grid they have.
        await using var context = NewContext();
        var (_, chapter) = Chapter("notes.md", "# Notes\n\nProse.\n");

        var component = context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, "# Notes\n\nProse.\n")
            .Add(editor => editor.Bare, true));

        Assert.DoesNotContain(
            "devbook-chapter-editor--fill",
            component.Find("[data-testid='devbook-chapter-surface']").ClassList);
        Assert.DoesNotContain("markdown-editor--fill", component.Find(".markdown-editor").ClassList);
    }

    /// <summary>
    /// Deletes the temp folders once every test has awaited its context away, so
    /// the editor's disposal save has landed before the folder it was aimed at
    /// goes. That ordering is the point: a synchronous <c>Dispose</c> hands the
    /// save to the renderer's dispatcher and returns without it, which on a slow
    /// machine put the delete inside the file replace and left the run red for a
    /// reason none of the assertions were about. The quiet delete stays as a courtesy
    /// for a lock this class does not own — a scanner or an indexer holding a
    /// file open — rather than as the thing keeping the suite green.
    /// </summary>
    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    /// <summary>A panel showing one chapter whose folder cannot be read again after a save, so it
    /// goes on handing in the text it first read.</summary>
    private sealed class HostThatCannotReadAgain : ComponentBase
    {
        [Parameter]
        public DevbookChapterRef? Chapter { get; set; }

        [Parameter]
        public string? Text { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<DevbookChapterEditor>(0);
            builder.AddAttribute(1, nameof(DevbookChapterEditor.Chapter), Chapter);
            builder.AddAttribute(2, nameof(DevbookChapterEditor.InitialText), Text);
            builder.AddAttribute(3, nameof(DevbookChapterEditor.Bare), true);
            builder.AddAttribute(4, nameof(DevbookChapterEditor.OnSaved), EventCallback.Factory.Create(this, ReadAgainAsync));
            builder.CloseComponent();
        }

        private static async Task ReadAgainAsync()
        {
            await Task.Yield();
            throw new IOException("The folder moved while it was being read.");
        }
    }

    /// <summary>Waits until the chapter's text satisfies <paramref name="holds"/>. Polled,
    /// and read through <see cref="RaceSafeTestHelpers.ReadOrNull"/>: a plain read that
    /// lands on the save's replace makes that save fail.</summary>
    private static Task WaitForTextAsync(string path, Func<string, bool> holds) =>
        Polling.WaitUntilAsync(
            () => Task.FromResult(RaceSafeTestHelpers.ReadOrNull(path) is { } text && holds(text)),
            () => $"{path} reads:\n{RaceSafeTestHelpers.ReadOrNull(path)}",
            TimeSpan.FromSeconds(5));

    private static IRenderedComponent<DevbookChapterEditor> Render(BunitContext context, DevbookChapterRef chapter, string text) =>
        context.Render<DevbookChapterEditor>(parameters => parameters
            .Add(editor => editor.Chapter, chapter)
            .Add(editor => editor.InitialText, text)
            .Add(editor => editor.Title, "Notes"));

    private BunitContext NewContext()
    {
        var context = new BunitContext();

        // The markdown editor watches its textarea through interop for the
        // highlight layer. None of that is what these tests are about.
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<TimeProvider>(_clock);
        context.Services.AddSingleton(_edits);
        return context;
    }

    private (string Root, DevbookChapterRef Chapter) Chapter(string relativePath, string markdown)
    {
        var temp = new TemporaryDirectory("devbook-chapter-editor-tests");
        _temps.Add(temp);
        var root = temp.Path;
        File.WriteAllText(Path.Combine(root, relativePath), markdown);

        return (root, new DevbookChapterRef("arc42", root, relativePath));
    }
}
