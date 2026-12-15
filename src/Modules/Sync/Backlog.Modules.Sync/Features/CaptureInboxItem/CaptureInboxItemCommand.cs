using System.Runtime.CompilerServices;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features.ListInbox;
using Backlog.Modules.Sync.Ports;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.Features.CaptureInboxItem;

/// <summary>A thought pushed at the sync service from wherever the person was —
/// the phone, the editor extension — to be picked up on the desktop
/// later. Everything after <paramref name="Source"/> is optional: a
/// <paramref name="Id"/> the client minted, so a retry is recognised; the notes
/// beneath the title; tags; a person, with or without its <c>@</c>; and when
/// the device made it. The endpoint has bounded all of them before this is
/// built.</summary>
public sealed record CaptureInboxItemCommand(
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
public sealed record CaptureOutcome(InboxItem Item, bool Created);

/// <summary>
/// Writes the capture as a task-shaped document with its own kind token, so
/// the desktop pulls it through the same feed as everything else and no second
/// sync path exists for captures.
/// <para>
/// The three tokens below are wire spellings duplicated here as constants
/// rather than referenced. The Sync module has no reference to
/// Backlog.Modules.Work.Tasks and must not grow one: the replica is a relay between
/// devices, and a service that imported the task domain to name a status would
/// have to be redeployed whenever that domain gained one. What the two sides
/// share is three literals, and a device that reads this document parses them
/// with its own vocabulary.
/// </para>
/// <para>
/// <see cref="CaptureType"/> is the one of the three that is <em>not</em> a
/// task-vocabulary word, and that is the design. It is the document kind the
/// replica's inbox predicate filters on, and the desktop's inbox intake takes
/// a document carrying it before the task merge ever sees it. A desktop build
/// that does not know the inbox has no member for it either, so it skips the
/// document as unreadable and leaves it on the replica — which is exactly what
/// keeps a capture out of that build's task table. The desktop's <em>tasks</em>
/// carry the inbox item's id in <c>SourceInboxId</c> once routed, so that field
/// stopped being able to mean "this is a capture"; the type token is what does.
/// </para>
/// <para>
/// <b>A client id makes the write idempotent.</b> A phone that timed out
/// waiting for its 201 cannot tell a capture that was never stored from one
/// whose answer was lost, so it sends the same id again. Found under this
/// owner as a capture — live, or already acknowledged — it is answered as it
/// stands and nothing is written: re-upserting would restamp it, and a
/// restamped tombstone is a withdrawn capture brought back. Found as anything
/// else it is a conflict, because that id already names one of this owner's
/// tasks and a capture written over it would replace the task on every device.
/// Another owner's document under the same id is invisible here — the lookup
/// starts from the owner — and the partitions keep the two apart.
/// </para>
/// <para>
/// <b>The person travels among the tags as <c>@name</c>.</b> The task shape
/// has no field for a person, and the Sync module adds none: the desktop's
/// intake reads the one tag carrying the sigil as the capture's person and the
/// rest as its tags. The endpoint refuses a tag that reads as a person, so the
/// sigil on the document is only ever this one.
/// </para>
/// <para>
/// <b>Every attachment it names must already be stored</b> (local ADR 0014): a
/// client uploads the files first and posts the capture after. Each is looked up
/// under this owner and must match the size and digest the capture claims;
/// otherwise the whole capture is refused, naming the ids, and nothing is
/// written. So a capture on the replica never names a blob that is not there.
/// What the document carries is the metadata as the capture sent it — the name
/// is the capture's to give — and never a byte of the file.
/// </para>
/// <para>
/// <b>The device's time is the capture's time.</b> A capture that says when it
/// was made carries that as the document's creation stamp, which is what the
/// inbox list and the desktop's intake read as when it was captured; one that
/// does not is stamped on arrival. The change stamp is always the service's
/// own: it orders writes on the replica, and a phone's clock has no say in
/// that.
/// </para>
/// </summary>
public sealed class CaptureInboxItemCommandHandler(ITaskReplica replica, IAttachmentStore attachments, TimeProvider clock)
    : ICommandHandler<CaptureInboxItemCommand, Result<CaptureOutcome>>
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

    public async Task<Result<CaptureOutcome>> Handle(
        CaptureInboxItemCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.Id is { } requested
            && await replica.Find(command.Scope.OwnerId, requested, cancellationToken) is { } stored)
        {
            if (!string.Equals(stored.Change.Task.Type, CaptureType, StringComparison.Ordinal))
            {
                return Result.Failure<CaptureOutcome>(Error.Conflict(
                    SyncErrorCodes.CaptureIdTaken,
                    "That id already names a task, not a capture."));
            }

            var answered = new StrongBox<CaptureOutcome?>();
            ResentCaptureIsTheSameCapture.Apply(
                answered,
                stored.Change,
                static (answer, change) => answer.Value = new CaptureOutcome(ListInboxQueryHandler.Project(change), Created: false));

            if (answered.Value is { } same) return same;
        }

        var named = command.Attachments is { Count: > 0 } list ? list : null;

        if (named is not null && await NotUploaded(command.Scope.OwnerId, named, cancellationToken) is { Count: > 0 } missing)
        {
            return Result.Failure<CaptureOutcome>(Error.Validation(
                AttachmentsNamedAreStored.Id,
                $"Upload these attachments before the capture that names them, with the size and SHA-256 it claims: {string.Join(", ", missing)}."));
        }

        var now = clock.GetUtcNow();
        var id = command.Id ?? Guid.CreateVersion7();

        // The document holds AttachmentMetadata only, which has no field for a byte.
        var carried = new StrongBox<IReadOnlyList<AttachmentMetadata>?>();
        MetadataTravels.Apply(carried, named, static (document, metadata) => document.Value = metadata);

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
                Attachments: carried.Value));

        await replica.Upsert(command.Scope, [change], cancellationToken);

        return new CaptureOutcome(ListInboxQueryHandler.Project(change), Created: true);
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
