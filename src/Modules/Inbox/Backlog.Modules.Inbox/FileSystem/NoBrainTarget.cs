using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.FileSystem;

/// <summary>The target of a host composed without a Brain: every route is
/// refused in words, and nothing is written.</summary>
internal sealed class NoBrainTarget : IInboxBrainTarget
{
    public Task<Result<InboxBrainNoteWrittenDto>> WriteNoteAsync(InboxBrainNoteRequestDto request, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<InboxBrainNoteWrittenDto>(InboxErrors.BrainUnavailable(InboxErrors.NoBrainHere)));

    public string? UnavailableReason => InboxErrors.NoBrainHere;
}
