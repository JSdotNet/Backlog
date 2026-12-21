using Backlog.Modules.Inbox;
using Backlog.Modules.Inbox.Domain;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.UnitTests;

/// <summary>
/// Both repository ports over two dictionaries, the way the real adapter
/// answers both over one file. Shared by every test in this project that goes
/// near a handler, so there is one answer to "what does the store do".
/// <para>
/// It records every save so a test can assert that a refused command wrote
/// nothing — which is half of what "the item is not touched" means.
/// </para>
/// </summary>
internal sealed class InMemoryInboxStore : IInboxItemRepository, IInboxOrganizerRepository
{
    public Dictionary<Guid, InboxItem> Items { get; } = [];

    public Dictionary<Guid, InboxList> Lists { get; } = [];

    public Dictionary<Guid, InboxGroup> Groups { get; } = [];

    /// <summary>Every item save, in order.</summary>
    public List<Guid> ItemWrites { get; } = [];

    /// <summary>The change set current at each item save and delete, in order
    /// (local ADR 0086 §7).</summary>
    public List<ChangeSet?> WriteChangeSets { get; } = [];

    public void Seed(InboxItem item) => Items[item.Id] = item;

    public void Seed(InboxList list) => Lists[list.Id] = list;

    public void Seed(InboxGroup group) => Groups[group.Id] = group;

    /// <summary>Which item save, counted from one, throws instead — the way a
    /// test makes the store fail part way through a batch.</summary>
    public int? FailOnSave { get; set; }

    /// <summary>What that save throws; a full disk unless a test says otherwise.</summary>
    public Exception? SaveFailure { get; set; }

    private int _saves;

    public Task SaveAsync(InboxItem item, CancellationToken cancellationToken = default)
    {
        if (++_saves == FailOnSave) throw SaveFailure ?? new IOException("The disk is full.");

        ItemWrites.Add(item.Id);
        WriteChangeSets.Add(ChangeContext.Current);
        Items[item.Id] = item;

        // As the SQLite store does, so a command's events step drains what the item raised.
        UnitOfWork.Track(item, "inbox-item", item.Id.ToString());
        return Task.CompletedTask;
    }

    /// <summary>How many single-item reads a handler made.</summary>
    public int GetReads { get; private set; }

    /// <summary>How many batch reads a handler made.</summary>
    public int GetManyReads { get; private set; }

    public Task<InboxItem?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        GetReads++;
        return Task.FromResult(Items.GetValueOrDefault(id));
    }

    /// <summary>The items that exist among <paramref name="ids"/>, in the order
    /// asked — one read, the way the real store answers a batch.</summary>
    public Task<IReadOnlyList<InboxItem>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        GetManyReads++;
        return Task.FromResult<IReadOnlyList<InboxItem>>(
            [.. ids.Select(id => Items.GetValueOrDefault(id)).OfType<InboxItem>()]);
    }

    /// <summary>Newest capture first, every status — the order and the scope the
    /// real store promises.</summary>
    public Task<IReadOnlyList<InboxItem>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InboxItem>>([.. Items.Values.OrderByDescending(item => item.CapturedAt)]);

    public Task<IReadOnlyList<InboxItem>> ListPendingReplicaAckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InboxItem>>([.. Items.Values.Where(item => item.ReplicaAckPending)]);

    public Dictionary<Guid, InboxDeletedCapture> DeletedCaptures { get; } = [];

    public Task DeleteAsync(InboxItem item, CancellationToken cancellationToken = default)
    {
        if (!item.Deleted) throw new ArgumentException("Only an item Delete() has run on is removed.", nameof(item));

        WriteChangeSets.Add(ChangeContext.Current);
        Items.Remove(item.Id);
        if (item.ReplicaAckPending)
        {
            DeletedCaptures[item.Id] = new InboxDeletedCapture(item.Id, item.Title, item.CapturedAt, item.UpdatedAt, item.KindSlug);
        }

        if (!item.ReplicaBacked || item.IsNote) Dismissed.Add(item.Id);

        return Task.CompletedTask;
    }

    public HashSet<Guid> Dismissed { get; } = [];

    public Task<bool> WasDismissedAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Dismissed.Contains(id));

    public Task<IReadOnlyList<InboxDeletedCapture>> ListDeletedCapturesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InboxDeletedCapture>>([.. DeletedCaptures.Values.OrderBy(capture => capture.DeletedAt)]);

    public Task<InboxDeletedCapture?> GetDeletedCaptureAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(DeletedCaptures.GetValueOrDefault(id));

    public Task ForgetDeletedCaptureAsync(Guid id, CancellationToken cancellationToken = default)
    {
        DeletedCaptures.Remove(id);
        return Task.CompletedTask;
    }

    public Task RememberDeletedCaptureAsync(InboxDeletedCapture capture, CancellationToken cancellationToken = default)
    {
        DeletedCaptures[capture.Id] = capture;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<InboxList>> ListListsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InboxList>>(
            [.. Lists.Values.OrderBy(list => list.Order).ThenBy(list => list.Name, StringComparer.OrdinalIgnoreCase)]);

    public Task<IReadOnlyList<InboxGroup>> ListGroupsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InboxGroup>>(
            [.. Groups.Values.OrderBy(group => group.Order).ThenBy(group => group.Name, StringComparer.OrdinalIgnoreCase)]);

    public Task SaveListAsync(InboxList list, CancellationToken cancellationToken = default)
    {
        Lists[list.Id] = list;
        return Task.CompletedTask;
    }

    public Task DeleteListAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Lists.Remove(id);
        return Task.CompletedTask;
    }

    public Task SaveGroupAsync(InboxGroup group, CancellationToken cancellationToken = default)
    {
        Groups[group.Id] = group;
        return Task.CompletedTask;
    }

    public Task DeleteGroupAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Groups.Remove(id);
        return Task.CompletedTask;
    }
}
