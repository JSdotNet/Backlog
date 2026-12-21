using Backlog.Modules.Events.Adapters.FileSystem;
using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Events.Adapters.UnitTests.FileSystem;

/// <summary>
/// Events' task target over Tasks' published <see cref="TaskHandlersDouble"/>
/// (<c>.devbook/domain/events/requirements.md#prep-tasks</c>): a prep task is filed with no
/// repository, so it lands under the Brain scope, and the text Tasks receives says nothing about
/// the event — and nothing a title holds becomes a step, a second entry or a fence.
/// </summary>
public sealed class EventsTaskTargetTests
{
    [Fact]
    public void A_prep_task_parses_back_to_its_title_alone()
    {
        var parsed = EntryTextParser.Parse(EventsTaskTarget.Compose("Book hotel in Antwerp"));

        Assert.Equal("Book hotel in Antwerp", parsed.Title);
        Assert.Equal(EntryType.Task, parsed.Type);
        Assert.Empty(parsed.RepoIds ?? []);
        Assert.Empty(parsed.Tags);
        Assert.Equal(string.Empty, parsed.Body.Trim());
        Assert.Empty(parsed.Unreadable ?? []);
    }

    [Theory]
    [InlineData("Book hotel\n## in Antwerp")]
    [InlineData("Book hotel\n- [ ] in Antwerp")]
    [InlineData("Book hotel\n```\nin Antwerp")]
    [InlineData("Book hotel\n# in Antwerp")]
    public void Nothing_a_title_holds_becomes_structure(string title)
    {
        var text = EventsTaskTarget.Compose(title);

        Assert.Single(EntryTextParser.SplitSegments(text));
        Assert.Equal(0, EntryTextParser.CountSubItems(text));
        Assert.DoesNotContain('\n', EntryTextParser.Parse(text).Title);
        Assert.Equal(string.Empty, EntryTextParser.Parse(text).Body.Trim());
    }

    [Fact]
    public async Task Filing_appends_after_the_backlog_with_no_repository_and_answers_the_id()
    {
        var tasks = new RecordingTasks(existing: 4);
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var filed = await target.FileAsync("Book hotel in Antwerp", TestContext.Current.CancellationToken);

        var save = Assert.Single(tasks.Saves);
        Assert.Equal(save.Id.ToString("D"), Assert.IsType<Ok<string>>(filed.Value).Value);
        Assert.Null(save.EntryId);
        Assert.Equal(4, save.Order);
        Assert.Null(save.SourceInboxId);
        Assert.DoesNotContain("repo:", save.RawText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_save_is_answered_as_it_came()
    {
        var tasks = new RecordingTasks(existing: 0) { Refuse = true };
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var filed = await target.FileAsync("Book hotel", TestContext.Current.CancellationToken);

        Assert.Equal("entry.needs_title", Assert.IsType<Failure>(filed.Value).Error.Code);
    }

    /// <summary>The Harvest Task Policy's filing (<c>.devbook/domain/events/domain.md#harvest-task-policy</c>):
    /// under the id it derived, with the same text and the same place at the end of the backlog as
    /// a prep task, and only when Tasks holds no task with that id.</summary>
    [Fact]
    public async Task Filing_once_passes_the_id_the_text_and_the_end_of_the_backlog_and_answers_filed()
    {
        var tasks = new RecordingTasks(existing: 3);
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());
        var id = new Guid("0b6f4c1e-2d3a-8b5c-9e7f-1a2b3c4d5e6f");

        var filed = await target.FileOnceAsync(id.ToString("D"), "Harvest Techorama\nBelgium", TestContext.Current.CancellationToken);

        Assert.True(Assert.IsType<Ok<bool>>(filed.Value).Value);
        var create = Assert.Single(tasks.Creates);
        Assert.Equal(id, create.Id);
        Assert.Equal("# Harvest Techorama Belgium\n`task`\n", create.RawText);
        Assert.Equal(3, create.Order);
        Assert.Empty(tasks.Saves);
    }

    [Fact]
    public async Task Filing_once_a_task_tasks_already_holds_answers_not_filed()
    {
        var id = Guid.NewGuid();
        var tasks = new RecordingTasks(existing: 0) { HeldIds = { id } };
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var filed = await target.FileOnceAsync(id.ToString("D"), "Harvest Techorama Belgium", TestContext.Current.CancellationToken);

        var ok = Assert.IsType<Ok<bool>>(filed.Value);
        Assert.False(ok.Value);
    }

    [Fact]
    public async Task A_refused_filing_once_is_answered_as_it_came()
    {
        var tasks = new RecordingTasks(existing: 0) { Refuse = true };
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var filed = await target.FileOnceAsync(Guid.NewGuid().ToString("D"), "Harvest Techorama Belgium", TestContext.Current.CancellationToken);

        Assert.Equal("entry.needs_title", Assert.IsType<Failure>(filed.Value).Error.Code);
    }

    [Fact]
    public async Task Filing_once_under_an_id_that_is_no_guid_is_refused_and_writes_nothing()
    {
        var tasks = new RecordingTasks(existing: 0);
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var filed = await target.FileOnceAsync("not-a-task", "Harvest Techorama Belgium", TestContext.Current.CancellationToken);

        Assert.IsType<Failure>(filed.Value);
        Assert.Empty(tasks.Creates);
    }

    [Fact]
    public async Task A_lookup_answers_the_held_tasks_with_their_status_in_words()
    {
        var tasks = new RecordingTasks(existing: 0);
        var hotel = tasks.Hold("Book hotel", EntryStatus.InProgress);
        var budget = tasks.Hold("Ask about training budget", EntryStatus.Done);
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var found = await target.LookupAsync(
            [hotel.ToString("D"), budget.ToString("D").ToUpperInvariant(), Guid.NewGuid().ToString("D"), "not-a-task"],
            TestContext.Current.CancellationToken);

        Assert.Equal(2, found.Count);
        Assert.Equal(new EventTaskFactsDto(hotel.ToString("D"), "Book hotel", "In progress"), found[hotel.ToString("D")]);
        Assert.Equal("Done", found[budget.ToString("D").ToUpperInvariant()].Status);
    }

    /// <summary>The Harvest Task Policy's completion (<c>.devbook/domain/events/requirements.md#harvest-task</c>):
    /// the task is rewritten to Done in place, at its own rank.</summary>
    [Fact]
    public async Task Completing_an_open_task_marks_it_done_where_it_stands()
    {
        var tasks = new RecordingTasks(existing: 2);
        var harvest = tasks.Hold("Harvest Techorama Belgium", EntryStatus.Draft);
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var completed = await target.CompleteAsync(harvest.ToString("D"), TestContext.Current.CancellationToken);

        Assert.IsType<Ok>(completed.Value);
        var save = Assert.Single(tasks.Saves);
        Assert.Equal(harvest, save.EntryId);
        Assert.Equal(2, save.Order);
        Assert.Equal(EntryStatus.Done, tasks.StatusOf(harvest));
        Assert.Equal("Harvest Techorama Belgium", EntryTextParser.Parse(save.RawText).Title);
    }

    /// <summary>As a tick in the Tasks pane does it, so the task lands under Completed: ticked
    /// off on the desktop's local day, Done, and its steps with it.</summary>
    [Fact]
    public async Task Completing_an_open_task_ticks_it_off_today_with_its_steps()
    {
        // 23:30 UTC on 9 November is already 10 November in Amsterdam.
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 9, 23, 30, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("CET-test", TimeSpan.FromHours(1), "CET", "CET"));
        var tasks = new RecordingTasks(existing: 0);
        var harvest = tasks.Hold("Harvest Techorama Belgium", EntryStatus.Draft, "## Write the takeaways\n`task` `!draft`\n");
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal(), clock);

        await target.CompleteAsync(harvest.ToString("D"), TestContext.Current.CancellationToken);

        var saved = EntryTextParser.Parse(Assert.Single(tasks.Saves).RawText);
        Assert.Equal(EntryStatus.Done, saved.Status);
        Assert.Equal(new DateOnly(2026, 11, 10), saved.CompletedOn);
        Assert.True(Assert.Single(saved.SubItems).Done);
    }

    [Theory]
    [InlineData(EntryStatus.Done)]
    [InlineData(EntryStatus.Archived)]
    public async Task Completing_a_finished_task_leaves_it_as_it_is(EntryStatus finished)
    {
        var tasks = new RecordingTasks(existing: 0);
        var harvest = tasks.Hold("Harvest Techorama Belgium", finished);
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var completed = await target.CompleteAsync(harvest.ToString("D"), TestContext.Current.CancellationToken);

        Assert.IsType<Ok>(completed.Value);
        Assert.Empty(tasks.Saves);
        Assert.Equal(finished, tasks.StatusOf(harvest));
    }

    [Theory]
    [InlineData("not-a-task")]
    [InlineData("3f2b8a51-6c1e-4f1e-9d7a-0c4b1a2e9f10")]
    public async Task Completing_a_task_this_backlog_does_not_hold_is_refused(string taskId)
    {
        var tasks = new RecordingTasks(existing: 1);
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, new Signal());

        var completed = await target.CompleteAsync(taskId, TestContext.Current.CancellationToken);

        Assert.Equal("event_task.not_in_backlog", Assert.IsType<Failure>(completed.Value).Error.Code);
        Assert.Empty(tasks.Saves);
    }

    [Fact]
    public void A_task_written_anywhere_on_this_machine_is_heard()
    {
        var signal = new Signal();
        var tasks = new RecordingTasks(existing: 0);
        var target = new EventsTaskTarget(tasks, tasks, tasks, tasks, signal);
        var heard = 0;
        void Listen() => heard++;

        target.Changed += Listen;
        signal.Raise();
        target.Changed -= Listen;
        signal.Raise();

        Assert.Equal(1, heard);
    }

    private sealed class Signal : ITaskChangeSignal
    {
        public event Action? Changed;

        public void Raise() => Changed?.Invoke();

        public IDisposable Suppress() => throw new NotSupportedException();
    }

    /// <summary>The Tasks facade at the boundary: what it was asked to save, and the entries it holds.</summary>
    // Differs from RecordingTaskItems: holds entries, applies updates and records create-if-absent.
    private sealed class RecordingTasks(int existing) : TaskHandlersDouble
    {
        private readonly List<TaskView> _held = [.. Enumerable.Range(0, existing).Select(i => Entry(Guid.NewGuid(), $"Existing {i}", EntryStatus.Ready))];

        public List<(Guid Id, Guid? EntryId, string RawText, int Order, string? SourceInboxId)> Saves { get; } = [];

        public bool Refuse { get; init; }

        /// <summary>What it was asked to create under a caller's id, created or not.</summary>
        public List<(Guid Id, string RawText, int Order)> Creates { get; } = [];

        /// <summary>Ids it holds a task under, live or deleted, beyond the listed entries.</summary>
        public HashSet<Guid> HeldIds { get; } = [];

        public Guid Hold(string title, EntryStatus status, string body = "")
        {
            var id = Guid.NewGuid();
            _held.Add(Entry(id, title, status) with { Order = _held.Count, Body = body });
            return id;
        }

        public EntryStatus StatusOf(Guid id) => _held.Single(entry => entry.Id == id).Status;

        public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TaskView>>([.. _held]);

        public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default)
        {
            if (Refuse) return Task.FromResult(Result.Failure<SaveTaskFromText.Response>(Error.Validation("entry.needs_title", "An entry needs a title line before it can be saved.")));

            if (id is { } existing)
            {
                // An update: the held entry takes the status its text now carries.
                var at = _held.FindIndex(entry => entry.Id == existing);
                var parsed = EntryTextParser.Parse(rawText);
                _held[at] = _held[at] with { Title = parsed.Title, Status = parsed.Status ?? _held[at].Status };
                Saves.Add((existing, id, rawText, order, sourceInboxId));
                return Task.FromResult(Result.Success(new SaveTaskFromText.Response(_held[at])));
            }

            var created = Guid.NewGuid();
            Saves.Add((created, id, rawText, order, sourceInboxId));
            return Task.FromResult(Result.Success(new SaveTaskFromText.Response(Entry(created, EntryTextParser.Parse(rawText).Title, EntryStatus.Draft))));
        }

        public override Task<Result<bool>> CreateFromTextIfAbsentAsync(Guid id, string rawText, int order, CancellationToken cancellationToken = default)
        {
            if (Refuse) return Task.FromResult(Result.Failure<bool>(Error.Validation("entry.needs_title", "An entry needs a title line before it can be saved.")));
            if (HeldIds.Contains(id) || _held.Exists(entry => entry.Id == id)) return Task.FromResult(Result.Success(false));

            Creates.Add((id, rawText, order));
            return Task.FromResult(Result.Success(true));
        }

        public override Task<Result<ImportPlan.Response>> ImportPlanAsync(string rawText, string? defaultRepo = null, IReadOnlyDictionary<string, string>? repoMatches = null, string? sourceInboxId = null, IReadOnlyDictionary<string, string>? sourceInboxIds = null, bool layOutOnRoadmap = false, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        private static TaskView Entry(Guid id, string title, EntryStatus status) =>
            new(id, title, string.Empty, EntryType.Task, Priority.Medium, status, null, [], 0, 0, 0, []);
    }
}
