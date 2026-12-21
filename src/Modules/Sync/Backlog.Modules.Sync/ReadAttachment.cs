using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>ReadAttachment</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class ReadAttachment
{
    /// <summary>A device fetches one attachment — the desktop taking a capture's
    /// files into its Inbox.</summary>
    public sealed record Query(OwnerScope Scope, Guid Id);

    /// <summary>
    /// Opens the caller's attachment for streaming. Another owner's attachment is
    /// not found rather than forbidden: the store is asked under the caller's own
    /// owner, so there is no read here that could reach it, and "forbidden" would
    /// confirm the id exists.
    /// </summary>
    public sealed class Handler(IAttachmentStore store)
        : IQueryHandler<Query, Result<AttachmentContent>>
    {
        public async Task<Result<AttachmentContent>> Handle(
            Query query,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            return await store.Open(query.Scope.OwnerId, query.Id, cancellationToken) is { } content
                ? content
                : Result.Failure<AttachmentContent>(Error.NotFound(
                    SyncErrorCodes.AttachmentNotFound,
                    "No attachment with that id is stored for this owner."));
        }
    }
}
