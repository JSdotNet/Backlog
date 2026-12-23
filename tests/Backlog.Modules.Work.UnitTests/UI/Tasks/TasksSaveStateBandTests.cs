using Backlog.Modules.Work.UI.Tasks;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.UI.Components.Feedback;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The save state as a band on every route rather than a line on one screen.
/// <para>
/// The indicator used to live in Home's header, where it was only ever on screen
/// while the backlog was, and where a latched "Saved" was harmless because leaving
/// the screen took it away. It is the app shell's footer now, which changes what
/// the state has to mean: a resting "Saved" would sit on Settings asserting
/// something about a screen the reader is not on, and
/// <c>.devbook/design/interaction-guidelines.md#save-state-indicator-vocabulary</c> says in
/// so many words that <c>Saved</c> "MUST NOT nag". So the band has a quiet state,
/// it starts in it, and it goes back to it.
/// </para>
/// <para>
/// The dwell runs on a <see cref="FakeTimeProvider"/> the tests move by hand, so
/// "goes back to it" is asserted on either side of the 2 s rather than after a
/// sleep comfortably past it.
/// </para>
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TasksSaveStateBandTests : IDisposable
{
    /// <summary>The 2 s dwell, one millisecond short of it.</summary>
    private static readonly TimeSpan JustShortOfTheDwell = TimeSpan.FromMilliseconds(1999);

    /// <summary>A roadmap-level entry: the same grammar, and the one type word
    /// this path refuses.</summary>
    private const string PlanEntry = "# Imported plans on the roadmap\n`plan` `+roadmap-imported-plans`\n";

    private readonly FakeTimeProvider _clock = new();
    private readonly List<TemporaryDirectory> _tempDirs = [];
    private readonly List<TasksDesktopState> _states = [];

    [Fact]
    public async Task A_backlog_nobody_has_touched_says_nothing()
    {
        var (state, _) = Build();
        await state.InitializeAsync();

        Assert.Equal(AppSaveState.Idle, state.SaveState);
    }

    [Fact]
    public async Task A_save_says_so_and_then_goes_quiet_again()
    {
        var (state, _) = Build();
        await state.InitializeAsync();

        await WriteEntryAsync(state, "# Something worth saving");

        Assert.Equal(AppSaveState.Saved, state.SaveState);

        var raised = 0;
        state.Changed += () => raised++;

        _clock.Advance(JustShortOfTheDwell);

        Assert.Equal(AppSaveState.Saved, state.SaveState);
        var beforeTheSettle = raised;

        _clock.Advance(TimeSpan.FromMilliseconds(1));

        await TasksTestHost.UntilAsync(state, () => state.SaveState == AppSaveState.Idle);

        // The settle has to tell the footer, or the band would keep drawing the
        // word after the state behind it had stopped meaning it.
        Assert.True(raised > beforeTheSettle, "Settling back to Idle re-renders the band.");
    }

    /// <summary>
    /// A failure has no timeout. The vocabulary chapter gives an error a retry
    /// affordance rather than a dwell, and there is nowhere else on the shell the
    /// reader could find out afterwards that the write did not land.
    /// </summary>
    [Fact]
    public async Task A_failure_stays_up()
    {
        var (state, _) = Build(entries => new Faulting(entries) { ImportThrows = true });
        await state.InitializeAsync();

        await state.ImportPlanAsync("# One\n`prompt`\n");

        Assert.Equal(AppSaveState.Error, state.SaveState);

        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(AppSaveState.Error, state.SaveState);
    }

    /// <summary>
    /// A repository a plan names that the registry could not keep stops the
    /// import, and the import surface says so in the registry's own words rather
    /// than the generic "Import failed." — which says nothing about what to fix.
    /// Driven through the real Settings adapter over a registry that cannot be
    /// read, the worse of the two ways a registration fails.
    /// </summary>
    [Fact]
    public async Task An_import_whose_repository_could_not_be_registered_says_why()
    {
        var temp = new TemporaryDirectory("backlog-save-band");
        _tempDirs.Add(temp);
        var root = temp.Path;
        var registry = Path.Combine(root, "github", GitHubSettingsStore.RegistryFolderName, "repos.json");
        Directory.CreateDirectory(Path.GetDirectoryName(registry)!);
        File.WriteAllText(registry, "{ this is not a registry");

        var settings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        Assert.NotNull(settings.RegistryError);

        var (state, store) = Build(repositories: new SettingsRepositoryDirectory(settings));
        await state.InitializeAsync();

        var sentence = await state.ImportPlanAsync("# One\n`prompt` `repo:newcomer`\n");

        Assert.Equal(settings.RegistryError, sentence);
        Assert.Empty(await TasksTestHost.EntriesFor(store).ListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// A <c>plan</c> entry is refused outright (ADR 0096 §4), and that is
    /// not one of the failures this band holds quietly. The other two are states
    /// somebody is passing through — no title yet, or an entry deleted from under
    /// them. This is finished text, still on screen, that was not stored: a band
    /// reading "Saved" would be asserting something untrue about it, and nothing
    /// else on the row would say otherwise.
    /// </summary>
    [Fact]
    public async Task A_refused_plan_entry_says_so_rather_than_claiming_a_save()
    {
        var toasts = new ToastChannel();
        var (state, _) = Build(toasts: toasts);
        await state.InitializeAsync();

        await WriteEntryAsync(state, PlanEntry);

        Assert.Equal(AppSaveState.Error, state.SaveState);

        var toast = Assert.Single(toasts.Visible);
        Assert.Equal(ToastSeverity.Error, toast.Severity);
        Assert.Contains("Import", toast.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Saving runs on a debounce while somebody is still typing, and a commit can
    /// arrive twice for one gesture, so the refusal is announced on the way into
    /// it rather than once per save. Announced per save, a plan entry left sitting
    /// on screen would raise a toast for every keystroke that followed it.
    /// </summary>
    [Fact]
    public async Task A_refused_plan_entry_is_announced_once_however_often_it_is_saved()
    {
        var toasts = new ToastChannel();
        var (state, _) = Build(toasts: toasts);
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, PlanEntry);

        await state.EndEditAsync(row);
        await state.EndEditAsync(row);

        Assert.Single(toasts.Visible);
        Assert.Equal(AppSaveState.Error, state.SaveState);
    }

    /// <summary>Fixing the type word lets the entry land, and re-arms the
    /// announcement — a second mistake is reported rather than swallowed because
    /// the first one already was.</summary>
    [Fact]
    public async Task Fixing_a_refused_plan_entry_saves_and_re_arms_the_announcement()
    {
        var toasts = new ToastChannel();
        var (state, _) = Build(toasts: toasts);
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, PlanEntry);
        Assert.Equal(AppSaveState.Error, state.SaveState);

        state.OnRawTextInput(row, "# Imported plans on the roadmap\n`task` `+roadmap-imported-plans`\n");
        await state.EndEditAsync(row);

        Assert.Equal(AppSaveState.Saved, state.SaveState);

        state.OnRawTextInput(row, PlanEntry);
        await state.EndEditAsync(row);

        Assert.Equal(AppSaveState.Error, state.SaveState);
        Assert.Equal(2, toasts.Visible.Count);
    }

    /// <summary>
    /// A save the store refused because the entry changed somewhere else — an
    /// agent's write landing between this save's read and its write — reloads the
    /// entry as the store holds it, keeps the reader's unsaved edit merged onto it,
    /// and says so beside the editor. Not swallowed the way a half-typed title is:
    /// the band reads Error, not Saved.
    /// </summary>
    [Fact]
    public async Task A_save_refused_as_stale_reloads_the_entry_and_says_so()
    {
        var toasts = new ToastChannel();
        Interleaving? interleaving = null;
        var (state, _) = Build(toasts: toasts, wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Shared entry");
        interleaving!.NextSaveOf = row.Id;

        state.OnRawTextInput(row, "# Shared entry, as I typed it");
        await state.EndEditAsync(row);

        Assert.Equal(AppSaveState.Error, state.SaveState);
        Assert.Equal(TasksDesktopState.StaleWriteMessage, row.StaleWriteNotice);
        Assert.Contains("Agent's note.", row.RawText, StringComparison.Ordinal);
        Assert.Contains("as I typed it", row.RawText, StringComparison.Ordinal);

        var toast = Assert.Single(toasts.Visible);
        Assert.Equal(ToastSeverity.Error, toast.Severity);
        Assert.Contains(TasksDesktopState.StaleWriteMessage, toast.Message, StringComparison.Ordinal);
    }

    /// <summary>The notice stays until the row's next save lands, and that save — made
    /// on the reloaded version — is not refused, and keeps the other writer's change.</summary>
    [Fact]
    public async Task The_next_save_after_a_stale_refusal_lands_and_clears_the_notice()
    {
        var toasts = new ToastChannel();
        Interleaving? interleaving = null;
        var (state, _) = Build(toasts: toasts, wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Shared entry");
        interleaving!.NextSaveOf = row.Id;
        state.OnRawTextInput(row, "# Shared entry, as I typed it");
        await state.EndEditAsync(row);
        Assert.NotNull(row.StaleWriteNotice);

        state.OnRawTextInput(row, row.RawText + "\nAnd mine.\n");
        await state.EndEditAsync(row);

        Assert.Equal(AppSaveState.Saved, state.SaveState);
        Assert.Null(row.StaleWriteNotice);
        Assert.Contains("Agent's note.", row.RawText, StringComparison.Ordinal);
        Assert.Single(toasts.Visible, toast => toast.Message.Contains(TasksDesktopState.StaleWriteMessage, StringComparison.Ordinal));
    }

    /// <summary>
    /// A delete the store refused because the entry changed somewhere else keeps
    /// the row, reloads the entry as the store holds it and says so — the band
    /// reads Error, not Saved, as the editor's own stale save does
    /// (<c>.devbook/design/interaction-guidelines.md#conflict-handling</c>).
    /// </summary>
    [Fact]
    public async Task A_delete_refused_as_stale_keeps_the_row_and_says_so()
    {
        var toasts = new ToastChannel();
        Interleaving? interleaving = null;
        var (state, _) = Build(toasts: toasts, wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Shared entry");
        interleaving!.NextSaveOf = row.Id;

        await state.DeleteRowAsync(row);

        Assert.Equal(AppSaveState.Error, state.SaveState);
        Assert.Contains(row, state.Rows);
        Assert.Equal(TasksDesktopState.StaleWriteMessage, row.StaleWriteNotice);
        Assert.Contains("Agent's note.", row.RawText, StringComparison.Ordinal);

        var toast = Assert.Single(toasts.Visible);
        Assert.Equal(TasksDesktopState.StaleWriteTestId, toast.TestId);
        Assert.Equal(ToastSeverity.Error, toast.Severity);
    }

    /// <summary>
    /// A delete refused as stale while the row is being typed in leaves its editor
    /// and the detail pane open on it, so the typing merged onto the reloaded entry
    /// still has a save to go out with: ending the edit writes it.
    /// </summary>
    [Fact]
    public async Task A_delete_refused_as_stale_mid_typing_keeps_the_editor_and_saves_on_its_close()
    {
        Interleaving? interleaving = null;
        var (state, store) = Build(toasts: new ToastChannel(), wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Shared entry");
        await state.SelectAsync(row);
        state.BeginEdit(row);
        state.OnRawTextInput(row, "# Shared entry, as I typed it");
        interleaving!.NextSaveOf = row.Id;

        await state.DeleteRowAsync(row);

        Assert.Equal(AppSaveState.Error, state.SaveState);
        Assert.Same(row, state.EditingRow);
        Assert.Same(row, state.SelectedRow);
        Assert.Contains("as I typed it", row.RawText, StringComparison.Ordinal);

        await state.EndEditAsync(row);

        Assert.Equal(AppSaveState.Saved, state.SaveState);
        var stored = Assert.Single(
            await TasksTestHost.EntriesFor(store).ListAsync(TestContext.Current.CancellationToken),
            entry => entry.Id == row.Id);
        Assert.Contains("as I typed it", stored.Title, StringComparison.Ordinal);
    }

    /// <summary>
    /// A bulk delete one of whose rows was refused as stale ends on Error, even when
    /// a later row's delete landed: a row on screen was not deleted, and the band
    /// says so as the toast does.
    /// </summary>
    [Fact]
    public async Task A_bulk_delete_with_a_stale_row_ends_on_error()
    {
        Interleaving? interleaving = null;
        var (state, _) = Build(toasts: new ToastChannel(), wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var first = await WriteEntryAsync(state, "# First");
        var second = await WriteEntryAsync(state, "# Second");
        state.SetSelection([first.TaskId, second.TaskId]);
        interleaving!.NextSaveOf = first.Id;

        var outcome = await state.BulkDeleteAsync();

        Assert.Single(outcome.Failures);
        Assert.Contains(first, state.Rows);
        Assert.DoesNotContain(second, state.Rows);
        Assert.Equal(AppSaveState.Error, state.SaveState);
    }

    /// <summary>
    /// Undoing an add whose delete the store refused as stale took nothing back, so
    /// the step stays where Ctrl+Z finds it rather than moving to redo — where redo
    /// would make a second entry beside the one never deleted — and no toast claims
    /// the undo. The next Ctrl+Z, on the reloaded entry, lands.
    /// </summary>
    [Fact]
    public async Task Undoing_an_add_refused_as_stale_keeps_the_step_to_undo()
    {
        var toasts = new ToastChannel();
        Interleaving? interleaving = null;
        var (state, _) = Build(toasts: toasts, wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Shared entry");
        interleaving!.NextSaveOf = row.Id;

        Assert.False(await state.UndoAsync());

        Assert.Contains(row, state.Rows);
        Assert.True(state.CanUndo);
        Assert.False(state.CanRedo);
        Assert.DoesNotContain(toasts.Visible, shown => shown.Message.StartsWith("Undid", StringComparison.Ordinal));

        Assert.True(await state.UndoAsync());

        Assert.DoesNotContain(row, state.Rows);
        Assert.True(state.CanRedo);
        Assert.Contains(toasts.Visible, shown => shown.Message.StartsWith("Undid adding", StringComparison.Ordinal));
    }

    /// <summary>The mirror on redo: redoing a delete the store refused as stale
    /// keeps the step to redo, so undo cannot recreate an entry never deleted.</summary>
    [Fact]
    public async Task Redoing_a_delete_refused_as_stale_keeps_the_step_to_redo()
    {
        var toasts = new ToastChannel();
        Interleaving? interleaving = null;
        var (state, _) = Build(toasts: toasts, wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Shared entry");
        await state.DeleteRowAsync(row);
        Assert.True(await state.UndoAsync());
        var back = Assert.Single(state.Rows);
        interleaving!.NextSaveOf = back.Id;

        Assert.False(await state.RedoAsync());

        Assert.Single(state.Rows);
        Assert.True(state.CanRedo);
        Assert.DoesNotContain(toasts.Visible, shown => shown.Message.StartsWith("Redid", StringComparison.Ordinal));
    }

    /// <summary>
    /// A reorder the store refused puts the order the store holds back on screen,
    /// says so, and records no undo step — there is no move to take back.
    /// </summary>
    [Fact]
    public async Task A_reorder_refused_as_stale_puts_the_stored_order_back_and_says_so()
    {
        var toasts = new ToastChannel();
        Interleaving? interleaving = null;
        var (state, _) = Build(toasts: toasts, wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var first = await WriteEntryAsync(state, "# First");
        var second = await WriteEntryAsync(state, "# Second");
        interleaving!.NextSaveOf = second.Id;

        await state.MoveEntryAsync(second, first);

        Assert.Equal(AppSaveState.Error, state.SaveState);
        Assert.Equal([first.Id, second.Id], state.Rows.Select(row => row.Id));

        var toast = Assert.Single(toasts.Visible);
        Assert.Equal(TasksDesktopState.StaleWriteTestId, toast.TestId);
        Assert.Equal(ToastSeverity.Error, toast.Severity);
        Assert.Contains(TasksDesktopState.StaleOrderMessage, toast.Message, StringComparison.Ordinal);

        await state.UndoAsync();
        Assert.DoesNotContain(toasts.Visible, shown => shown.Message.Contains("reordering", StringComparison.Ordinal));
    }

    /// <summary>
    /// A reorder refused as stale whose re-read of the store fails leaves the list
    /// and the order it knows as stored alone. The next drag that lands is then a
    /// reorder of the same entries, so Ctrl+Z can take it back; forgetting the
    /// stored order would have made it look like entries arriving, which records
    /// no step.
    /// </summary>
    [Fact]
    public async Task A_stale_reorder_whose_re_read_fails_keeps_the_next_drag_undoable()
    {
        var toasts = new ToastChannel();
        Interleaving? interleaving = null;
        Faulting? faulting = null;
        var (state, _) = Build(
            decorate: entries => faulting = new Faulting(entries),
            toasts: toasts,
            wrapRepository: inner => interleaving = new Interleaving(inner));
        await state.InitializeAsync();

        var first = await WriteEntryAsync(state, "# First");
        var second = await WriteEntryAsync(state, "# Second");
        var third = await WriteEntryAsync(state, "# Third");

        interleaving!.NextSaveOf = third.Id;
        faulting!.ListThrows = true;
        await state.MoveEntryAsync(third, first);
        faulting.ListThrows = false;

        Assert.Equal(AppSaveState.Error, state.SaveState);
        Assert.Equal([third.Id, first.Id, second.Id], state.Rows.Select(row => row.Id));

        await state.MoveEntryAsync(second, third);

        Assert.Equal([second.Id, third.Id, first.Id], state.Rows.Select(row => row.Id));

        Assert.True(await state.UndoAsync());
        Assert.Contains(toasts.Visible, shown => shown.Message.Contains("Undid reordering", StringComparison.Ordinal));
        Assert.Equal([first.Id, second.Id, third.Id], state.Rows.Select(row => row.Id));
    }

    /// <summary>
    /// Setting the state to what it already is changes nothing and says nothing.
    /// <para>
    /// The guard is not tidiness. <c>Changed</c> re-renders the whole of TasksPane,
    /// and it is raised at the end of every debounce flush — so an unguarded
    /// re-assert would redraw the list on every keystroke's worth of typing. It is
    /// also what
    /// <c>.devbook/design/accessibility.md#screen-reader--announcements</c> asks for: routine
    /// Saving/Saved transitions "MUST be throttled so screen readers are not
    /// flooded during continuous typing", and re-raising a polite live region for a
    /// state that did not change is exactly that flood.
    /// </para>
    /// <para>
    /// Driven through the Copilot CLI because it is the one public path that
    /// reports a successful save without passing through Saving on the way: the row
    /// goes busy, the CLI starts, and the state is asserted to be Saved when it
    /// already is. Two <c>Changed</c> raises are the ones the busy flag owes —
    /// going busy and coming back — and a third would be the redundant one.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Re_asserting_the_same_state_tells_nobody()
    {
        var (state, _) = Build(copilot: new TasksCopilotCli(new SilentCopilotCliLauncher()));
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Hand this to the CLI");

        Assert.Equal(AppSaveState.Saved, state.SaveState);

        var raised = 0;
        state.Changed += () => raised++;

        await state.StartCopilotCliAsync(row);

        Assert.Equal(2, raised);
    }

    /// <summary>A quiet band has no sentence. The label's default arm used to
    /// answer "Saved" for anything it did not recognise, which the new quiet state
    /// walked straight into — a backlog that has just opened would have claimed a
    /// write that never happened.</summary>
    [Fact]
    public async Task A_quiet_band_has_no_sentence()
    {
        var (state, _) = Build();
        await state.InitializeAsync();

        Assert.Equal(AppSaveState.Idle, state.SaveState);
        Assert.Equal(string.Empty, state.SaveStateLabel);
    }

    /// <summary>
    /// A save that lands on the state the last one left behind still gets its own
    /// dwell.
    /// <para>
    /// The equality guard in <c>SetSaveState</c> is about not re-announcing, and it
    /// must not also swallow the timer: a second save 1.9 seconds into the first
    /// one's window would otherwise inherit its tail and be put away a tenth of a
    /// second later, so the reader gets no confirmation that it landed.
    /// </para>
    /// <para>
    /// Measured from the second save on a moved clock: one millisecond short of
    /// its own 2 s the band still says Saved, and it goes quiet on the next one.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_second_save_inside_the_dwell_gets_its_own()
    {
        var (state, _) = Build(copilot: new TasksCopilotCli(new SilentCopilotCliLauncher()));
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Hand this to the CLI");

        Assert.Equal(AppSaveState.Saved, state.SaveState);

        // Partway into the first dwell, so the settle it armed is still pending.
        _clock.Advance(TimeSpan.FromMilliseconds(1000));

        await state.StartCopilotCliAsync(row);

        Assert.Equal(AppSaveState.Saved, state.SaveState);

        // Past where the first dwell would have ended, and short of the second.
        _clock.Advance(JustShortOfTheDwell);

        Assert.Equal(AppSaveState.Saved, state.SaveState);

        _clock.Advance(TimeSpan.FromMilliseconds(1));

        await TasksTestHost.UntilAsync(state, () => state.SaveState == AppSaveState.Idle);
    }

    /// <summary>
    /// A failure the reader may not be looking at is published as a toast as well
    /// as left on the row, and the toast has to say which row — the band it lands
    /// in is nowhere near the entry that failed.
    /// </summary>
    [Fact]
    public async Task A_copilot_failure_names_the_row_it_came_from()
    {
        var toasts = new ToastChannel();
        var (state, _) = Build(
            copilot: new TasksCopilotCli(new FailingCopilotCliLauncher("No CLI here.")),
            toasts: toasts);
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Hand this to the CLI");

        await state.StartCopilotCliAsync(row);

        var toast = Assert.Single(toasts.Visible);
        Assert.Equal("copilot-cli-error", toast.TestId);
        Assert.Equal(ToastSeverity.Error, toast.Severity);
        Assert.Contains(row.PreviewTitle, toast.Message, StringComparison.Ordinal);
        Assert.Contains("No CLI here.", toast.Message, StringComparison.Ordinal);

        // The row keeps its own line as well. The toast is the action-level
        // feedback and goes away; the inline alert is the section-level record and
        // stays with the entry that failed, per
        // .devbook/design/interaction-guidelines.md#error-states.
        Assert.Equal("No CLI here.", row.CopilotError);
    }

    // --- Composition --------------------------------------------------------

    private (TasksDesktopState State, WorkspaceSettingsStore Store) Build(
        Func<TaskHandlersDouble, TaskHandlersDouble>? decorate = null,
        TasksCopilotCli? copilot = null,
        IToastChannel? toasts = null,
        IRepositoryDirectory? repositories = null,
        Func<ITaskRepository, ITaskRepository>? wrapRepository = null)
    {
        var temp = new TemporaryDirectory("backlog-save-band");
        _tempDirs.Add(temp);
        var root = temp.Path;

        var store = new WorkspaceSettingsStore(Path.Combine(root, "settings"));
        Assert.Null(store.TryUseRoot(root));

        var settings = new GitHubSettingsStore(Path.Combine(root, "github.json"));
        var integration = new GitHubIntegration(settings, new StubGitHubClient(), new StubProbe());

        var repository = TasksTestHost.RepositoryFor(store);
        var entries = TasksTestHost.EntriesFor(
            wrapRepository is null ? repository : wrapRepository(repository),
            repositories,
            TasksTestHost.ReadsOver(repository));
        var state = new TasksDesktopState(
            TasksTestHost.TaskStoreFor(store),
            (decorate is null ? entries : decorate(entries)).DesktopHandlers(),
            integration,
            copilot,
            toasts: toasts,
            timeProvider: _clock);

        _states.Add(state);

        return (state, store);
    }

    private static async Task<EntryRow> WriteEntryAsync(TasksDesktopState state, string text)
    {
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, text);
        await state.EndEditAsync(row);
        return row;
    }

    public void Dispose()
    {
        // Before the folders below go: the state arms timed saves and a timed
        // settle, and one that elapsed after its folder was deleted is work the
        // test host is still holding when the run is over.
        foreach (var state in _states)
        {
            state.Dispose();
        }

        foreach (var dir in _tempDirs)
        {
            TestDatabases.Release(dir.Path);
            dir.Dispose();
        }
    }

    /// <summary>
    /// The real store, with one other writer's save slipped in front of the next save
    /// of <see cref="NextSaveOf"/> — after the save path read the entry, before it
    /// wrote. That is the race the store's stale-write check refuses, so the refusal
    /// the pane meets here is the real one.
    /// </summary>
    // Differs from InMemoryTaskRepository: wraps the real SQLite store and lands another writer's save before one chosen save.
    private sealed class Interleaving(ITaskRepository inner) : ITaskRepository
    {
        public Guid? NextSaveOf { get; set; }

        public async Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default)
        {
            if (NextSaveOf is { } id && task.Id == id)
            {
                NextSaveOf = null;

                var theirs = (await inner.GetAsync(id, cancellationToken))!;
                theirs.UpdateContent("Agent's note.\n");
                await inner.SaveAsync(theirs, cancellationToken);
            }

            await inner.SaveAsync(task, cancellationToken);
        }

        public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            inner.GetAsync(id, cancellationToken);

        public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) =>
            inner.GetIncludingDeletedAsync(id, cancellationToken);

        public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) =>
            inner.ListAsync(cancellationToken);

        public Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
            inner.ListChangedSinceAsync(since, cancellationToken);
    }

    /// <summary>The module, with its import or its list replaced by a throw while
    /// armed. Everything else delegates, so the state under test is otherwise the
    /// real one.</summary>
    // Differs from RecordingTaskItems: wraps the real module and throws on import or list when armed.
    private sealed class Faulting(TaskHandlersDouble inner) : TaskHandlersDouble
    {
        public bool ImportThrows { get; set; }

        public bool ListThrows { get; set; }

        public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
            ListThrows ? throw new InvalidOperationException("The store is not reachable.") : inner.ListAsync(cancellationToken);

        public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default) =>
            inner.SaveFromTextAsync(id, rawText, order, sourceInboxId, cancellationToken);

        public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
            inner.DeleteAsync(id, cancellationToken);

        public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) =>
            inner.ReorderAsync(idsInOrder, cancellationToken);

        public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
            inner.LinkToIssueAsync(id, repoId, externalId, targetType, cancellationToken);

        public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
            inner.UnlinkFromIssueAsync(id, repoId, externalId, targetType, cancellationToken);

        public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) =>
            inner.SetDevbookReferencesAsync(id, references, cancellationToken);

        public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) =>
            inner.RecordUsageAsync(id, action, cancellationToken);

        public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) =>
            inner.ReconcileRepositoryIdsAsync(cancellationToken);

        public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) =>
            inner.RenameRepositoryAsync(oldId, newId, cancellationToken);

        public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) =>
            inner.RefileRepositoryTasksAsync(repositoryId, moveToId, drop, cancellationToken);

        public override Task<Result<ImportPlan.Response>> ImportPlanAsync(
            string rawText,
            string? defaultRepo = null,
            IReadOnlyDictionary<string, string>? repoMatches = null,
            string? sourceInboxId = null,
            IReadOnlyDictionary<string, string>? sourceInboxIds = null,
            bool layOutOnRoadmap = false,
            CancellationToken cancellationToken = default) =>
            ImportThrows
                ? throw new InvalidOperationException("The store is not reachable.")
                : inner.ImportPlanAsync(rawText, defaultRepo, repoMatches, sourceInboxId, sourceInboxIds, layOutOnRoadmap, cancellationToken);
    }

    private sealed class SilentCopilotCliLauncher : ICopilotCliLauncher
    {
        public Task LaunchAsync(CopilotCliRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FailingCopilotCliLauncher(string message) : ICopilotCliLauncher
    {
        public Task LaunchAsync(CopilotCliRequest request, CancellationToken cancellationToken = default) =>
            throw new CopilotCliException(message);
    }
}
