using Backlog.Modules.Inbox.Abstractions;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Inbox.DomainModels.Rules;

/// <summary>A lifecycle step an <see cref="InboxItem"/> is asked to take, as
/// <see cref="InboxItemRules.StatusLifecycle"/> judges it.</summary>
public enum InboxMove
{
    /// <summary>Routed to Tasks, the Brain or Events, or linked to a task.</summary>
    Route,

    /// <summary>Put aside, or given a new review date.</summary>
    Defer,

    /// <summary>A deferred item back in the queue.</summary>
    Resurface,

    /// <summary>Dismissed, plain or as a duplicate.</summary>
    Archive,

    /// <summary>An archive taken back.</summary>
    Restore,

    /// <summary>A route taken back.</summary>
    ReturnFromBacklog,
}

/// <summary>
/// The rules the <see cref="InboxItem"/> enforces, one per invariant of
/// <c>.devbook/domain/inbox/domain.invariants.md</c> that the aggregate holds (local ADR 0079).
/// Each id is the chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves it; the rules an
/// attachment, the capture intake and Classification hold are declared on those types.
/// </summary>
public static class InboxItemRules
{
    /// <summary>
    /// A lifecycle step moves only along the lifecycle <c>domain.md</c> draws: an open item —
    /// unprocessed, deferred, or triaged with no routing target — is routed, deferred or
    /// archived; only a deferred one resurfaces; only an archived one is restored, and only a
    /// routed one returned.
    /// </summary>
    public static readonly Guard<(InboxStatus Status, bool Routed, InboxMove Move)> StatusLifecycle =
        Rule.Guard<(InboxStatus Status, bool Routed, InboxMove Move)>(
            "inbox.item.status-lifecycle",
            step => IsAllowed(step.Status, step.Routed, step.Move),
            step => $"An item that is {(step.Routed ? "routed" : step.Status.ToString().ToLowerInvariant())} cannot be {Participle(step.Move)}.");

    /// <summary>A routing decision records exactly one target: an item already routed is not routed again.</summary>
    public static readonly Guard<bool> RoutedOnce = Rule.Guard<bool>(
        "inbox.item.routed-once",
        routed => !routed,
        "This item is already routed, and an item is routed exactly once.");

    /// <summary>A routed item is never archived: routing is the terminal outcome of triage.</summary>
    public static readonly Guard<bool> RoutedItemNeverArchived = Rule.Guard<bool>(
        "inbox.item.routed-item-never-archived",
        routed => !routed,
        "This item is routed, and a routed item is never archived.");

    /// <summary>An archived item is never routed.</summary>
    public static readonly Guard<InboxStatus> ArchivedItemNeverRouted = Rule.Guard<InboxStatus>(
        "inbox.item.archived-item-never-routed",
        status => status is not InboxStatus.Archived,
        "This item is archived, and an archived item is never routed.");

    /// <summary>Deleting a replica-backed item while it is open leaves its acknowledgement owed to the phone.</summary>
    public static readonly Effect DeleteKeepsOwedAcknowledgement = Rule.Effect("inbox.item.delete-keeps-owed-acknowledgement");

    /// <summary>
    /// The phone's later wording reaches only an open, replica-backed capture, and only when its
    /// stamp is after the copy held.
    /// </summary>
    public static readonly Guard<(bool ReplicaBacked, bool Open, bool Later)> CaptureEditNeedsAnOpenReplica =
        Rule.Guard<(bool ReplicaBacked, bool Open, bool Later)>(
            "inbox.item.capture-edit-needs-an-open-replica",
            edit => edit.ReplicaBacked && edit.Open && edit.Later,
            "Only an open capture from the phone takes a later wording.");

    /// <summary>Restoring an item or returning it from the backlog stamps <c>restored_at</c>.</summary>
    public static readonly Effect ReopeningRecordsWhen = Rule.Effect("inbox.item.reopening-records-when");

    /// <summary>
    /// A tombstone stamped at or before the item's reopening leaves it open: the guard allows a
    /// tombstone to close the item only when it is stamped after <c>restored_at</c>, or the item
    /// was never reopened.
    /// </summary>
    public static readonly Guard<(DateTimeOffset? RestoredAt, DateTimeOffset WithdrawnAt)> ReopenedItemOutlastsItsTombstone =
        Rule.Guard<(DateTimeOffset? RestoredAt, DateTimeOffset WithdrawnAt)>(
            "inbox.item.reopened-item-outlasts-its-tombstone",
            tombstone => tombstone.RestoredAt is not { } restored || tombstone.WithdrawnAt > restored,
            "The tombstone is stamped at or before the item was reopened.");

    /// <summary>A deferred item whose review date is reached resurfaces as unprocessed.</summary>
    public static readonly Effect DueDeferralResurfaces = Rule.Effect("inbox.item.due-deferral-resurfaces");

    /// <summary>Deferring sets the review date, so deferring a deferred item changes it.</summary>
    public static readonly Effect DeferralSetsReviewDate = Rule.Effect("inbox.item.deferral-sets-review-date");

    /// <summary>A kind this build does not know keeps its own word.</summary>
    public static readonly Effect UnknownKindKeepsItsWord = Rule.Effect("inbox.item.unknown-kind-keeps-its-word");

    /// <summary>A person is never a tag: a bare name that starts with <c>@</c> is refused.</summary>
    public static readonly Guard<string> PersonIsNeverATag = Rule.Guard<string>(
        "inbox.item.person-is-never-a-tag",
        bare => !bare.StartsWith('@'),
        bare => $"'{bare}' names a person, and a person is not a tag.");

    /// <summary>Tags are stored bare, without <c>#</c>, and de-duplicated by canonical name.</summary>
    public static readonly Effect TagsAreBareAndDistinct = Rule.Effect("inbox.item.tags-are-bare-and-distinct");

    /// <summary>Assigned repositories are distinct without regard to case.</summary>
    public static readonly Effect RepositoriesAreDistinct = Rule.Effect("inbox.item.repositories-are-distinct");

    /// <summary>Filing is not triage: the list changes in any state, archived included.</summary>
    public static readonly Effect FilingIsNotTriage = Rule.Effect("inbox.item.filing-is-not-triage");

    /// <summary>An item's attachments are distinct by id: a file the item holds is not recorded again.</summary>
    public static readonly Guard<(IReadOnlyList<InboxAttachment> Held, Guid Id)> FileHeldOnce =
        Rule.Guard<(IReadOnlyList<InboxAttachment> Held, Guid Id)>(
            "inbox.item.file-held-once",
            file => !file.Held.Any(held => held.Id == file.Id),
            file => $"The item already holds the file {file.Id}.");

    /// <summary>
    /// Recording a file the item holds leaves it as it was: a held file is replaced only by
    /// one equal to it, which changes nothing, so a replay never resets a downloaded file.
    /// </summary>
    public static readonly Guard<(InboxAttachment Held, InboxAttachment Named)> RecordingAgainKeepsTheFile =
        Rule.Guard<(InboxAttachment Held, InboxAttachment Named)>(
            "inbox.item.recording-again-keeps-the-file",
            file => file.Held == file.Named,
            file => $"The file {file.Held.Id} is already recorded, and recording it again changes nothing about it.");

    /// <summary>A file is on this machine or it is not: a download clears the last error, and a failure the local copy.</summary>
    public static readonly Effect FileIsHereOrNot = Rule.Effect("inbox.item.file-is-here-or-not");

    /// <summary>
    /// Each file has one name in the item's folder: a name an earlier file already took is
    /// not taken again, so the later file gets its id's first eight characters.
    /// </summary>
    public static readonly Guard<(IReadOnlyList<string> Earlier, string Name)> FileNameIsUniqueInItsFolder =
        Rule.Guard<(IReadOnlyList<string> Earlier, string Name)>(
            "inbox.item.file-name-is-unique-in-its-folder",
            file => !file.Earlier.Contains(file.Name, StringComparer.OrdinalIgnoreCase),
            file => $"An earlier file on the item is already named {file.Name}.");

    /// <summary>An item archived as a duplicate records what it duplicates, and whether that is a task.</summary>
    public static readonly Effect DuplicateNamesWhatItDuplicates = Rule.Effect("inbox.item.duplicate-names-what-it-duplicates");

    /// <summary>A turned-down suggestion is recorded once, by its key in lower case.</summary>
    public static readonly Guard<(IReadOnlyList<string> Held, string Key)> SuggestionTurnedDownOnce =
        Rule.Guard<(IReadOnlyList<string> Held, string Key)>(
            "inbox.item.suggestion-turned-down-once",
            refusal => !refusal.Held.Contains(refusal.Key, StringComparer.Ordinal),
            refusal => $"The suggestion {refusal.Key} is already turned down.");

    private static bool IsAllowed(InboxStatus status, bool routed, InboxMove move) => move switch
    {
        InboxMove.Route or InboxMove.Defer or InboxMove.Archive =>
            !routed && status is InboxStatus.Unprocessed or InboxStatus.Triaged or InboxStatus.Deferred,
        InboxMove.Resurface => !routed && status is InboxStatus.Deferred,
        InboxMove.Restore => !routed && status is InboxStatus.Archived,
        InboxMove.ReturnFromBacklog => routed,
        _ => false,
    };

    private static string Participle(InboxMove move) => move switch
    {
        InboxMove.Route => "routed",
        InboxMove.Defer => "deferred",
        InboxMove.Resurface => "resurfaced",
        InboxMove.Archive => "archived",
        InboxMove.Restore => "restored",
        InboxMove.ReturnFromBacklog => "returned from the backlog",
        _ => move.ToString(),
    };
}
