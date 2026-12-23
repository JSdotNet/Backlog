using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync;

/// <summary>The <c>StoreAttachment</c> use case: its command, its response, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class StoreAttachment
{
    /// <summary>A device uploads one file ahead of the capture that will name it.
    /// The endpoint has already checked the declared type against the allowlist,
    /// the declared length against the cap, and the digest's shape; what is left is
    /// the part only reading the bytes can settle.</summary>
    /// <param name="Sha256">The digest the upload declared, lowercase hex.</param>
    /// <param name="MaxBytes">The per-file cap, so a body with no length, or one
    /// that lied about it, is stopped where it passes the cap.</param>
    public sealed record Command(
        OwnerScope Scope,
        Guid Id,
        string ContentType,
        string Sha256,
        Stream Content,
        long MaxBytes);

    /// <summary>What is now stored, and whether this call is what stored it.
    /// <see cref="Created"/> is false for a repeat of an upload already held — the
    /// endpoint answers that 200 rather than 201.</summary>
    public sealed record Response(StoredAttachment Attachment, bool Created);

    /// <summary>
    /// Streams the bytes into the store, and makes them the attachment only once they fit the size cap
    /// and hash to the declared digest. A repeat under the same id and digest is answered as stored before a byte is read; a
    /// different digest under a used id is a conflict rather than an overwrite, because a capture may
    /// already name the first file.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/capture/domain.invariants.md#invariant-stored-bytes-match-their-digest</remarks>
    /// <remarks>Decision: local ADR 0087 §9</remarks>
    public sealed class Handler(IAttachmentStore store)
        : ICommandHandler<Command, Result<Response>>
    {
        /// <summary>
        /// Bytes are committed only when they hash to the digest the upload declared (local ADR
        /// 0079; <c>.devbook/domain/capture/domain.invariants.md</c>). The handler answers a violation
        /// with a refusal coded by this rule's id, which the sync edge publishes as
        /// <see cref="SyncErrorCodes.AttachmentInvalid"/>, the code the clients already read, and
        /// drops the staged bytes uncommitted. The per-file cap is the
        /// <see cref="DigestingStream"/>'s, which stops a body where it passes the cap.
        /// </summary>
        public static readonly Guard<(string Declared, string Actual)> StoredBytesMatchTheirDigest =
            Rule.Guard<(string Declared, string Actual)>(
                "capture.capture.stored-bytes-match-their-digest",
                digests => string.Equals(digests.Actual, digests.Declared, StringComparison.Ordinal),
                digests => $"The body hashes to {digests.Actual}, not the declared {digests.Declared}.");

        public async Task<Result<Response>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var owner = command.Scope.OwnerId;

            if (await store.Find(owner, command.Id, cancellationToken) is { } existing)
            {
                return string.Equals(existing.Sha256, command.Sha256, StringComparison.Ordinal)
                    ? new Response(existing, Created: false)
                    : Result.Failure<Response>(Error.Conflict(
                        SyncErrorCodes.AttachmentConflict,
                        "That id already holds a different file. Upload a new file under a new id."));
            }

            await using var digest = new DigestingStream(command.Content, command.MaxBytes);

            IStagedAttachment staged;
            try
            {
                staged = await store.Stage(owner, command.Id, digest, cancellationToken);
            }
            catch (AttachmentTooLargeException tooLarge)
            {
                return Result.Failure<Response>(TooLarge(tooLarge.MaxBytes));
            }

            var actual = digest.Sha256Hex();

            if (!StoredBytesMatchTheirDigest.Check((command.Sha256, actual)))
            {
                return Result.Failure<Response>(Error.Validation(
                    StoredBytesMatchTheirDigest.Id,
                    $"The body does not hash to the {SyncRoutes.AttachmentSha256Header} the upload declared; nothing was stored."));
            }

            var stored = new StoredAttachment(command.Id, command.ContentType, digest.BytesRead, actual);
            await staged.Commit(stored, cancellationToken);

            return new Response(stored, Created: true);
        }

        /// <summary>The refusal for an upload over the cap, worded the same whether
        /// the host saw the length up front or the stream ran past it.</summary>
        public static Error TooLarge(long maxBytes) => new(
            SyncErrorCodes.AttachmentTooLarge,
            $"An attachment's Content-Length may be at most {maxBytes} bytes; this upload was larger, and nothing was stored.",
            ErrorType.Validation);
    }
}
