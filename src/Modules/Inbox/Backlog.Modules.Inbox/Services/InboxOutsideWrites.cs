using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;

namespace Backlog.Modules.Inbox.Services;

/// <summary>
/// The one <see cref="IInboxOutsideWrites"/>: the write through <see cref="IInboxItems"/>, then
/// <see cref="IInboxChangeSignal.Raise"/> once it succeeded — the module raising its own signal after the save, as
/// Work's <c>ImpedimentChanges</c> does, and never a storage adapter or a tool.
/// </summary>
public sealed class InboxOutsideWrites(IInboxItems inbox, IInboxChangeSignal changes) : IInboxOutsideWrites
{
    private readonly IInboxItems _inbox = inbox ?? throw new ArgumentNullException(nameof(inbox));
    private readonly IInboxChangeSignal _changes = changes ?? throw new ArgumentNullException(nameof(changes));

    public async Task<Result<InboxItemDto>> CaptureAsync(
        string title,
        string? notes = null,
        string channel = InboxEnumMap.ManualChannel,
        string? sourceUrl = null,
        CancellationToken cancellationToken = default)
    {
        var captured = await _inbox.CaptureAsync(title, notes, channel, sourceUrl, cancellationToken).ConfigureAwait(false);
        if (captured is Ok<InboxItemDto>) _changes.Raise();
        return captured;
    }

    public async Task<Result> ArchiveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var archived = await _inbox.ArchiveAsync(id, cancellationToken).ConfigureAwait(false);
        if (archived is not Failure) _changes.Raise();
        return archived;
    }
}
