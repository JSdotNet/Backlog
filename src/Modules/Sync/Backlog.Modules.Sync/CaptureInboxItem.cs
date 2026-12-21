using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync;

/// <summary>The <c>CaptureInboxItem</c> use case: its command, its response, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class CaptureInboxItem
{
    /// <summary>A thought pushed at the sync service from wherever the person was —
    /// the phone, the editor extension — to be picked up on the desktop
    /// later. Everything after <paramref name="Source"/> is optional: a
    /// <paramref name="Id"/> the client minted, so a retry is recognised; the notes
    /// beneath the title; tags; a person, with or without its <c>@</c>; and when
    /// the device made it. The endpoint has bounded all of them before this is
    /// built.</summary>
    public sealed record Command(
        OwnerScope Scope,
        string Title,
        string Source,
        Guid? Id = null,
        string? BodyMd = null,
        IReadOnlyList<string>? Tags = null,
        string? Person = null,
        IReadOnlyList<AttachmentMetadata>? Attachments = null,
        DateTimeOffset? CapturedAt = null);

    /// <summary>The capture the caller now has, and whether this call is what
    /// wrote it. <see cref="Created"/> is false for a retry that found its own
    /// capture already stored — the endpoint answers that 200 rather than 201.</summary>
    public sealed record Response(InboxItem Item, bool Created);

    /// <summary>
    /// Writes the capture as a task-shaped document of the <see cref="CaptureType"/> kind, so the
    /// desktop pulls it through the task feed. A client id this owner already stored as a capture is
    /// answered as it stands; one stored as anything else is a conflict. Every attachment named must
    /// already be stored, or the whole capture is refused naming the ids. <c>CapturedAt</c> becomes
    /// the creation stamp, or the arrival time without one; the change stamp is the service's clock.
    /// </summary>
    /// <remarks>Decision: local ADR 0087 §7</remarks>
    /// <remarks>Rule: .devbook/domain/inbox/domain.invariants.md#invariant-a-resent-capture-is-the-same-capture</remarks>
    public sealed class Handler(ITaskReplica replica, IAttachmentStore attachments, TimeProvider clock)
        : ICommandHandler<Command, Result<Response>>
    {
        /// <summary>The document kind of a capture. Not a task type: the desktop's
        /// Tasks vocabulary has no member for it, on purpose (see the class remarks).
        /// The same literal is read in <c>InMemoryTaskReplica</c>, in
        /// <c>CosmosTaskReplica</c>, in <c>TaskChangePrecedence</c>, and in the
        /// desktop's <c>TaskFeedMerge</c>.</summary>
        internal const string CaptureType = "capture";

        /// <summary>Unreviewed. The desktop is what promotes it once a person has
        /// looked at it.</summary>
        private const string DraftStatus = "draft";

        /// <summary>No priority was expressed, and the local store has no token for
        /// "unset" — medium is the neutral one.</summary>
        private const string MediumPriority = "medium";

        /// <summary>
        /// A capture names only attachments already stored for its owner, each with the size and
        /// SHA-256 the capture claims (local ADR 0079; <c>.devbook/domain/capture/domain.invariants.md</c>).
        /// The handler answers a violation with a refusal coded by this rule's id, naming every id
        /// the rule refused; the sync edges publish it as
        /// <see cref="SyncErrorCodes.CaptureAttachmentMissing"/>, the code the clients already read.
        /// </summary>
        public static readonly Guard<(AttachmentMetadata Named, StoredAttachment? Stored)> AttachmentsNamedAreStored =
            Rule.Guard<(AttachmentMetadata Named, StoredAttachment? Stored)>(
                "capture.capture.attachments-named-are-stored",
                pair => pair.Stored is { } stored
                    && stored.SizeBytes == pair.Named.SizeBytes
                    && string.Equals(stored.Sha256, pair.Named.Sha256, StringComparison.OrdinalIgnoreCase),
                pair => $"Attachment {pair.Named.Id:D} is not stored with the size and SHA-256 the capture claims.");

        /// <summary>A capture carries its attachments' metadata onto its document, and never their bytes.</summary>
        public static readonly Effect MetadataTravels = Rule.Effect("capture.capture.metadata-travels-bytes-do-not");

        /// <summary>
        /// A capture sent again with the same client id is the same capture
        /// (<c>.devbook/domain/inbox/domain.invariants.md</c>, local ADR 0079): the capture stored
        /// under that id for this owner, live or acknowledged, is answered as it stands and nothing is
        /// written, so a retry never restamps it and never brings an acknowledged one back.
        /// </summary>
        public static readonly Effect ResentCaptureIsTheSameCapture = Rule.Effect("inbox.item.resent-capture-is-the-same-capture");

        public async Task<Result<Response>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (command.Id is { } requested
                && await replica.Find(command.Scope.OwnerId, requested, cancellationToken) is { } stored)
            {
                if (!string.Equals(stored.Change.Task.Type, CaptureType, StringComparison.Ordinal))
                {
                    return Result.Failure<Response>(Error.Conflict(
                        SyncErrorCodes.CaptureIdTaken,
                        "That id already names a task, not a capture."));
                }

                var answered = ResentCaptureIsTheSameCapture.Apply(
                    (Response?)null,
                    stored.Change,
                    static (_, change) => new Response(ListInbox.Handler.Project(change), Created: false));

                if (answered is { } same) return same;
            }

            var named = command.Attachments is { Count: > 0 } list ? list : null;

            if (named is not null && await NotUploaded(command.Scope.OwnerId, named, cancellationToken) is { Count: > 0 } missing)
            {
                return Result.Failure<Response>(Error.Validation(
                    AttachmentsNamedAreStored.Id,
                    $"Upload these attachments before the capture that names them, with the size and SHA-256 it claims: {string.Join(", ", missing)}."));
            }

            var now = clock.GetUtcNow();
            var id = command.Id ?? Guid.CreateVersion7();

            // The document holds AttachmentMetadata only, which has no field for a byte.
            var carried = MetadataTravels.Apply<IReadOnlyList<AttachmentMetadata>?, IReadOnlyList<AttachmentMetadata>?>(
                null, named, static (_, metadata) => metadata);

            var change = new TaskChange(
                id,
                now,
                DeletedAt: null,
                new TaskPayload(
                    command.Title,
                    ContentMd: command.BodyMd ?? string.Empty,
                    CaptureType,
                    DraftStatus,
                    MediumPriority,
                    Order: 0,
                    Area: null,
                    command.CapturedAt ?? now,
                    // Where it was captured — the phone, the editor — which the
                    // desktop files the item under as its channel.
                    command.Source,
                    RecurrenceSourceId: null,
                    DueOn: null,
                    RemindAt: null,
                    Recurrence: null,
                    InMyDayOn: null,
                    View: null,
                    Effort: null,
                    ImportPlanId: null,
                    ImportItemId: null,
                    AttachmentPath: null,
                    Tags: DocumentTags(command.Tags, command.Person),
                    RepoIds: [],
                    DependsOn: [],
                    SubItems: [],
                    UsageEvents: [],
                    ProjectionRefs: [],
                    Attachments: carried));

            await replica.Upsert(command.Scope, [change], cancellationToken);

            return new Response(ListInbox.Handler.Project(change), Created: true);
        }

        /// <summary>The ids of the named attachments this owner has not stored as
        /// claimed — absent, or held with a different size or digest.</summary>
        private async Task<List<Guid>> NotUploaded(
            OwnerId owner,
            IReadOnlyList<AttachmentMetadata> named,
            CancellationToken cancellationToken)
        {
            var missing = new List<Guid>();

            foreach (var attachment in named)
            {
                var stored = await attachments.Find(owner, attachment.Id, cancellationToken);

                if (!AttachmentsNamedAreStored.Check((attachment, stored)))
                {
                    missing.Add(attachment.Id);
                }
            }

            return missing;
        }

        /// <summary>The tags as sent, trimmed, followed by the person as one
        /// <c>@name</c> tag. Not de-duplicated or stripped of their <c>#</c>: that is
        /// the desktop's rule to apply (<c>InboxItem.SetTags</c>), and the service
        /// interprets no more of a task than it has to.</summary>
        private static IReadOnlyList<string> DocumentTags(IReadOnlyList<string>? tags, string? person)
        {
            var written = new List<string>();

            foreach (var tag in tags ?? []) written.Add(tag.Trim());

            // A bare "@" or a blank is no person at all, and is dropped rather than
            // written as a sigil with nobody behind it.
            var name = (person ?? string.Empty).Trim().TrimStart('@');
            if (name.Length > 0) written.Add("@" + name);

            return written;
        }
    }
}
