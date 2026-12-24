using Backlog.Mobile.UI.Events;
using Backlog.Mobile.UI.Notifications;
using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.Goals;
using Backlog.Mobile.UI.Recordings;
using Backlog.Mobile.UI.TalkNotes;
using Backlog.Mobile.UI.Tasks;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>A device store that forgets on dispose. The SQLite store has its own
/// round-trip tests; the screens only need something that keeps what it is given.</summary>
internal sealed class InMemoryDeviceStore : IDeviceStore
{
    private readonly List<OutboxEntry> _outbox = [];
    private CachedInbox? _inbox;

    public InMemoryDeviceStore(CachedInbox? inbox = null) => _inbox = inbox;

    /// <summary>How many more entries the phone's file takes before it is full, or null for no
    /// limit.</summary>
    public int? RoomFor { get; set; }

    public IReadOnlyList<OutboxEntry> ReadOutbox()
    {
        lock (_outbox) return [.. _outbox.OrderBy(entry => entry.CreatedAt)];
    }

    public Task AddAsync(OutboxEntry entry, CancellationToken cancellationToken = default)
    {
        if (RoomFor is 0) throw new IOException("The disk is full.");
        RoomFor--;

        lock (_outbox) _outbox.Add(entry);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(OutboxEntry entry, CancellationToken cancellationToken = default)
    {
        lock (_outbox)
        {
            var index = _outbox.FindIndex(queued => queued.Id == entry.Id);
            if (index >= 0) _outbox[index] = entry;
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        lock (_outbox) _outbox.RemoveAll(entry => entry.Id == id);
        return Task.CompletedTask;
    }

    public CachedInbox? ReadInbox() => _inbox;

    public Task SaveInboxAsync(CachedInbox inbox, CancellationToken cancellationToken = default)
    {
        _inbox = inbox;
        return Task.CompletedTask;
    }
}

internal static class TestOutbox
{
    /// <summary>What <c>AddDeviceOutbox</c> registers, over a store in memory. The
    /// capture kind sends through whichever <see cref="Services.CloudSyncClient"/>
    /// the test registered.</summary>
    public static IServiceCollection AddTestDeviceOutbox(this IServiceCollection services, IDeviceStore? store = null, ITaskViewStore? taskView = null)
    {
        services.AddSingleton(store ?? new InMemoryDeviceStore());
        services.AddSingleton<IOutboxKind, CaptureOutboxKind>();
        services.AddSingleton<IOutboxKind, TaskOutboxKind>();
        services.TryAddSingleton(_ => new TalkNoteFiles(TestFolders.Create()));
        services.AddSingleton<IOutboxKind, TalkNoteOutboxKind>();
        services.AddSingleton<TalkNoteComposer>();
        services.AddSingleton<CaptureDealtWithNotices>();
        services.AddSingleton<IOutboxKind, CaptureEditOutboxKind>();
        services.AddSingleton<IOutboxKind, CaptureWithdrawOutboxKind>();
        services.AddSingleton<CaptureEdits>();
        services.AddSingleton<DeviceOutbox>();
        services.AddSingleton(taskView ?? new InMemoryTaskViewStore());
        services.AddSingleton<TaskViewProjection>();
        services.AddSingleton<TaskEdits>();
        services.AddSingleton<INoteViewStore>(new InMemoryNoteViewStore());
        services.AddSingleton<NoteViewProjection>();
        services.AddSingleton<IOutboxKind, NoteOutboxKind>();
        services.AddSingleton<Backlog.Mobile.UI.Services.NewEntrySave>();
        services.TryAddSingleton(_ => new RecordingFiles(Path.Combine(TestFolders.Create(), "notes", "recordings")));
        services.AddSingleton<RecordingRecovery>();
        services.TryAddSingleton<IGoalsViewStore>(new InMemoryGoalsViewStore());
        services.AddSingleton<GoalsViewProjection>();
        services.AddSingleton<PhoneStandUp>();
        services.AddSingleton<IOutboxKind, ImpedimentEditOutboxKind>();
        services.TryAddSingleton<INotificationViewStore>(new InMemoryNotificationViewStore());
        services.AddSingleton<NotificationViewProjection>();
        services.AddSingleton<IOutboxKind, ReplyOutboxKind>();
        services.TryAddSingleton<IEventViewStore>(new InMemoryEventViewStore());
        services.AddSingleton<EventViewProjection>();
        services.AddSingleton<EventNoteAttachments>();
        services.AddSingleton<IOutboxKind, EventAttachmentRequestOutboxKind>();
        return services;
    }
}
