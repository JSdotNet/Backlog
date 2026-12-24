using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Brain;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Brain.Extensions;
using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Events;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Extensions;
using Backlog.Modules.Events.Services;
using Backlog.Modules.Events.Storage;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Extensions;
using Backlog.Modules.Inbox.FileSystem;
using Backlog.Modules.Inbox.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.SharedKernel.Handlers;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A harvested event's Talk note over a Brain folder that cannot be written for a while, sent through
/// the registered handlers of Events, the Inbox and the Brain over one <c>backlog.db</c>.
/// </summary>
/// <remarks>Invariant: .devbook/domain/events/domain.invariants.md#invariant-a-talk-note-leaves-the-inbox-only-once-its-brain-link-is-saved</remarks>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class HarvestTalkNoteRetryTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("harvest-talk-note-retry");
    private readonly PauselessClock _clock = new(Now);
    private readonly RecordingLogger<HarvestTaskPolicy> _log = new();
    private readonly ServiceProvider _provider;

    public HarvestTalkNoteRetryTests()
    {
        Directory.CreateDirectory(Brain);

        _provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton<ILogger<HarvestTaskPolicy>>(_log)
            .AddEventsSqlite(_ => _temp.Path)
            .AddInboxSqlite(_ => _temp.Path)
            .AddWorkSqlite(_ => _temp.Path)
            .AddSqlite(_ => _temp.Path)
            .AddSingleton<IInboxAttachmentFiles>(new WorkspaceInboxAttachmentFiles(() => _temp.Combine("_attachments")))
            .AddSingleton<IRepositoryDirectory, NoRepositories>()
            .AddTasksModule()
            .AddInboxModule()
            .AddEventsModule()
            .AddSingleton<IBrainNoteWriter>(new BrainNoteWriter(new BrainFolderSource(() => Brain)))
            .AddBrainUseCases()
            .AddScoped<IEventTalkNotes>(sp => new EventsTalkNotes(
                sp.GetRequiredService<IQueryHandler<GetInbox.Query, InboxSnapshotDto>>(),
                sp.GetRequiredService<ICommandHandler<WriteNote.Command, BrainNoteWrite>>(),
                sp.GetRequiredService<ICommandHandler<ArchiveItem.Command, Result>>()))
            .AddEventsAdapters()
            .BuildServiceProvider();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Brain => _temp.Combine("Brain");

    /// <summary>The Brain's inbox folder; while a file holds its name, no note can be written into it.</summary>
    private string BrainInbox => Path.Combine(Brain, "_inbox");

    [Fact]
    public async Task A_talk_note_whose_write_fails_twice_is_still_filed_linked_and_archived()
    {
        var (eventId, noteId) = await AttendedWithATalkNoteAsync();
        await File.WriteAllTextAsync(BrainInbox, "in the way", Token);
        _clock.OnPause = pauses => { if (pauses == 2) File.Delete(BrainInbox); };

        await HarvestAsync(eventId);

        Assert.Equal((NoteLinkKind.Brain, "_inbox/keynote-aspire.md"), await LinkAsync(eventId));
        Assert.Equal(["keynote-aspire.md"], Directory.EnumerateFiles(BrainInbox).Select(Path.GetFileName));
        Assert.Equal(InboxStatus.Archived, await StatusAsync(noteId));
        Assert.Equal([TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200)], _clock.Pauses);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task A_talk_note_that_cannot_be_written_stays_in_the_inbox_unlinked_and_is_logged_once()
    {
        var (eventId, noteId) = await AttendedWithATalkNoteAsync();
        await File.WriteAllTextAsync(BrainInbox, "in the way", Token);

        await HarvestAsync(eventId);

        Assert.Equal((NoteLinkKind.Talk, noteId.ToString("D")), await LinkAsync(eventId));
        Assert.Equal(InboxStatus.Unprocessed, await StatusAsync(noteId));
        Assert.Equal([TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200)], _clock.Pauses);
        Assert.Contains(noteId.ToString("D"), Assert.Single(_log.Warnings), StringComparison.Ordinal);
        Assert.Single(_log.Entries);
    }

    public void Dispose()
    {
        _provider.Dispose();
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    /// <summary>An Attended event linking an open Inbox note taken on the phone.</summary>
    private async Task<(Guid EventId, Guid NoteId)> AttendedWithATalkNoteAsync()
    {
        var noteId = Guid.CreateVersion7();
        await using var scope = _provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IInboxIntake>().ReceiveAsync(
            new InboxCaptureDto(noteId, "Keynote Aspire", "mobile", Now, Now, null, BodyMd: "Dashboards first.", Kind: "note"), Token);

        var attended = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.CreateVersion7(), "Techorama Belgium").Value).Value;
        Assert.IsType<Ok>(attended.MoveTo(KnowledgeEventState.Attended).Value);
        Assert.IsType<Ok>(attended.LinkNote(NoteLink.Create(NoteLinkKind.Talk, noteId.ToString("D"), "Keynote Aspire")).Value);
        await Events.SaveAsync(attended, Token);
        return (attended.Id, noteId);
    }

    private IKnowledgeEventRepository Events => _provider.GetRequiredService<IKnowledgeEventRepository>();

    private async Task HarvestAsync(Guid eventId)
    {
        await using var scope = _provider.CreateAsyncScope();
        var moved = await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<MoveKnowledgeEvent.Command, Result<KnowledgeEventDto>>>()
            .Handle(new MoveKnowledgeEvent.Command(eventId, KnowledgeEventState.Harvested), Token);

        Assert.Equal(KnowledgeEventState.Harvested, Assert.IsType<Ok<KnowledgeEventDto>>(moved.Value).Value.State);
    }

    private async Task<(NoteLinkKind Kind, string Reference)> LinkAsync(Guid eventId)
    {
        var link = Assert.Single((await Events.GetAsync(eventId, Token))!.Notes);
        return (link.Kind, link.Reference);
    }

    private async Task<InboxStatus> StatusAsync(Guid noteId)
    {
        await using var scope = _provider.CreateAsyncScope();
        var inbox = await scope.ServiceProvider.GetRequiredService<IQueryHandler<GetInbox.Query, InboxSnapshotDto>>().Handle(new GetInbox.Query(), Token);
        return inbox.Items.Single(item => item.Id == noteId).Status;
    }

    /// <summary>A clock whose timers are due at once, recording how long each was asked to wait.</summary>
    private sealed class PauselessClock(DateTimeOffset now) : FakeTimeProvider(now)
    {
        public List<TimeSpan> Pauses { get; } = [];

        /// <summary>Asked at the start of each pause, with how many there have been.</summary>
        public Action<int>? OnPause { get; set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Pauses.Add(dueTime);
            OnPause?.Invoke(Pauses.Count);
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    private sealed class NoRepositories : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories => [];

        public TasksRepositoryRef? Resolve(string name) => null;

        public Result<TasksRepositoryRef> Register(string name) => throw new NotSupportedException();
    }
}
