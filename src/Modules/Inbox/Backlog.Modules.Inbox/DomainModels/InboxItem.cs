using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.DomainModels.Rules;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Inbox.DomainModels;

/// <summary>
/// Aggregate root of the Inbox bounded context: one captured thought and every
/// decision taken about it since. All mutation of the tags, the repositories,
/// the filing and the lifecycle goes through this root.
/// <para>
/// Two things never change once the item exists: <see cref="CapturedAt"/> and
/// <see cref="SourceUrl"/>. They are what the capture <em>was</em>, and an
/// invariant of the domain (<c>.devbook/domain/inbox/domain.md</c>) rather than a
/// convenience — so they have no setter at all instead of a guarded one.
/// </para>
/// <para>
/// Two things here are not about the capture. <see cref="ReplicaBacked"/> says
/// the id is a replica capture's, and <see cref="ReplicaAckPending"/> says the
/// replica has not yet been told this desktop dealt with it. Both are sync
/// bookkeeping that happens to be cheapest to keep on the item, because the
/// events that set the flag — archive, route — are the item's own; nothing
/// outside the outbox reads either. <see cref="RestoredAt"/> is the third: when
/// the reader took such a decision back, which only the intake reads.
/// </para>
/// <para>
/// Every rule it holds is a named <see cref="InboxItemRules"/> rule (local ADR 0079): a step
/// the rules refuse comes back as an <see cref="Error"/> coded by the rule's id, never as a
/// throw, and the handlers answer it as <c>inbox.item.invalid_transition</c>.
/// </para>
/// </summary>
public sealed class InboxItem : AggregateRoot<Guid>
{
    private readonly List<InboxTag> _tags = [];
    private readonly List<string> _repoIds = [];
    private readonly List<InboxAttachment> _attachments = [];
    private readonly List<string> _dismissedSuggestions = [];

    /// <summary>A thought captured on this machine, or through a channel with no
    /// replica behind it. Born <see cref="InboxStatus.Unprocessed"/> with a fresh
    /// id. <paramref name="bodyMd"/> is whatever was written beneath the title —
    /// the Add dialog's notes — and is empty for a bare one-line capture.</summary>
    public static InboxItem Capture(
        string title,
        InboxSource source,
        string? sourceUrl,
        ContentKind kind,
        DateTimeOffset capturedAt,
        DateTimeOffset receivedAt,
        bool replicaBacked,
        string? bodyMd = null) =>
        new(Guid.CreateVersion7(), title, bodyMd ?? string.Empty, sourceUrl, capturedAt, receivedAt, kind, source, replicaBacked);

    /// <summary>A capture that arrived with an id of its own — pulled from the
    /// replica, or read off a feed. It <em>reuses the capture's id</em>, which
    /// is what makes intake idempotent by primary key: the same document
    /// arriving again is the same row, the desktop's own tombstone echo finds
    /// the item it acknowledged, and a feed read twice adds nothing.
    /// <paramref name="bodyMd"/> is whatever the channel offered beneath the
    /// title, and empty when it offered nothing. <paramref name="replicaBacked"/>
    /// is true for the replica's own captures and false for a feed's: the id
    /// is reused either way, but only the first has a document behind it to
    /// acknowledge.</summary>
    public static InboxItem FromCapture(
        Guid captureId,
        string title,
        InboxSource source,
        string? sourceUrl,
        ContentKind kind,
        DateTimeOffset capturedAt,
        DateTimeOffset receivedAt,
        string? bodyMd = null,
        bool replicaBacked = true) =>
        new(captureId, title, bodyMd ?? string.Empty, sourceUrl, capturedAt, receivedAt, kind, source, replicaBacked);

    /// <summary>Full constructor, also used by storage to rehydrate a persisted
    /// item. Born unprocessed and unstamped beyond <paramref name="receivedAt"/>;
    /// storage restores the rest through the load-only paths
    /// (<see cref="LoadTags"/>, then <see cref="LoadState"/> last) and the
    /// setters whose rules a stored row cannot fail.
    /// <para>
    /// The title is stored as one line: every run of whitespace, line breaks
    /// included, becomes a single space. A capture typed on a phone can carry
    /// a newline, and a title is drawn on one row here and written on one line
    /// when it becomes entry text — where line two is the metadata line, so a
    /// break in the title would put the tokens in the body.
    /// </para></summary>
    public InboxItem(
        Guid id,
        string title,
        string bodyMd,
        string? sourceUrl,
        DateTimeOffset capturedAt,
        DateTimeOffset receivedAt,
        ContentKind kind,
        InboxSource source,
        bool replicaBacked)
        : base(id)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title is required.", nameof(title));
        ArgumentNullException.ThrowIfNull(source);

        Title = Collapse(title);
        BodyMd = bodyMd ?? string.Empty;
        SourceUrl = string.IsNullOrWhiteSpace(sourceUrl) ? null : sourceUrl.Trim();
        CapturedAt = capturedAt;
        ReceivedAt = receivedAt;
        Kind = kind;
        KindSlug = InboxEnumMap.ToWire(kind);
        Source = source;
        ReplicaBacked = replicaBacked;
        Status = InboxStatus.Unprocessed;

        // Born already stamped, for the reason TaskItem is: an item saved with
        // no further mutation would otherwise carry the default 0001-01-01.
        UpdatedAt = receivedAt;
        EditedAt = receivedAt;

        // A note made on this desktop has a phone that has not heard of it yet.
        // One that arrived from the replica is already there.
        NotePushPending = IsNote && !replicaBacked;
    }

    /// <summary>Fixed at capture for every kind but <see cref="ContentKind.Note"/> and <see cref="ContentKind.Meeting"/>,
    /// whose title the person may change with <see cref="EditNote"/> — except that
    /// the phone may reword an open replica capture it still offers
    /// (<see cref="ApplyCaptureEdit"/>).</summary>
    public string Title { get; private set; }

    /// <summary>Fixed at capture for every kind but <see cref="ContentKind.Note"/> and <see cref="ContentKind.Meeting"/>,
    /// as <see cref="Title"/> is, with the same exception.</summary>
    public string BodyMd { get; private set; }

    /// <summary>Invariant: preserved unchanged from capture.</summary>
    public string? SourceUrl { get; }

    /// <summary>Invariant: preserved unchanged from capture. What the phone
    /// said, not when this desktop heard it — that is <see cref="ReceivedAt"/>.</summary>
    public DateTimeOffset CapturedAt { get; }

    public DateTimeOffset ReceivedAt { get; }

    public InboxStatus Status { get; private set; }

    public DateOnly? DeferredUntil { get; private set; }

    public ContentKind Kind { get; private set; }

    /// <summary>The kind's raw token. Equal to <c>InboxEnumMap.ToWire(Kind)</c>
    /// for every kind this build knows; for one it does not, the word the pane
    /// shows instead of "Text".</summary>
    public string KindSlug { get; private set; }

    public InboxSource Source { get; }

    public IReadOnlyList<InboxTag> Tags => _tags;

    public IReadOnlyList<string> RepoIds => _repoIds;

    /// <summary>The files the capture arrived with, in the order they were
    /// recorded. Distinct by id; see <see cref="RecordAttachments"/>.</summary>
    public IReadOnlyList<InboxAttachment> Attachments => _attachments;

    public Guid? ListId { get; private set; }

    /// <summary>The suggestions the reader turned down for this item, by key —
    /// <c>tag:sync</c>, <c>repository:owner/name</c>, <c>destination:tasks</c> —
    /// lower case, each once. Classification leaves out whatever is here, which
    /// is what keeps a rejected suggestion from coming back.</summary>
    public IReadOnlyList<string> DismissedSuggestions => _dismissedSuggestions;

    public RoutingTarget? Routing { get; private set; }

    /// <summary>What an event page capture found — dates, place, the watched page —
    /// or null for an item from any other source. Provenance, like
    /// <see cref="SourceUrl"/>: set when the item is made and never edited
    /// (<c>.devbook/domain/inbox/domain.md#event-facts</c>).</summary>
    public InboxEventFacts? EventFacts { get; private set; }

    /// <summary>True when <see cref="Id"/> is a replica capture id — the item
    /// arrived through sync, and the replica will want to hear what became of it.</summary>
    public bool ReplicaBacked { get; }

    /// <summary>True between this desktop deciding about a replica-backed item
    /// and the tombstone for it being accepted by the replica.</summary>
    public bool ReplicaAckPending { get; private set; }

    /// <summary>
    /// When the reader last took a decision back — <see cref="Restore"/> or
    /// <see cref="ReturnFromBacklog"/> — on the handler's clock, or null for an
    /// item never reopened. Sync bookkeeping, as <see cref="ReplicaAckPending"/>
    /// is: an acknowledgement already sent cannot be called back, and the
    /// replica keeps that tombstone, so a later pull may deliver it here again.
    /// <see cref="IsRestoredSince"/> is how the intake tells that echo from a
    /// dismissal made since. Kept apart from <see cref="UpdatedAt"/>, which
    /// tagging or filing restamps, and which would then hide a phone dismissal
    /// made in between.
    /// </summary>
    public DateTimeOffset? RestoredAt { get; private set; }

    /// <summary>When this item last changed. Restamped by every mutator; not
    /// synced, so the stamp is bookkeeping rather than a tie-break.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>What this item was archived as a duplicate of, or null: another
    /// inbox item, or — when <see cref="DuplicateOfTask"/> — the backlog task it
    /// was merged into. Set only by <see cref="Archive(DateTimeOffset, Guid?, bool)"/>
    /// with something named, and cleared only by <see cref="Restore"/> — the
    /// session undo taking the archive back; otherwise an archived item stays
    /// archived, and so does what it was archived as.</summary>
    public Guid? DuplicateOf { get; private set; }

    /// <summary>Whether <see cref="DuplicateOf"/> names a backlog task rather
    /// than an inbox item — the capture was merged into a task it repeats.
    /// False whenever <see cref="DuplicateOf"/> is null.</summary>
    public bool DuplicateOfTask { get; private set; }

    /// <summary>
    /// When the item's title or body last changed, as the replica orders versions —
    /// the stamp a phone's copy is compared against. For a note it is the note's own
    /// last-write-wins stamp, moved by an edit, a file change, an archive or a
    /// delete: the <c>updated_at</c> a note document carries on the task feed
    /// (<c>.devbook/arc42/06-runtime-view.md#mobile-note-sync</c>). For a replica
    /// capture it is the stamp of the copy last taken, on the service's clock, which
    /// <see cref="ApplyCaptureEdit"/> compares a phone's rewording against.
    /// Kept apart from <see cref="UpdatedAt"/>, which every mutator restamps
    /// (filing, tagging, a file arriving): a stamp moved by such a change would hide
    /// a phone edit made before it, or push a note over the phone's later text. So
    /// no mutator but those named here may move it. Kept on every item; a note's
    /// and a replica capture's are read.
    /// </summary>
    public DateTimeOffset EditedAt { get; private set; }

    /// <summary>A note, a meeting or a journal: the kinds that change after they are
    /// captured and sync both ways with the phone. A meeting is a note in everything but
    /// its kind (<c>.devbook/domain/inbox/domain.md#meeting</c>); a journal is one too,
    /// save that it never waits in the queue (<see cref="IsJournal"/>).</summary>
    public bool IsNote => Kind is ContentKind.Note or ContentKind.Meeting or ContentKind.Journal;

    /// <summary>A day's journal lines from the phone (local ADR 0076 §7): never
    /// triaged and never in the queue, its lines appended to the Brain's day file.</summary>
    public bool IsJournal => Kind is ContentKind.Journal;

    /// <summary>
    /// True between this desktop changing a live note and the replica taking the
    /// change: the note waits to be pushed. A flag on the item, as
    /// <see cref="ReplicaAckPending"/> is, rather than a watermark over
    /// <see cref="EditedAt"/>, because a note's stamp may come from the phone's
    /// clock, and one clock running ahead would hide the other's edits from a
    /// watermark. A note taken in from the phone never sets it, so the desktop
    /// does not echo the phone's own copy back.
    /// </summary>
    public bool NotePushPending { get; private set; }

    /// <summary>"Routed" as <c>flow.md</c> defines it: triaged, with a target.</summary>
    public bool IsRouted => Routing is not null;

    /// <summary>What a list counts: items still waiting for a decision.</summary>
    public bool IsOpen => Status is InboxStatus.Unprocessed or InboxStatus.Deferred;

    // --- Reading the capture ------------------------------------------------

    /// <summary>Records what the capture turned out to be, with the raw slug
    /// beside it. The slug is stored verbatim so an unknown one survives a
    /// round trip through this build unchanged.</summary>
    public Result SetKind(ContentKind kind, string slug)
    {
        Kind = kind;
        KindSlug = InboxEnumMap.ToWire(kind);
        InboxItemRules.UnknownKindKeepsItsWord.Apply(this, slug, static (item, given) =>
        {
            if (!string.IsNullOrWhiteSpace(given)) item.KindSlug = given.Trim();
        });
        Touch();
        return Result.Success();
    }

    /// <summary>Replaces the tags. Names are stored bare and de-duplicated by
    /// canonical name; a name that reads as a person (<c>@bob</c>) is refused,
    /// because a person is a <see cref="Source"/> and putting one among the tags
    /// would draw <c>#@bob</c> on the chip. The check runs on the bare name —
    /// after the <c>#</c> is stripped — so <c>#@bob</c> is caught as the
    /// person it is rather than stored as <c>@bob</c>. A refused person leaves
    /// the tags as they were (<see cref="InboxItemRules.PersonIsNeverATag"/>).</summary>
    public Result SetTags(IEnumerable<InboxTag> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        var given = new List<InboxTag>();

        foreach (var tag in tags)
        {
            var written = (tag.Name ?? string.Empty).Trim();
            var refused = InboxItemRules.PersonIsNeverATag.Enforce(BareTag(written));
            if (refused is Error or Failure) return refused;

            if (BareTag(written).Length == 0) continue;

            given.Add(new InboxTag(written, tag.AutoGenerated));
        }

        InboxItemRules.TagsAreBareAndDistinct.Apply(given, 0, static (held, _) =>
        {
            var bare = held.Select(tag => tag with { Name = BareTag(tag.Name) }).Distinct().ToList();
            held.Clear();
            held.AddRange(bare);
        });

        _tags.Clear();
        _tags.AddRange(given);
        Touch();
        return Result.Success();
    }

    /// <summary>A tag's name without the <c>#</c> it may have been written with.</summary>
    private static string BareTag(string written) => written.TrimStart('#').Trim();

    /// <summary>Replaces the repositories the item will route to. Registry ids,
    /// distinct without regard to case, because the registry compares them that
    /// way and two spellings of one repository would make two entries.</summary>
    public Result SetRepoIds(IEnumerable<string> repoIds)
    {
        ArgumentNullException.ThrowIfNull(repoIds);

        var given = repoIds
            .Select(id => (id ?? string.Empty).Trim())
            .Where(id => id.Length > 0)
            .ToList();

        InboxItemRules.RepositoriesAreDistinct.Apply(given, 0, static (held, _) =>
        {
            var distinct = held.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            held.Clear();
            held.AddRange(distinct);
        });

        _repoIds.Clear();
        _repoIds.AddRange(given);
        Touch();
        return Result.Success();
    }

    /// <summary>
    /// Follows a repository that was renamed on GitHub: an assignment to
    /// <paramref name="oldId"/> becomes one to <paramref name="newId"/>. Answers
    /// whether anything moved, so a caller can count and skip the write when
    /// nothing did.
    /// <para>
    /// The assignment only. <see cref="Routing"/> is the record of where the
    /// item went and is never edited — see <see cref="RoutingTarget"/>. Ids match
    /// the way the registry matches them, without regard to case, and the list is
    /// de-duplicated afterwards as <see cref="SetRepoIds"/> would.
    /// </para>
    /// </summary>
    public bool RenameRepository(string oldId, string newId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(oldId);
        ArgumentException.ThrowIfNullOrWhiteSpace(newId);

        if (!_repoIds.Any(id => string.Equals(id, oldId, StringComparison.OrdinalIgnoreCase))) return false;

        _ = SetRepoIds(_repoIds
            .Select(id => string.Equals(id, oldId, StringComparison.OrdinalIgnoreCase) ? newId : id)
            .ToList());
        return true;
    }

    /// <summary>Files the item in a list, or back in the unfiled inbox. Allowed
    /// in every state, archived included: filing is not triage, and a person
    /// tidying an archive is not reopening anything.</summary>
    public Result MoveToList(Guid? listId)
    {
        InboxItemRules.FilingIsNotTriage.Apply(this, listId, static (item, list) => item.ListId = list);
        Touch();
        return Result.Success();
    }

    // --- Suggestions --------------------------------------------------------

    /// <summary>Records that the reader turned a suggestion down, and answers
    /// whether it was new. Kept by key, not by the suggestion's wording, so the
    /// same tag suggested again for another reason is still the one refused.
    /// Allowed in every state: a refusal is the reader's, whatever became of the
    /// item since.</summary>
    public bool DismissSuggestion(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var normalized = NormalizeSuggestionKey(key);
        if (!InboxItemRules.SuggestionTurnedDownOnce.Check((_dismissedSuggestions, normalized))) return false;

        _dismissedSuggestions.Add(normalized);
        Touch();
        return true;
    }

    /// <summary>Whether the reader turned down the suggestion with this key.</summary>
    public bool IsSuggestionDismissed(string key) =>
        !string.IsNullOrWhiteSpace(key) && _dismissedSuggestions.Contains(NormalizeSuggestionKey(key), StringComparer.Ordinal);

    /// <summary>Restores the refusals a persisted item was written with. No rule
    /// and no stamp, for the reason <see cref="LoadTags"/> gives.</summary>
    public Result LoadDismissedSuggestions(IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        _dismissedSuggestions.Clear();
        _dismissedSuggestions.AddRange(keys
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Select(NormalizeSuggestionKey)
            .Distinct(StringComparer.Ordinal));
        return Result.Success();
    }

    private static string NormalizeSuggestionKey(string key) => key.Trim().ToLowerInvariant();

    // --- Attachments --------------------------------------------------------

    /// <summary>
    /// Records the files a capture names, and answers how many were new.
    /// <para>
    /// By id, and only ever added. A file already on the item is left exactly as
    /// it is — what the capture said about it, and whether this machine has it —
    /// so a replayed page, or the same capture offered twice, records nothing
    /// twice and cannot reset a file that was downloaded back to waiting. The
    /// capture's metadata is what it <em>was</em>, like <see cref="CapturedAt"/>,
    /// and nothing edits it afterwards. Allowed in every state: a file belongs to
    /// the thought however it has since been decided.
    /// </para>
    /// </summary>
    public int RecordAttachments(IEnumerable<InboxAttachment> named)
    {
        ArgumentNullException.ThrowIfNull(named);

        var added = 0;

        foreach (var attachment in named)
        {
            ArgumentNullException.ThrowIfNull(attachment);

            if (InboxItemRules.FileHeldOnce.Check((_attachments, attachment.Id)))
            {
                _attachments.Add(attachment);
                added++;
                continue;
            }

            // Held already: the file stays exactly as it is. The rule allows a
            // replacement only by an equal file, which changes nothing; it is
            // asked so that a held file is never reset by a replay.
            var index = _attachments.FindIndex(existing => existing.Id == attachment.Id);
            if (index >= 0 && InboxItemRules.RecordingAgainKeepsTheFile.Check((_attachments[index], attachment)))
            {
                _attachments[index] = attachment;
            }
        }

        if (added > 0) Touch();

        return added;
    }

    /// <summary>Records that the file is on this machine at
    /// <paramref name="localPath"/>, clearing any earlier failure.</summary>
    public Result MarkAttachmentDownloaded(Guid attachmentId, string localPath, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);

        var index = IndexOfAttachment(attachmentId);
        _attachments[index] = _attachments[index].Downloaded(localPath.Trim(), at);
        InboxItemRules.FileIsHereOrNot.Apply(_attachments, index, static (held, i) => held[i] = held[i].WithoutError());
        Touch(at);
        return Result.Success();
    }

    /// <summary>Records why the file could not be fetched. The file is then not
    /// on this machine — a failure and a local copy never stand together — and
    /// the item is otherwise untouched: a file that did not arrive does not make
    /// the thought any less captured.</summary>
    public Result MarkAttachmentFailed(Guid attachmentId, string error, DateTimeOffset at)
    {
        var reason = string.IsNullOrWhiteSpace(error) ? "The file could not be downloaded." : error.Trim();

        var index = IndexOfAttachment(attachmentId);
        _attachments[index] = _attachments[index].Failed(reason);
        InboxItemRules.FileIsHereOrNot.Apply(_attachments, index, static (held, i) => held[i] = held[i].WithoutLocalCopy());
        Touch(at);
        return Result.Success();
    }

    /// <summary>
    /// The bare file name <paramref name="attachmentId"/> is kept under in the
    /// item's folder: the capture's name with what no file system accepts taken
    /// out, and — when another file on the item would take the same name — the
    /// first eight characters of its id before the extension. The first file
    /// recorded under a name keeps it, so the answer is the same on every call
    /// and a retry writes where the first attempt did.
    /// </summary>
    public string AttachmentFileName(Guid attachmentId)
    {
        var index = IndexOfAttachment(attachmentId);

        var name = SafeFileName(_attachments[index].Name, attachmentId);
        var earlier = _attachments
            .Take(index)
            .Select(file => SafeFileName(file.Name, file.Id))
            .ToList();

        if (InboxItemRules.FileNameIsUniqueInItsFolder.Check((earlier, name))) return name;

        var dot = name.LastIndexOf('.');
        var suffix = "-" + attachmentId.ToString("N")[..8];
        return dot > 0 ? name[..dot] + suffix + name[dot..] : name + suffix;
    }

    /// <summary>Restores the files a persisted item was written with, as they
    /// are. No rule and no stamp, for the reason <see cref="LoadTags"/> gives.</summary>
    public Result LoadAttachments(IEnumerable<InboxAttachment> attachments)
    {
        ArgumentNullException.ThrowIfNull(attachments);

        _attachments.Clear();
        _attachments.AddRange(attachments);
        return Result.Success();
    }

    private int IndexOfAttachment(Guid attachmentId)
    {
        var index = _attachments.FindIndex(attachment => attachment.Id == attachmentId);
        return index < 0 ? throw new ArgumentException("The attachment is not on this item.", nameof(attachmentId)) : index;
    }

    /// <summary>The characters Windows refuses in a file name, which is the
    /// strictest of the file systems a workspace lands on; the same list on every
    /// platform, so one item's folder reads the same wherever it is synced.</summary>
    private static readonly char[] UnsafeFileNameChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    private static string SafeFileName(string name, Guid id)
    {
        var cleaned = new string([.. name.Select(c => char.IsControl(c) || UnsafeFileNameChars.Contains(c) ? '_' : c)])
            .Trim()
            .TrimEnd('.');

        // A name that is nothing but dots or spaces is no name at all.
        return cleaned.Trim('.', ' ', '_').Length == 0 ? id.ToString("N") : cleaned;
    }

    // --- Lifecycle ----------------------------------------------------------

    /// <summary>Puts the item aside until <paramref name="until"/>, or until a
    /// person brings it back when there is no date. From unprocessed,
    /// triaged-but-not-routed, or deferred — deferring a deferred item is how its
    /// review date changes. A routed item has left, and an archived one is closed.</summary>
    public Result Defer(DateOnly? until, DateTimeOffset now)
    {
        var refused = InboxItemRules.StatusLifecycle.Enforce((Status, IsRouted, InboxMove.Defer));
        if (refused is Error or Failure) return refused;

        Status = InboxStatus.Deferred;
        InboxItemRules.DeferralSetsReviewDate.Apply(this, until, static (item, date) => item.DeferredUntil = date);
        Touch(now);
        return Result.Success();
    }

    /// <summary>Whether the item is deferred with a review date that
    /// <paramref name="today"/> has reached. An undated deferral is never due.</summary>
    public bool IsDue(DateOnly today) =>
        Status is InboxStatus.Deferred && DeferredUntil is { } until && until <= today;

    /// <summary>Brings the item back into the queue when its review date has been
    /// reached, and answers whether it did. The rule the resurface sweep applies
    /// to every item; anything not due is left exactly as it was.</summary>
    public bool ResurfaceIfDue(DateOnly today, DateTimeOffset now)
    {
        if (!IsDue(today)) return false;

        InboxItemRules.DueDeferralResurfaces.Apply(this, now, static (item, at) => item.BackToTheQueue(at));
        return Status is InboxStatus.Unprocessed;
    }

    /// <summary>Brings a deferred item back into the queue, whatever its date:
    /// the sweep through <see cref="ResurfaceIfDue"/>, a person through
    /// "Return to inbox".</summary>
    public Result Resurface(DateTimeOffset now)
    {
        var refused = InboxItemRules.StatusLifecycle.Enforce((Status, IsRouted, InboxMove.Resurface));
        if (refused is Error or Failure) return refused;

        BackToTheQueue(now);
        return Result.Success();
    }

    private void BackToTheQueue(DateTimeOffset now)
    {
        Status = InboxStatus.Unprocessed;
        DeferredUntil = null;
        Touch(now);
    }

    /// <summary>
    /// Dismisses the item. From any state but the two terminal ones — routed and
    /// archived. Marks the replica acknowledgement pending when the item came
    /// from one, because the phone is still offering it.
    /// <para>
    /// With <paramref name="duplicateOf"/> it is dismissed as the same capture as
    /// that item, and remembers which (<see cref="DuplicateOf"/>). Two rules on
    /// top of archiving's: an item is never a duplicate of itself, and only an
    /// open item — unprocessed or deferred — is archived as one, because that is
    /// a triage decision and an item already triaged has had its decision. The
    /// item named may be in any state; whether it still exists is the handler's
    /// to check, since the aggregate cannot see another item.
    /// </para>
    /// <para>
    /// With <paramref name="task"/> the id is a backlog task's — the item was
    /// merged into a task it repeats — under the same two rules. The aggregate
    /// cannot see a task either, so whether it exists is the handler's too.
    /// </para>
    /// </summary>
    public Result Archive(DateTimeOffset now, Guid? duplicateOf = null, bool task = false)
    {
        var routed = InboxItemRules.RoutedItemNeverArchived.Enforce(IsRouted);
        if (routed is Error or Failure) return routed;
        var refused = InboxItemRules.StatusLifecycle.Enforce((Status, IsRouted, InboxMove.Archive));
        if (refused is Error or Failure) return refused;

        if (duplicateOf is { } original)
        {
            if (original == Id) throw new ArgumentException("An item cannot be a duplicate of itself.", nameof(duplicateOf));
            if (!IsOpen) return NotOpen("archived as a duplicate");

            InboxItemRules.DuplicateNamesWhatItDuplicates.Apply(this, (Original: original, Task: task), static (item, named) =>
            {
                item.DuplicateOf = named.Original;
                item.DuplicateOfTask = named.Task;
            });
        }

        Status = InboxStatus.Archived;
        DeferredUntil = null;

        // A note owes the phone its tombstone wherever it was made: every note
        // reaches the phone, so archiving any of them is what takes it away.
        if (ReplicaBacked || IsNote) ReplicaAckPending = true;

        if (IsNote)
        {
            // The tombstone replaces whatever live copy went out; the archived
            // note is no longer pushed live.
            EditedAt = NextEdit(now);
            NotePushPending = false;
        }
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// Records that the item became backlog entries. Exactly once: routing is
    /// the terminal outcome of triage (<c>flow.md</c>), and a second routing
    /// would be a second set of entries for one thought with no record of the
    /// first. The status becomes <see cref="InboxStatus.Triaged"/> here rather
    /// than through a separate step, because in this product deciding
    /// <em>is</em> routing.
    /// </summary>
    public Result RouteToBacklog(IReadOnlyList<Guid> taskIds, IReadOnlyList<string> repoIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        ArgumentNullException.ThrowIfNull(repoIds);

        return Route(new RoutingTarget(RoutingDomain.Tasks, [.. repoIds], [.. taskIds], now), now);
    }

    /// <summary>
    /// Whether the item may be routed now, by the rules every route is held to,
    /// changing nothing: a handler asks before it makes the entries, the note
    /// or the event a route records, so a refusal leaves nothing behind.
    /// </summary>
    public Result CanRoute()
    {
        var again = InboxItemRules.RoutedOnce.Enforce(IsRouted);
        if (again is Error or Failure) return again;
        var archived = InboxItemRules.ArchivedItemNeverRouted.Enforce(Status);
        if (archived is Error or Failure) return archived;
        return InboxItemRules.StatusLifecycle.Enforce((Status, IsRouted, InboxMove.Route));
    }

    /// <summary>
    /// The one routing step every route takes: exactly once
    /// (<see cref="InboxItemRules.RoutedOnce"/>), never from an archived item
    /// (<see cref="InboxItemRules.ArchivedItemNeverRouted"/>), and only along the
    /// lifecycle. A note is never acknowledged away
    /// (<c>.devbook/domain/inbox/domain.md#note</c>): routed, it stays on the
    /// phone and keeps syncing, and only archiving or deleting it ends that.
    /// </summary>
    private Result Route(RoutingTarget target, DateTimeOffset now)
    {
        var refused = CanRoute();
        if (refused is Error or Failure) return refused;

        Routing = target;
        Status = InboxStatus.Triaged;
        DeferredUntil = null;

        if (ReplicaBacked && !IsNote) ReplicaAckPending = true;
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// Records that the item became a note in the person's Brain — To Brain
    /// (<c>.devbook/domain/inbox/features.md#route-to-brain</c>). The same terminal
    /// step <see cref="RouteToBacklog"/> is, exactly once and only from an item
    /// not archived, with <see cref="RoutingDomain.Devbook"/> as its domain and no
    /// repository or task: the note is a file in the person's own folder, and the
    /// aggregate keeps no reference into it.
    /// <para>
    /// A note stays on the phone as the Inbox note it was, as a note routed to
    /// Tasks does (ADR 0026 §6): the Brain note it became never rides the task
    /// feed. Any other replica-backed capture is acknowledged away.
    /// </para>
    /// </summary>
    public Result RouteToBrain(DateTimeOffset now) =>
        Route(new RoutingTarget(RoutingDomain.Devbook, [], [], now), now);

    /// <summary>
    /// Records that the item became a Spotted knowledge event — To Event
    /// (<c>.devbook/domain/inbox/features.md#route-to-event</c>). The same terminal
    /// step <see cref="RouteToBrain"/> is, exactly once and only from an item not
    /// archived, with <see cref="RoutingDomain.Events"/> as its domain, the event's
    /// id, and no repository or task.
    /// </summary>
    public Result RouteToEvent(Guid eventId, DateTimeOffset now)
    {
        if (eventId == Guid.Empty) throw new ArgumentException("An event id is required.", nameof(eventId));

        return Route(new RoutingTarget(RoutingDomain.Events, [], [], now, eventId), now);
    }

    /// <summary>
    /// Records that the item is already a task the backlog has — "Link to
    /// task…" — rather than making it one. The same routing a route records,
    /// naming that one task, so the item leaves the queue as decided and says
    /// where it went; nothing is created, and the task is not touched, because
    /// its source is fixed when it is made.
    /// <para>
    /// Only from an open item, as archiving as a duplicate is: linking is a
    /// triage decision. <paramref name="repoIds"/> are the task's repositories,
    /// which is where the work the item became actually lives.
    /// </para>
    /// </summary>
    public Result LinkToTask(Guid taskId, IReadOnlyList<string> repoIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(repoIds);

        if (taskId == Guid.Empty) throw new ArgumentException("A task id is required.", nameof(taskId));
        if (IsRouted || !IsOpen) return NotOpen("linked to a task");

        return RouteToBacklog([taskId], repoIds, now);
    }

    /// <summary>A triage decision asked of an item that is not open — the two
    /// that only an open item may take, linking and archiving as a duplicate,
    /// beside the lifecycle the rules hold.</summary>
    private Error NotOpen(string attempted) =>
        InboxErrors.InvalidTransition($"An item that is {(IsRouted ? "routed" : Status.ToString().ToLowerInvariant())} cannot be {attempted}.");

    // --- Taking a decision back -----------------------------------------------
    //
    // The session undo history's two ways back (interaction-guidelines.md, "Undo
    // and history"). Each returns the item to unprocessed — the state a decision
    // is made from — rather than to whatever it was before, because a decision
    // already cleared the deferral date and the list is the item's own and was
    // never changed by one.

    /// <summary>
    /// Undoes an archive — plain, as a duplicate, or as the merge into a task:
    /// the item is unprocessed again and no longer a duplicate of anything. A
    /// merge's comment is on the task, and the task is not this aggregate's to
    /// change, so it stays.
    /// <para>
    /// An acknowledgement still waiting in the outbox is withdrawn: the capture
    /// is open again and the replica may keep it. One already sent cannot be
    /// called back: the replica keeps the tombstone, and a pull — the next one,
    /// or a full replay of the feed long after — delivers it here again. So the
    /// reopening is stamped (<see cref="RestoredAt"/>), and the intake leaves the
    /// item open for a tombstone stamped at or before it; see
    /// <see cref="IsRestoredSince"/>.
    /// </para>
    /// </summary>
    public Result Restore(DateTimeOffset now)
    {
        var refused = InboxItemRules.StatusLifecycle.Enforce((Status, IsRouted, InboxMove.Restore));
        if (refused is Error or Failure) return refused;

        Status = InboxStatus.Unprocessed;
        DeferredUntil = null;
        DuplicateOf = null;
        DuplicateOfTask = false;
        ReplicaAckPending = false;
        InboxItemRules.ReopeningRecordsWhen.Apply(this, now, static (item, at) => item.RestoredAt = at);

        // An archived note owed the phone its tombstone; restored, it goes back
        // out live, stamped after that tombstone so the replica takes it.
        if (IsNote)
        {
            EditedAt = NextEdit(now);
            NotePushPending = true;
        }
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// Undoes a route or a link: the item no longer names where it went and is
    /// unprocessed again. Whether the entries the route made are deleted is the
    /// handler's to settle with the backlog first — the aggregate cannot see
    /// them. The outbox acknowledgement is withdrawn as <see cref="Restore"/>
    /// withdraws it, and the reopening is stamped for the same reason: the
    /// routed tombstone, once sent, comes back on a later pull.
    /// </summary>
    public Result ReturnFromBacklog(DateTimeOffset now)
    {
        var refused = InboxItemRules.StatusLifecycle.Enforce((Status, IsRouted, InboxMove.ReturnFromBacklog));
        if (refused is Error or Failure) return refused;

        Routing = null;
        Status = InboxStatus.Unprocessed;
        DeferredUntil = null;
        ReplicaAckPending = false;
        InboxItemRules.ReopeningRecordsWhen.Apply(this, now, static (item, at) => item.RestoredAt = at);
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// Whether the reader reopened the item at or after
    /// <paramref name="withdrawnAt"/> — a tombstone stamped then is the decision
    /// the reader took back, not news, and must not close the item again. A
    /// tombstone stamped after the reopening is a dismissal made since, by the
    /// phone or another desktop, and this answers false for it, as it does for
    /// an item never reopened.
    /// <para>
    /// The two stamps come from different clocks when the tombstone is not this
    /// desktop's own: a phone's dismissal carries the stamp it was pushed with.
    /// One stamped at or before the reopening, though made after it, is ignored
    /// here — which only clock skew wider than the gap between the two acts can
    /// produce, and which is accepted rather than an undo that does not hold.
    /// </para>
    /// </summary>
    public bool IsRestoredSince(DateTimeOffset withdrawnAt) =>
        !InboxItemRules.ReopenedItemOutlastsItsTombstone.Check((RestoredAt, withdrawnAt));

    // --- Notes ----------------------------------------------------------------

    /// <summary>
    /// Changes a note's title and body: the reader editing it on the desktop.
    /// Only a <see cref="ContentKind.Note"/> or a <see cref="ContentKind.Meeting"/> changes after it is captured
    /// (<c>.devbook/domain/inbox/domain.md#content-kind</c>), and only while it
    /// still syncs: an archived note has left the phone and is not edited back
    /// onto it. A routed note may be edited, because routing does not end its
    /// syncing. Stamps <see cref="EditedAt"/>, so the edit is pushed to the phone.
    /// </summary>
    public Result EditNote(string title, string? bodyMd, DateTimeOffset now)
    {
        if (!IsNote) return Refused("edited as a note");
        if (Status is InboxStatus.Archived) return Refused("edited");
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Title is required.", nameof(title));

        Title = Collapse(title);
        BodyMd = bodyMd?.Trim() ?? string.Empty;
        EditedAt = NextEdit(now);
        NotePushPending = true;
        Touch(now);
        return Result.Success();
    }

    /// <summary>A step the item's kind or state does not allow, outside the
    /// lifecycle the rules hold: a capture edited as a note, an archived note
    /// edited, an item deleted twice.</summary>
    private Error Refused(string attempted) =>
        InboxErrors.InvalidTransition($"An item that is {Status.ToString().ToLowerInvariant()} cannot be {attempted}.");

    /// <summary>
    /// Writes a meeting recording's transcript onto the note and takes the recording off it,
    /// in one change (local ADR 0049 §5, §6): <paramref name="sectionsMd"/> is appended to
    /// the end of the body unless the body already holds it, and the file is removed from
    /// the note's files when it is still there. Never replaces the body. Answers whether
    /// anything changed; a change is stamped after the copy it replaces and pushed, so the
    /// replica releases the file's blob and the phone drops it.
    /// <para>
    /// The same call repairs a phone edit that dropped the sections or named the file again:
    /// whatever is already as it should be is left alone, so a second call changes nothing.
    /// </para>
    /// </summary>
    public Result<bool> AppendTranscript(Guid attachmentId, string sectionsMd, DateTimeOffset now)
    {
        if (!IsNote) return Refused("given a transcript");
        ArgumentException.ThrowIfNullOrWhiteSpace(sectionsMd);
        if (Status is InboxStatus.Archived) return false;

        var sections = sectionsMd.Trim();
        var changed = false;

        // Compared with line endings set aside: a phone that saved the body with CRLF still
        // holds the sections, and appending them again would write them twice.
        if (!BodyMd.ReplaceLineEndings("\n").Contains(sections.ReplaceLineEndings("\n"), StringComparison.Ordinal))
        {
            BodyMd = BodyMd.Length == 0 ? sections : BodyMd.TrimEnd() + "\n\n" + sections;
            changed = true;
        }

        if (_attachments.RemoveAll(attachment => attachment.Id == attachmentId) > 0) changed = true;

        if (!changed) return false;

        EditedAt = NextEdit(now);
        NotePushPending = true;
        Touch(now);
        return true;
    }

    /// <summary>
    /// Takes the phone's copy of a note, pulled from the replica, when it is the
    /// later one: its stamp after <see cref="EditedAt"/>. Answers whether it
    /// changed anything. The stamp is the note's, not this machine's clock, so
    /// the copy is pushed back under the same stamp and the replica keeps the
    /// one it has. Last write wins by the document's stamp
    /// (<c>.devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md</c>).
    /// </summary>
    public Result<bool> ApplyNote(string title, string? bodyMd, DateTimeOffset editedAt)
    {
        if (!IsNote) return Refused("edited as a note");
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Title is required.", nameof(title));
        if (editedAt <= EditedAt) return false;

        Title = Collapse(title);
        BodyMd = bodyMd?.Trim() ?? string.Empty;
        EditedAt = editedAt;
        Touch();
        return true;
    }

    /// <summary>
    /// Takes the phone's rewording of a capture it still offers, pulled from the
    /// replica, when it is the later copy: its stamp after <see cref="EditedAt"/>.
    /// Answers whether it changed anything: a later copy with the same words —
    /// the service restamped it without a rewording, a retried push, a file added —
    /// changes nothing and answers false, so no edit is reported that the person
    /// never made.
    /// <para>
    /// Only the title and body move. What the capture was —
    /// <see cref="CapturedAt"/>, <see cref="SourceUrl"/> — never changes, and what
    /// this desktop set on the item — kind, tags, list — is the desktop's, so the
    /// phone's copy does not reach it. Only while the item is open and replica
    /// backed: a decided item has had its decision, and its tombstone settles the
    /// phone's copy on the replica; an item with no replica behind it has no phone
    /// that could have edited it. The stamp is the service's, and this desktop
    /// pushes nothing back, so nothing is owed.
    /// </para>
    /// <para>
    /// A note or a meeting is refused: each syncs both ways through <see cref="ApplyNote"/>.
    /// </para>
    /// </summary>
    public Result<bool> ApplyCaptureEdit(string title, string? bodyMd, DateTimeOffset editedAt)
    {
        if (IsNote) return Refused("edited as a capture");
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Title is required.", nameof(title));
        if (!InboxItemRules.CaptureEditNeedsAnOpenReplica.Check((ReplicaBacked, IsOpen, editedAt > EditedAt))) return false;

        var collapsed = Collapse(title);
        var body = bodyMd?.Trim() ?? string.Empty;
        if (collapsed == Title && body == BodyMd) return false;

        Title = collapsed;
        BodyMd = body;
        EditedAt = editedAt;
        Touch();
        return true;
    }

    /// <summary>
    /// The phone edited a note this desktop has already archived. The archive
    /// stands, because a note stops syncing when the desktop archives it, so its
    /// tombstone is owed again, stamped now and so later than the phone's edit.
    /// Otherwise the phone would keep showing the copy it edited.
    /// </summary>
    public Result RestateArchive(DateTimeOffset now)
    {
        if (!IsNote || Status is not InboxStatus.Archived) return Result.Success();

        ReplicaAckPending = true;
        EditedAt = NextEdit(now);
        Touch(now);
        return Result.Success();
    }

    /// <summary>The replica took the note as it was at <paramref name="pushedAt"/>.
    /// Cleared only when nothing changed it since, so an edit made while the push
    /// was in flight still goes out on the next one.</summary>
    public Result MarkNotePushed(DateTimeOffset pushedAt)
    {
        if (EditedAt != pushedAt) return Result.Success();

        NotePushPending = false;
        Touch();
        return Result.Success();
    }

    /// <summary>Stamps an item that arrived from the replica — a note, or a phone
    /// capture — with its document's stamp rather than the moment it landed here:
    /// a note's copy is then pushed back under the stamp the replica already holds,
    /// and a capture's later rewording is compared on the same clock. Called once,
    /// right after <see cref="FromCapture"/>.</summary>
    public Result StampEdited(DateTimeOffset editedAt)
    {
        EditedAt = editedAt;
        return Result.Success();
    }

    /// <summary>The outbox drained: the replica has the tombstone.</summary>
    public Result MarkReplicaAcknowledged()
    {
        ReplicaAckPending = false;
        Touch();
        return Result.Success();
    }

    /// <summary>
    /// Removes the item for good, from any state. Not Archive: nothing is kept,
    /// so there is no terminal state to protect, and a routed item's entries
    /// live in Tasks whatever happens to the item that produced them.
    /// <para>
    /// An item that came from the replica still owes it an acknowledgement
    /// when the phone may be offering it — while it was open, or when an
    /// earlier decision's tombstone has not left yet. The store keeps that
    /// acknowledgement, and nothing else of the item, until the outbox drains it.
    /// </para>
    /// </summary>
    public Result Delete(DateTimeOffset now)
    {
        if (Deleted) return Refused("deleted again");

        InboxItemRules.DeleteKeepsOwedAcknowledgement.Apply(this, 0, static (item, _) =>
        {
            if (item.ReplicaBacked && item.IsOpen) item.ReplicaAckPending = true;
        });

        // A note's tombstone is owed from any state: a routed note is still on
        // the phone, and a second tombstone for one archived earlier is harmless.
        if (IsNote)
        {
            ReplicaAckPending = true;
            EditedAt = NextEdit(now);
            NotePushPending = false;
        }

        Deleted = true;
        Touch(now);
        return Result.Success();
    }

    /// <summary>True once <see cref="Delete"/> has run. Never stored: a
    /// deleted item has no row to store it in.</summary>
    public bool Deleted { get; private set; }

    // --- Rehydration --------------------------------------------------------

    /// <summary>Keeps what an event page capture found, on intake or on load. Empty
    /// facts are kept as none. Not an edit: the facts are what the capture was,
    /// so nothing is stamped.</summary>
    public Result LoadEventFacts(InboxEventFacts? facts)
    {
        EventFacts = facts is null || facts.IsEmpty ? null : facts;
        return Result.Success();
    }

    /// <summary>
    /// Restores the tags a persisted item was written with, as they are. No
    /// rule and no stamp, for the reason <c>TaskItem.LoadSubItem</c> gives
    /// none: a row was valid when it was written, and a rule added since — the
    /// person check in <see cref="SetTags"/> is one — must not turn a stored
    /// row into an exception on read, which would take the whole inbox down
    /// with it. Storage calls this; nothing else should.
    /// </summary>
    public Result LoadTags(IEnumerable<InboxTag> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        _tags.Clear();
        _tags.AddRange(tags);
        return Result.Success();
    }

    /// <summary>
    /// Restores the state a persisted item was written with, without treating
    /// the load as an edit. <b>Storage must call this last</b>, for the reason
    /// <c>TaskItem.LoadStamps</c> gives: every setter above restamps
    /// <see cref="UpdatedAt"/> to now, so a read that ended anywhere but here
    /// would overwrite the stamp it had just read. The lifecycle fields are here
    /// as well because the guarded mutators refuse the very transitions a stored
    /// row may already have made — an archived item cannot be re-archived on
    /// load.
    /// </summary>
    public Result LoadState(
        InboxStatus status,
        DateOnly? deferredUntil,
        RoutingTarget? routing,
        bool replicaAckPending,
        DateTimeOffset updatedAt,
        Guid? duplicateOf = null,
        bool duplicateOfTask = false,
        DateTimeOffset? editedAt = null,
        bool notePushPending = false,
        DateTimeOffset? restoredAt = null)
    {
        Status = status;
        DuplicateOf = duplicateOf;
        DuplicateOfTask = duplicateOf is not null && duplicateOfTask;
        DeferredUntil = deferredUntil;
        Routing = routing;
        ReplicaAckPending = replicaAckPending;
        UpdatedAt = updatedAt;

        // A row written before the stamp existed has none; the item's own stamp
        // is the nearest thing to when its text last changed.
        EditedAt = editedAt ?? updatedAt;
        NotePushPending = notePushPending;

        // A row written before the stamp existed was never reopened as far as
        // anything here can tell, which is what null says.
        RestoredAt = restoredAt;
        return Result.Success();
    }

    // --- Internals ----------------------------------------------------------

    /// <summary>
    /// The stamp a change made here carries: now, but never at or before the copy
    /// it replaces. The copy may carry the phone's stamp, and a desktop clock
    /// behind the phone's would otherwise stamp the edit, or the archive's
    /// tombstone, older than what the replica holds, and the replica would refuse it.
    /// </summary>
    private DateTimeOffset NextEdit(DateTimeOffset now) => InboxStamps.After(now, EditedAt);

    /// <summary>A title is one line: runs of whitespace collapse to a space.</summary>
    private static string Collapse(string title) =>
        string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The mutators that carry no instant of their own stamp the wall
    /// clock, as <c>TaskItem.Touch</c> does; the lifecycle steps take the
    /// handler's clock so a test can place them.</summary>
    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;

    private void Touch(DateTimeOffset now) => UpdatedAt = now;
}
