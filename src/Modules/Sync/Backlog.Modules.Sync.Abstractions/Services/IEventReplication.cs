using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>What Events did with an event or a series document the knowledge event exchange
/// offered it.</summary>
public enum EventReplicaOutcome
{
    /// <summary>The copy was later than this device's, or this device held none, and it
    /// replaced it whole at the copy's stamp.</summary>
    Taken,

    /// <summary>This device holds the same version or a later one. Nothing was written.</summary>
    NotLater,

    /// <summary>The document does not read as the event or series its envelope names, Events'
    /// own rules refuse it, or this device keeps no events. Nothing was written.</summary>
    Unreadable,
}

/// <summary>What Events did with an <c>event-attachment-request</c> document the task exchange
/// handed it. The exchange retires every answered request but <see cref="UnknownEvent"/> and
/// <see cref="AreaOff"/>, which it holds for a later retry, and <see cref="NotKept"/>, which it
/// leaves on the replica.</summary>
public enum AttachmentRequestOutcome
{
    /// <summary>The event gained the Talk Note Link and was saved.</summary>
    Attached,

    /// <summary>The event already links the note. Nothing was written.</summary>
    AlreadyAttached,

    /// <summary>The request does not name both an event and a note. Nothing was written, and
    /// asking again will not change that.</summary>
    Incomplete,

    /// <summary>This device holds no event by that id yet. Nothing was written; the event may
    /// arrive on its own feed.</summary>
    UnknownEvent,

    /// <summary>This device holds the event removed. Nothing was written, and asking again will
    /// not change that.</summary>
    RemovedEvent,

    /// <summary>The <c>events</c> area is off on this device, or it cannot say it is on. Nothing
    /// was written; the area may be switched on later.</summary>
    AreaOff,

    /// <summary>The document does not read as a request. Nothing was written.</summary>
    Unreadable,

    /// <summary>This head applies no attachment request, so the document stays on the replica
    /// for a desktop that does (local ADR 0085 §11, decision Q3).</summary>
    NotKept,
}

/// <summary>An attachment request's outcome, and the request as Events read it — absent for
/// <see cref="AttachmentRequestOutcome.NotKept"/>, <see cref="AttachmentRequestOutcome.AreaOff"/>
/// and <see cref="AttachmentRequestOutcome.Unreadable"/> — so the exchange can name the event and
/// the note in what it logs.</summary>
public sealed record AttachmentRequestResult(AttachmentRequestOutcome Outcome, EventAttachmentRequestDto? Request = null)
{
    /// <summary>This head applies no attachment request.</summary>
    public static AttachmentRequestResult NotKept { get; } = new(AttachmentRequestOutcome.NotKept);
}

/// <summary>
/// The port the knowledge event exchange reads this device's events and series from and hands
/// other desktops' copies to, and the task exchange hands the phone's attachment requests to
/// (local ADR 0085 §11, ADR 0101 §2 to §3). Events answers it in its adapters: a document is mapped to
/// and from Events' own shapes there, and whether a copy beats the local one, whether a request
/// is applied, and when this device changed something are Events' to say. The exchanges keep the
/// watermarks, the cursor, the per-page winner (<c>KnowledgeEventReplicaMerge.Wins</c>), the
/// held-request retry and the tombstones; they never look inside a document.
/// </summary>
public interface IEventReplication
{
    /// <summary>Raised after an event or a series was saved on this machine — never for a copy
    /// <see cref="OfferAsync"/> took — so the sync loop can push it within seconds. It may
    /// arrive on any thread.</summary>
    event Action? Changed;

    /// <summary>Every event and then every series changed on this device or taken from another
    /// after <paramref name="watermark"/>, each oldest stamp first, as the documents the push
    /// sends.</summary>
    Task<IReadOnlyList<KnowledgeEventChange>> ListChangedSinceAsync(
        DateTimeOffset watermark,
        CancellationToken cancellationToken = default);

    /// <summary>Offers an event or a series document another desktop wrote. Taken whole at its
    /// stamp when that is later than this device's copy, or this device holds none.</summary>
    Task<EventReplicaOutcome> OfferAsync(KnowledgeEventChange change, CancellationToken cancellationToken = default);

    /// <summary>Applies an attachment request document the phone wrote. Answers every request,
    /// never throws for one it cannot apply.</summary>
    Task<AttachmentRequestResult> ApplyAttachmentRequestAsync(TaskChange change, CancellationToken cancellationToken = default);
}
