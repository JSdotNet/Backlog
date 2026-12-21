using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// The Inbox's writes from outside its pane — an MCP tool, the Brain's journal, an event's Talk note — which the module
/// announces on <see cref="IInboxChangeSignal"/> once each lands, so an open pane reloads (local ADR 0085 §8). Each is
/// <see cref="IInboxItems"/>' own write, with its rules and its refusals; a refused write announces nothing. The pane's own
/// writes go through <see cref="IInboxItems"/> and announce nothing, since the pane already shows them.
/// </summary>
public interface IInboxOutsideWrites
{
    /// <summary><see cref="IInboxItems.CaptureAsync"/>, announced once it lands.</summary>
    Task<Result<InboxItemDto>> CaptureAsync(
        string title,
        string? notes = null,
        string channel = InboxEnumMap.ManualChannel,
        string? sourceUrl = null,
        CancellationToken cancellationToken = default);

    /// <summary><see cref="IInboxItems.ArchiveAsync(Guid, CancellationToken)"/>, announced once it lands.</summary>
    Task<Result> ArchiveAsync(Guid id, CancellationToken cancellationToken = default);
}
