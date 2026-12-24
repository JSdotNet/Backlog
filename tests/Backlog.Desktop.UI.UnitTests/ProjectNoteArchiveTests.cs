using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Brain;
using Backlog.Modules.Brain.Extensions;
using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Brain.Storage;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.FileSystem;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.SharedKernel.Changes;
using Backlog.UI.Components.Feedback;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Offering to move a finished plan's project note to the Brain's archive (local ADR
/// 0092 §12, <c>.devbook/domain/work/features.plan.md#archiving-a-finished-plans-project-note</c>),
/// over a real stored plan and a real Brain folder: only the gathering is scripted, so
/// a test says which plan is finished without writing its backlog.
/// </summary>
public sealed class ProjectNoteArchiveTests : IDisposable
{
    private const string NoteText = "# House move\r\n\r\n```meta\r\nroadmap: [house-move]\r\n```\r\n\r\nThe person's words.\n";

    private readonly TemporaryDirectory _temp = new("project-note-archive-tests");
    private readonly WorkspaceSettingsStore _settings;
    private readonly PlanCalls _planning;
    private readonly ScriptedRollup _rollup = new();
    private readonly ShellNavigationStore _store;
    private readonly BrainRoadmapProjectNotes _notes;
    private readonly ToastChannel _toasts = new();

    public ProjectNoteArchiveTests()
    {
        _settings = new WorkspaceSettingsStore(_temp.Combine("storage"), _temp.Combine("settings.json"));
        _planning = TasksTestHost.PlanningFor(_settings);
        _store = new ShellNavigationStore(_temp.Combine("shell", "shell-navigation.json"));
        var brain = new BrainFolderSource(() => BrainRoot);
        _notes = new BrainRoadmapProjectNotes(brain, new BrainNoteLinkWriter(brain));
        Directory.CreateDirectory(BrainRoot);
    }

    private string BrainRoot => _temp.Combine("brain");

    private IPlanChangeNotice Notice => _planning.Services.GetRequiredService<IPlanChangeNotice>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    private RoadmapProjectNoteArchive Archive() => Archive(_store);

    private RoadmapProjectNoteArchive Archive(ShellNavigationStore store) =>
        _planning.Create<RoadmapProjectNoteArchive>(_rollup, _notes, store);

    private string WriteNote(string relativePath)
    {
        var path = Path.Combine([BrainRoot, .. relativePath.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, NoteText);
        return path;
    }

    private async Task<RoadmapItemDto> PlanAsync(params string[] knowledgeRefs)
    {
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await _planning.AddItemAsync(
            "House move",
            new DateOnly(2026, 11, 2),
            new DateOnly(2026, 11, 13),
            PlanningPriority.High,
            notes: "Kept as written.",
            tag: "house-move",
            knowledgeRefs: knowledgeRefs,
            cancellationToken: Ct)).Value).Value;
        return added;
    }

    private static RoadmapGatheredLink Entry(bool done) =>
        new("task-1", "Pack the boxes", 3, RollupOrigin.Tag, done ? RoadmapProgress.Done : RoadmapProgress.InProgress);

    private static RoadmapGatheredLink BrainNote(string path, string? slug = null, RollupOrigin origin = RollupOrigin.Direct) =>
        new(Backlog.SharedKernel.BrainNoteAddress.Format(path, slug), "House move", null, origin);

    [Fact]
    public async Task A_finished_plan_lists_its_project_notes_once_each_and_nothing_else()
    {
        WriteNote("projects/house.md");
        var item = await PlanAsync("#brain:projects/house.md", "#brain:projects/house.md#budget");
        var open = await PlanAsync("#brain:projects/other.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto(
            [Entry(done: true)],
            [],
            [BrainNote("projects/house.md"), BrainNote("projects/house.md", "budget"), BrainNote("areas/health.md", origin: RollupOrigin.Tag)]));
        _rollup.Set(open.Id, new RoadmapItemRollupDto([Entry(done: false)], [], [BrainNote("projects/other.md")]));

        var finished = await Archive().FinishedAsync(Ct);

        var note = Assert.Single(finished);
        Assert.Equal(item.Id, note.ItemId);
        Assert.Equal("projects/house.md", note.NotePath);
        Assert.Equal("House move", note.PlanTitle);
    }

    [Fact]
    public async Task The_press_moves_the_file_unchanged_and_the_Knowledge_Ref_follows()
    {
        var source = WriteNote("projects/house.md");
        var before = await File.ReadAllBytesAsync(source, Ct);
        var item = await PlanAsync("#brain:projects/house.md#budget", "arc42/adr/0052.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md", "budget")]));
        var archive = Archive();
        var note = Assert.Single(await archive.FinishedAsync(Ct));

        var archived = await archive.ArchiveAsync(note, Ct);

        Assert.Equal("archive/house.md", Assert.IsType<Ok<string>>(archived.Value).Value);
        Assert.False(File.Exists(source));
        Assert.Equal(before, await File.ReadAllBytesAsync(Path.Combine(BrainRoot, "archive", "house.md"), Ct));

        var stored = Assert.Single((await _planning.GetPlanAsync(Ct)).Items);
        Assert.Equal(["#brain:archive/house.md#budget", "arc42/adr/0052.md"], stored.Knowledge);
        Assert.Equal(item.Start, stored.Start);
        Assert.Equal(item.End, stored.End);
        Assert.Equal(item.Notes, stored.Notes);
        Assert.Equal(item.Tag, stored.Tag);
        Assert.Equal(item.Priority, stored.Priority);
    }

    [Fact]
    public async Task A_refused_move_leaves_the_plan_as_it_was()
    {
        WriteNote("projects/house.md");
        WriteNote("archive/house.md");
        var item = await PlanAsync("#brain:projects/house.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md")]));
        var archive = Archive();

        var archived = await archive.ArchiveAsync(Assert.Single(await archive.FinishedAsync(Ct)), Ct);

        Assert.IsType<Failure>(archived.Value);
        Assert.Equal(["#brain:projects/house.md"], Assert.Single((await _planning.GetPlanAsync(Ct)).Items).Knowledge);
    }

    [Fact]
    public async Task A_plan_that_finishes_while_the_app_is_open_is_offered_once()
    {
        WriteNote("projects/house.md");
        var item = await PlanAsync("#brain:projects/house.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: false)], [], [BrainNote("projects/house.md")]));
        using var offers = new ProjectNoteArchiveOffers(Archive(), Notice, _toasts);
        await offers.StartAsync(Ct);
        await offers.CheckAsync(Ct);
        Assert.Empty(_toasts.Visible);

        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md")]));
        await offers.CheckAsync(Ct);
        await offers.CheckAsync(Ct);

        var offer = Assert.Single(_toasts.Visible);
        Assert.Equal(ProjectNoteArchiveOffers.ActionLabel, offer.ActionLabel);
        Assert.True(offer.HasAction);
        Assert.Equal([item.Id.ToString("D")], _store.RoadmapArchiveOffered);
    }

    [Fact]
    public async Task Dismissing_the_offer_changes_nothing_and_it_is_not_offered_again()
    {
        var source = WriteNote("projects/house.md");
        var before = await File.ReadAllBytesAsync(source, Ct);
        var item = await PlanAsync("#brain:projects/house.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: false)], [], [BrainNote("projects/house.md")]));
        using (var offers = new ProjectNoteArchiveOffers(Archive(), Notice, _toasts))
        {
            await offers.StartAsync(Ct);
            _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md")]));
            await offers.CheckAsync(Ct);
        }

        _toasts.Dismiss(Assert.Single(_toasts.Visible).Id);

        Assert.Equal(before, await File.ReadAllBytesAsync(source, Ct));
        Assert.Equal(["#brain:projects/house.md"], Assert.Single((await _planning.GetPlanAsync(Ct)).Items).Knowledge);

        // A restart, the plan reopened and finished again: still never offered twice.
        var restarted = new ShellNavigationStore(_temp.Combine("shell", "shell-navigation.json"));
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: false)], [], [BrainNote("projects/house.md")]));
        using var again = new ProjectNoteArchiveOffers(Archive(restarted), Notice, _toasts);
        await again.StartAsync(Ct);
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md")]));
        await again.CheckAsync(Ct);

        Assert.Empty(_toasts.Visible);
    }

    [Fact]
    public async Task A_plan_already_finished_when_the_app_opens_is_left_to_the_weekly_review()
    {
        WriteNote("projects/house.md");
        var item = await PlanAsync("#brain:projects/house.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md")]));
        using var offers = new ProjectNoteArchiveOffers(Archive(), Notice, _toasts);

        await offers.StartAsync(Ct);
        await offers.CheckAsync(Ct);

        Assert.Empty(_toasts.Visible);
        Assert.Single(await Archive().FinishedAsync(Ct));
    }

    [Fact]
    public async Task An_old_plan_is_not_offered_when_the_archive_area_appears_later()
    {
        var conventions = Path.Combine(BrainRoot, "CONVENTIONS.md");
        File.WriteAllText(conventions, "## Areas\n\n| Area | Folder |\n|---|---|\n| Projects | projects |\n");
        WriteNote("projects/house.md");
        var item = await PlanAsync("#brain:projects/house.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md")]));
        using var offers = new ProjectNoteArchiveOffers(Archive(), Notice, _toasts);
        await offers.StartAsync(Ct);

        File.Delete(conventions);
        await offers.CheckAsync(Ct);

        Assert.Empty(_toasts.Visible);
        Assert.Single(await Archive().FinishedAsync(Ct));
    }

    [Fact]
    public async Task Pressing_the_offer_archives_the_note_and_says_where_it_went()
    {
        WriteNote("projects/house.md");
        var item = await PlanAsync("#brain:projects/house.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: false)], [], [BrainNote("projects/house.md")]));
        using var offers = new ProjectNoteArchiveOffers(Archive(), Notice, _toasts);
        await offers.StartAsync(Ct);
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md")]));
        await offers.CheckAsync(Ct);
        var offer = Assert.Single(_toasts.Visible);
        _toasts.Dismiss(offer.Id);

        await offer.Action!();

        Assert.True(File.Exists(Path.Combine(BrainRoot, "archive", "house.md")));
        Assert.Equal(["#brain:archive/house.md"], Assert.Single((await _planning.GetPlanAsync(Ct)).Items).Knowledge);
        Assert.Contains("archive/house.md", Assert.Single(_toasts.Visible).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Brain_with_no_archive_area_is_never_offered_the_move()
    {
        File.WriteAllText(Path.Combine(BrainRoot, "CONVENTIONS.md"), "## Areas\n\n| Area | Folder |\n|---|---|\n| Projects | projects |\n");
        WriteNote("projects/house.md");
        var item = await PlanAsync("#brain:projects/house.md");
        _rollup.Set(item.Id, new RoadmapItemRollupDto([Entry(done: true)], [], [BrainNote("projects/house.md")]));

        Assert.Empty(await Archive().FinishedAsync(Ct));
    }

    // --- Changes heard while the app is open ----------------------------------------

    public static TheoryData<string> Signals => ["a task change", "a plan change"];

    /// <summary>Proves <c>.devbook/design/interaction-guidelines.md#press-feedback</c>: no
    /// synchronous IO on the UI thread.</summary>
    [Theory]
    [MemberData(nameof(Signals))]
    public async Task A_change_is_checked_off_the_thread_that_raised_it_and_outside_its_change_set(string signal)
    {
        var archive = new ScriptedArchive();
        var changes = new Changes();
        using var offers = new ProjectNoteArchiveOffers(archive, changes, _toasts, changes);
        await offers.StartAsync(Ct);

        // A thread of its own, because the pool may hand a test's own thread to the check.
        var writer = new Thread(() =>
        {
            using var write = ChangeContext.Begin(ChangeActor.Person, "ticking a task off");
            changes.Raise(signal);
        });
        writer.Start();
        writer.Join();

        await Polling.WaitUntilAsync(() => Task.FromResult(archive.Looks.Count == 2));
        var look = archive.Looks.Last();
        Assert.NotSame(writer, look.Thread);
        Assert.Null(look.ChangeSet);
    }

    [Fact]
    public async Task Changes_during_a_check_cost_one_more_check_that_sees_the_last_of_them()
    {
        var archive = new ScriptedArchive();
        var changes = new Changes();
        using var offers = new ProjectNoteArchiveOffers(archive, changes, _toasts, changes);
        await offers.StartAsync(Ct);
        var started = archive.Looks.Count;
        var held = archive.HoldNextLook();
        changes.Raise("a task change");
        await Polling.WaitUntilAsync(() => Task.FromResult(archive.Looks.Count == started + 1));

        for (var i = 0; i < 4; i++) changes.Raise("a task change");
        archive.Finish("House move");
        changes.Raise("a task change");
        held.SetResult();

        await Polling.WaitUntilAsync(() => Task.FromResult(_toasts.Visible.Count == 1));
        Assert.Equal("House move is done", _toasts.Visible[0].Title);

        // Waits its turn behind any check still queued, so the count is the final one.
        await offers.CheckAsync(Ct);
        const int asked = 1;
        Assert.Equal(started + 2 + asked, archive.Looks.Count);
    }

    [Fact]
    public async Task A_check_that_fails_is_made_again_on_the_next_change()
    {
        var archive = new ScriptedArchive();
        var changes = new Changes();
        using var offers = new ProjectNoteArchiveOffers(archive, changes, _toasts, changes);
        await offers.StartAsync(Ct);
        archive.HoldNextLook().SetException(new IOException("The workspace is not ready."));
        changes.Raise("a plan change");
        await Polling.WaitUntilAsync(() => Task.FromResult(archive.Looks.Count == 2));

        archive.Finish("House move");
        changes.Raise("a plan change");

        await Polling.WaitUntilAsync(() => Task.FromResult(_toasts.Visible.Count == 1));
    }

    [Fact]
    public async Task A_check_still_running_when_the_app_closes_offers_nothing()
    {
        var archive = new ScriptedArchive();
        var offers = new ProjectNoteArchiveOffers(archive, new Changes(), _toasts);
        await offers.StartAsync(Ct);
        archive.Finish("House move");
        var held = archive.HoldNextLook();
        var check = offers.CheckAsync(Ct);

        offers.Dispose();
        held.SetResult();
        await check;

        Assert.Empty(_toasts.Visible);
    }

    /// <summary>Both signals the offers listen to, raised by the test on its own thread.</summary>
    private sealed class Changes : IPlanChangeNotice, IRoadmapWorkChanges
    {
        private Action? _plan;
        private Action? _work;

        event Action? IPlanChangeNotice.Changed
        {
            add => _plan += value;
            remove => _plan -= value;
        }

        event Action? IRoadmapWorkChanges.Changed
        {
            add => _work += value;
            remove => _work -= value;
        }

        public void Raise(string signal) => (signal == "a plan change" ? _plan : _work)?.Invoke();
    }

    /// <summary>Says which plans are finished as a look begins, notes who looked, and can hold
    /// a look open.</summary>
    private sealed class ScriptedArchive : IRoadmapProjectNoteArchive
    {
        private readonly ConcurrentDictionary<Guid, bool> _offered = new();
        private volatile RoadmapFinishedPlans _finished = RoadmapFinishedPlans.None;
        private TaskCompletionSource? _hold;

        public ConcurrentQueue<(Thread Thread, ChangeSet? ChangeSet)> Looks { get; } = new();

        public void Finish(string planTitle)
        {
            var id = Guid.NewGuid();
            _finished = new RoadmapFinishedPlans(
                new HashSet<Guid> { id },
                [new FinishedProjectNote(id, planTitle, "projects/house.md", planTitle)]);
        }

        /// <summary>The next look answers only once the source completes.</summary>
        public TaskCompletionSource HoldNextLook() =>
            _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<RoadmapFinishedPlans> FinishedPlansAsync(CancellationToken cancellationToken = default)
        {
            var finished = _finished;
            var hold = Interlocked.Exchange(ref _hold, null);
            Looks.Enqueue((Thread.CurrentThread, ChangeContext.Current));
            if (hold is not null) await hold.Task;
            return finished;
        }

        public async Task<IReadOnlyList<FinishedProjectNote>> FinishedAsync(CancellationToken cancellationToken = default) =>
            (await FinishedPlansAsync(cancellationToken)).Notes;

        public Task<Result<string>> ArchiveAsync(FinishedProjectNote note, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("These tests press no offer.");

        public bool WasOffered(Guid itemId) => _offered.ContainsKey(itemId);

        public void MarkOffered(Guid itemId) => _offered[itemId] = true;
    }

    /// <summary>The gathering, said per item by the test.</summary>
    private sealed class ScriptedRollup : IRoadmapItemRollup
    {
        private readonly Dictionary<Guid, RoadmapItemRollupDto> _rollups = [];

        public void Set(Guid itemId, RoadmapItemRollupDto rollup) => _rollups[itemId] = rollup;

        public Task<RoadmapItemRollupDto> GatherAsync(RoadmapItemDto item, CancellationToken cancellationToken = default) =>
            Task.FromResult(_rollups.GetValueOrDefault(item.Id, RoadmapItemRollupDto.Empty));

        public Task<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>> GatherPlanAsync(
            RoadmapPlanDto plan,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>>(
                plan.Items.ToDictionary(item => item.Id, item => _rollups.GetValueOrDefault(item.Id, RoadmapItemRollupDto.Empty)));
    }
}
