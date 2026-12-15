using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks.DomainModels.Rules;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Work.Tasks.DomainModels;

/// <summary>
/// The task aggregate of Work, and its root. A refined,
/// actionable item and the single consistency boundary for its sub-items,
/// projections, and usage history. All mutations to owned collections and the
/// lifecycle status go through this root.
/// <para>
/// Every invariant it holds is a named rule in <see cref="TaskRules"/>, and every
/// mutator returns a <see cref="Result"/>: a refused change comes back as an
/// <see cref="Error"/> whose code is the rule id, never as an exception
/// (local ADR 0079).
/// </para>
/// </summary>
public sealed class TaskItem : AggregateRoot<Guid>
{
    private readonly List<SubItem> _subItems = new();
    private readonly List<UsageEvent> _usageEvents = new();
    private readonly List<ProjectionRef> _projectionRefs = new();
    private readonly List<string> _repoIds = new();
    private readonly List<string> _tags = new();
    private readonly List<string> _dependsOn = new();
    private readonly List<string> _devbookReferences = new();
    private readonly List<PlannedHoursBlock> _plannedHours = new();

    /// <summary>Creates a new, manually authored entry. It starts at
    /// <see cref="EntryStatus.Draft"/> with no source inbox id.</summary>
    public TaskItem(
        string title,
        string contentMd,
        EntryType type,
        Priority priority = Priority.Medium,
        IEnumerable<string>? repoIds = null,
        IEnumerable<string>? tags = null)
        : this(
            Guid.NewGuid(),
            title,
            contentMd,
            type,
            EntryStatus.Draft,
            priority,
            repoIds,
            tags,
            sourceInboxId: null,
            createdAt: DateTimeOffset.UtcNow)
    {
    }

    // Full constructor, also used by storage to rehydrate a persisted entry.
    public TaskItem(
        Guid id,
        string title,
        string contentMd,
        EntryType type,
        EntryStatus status,
        Priority priority,
        IEnumerable<string>? repoIds,
        IEnumerable<string>? tags,
        string? sourceInboxId,
        DateTimeOffset createdAt,
        Guid? recurrenceSourceId = null,
        Guid? sourceNotificationId = null)
        : base(id)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title is required.", nameof(title));

        Title = title;
        ContentMd = contentMd ?? string.Empty;
        Type = type;
        Status = status;
        Priority = priority;
        SourceInboxId = sourceInboxId;
        CreatedAt = createdAt;
        RecurrenceSourceId = recurrenceSourceId;
        SourceNotificationId = sourceNotificationId;

        // Born already stamped. A task constructed and saved with no further
        // mutation would otherwise persist the default 0001-01-01, which sorts
        // behind every real edit in the tie-break — so the newest task on this
        // machine would lose to the oldest edit on the other one. Creation is the
        // last time this task changed until something changes it.
        UpdatedAt = createdAt;

        if (repoIds is not null) _repoIds.AddRange(repoIds);
        if (tags is not null) _tags.AddRange(tags);
    }

    public string Title { get; private set; }

    public string ContentMd { get; private set; }

    public EntryType Type { get; private set; }

    public EntryStatus Status { get; private set; }

    public Priority Priority { get; private set; }

    public string? SourceInboxId { get; }

    /// <summary>The entry this one was spawned from as the next occurrence of a
    /// repeat, or null when it was not. Provenance in the same spirit as
    /// <see cref="SourceInboxId"/> and carrying no invariant: the entry it names
    /// is a separate aggregate that may since have been archived or deleted, so
    /// this is set once at birth and never edited afterwards.</summary>
    public Guid? RecurrenceSourceId { get; }

    /// <summary>The notification whose answer asked for this entry — an Approve +
    /// follow-up answer to a delivery run's Personal Validation question — or null
    /// when no answer did (<c>.devbook/domain/work/domain.task.md#task</c>). Provenance on
    /// <see cref="RecurrenceSourceId"/>'s terms, set once at birth and never edited,
    /// and also the key that keeps a second delivery of the same answer from filing a
    /// second follow-up.</summary>
    public Guid? SourceNotificationId { get; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>When this task last changed, in UTC. Restamped by the device on
    /// every mutation and never set by hand.
    /// <para>
    /// Here rather than in the storage adapter because reconciliation is a domain
    /// rule: the same task can live on more than one of the person's machines, and
    /// when both edit it the later edit wins whole, which is a question only the
    /// task itself can answer. See
    /// <c>.devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md</c>.
    /// </para>
    /// <para>
    /// Not nullable, and equal to <see cref="CreatedAt"/> on a task that has never
    /// been edited. A null would have to mean "unknown", and no comparison can act
    /// on that: the sync push asks for documents changed since a watermark, and
    /// <c>null &gt; watermark</c> is never true, so a task with no stamp would never
    /// travel and would stay invisible to the second machine for good.
    /// </para>
    /// <para>
    /// Ordering across machines is <em>not</em> this value's job. Two devices'
    /// clocks disagree, so the server orders the change feed and this only breaks
    /// ties, with the device id breaking those. Nothing here may be read as
    /// authoritative about which of two machines wrote last.
    /// </para></summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>When this task was deleted, or null when it is live.
    /// <para>
    /// A deletion has to travel between machines, and a task that is simply gone
    /// from one machine is indistinguishable from one that machine has never seen
    /// — so deleting leaves this behind instead of removing the task. A task
    /// carrying it is gone as far as every read is concerned; it survives only far
    /// enough for the other devices to learn that it went.
    /// </para>
    /// <para>
    /// Nullable where <see cref="UpdatedAt"/> is not, because here null is the
    /// value rather than the absence of one: it is what "this task is live" says.
    /// </para></summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>The <see cref="UpdatedAt"/> the store held for this task when it
    /// was last read or written, or null for an aggregate no store has handed out.
    /// <para>
    /// The optimistic-concurrency token. A save of a task carrying one is applied
    /// only while the store still holds that stamp: a second writer that read the
    /// same version and saves after the first is refused rather than allowed to put
    /// the older version back over the newer one (<c>tasks.stale_write</c>).
    /// </para>
    /// <para>
    /// What it guards is each save's own read-modify-write — a use case reads the
    /// task, applies a change, saves it. On its own it does not reach further back:
    /// a caller that built its text on an older read hands that text to a use case
    /// that reads the task afresh. A caller that names the version it read
    /// (<see cref="RequireLoadedAt"/>) carries the guard back to that read — the MCP
    /// tools do, with the version <c>read_item</c> answered or the one they read
    /// themselves. The Tasks pane closes the gap its own way, by merging its edit
    /// onto the stored entry before it saves (<c>RebaseOnStoreAsync</c>).
    /// </para>
    /// <para>
    /// Null is deliberate and means "not read from this store": a task being
    /// created, and a copy the replica merge builds from another device's document,
    /// which <c>TaskReplicaMerge</c> decides by its own precedence rule. Such a save
    /// is written unconditionally, as every save was before the check existed.
    /// </para></summary>
    public DateTimeOffset? LoadedUpdatedAt { get; private set; }

    /// <summary>Manual rank within the backlog. Lower sorts first. Entries that
    /// have never been ranked share the default 0 and fall back to recency.</summary>
    public int Order { get; private set; }

    /// <summary>Free-form grouping the entry belongs to — "repos", "projects",
    /// "inbox", or whatever vocabulary the person actually uses. Deliberately a
    /// string rather than an enum: the taxonomy is theirs, not ours. Null means
    /// unfiled.</summary>
    public string? Area { get; private set; }

    /// <summary>The rough size of the entry in story points, or null when nobody
    /// has estimated it yet. Null and zero are different answers on purpose: zero
    /// is "this is trivial", a genuine estimate, while null is "no one has said" —
    /// so the field is nullable rather than defaulting to a size the reader never
    /// chose. Deliberately a bare count with no unit: the number means whatever the
    /// team's points mean, and the model has no opinion on the scale beyond
    /// refusing one that cannot exist. Often filled in later by an agent, so it has
    /// to be as writable from a parsed token as from a person's keystroke.</summary>
    public int? Effort { get; private set; }

    /// <summary>The calendar day the entry is committed to, or null when it is not
    /// committed to one. A date rather than an instant: "due Friday" is a promise
    /// about a day, and an instant would move the deadline whenever the device
    /// changed timezone.</summary>
    public DateOnly? DueOn { get; private set; }

    /// <summary>When the person asked to be reminded, held as wall-clock intent —
    /// <see cref="DateTimeKind.Unspecified"/> on purpose, so 09:00 means 09:00
    /// wherever they are when it arrives. Deliberately not a
    /// <see cref="DateTimeOffset"/>: an offset would pin the reminder to the zone
    /// it was written in, which is the opposite of what was asked for. Recording
    /// the request is all the aggregate does; delivering it is somebody
    /// else's job.</summary>
    public DateTime? RemindAt { get; private set; }

    /// <summary>The shape of the repeat, or null when the entry happens once. The
    /// date of the next occurrence is never stored — it is calculated from
    /// <see cref="DueOn"/> when an occurrence completes.</summary>
    public Recurrence? Recurrence { get; private set; }

    /// <summary>The date this entry was picked for My Day, or null when it was
    /// not picked. A date rather than a flag, so membership is a comparison
    /// against the reader's current local date and yesterday's list expires by
    /// arithmetic rather than by an overnight sweep.</summary>
    public DateOnly? InMyDayOn { get; private set; }

    /// <summary>Where the entry sits in its My Day — a start and a duration — or
    /// null when it has no slot. Held only while <see cref="InMyDayOn"/> is set,
    /// because it has no date of its own, and dropped whenever that date changes
    /// or is cleared.</summary>
    public AgendaTime? AgendaTime { get; private set; }

    /// <summary>The day the person ticked this entry off, or null while it is
    /// still on their list. Deliberately not the same fact as <see cref="Status"/>:
    /// Done and Archived say the work is over, this says the person has dealt with
    /// the entry — and the two are ticked separately, so an entry whose work
    /// finished can sit unticked in the open list until they have looked at it.
    /// A date rather than a flag so the record says when, on the same terms as
    /// <see cref="InMyDayOn"/>. No lifecycle rule reads it: any status can be
    /// ticked, and unticking changes nothing else.</summary>
    public DateOnly? CompletedOn { get; private set; }

    /// <summary>The local day work on this entry first moved to
    /// <see cref="EntryStatus.InProgress"/>, or null when it never has. Stamped by
    /// <see cref="ChangeStatus"/> and <see cref="SetStatus"/> the first time the
    /// entry goes in progress and never moved afterwards: an entry that goes back to
    /// Ready and in again started on the first day, not the second. A date on the
    /// same terms as <see cref="CompletedOn"/>, so the pair spans the work.</summary>
    public DateOnly? StartedOn { get; private set; }

    /// <summary>The local day a person marked this entry blocked by hand, or null
    /// while it is not marked. Two things in this product are called blocked, and
    /// this is the stored one: the other is the <c>Blocked</c> readiness a
    /// dependency chain derives, which is worked out from the other entries and
    /// never written down (<c>.devbook/domain/work/domain.task.md#readiness</c>). This
    /// one is somebody saying that something outside the backlog — a person, a
    /// vendor, an environment — is in the way, which no chain can know. A date
    /// rather than a flag on the same terms as <see cref="CompletedOn"/>, so the
    /// record says since when. No lifecycle rule reads it: a marked entry keeps its
    /// status, still counts as ready to a chain, and can still be ticked off.</summary>
    public DateOnly? BlockedSince { get; private set; }

    /// <summary>Who the entry waits on and when to follow up, or null when it waits
    /// on nobody (<c>.devbook/domain/work/domain.md#waiting-for</c>). Not the hand-set
    /// <see cref="BlockedSince"/> and not an Impediment: it names a party the person
    /// is waiting to hear from. No lifecycle rule reads it.</summary>
    public WaitingFor? WaitingFor { get; private set; }

    /// <summary>Which reading of the body the person last asked for, or null when
    /// they have never said. Held on the aggregate and not in a view-model because
    /// the entry's markdown is canonical: the preference is written on the metadata
    /// line, so it has to survive the round trip through here or the next save
    /// deletes it. It carries no invariant and nothing in the lifecycle reads it —
    /// see <see cref="EntryView"/> for why a presentation preference lives in the
    /// text at all.</summary>
    public EntryView? View { get; private set; }

    /// <summary>The one place attached to this task, or null when nothing is.
    /// One and not a list, and a path rather than a copy — see
    /// <see cref="Attachment"/>, which holds both of those decisions and the
    /// reasons for them.</summary>
    public Attachment? Attachment { get; private set; }

    public IReadOnlyList<string> RepoIds => _repoIds;

    public IReadOnlyList<string> Tags => _tags;

    /// <summary>The entries this one waits on, named by id. Plain strings for the
    /// same reason <see cref="RepoIds"/> are: every entry is its own aggregate
    /// root, so a dependency is a weak reference across a boundary rather than an
    /// object graph — and an id that resolves to nothing still blocks, because
    /// dropping it would let a chain claim to be ready when the step it waits on
    /// is merely out of view.</summary>
    public IReadOnlyList<string> DependsOn => _dependsOn;

    /// <summary>The Devbook pages and chapters this task is about, as normalised
    /// <see cref="TaskDevbookReference"/> spellings, in the order they were given.
    /// <para>
    /// The task's own field and never text in it: nothing writes these into
    /// <see cref="ContentMd"/> or the metadata line, so the ordinary text save has
    /// nothing to read them back from and leaves them as they are. Plain strings
    /// for the reason <see cref="DependsOn"/> is — a weak reference across a
    /// boundary, here into the repository's Devbook, kept even when what it names
    /// has since been renamed.
    /// </para></summary>
    public IReadOnlyList<string> DevbookReferences => _devbookReferences;

    /// <summary>The hours the person set aside for this task on given days, one block
    /// per day, in date order. The task's own field and never text in it, as
    /// <see cref="DevbookReferences"/> are, so the text save leaves them as they are.
    /// <para>
    /// The person's plan for the Calendar alone: nothing the roadmap counts — its pace,
    /// its windows, what an item gathered — reads these.
    /// </para></summary>
    public IReadOnlyList<PlannedHoursBlock> PlannedHours => _plannedHours;

    public IReadOnlyList<SubItem> SubItems => _subItems;

    public IReadOnlyList<UsageEvent> UsageEvents => _usageEvents;

    public IReadOnlyList<ProjectionRef> ProjectionRefs => _projectionRefs;

    /// <summary>The item in another system this task follows, or null when the task
    /// is local work. The inbound counterpart of <see cref="ProjectionRefs"/>: those
    /// were created from this task, this is what the task was created from — see
    /// <see cref="Abstractions.SourceRef"/>.</summary>
    public SourceRef? SourceRef { get; private set; }

    // --- Scalar edits -------------------------------------------------------

    public Result Rename(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title is required.", nameof(title));
        Title = title;
        Touch();
        return Result.Success();
    }

    public Result UpdateContent(string contentMd)
    {
        ContentMd = contentMd ?? string.Empty;
        Touch();
        return Result.Success();
    }

    public Result ChangeType(EntryType type)
    {
        Type = type;
        Touch();
        return Result.Success();
    }

    public Result ChangePriority(Priority priority)
    {
        Priority = priority;
        Touch();
        return Result.Success();
    }

    /// <summary>Sets the manual rank used to order the backlog by hand.</summary>
    public Result SetOrder(int order)
    {
        Order = order;
        Touch();
        return Result.Success();
    }

    /// <summary>Files the entry under an area, or clears it. Blank is stored as
    /// null so "unfiled" has exactly one representation.</summary>
    public Result SetArea(string? area)
    {
        Area = area;
        TaskRules.BlankAreaIsUnfiled.Apply(this, area, static (task, given) =>
            task.Area = string.IsNullOrWhiteSpace(given) ? null : given.Trim());
        Touch();
        return Result.Success();
    }

    /// <summary>Estimates the entry at a number of story points, or clears the
    /// estimate with null. A negative size is refused rather than clamped: unlike
    /// <see cref="SetArea"/>, which normalises a blank to null because "unfiled" is
    /// a legal place, a negative count names no legal size the caller could have
    /// meant, so silently rounding it to zero would invent an estimate. Any
    /// non-negative number is accepted — the Fibonacci presets the UI offers are a
    /// convenience, not the rule, because a value written by hand or by an agent
    /// still has to load.</summary>
    public Result SetEffort(int? effort)
    {
        var verdict = TaskRules.EffortIsNeverNegative.Enforce(effort);
        if (verdict is Error or Failure)
            return verdict;

        Effort = effort;
        Touch();
        return Result.Success();
    }

    public Result SetRepoIds(IEnumerable<string> repoIds)
    {
        _repoIds.Clear();
        if (repoIds is not null) _repoIds.AddRange(repoIds);
        Touch();
        return Result.Success();
    }

    /// <summary>
    /// Follows a repository that was renamed on GitHub: every place this entry
    /// names <paramref name="oldId"/> — its repository assignments and the issue
    /// links it holds — names <paramref name="newId"/> afterwards. Answers whether
    /// anything moved, so a caller can count and can skip the write when nothing
    /// did.
    /// <para>
    /// Ids are registry coordinates and are matched the way the registry matches
    /// them, without regard to case. Assignments are de-duplicated afterwards,
    /// because an entry that somehow named both spellings would otherwise name
    /// the new one twice.
    /// </para>
    /// </summary>
    public bool RenameRepository(string oldId, string newId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(oldId);
        ArgumentException.ThrowIfNullOrWhiteSpace(newId);

        var changed = false;

        if (_repoIds.Any(id => Matches(id, oldId)))
        {
            var renamed = _repoIds
                .Select(id => Matches(id, oldId) ? newId : id)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            _repoIds.Clear();
            _repoIds.AddRange(renamed);
            changed = true;
        }

        for (var i = 0; i < _projectionRefs.Count; i++)
        {
            if (!Matches(_projectionRefs[i].RepoId, oldId)) continue;
            _projectionRefs[i] = _projectionRefs[i] with { RepoId = newId };
            changed = true;
        }

        if (changed) Touch();
        return changed;

        static bool Matches(string stored, string id) =>
            string.Equals(stored.Trim(), id, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The shared <c>#tag</c> the plan this entry was imported from was
    /// filed under, or null when the entry was not imported (or was imported from
    /// a plan with no shared tag). Provenance in the same spirit as
    /// <see cref="SourceInboxId"/>, but mutable rather than constructor-only: an
    /// entry re-saved through the ordinary text-save path has to keep carrying it,
    /// the same way <see cref="Area"/> and <see cref="Effort"/> survive an
    /// unrelated edit.</summary>
    public string? ImportPlanId { get; private set; }

    /// <summary>The <c>id:</c> token the imported plan gave this entry, or null
    /// when the entry carries none. Together with <see cref="ImportPlanId"/> this
    /// is what a later re-import matches an entry against.</summary>
    public string? ImportItemId { get; private set; }

    /// <summary>Files the entry under a plan, or clears it. Blank is stored as
    /// null, the same normalization <see cref="SetArea"/> applies.</summary>
    public Result SetImportPlanId(string? importPlanId)
    {
        ImportPlanId = importPlanId;
        TaskRules.PlanIdKeepsItsSigil.Apply(this, importPlanId, static (task, given) =>
            task.ImportPlanId = string.IsNullOrWhiteSpace(given) ? null : given.Trim());
        Touch();
        return Result.Success();
    }

    /// <summary>Records the plan's local id for this entry, or clears it.</summary>
    public Result SetImportItemId(string? importItemId)
    {
        ImportItemId = string.IsNullOrWhiteSpace(importItemId) ? null : importItemId.Trim();
        Touch();
        return Result.Success();
    }

    public Result SetTags(IEnumerable<string> tags)
    {
        _tags.Clear();
        if (tags is not null) _tags.AddRange(tags);
        Touch();
        return Result.Success();
    }

    // --- Scheduling ---------------------------------------------------------
    //
    // None of these is load-bearing for the lifecycle, and all of them are
    // clearable: an entry losing its due date is an ordinary edit rather than an
    // exception, so null is a value here and not a missing argument.

    public Result SetDueOn(DateOnly? dueOn)
    {
        DueOn = dueOn;
        Touch();
        return Result.Success();
    }

    /// <summary>Records the reminder as wall-clock intent. A value that arrives
    /// tagged Utc or Local is stripped back to Unspecified rather than converted:
    /// the clock reading is what was asked for, and honouring the tag would
    /// silently move the reminder.</summary>
    public Result SetReminder(DateTime? remindAt)
    {
        RemindAt = remindAt is { } value ? DateTime.SpecifyKind(value, DateTimeKind.Unspecified) : null;
        Touch();
        return Result.Success();
    }

    public Result SetRecurrence(Recurrence? recurrence)
    {
        Recurrence = recurrence;
        Touch();
        return Result.Success();
    }

    /// <summary>Picks the entry for a day's My Day, or takes it out. A different
    /// day — or none — drops the <see cref="AgendaTime"/>, which borrowed its date
    /// from the old one: a task moved to tomorrow or taken out of My Day loses its
    /// slot. The same day keeps it.</summary>
    public Result SetInMyDayOn(DateOnly? inMyDayOn)
    {
        TaskRules.NewMyDayDropsAgendaTime.Apply(this, inMyDayOn, static (task, day) =>
        {
            if (task.InMyDayOn != day) task.AgendaTime = null;
        });
        InMyDayOn = inMyDayOn;
        Touch();
        return Result.Success();
    }

    /// <summary>Places the entry at a time within its My Day, or clears the
    /// agenda time. An entry with no <see cref="InMyDayOn"/> has no day for the
    /// time to fall in, so it holds none — the value is dropped rather than
    /// refused, the way the parser drops what it cannot place
    /// (<c>.devbook/domain/work/domain.task.md#agenda-time</c>).</summary>
    public Result SetAgendaTime(AgendaTime? agendaTime)
    {
        AgendaTime = agendaTime;
        TaskRules.AgendaTimeNeedsMyDay.Apply(this, 0, static (task, _) =>
        {
            if (task.InMyDayOn is null) task.AgendaTime = null;
        });
        Touch();
        return Result.Success();
    }

    /// <summary>Ticks the entry off on a day, or unticks it. Touches nothing
    /// else on purpose — see <see cref="CompletedOn"/>.</summary>
    public Result SetCompletedOn(DateOnly? completedOn)
    {
        CompletedOn = completedOn;
        Touch();
        return Result.Success();
    }

    /// <summary>Whether the person has ticked this entry off. The list's checkbox
    /// and the Completed section read this, never <see cref="Status"/>.</summary>
    public bool IsCompleted => CompletedOn is not null;

    /// <summary>Records the day work started, or clears it. Written by the
    /// text-save path and storage replaying a <c>started:</c> token; the automatic
    /// stamp comes from the status changes — see <see cref="StartedOn"/>.</summary>
    public Result SetStartedOn(DateOnly? startedOn)
    {
        StartedOn = startedOn;
        Touch();
        return Result.Success();
    }

    /// <summary>Marks the entry blocked as of a day, or unblocks it with null.
    /// Touches nothing else on purpose — see <see cref="BlockedSince"/>.</summary>
    public Result SetBlockedSince(DateOnly? blockedSince)
    {
        BlockedSince = blockedSince;
        Touch();
        return Result.Success();
    }

    /// <summary>Whether a person has marked this entry blocked. A reading of
    /// <see cref="BlockedSince"/> for code holding the aggregate; no lifecycle
    /// rule reads it, and the screens do not either — they read the
    /// <c>blocked:</c> token off the entry's text, the way they read the tick.</summary>
    public bool IsBlocked => BlockedSince is not null;

    /// <summary>Records who the entry waits on and its follow-up date, or clears the
    /// waiting-for with null. Touches nothing else — see <see cref="WaitingFor"/>.</summary>
    public Result SetWaitingFor(WaitingFor? waitingFor)
    {
        WaitingFor = waitingFor;
        Touch();
        return Result.Success();
    }

    /// <summary>
    /// Attaches a place, or detaches whatever was attached.
    /// <para>
    /// One setter and not an <c>Attach</c>/<c>Detach</c> pair, because there is
    /// only ever one attachment: attaching a second place is replacing the first,
    /// so a method named <c>Attach</c> would be a method whose name promised
    /// something the model cannot do. Null detaches, the same way null clears
    /// every other optional field here.
    /// </para>
    /// <para>
    /// Nothing is checked. Whether the path resolves is the file system's answer
    /// and it is a different answer on a different machine — a task written on the
    /// desktop and read on the phone would fail a check here that has nothing to
    /// do with whether the task is valid.
    /// </para>
    /// </summary>
    public Result SetAttachment(Attachment? attachment)
    {
        Attachment = attachment;
        Touch();
        return Result.Success();
    }

    /// <summary>Records which reading of the body was asked for, or clears it back
    /// to "never said". Grouped with the scheduling setters because it behaves like
    /// them — absent by default, clearable, and load-bearing for nothing — not
    /// because it is one of them.</summary>
    public Result SetView(EntryView? view)
    {
        View = view;
        Touch();
        return Result.Success();
    }

    /// <summary>Replaces the whole dependency list. Ids are stored as written —
    /// trimmed of surrounding space and of blanks, but never validated against
    /// anything, because an id naming no visible entry is precisely the case that
    /// must keep blocking.</summary>
    public Result SetDependsOn(IEnumerable<string>? dependsOn)
    {
        _dependsOn.Clear();

        // Touch below covers the null case too: clearing the list is a mutation,
        // so an early return here would leave "all dependencies removed" as the one
        // edit that does not restamp — and therefore the one edit the other machine
        // never learns about.
        if (dependsOn is not null)
        {
            _dependsOn.AddRange(dependsOn
                .Select(id => (id ?? string.Empty).Trim())
                .Where(id => id.Length > 0)
                .Distinct(StringComparer.Ordinal));
        }

        Touch();
        return Result.Success();
    }

    /// <summary>Replaces the whole list of Devbook references. Each is normalised
    /// through <see cref="TaskDevbookReference"/>, order is kept and a repeat —
    /// compared ordinally after normalisation — is kept once. Null and empty both
    /// clear it.
    /// <para>
    /// One value that names no page refuses the whole list with an
    /// <see cref="ArgumentException"/>, and the list the task had stands: unlike
    /// <see cref="SetDependsOn"/>, where any string is an id, here there is a shape
    /// to be wrong, and keeping the rest would store a list nobody asked for.
    /// Every value is read before anything is cleared for that reason.
    /// </para></summary>
    public Result SetDevbookReferences(IEnumerable<string>? references)
    {
        var normalised = (references ?? [])
            .Select(reference => TaskDevbookReference.Parse(reference).Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        _devbookReferences.Clear();
        _devbookReferences.AddRange(normalised);

        Touch();
        return Result.Success();
    }

    /// <summary>Replaces the whole list of planned-hours blocks. A later block on a day
    /// an earlier one names wins, so a day holds one block; the list is kept in date
    /// order. Null and empty both clear it.</summary>
    public Result SetPlannedHours(IEnumerable<PlannedHoursBlock>? blocks)
    {
        var given = (blocks ?? []).ToList();
        foreach (var block in given) ArgumentNullException.ThrowIfNull(block);

        _plannedHours.Clear();
        _plannedHours.AddRange(given);
        TaskRules.OnePlannedHoursFigureADay.Apply(_plannedHours, given, static (held, all) =>
        {
            var byDay = new SortedDictionary<DateOnly, PlannedHoursBlock>();
            foreach (var block in all) byDay[block.On] = block;
            held.Clear();
            held.AddRange(byDay.Values);
        });

        Touch();
        return Result.Success();
    }

    // --- Lifecycle ----------------------------------------------------------

    // The graph these two answer from is EntryStatusFlow, in this module's
    // abstractions, and the delegation is the point rather than an indirection to
    // be tidied away. The table used to sit here, on the aggregate that enforces
    // it, which was right while the aggregate was the only thing that asked. The
    // MCP `transition` tool now asks as well, from a project that may not
    // reference this one (local ADR 0012 §5: it "consults it rather than carrying
    // a copy of the graph"), so the table moved to where both can see it and
    // these two stayed, unchanged, because every caller in this module and in the
    // desktop tests names them.

    /// <summary>Returns true if an entry at <paramref name="from"/> may move
    /// directly to <paramref name="to"/>. The published spelling of
    /// <see cref="EntryStatusFlow.IsAllowed"/>.</summary>
    public static bool IsTransitionAllowed(EntryStatus from, EntryStatus to) =>
        EntryStatusFlow.IsAllowed(from, to);

    /// <summary>Returns true if the entry may currently transition to <paramref name="target"/>.</summary>
    public bool CanChangeStatusTo(EntryStatus target) => IsTransitionAllowed(Status, target);

    /// <summary>Sets the current status from canonical metadata without walking the lifecycle graph.
    /// <para>
    /// Restamps, and "without walking the lifecycle graph" is not a reason it
    /// should not: what this bypasses is <see cref="EntryStatusFlow"/>, not mutation.
    /// Every caller is a person's edit or an import — <c>!done</c> typed on the
    /// metadata line is the most consequential edit in the product — and the load
    /// path does not come through here at all, because storage passes status
    /// through the constructor.
    /// </para>
    /// <para>
    /// <paramref name="today"/> is the caller's local date, stamped as
    /// <see cref="StartedOn"/> when this is the first move into progress.
    /// </para></summary>
    public Result SetStatus(EntryStatus target, DateOnly today)
    {
        Status = target;
        StampStartedOnFirstInProgress(today);
        Touch();
        return Result.Success();
    }

    /// <summary>Moves the entry to <paramref name="target"/> if the lifecycle
    /// draws the move, and refuses it otherwise with an <see cref="Error"/> coded
    /// <c>work.task.status-lifecycle</c>, leaving the task as it was.
    /// <paramref name="today"/> is the caller's local date, as for
    /// <see cref="SetStatus"/>.</summary>
    public Result ChangeStatus(EntryStatus target, DateOnly today)
    {
        if (target == Status) return Result.Success();
        var verdict = TaskRules.StatusLifecycle.Enforce((Status, target));
        if (verdict is Error or Failure)
            return verdict;

        Status = target;
        StampStartedOnFirstInProgress(today);
        Touch();
        return Result.Success();
    }

    /// <summary>Stamps <see cref="StartedOn"/> with <paramref name="today"/> the
    /// first time the entry is in progress; a date already carried is kept.
    /// The date comes from the caller rather than a clock read here, so the rule
    /// is the aggregate's and the calendar is the host's.</summary>
    private void StampStartedOnFirstInProgress(DateOnly today) =>
        TaskRules.FirstInProgressStampsStart.Apply(this, today, static (task, day) =>
        {
            if (task.Status == EntryStatus.InProgress && task.StartedOn is null)
                task.StartedOn = day;
        });

    /// <summary>Marks this task deleted, leaving it behind as a tombstone rather
    /// than removing it.
    /// <para>
    /// A task that is simply gone from one machine is indistinguishable from one
    /// that machine has never seen, so a deletion has to leave something behind to
    /// travel. Every read hides a task carrying <see cref="DeletedAt"/>, so from
    /// the app's side this is a delete; what survives is only enough for the other
    /// devices to learn that it went.
    /// </para>
    /// <para>
    /// Deleting an already-deleted task keeps the first instant. The second call
    /// says nothing new, and moving the stamp would extend the tombstone's life
    /// past the retention its first deletion started.
    /// </para>
    /// <para>
    /// <see cref="Restore"/> undoes it, for linked tasks only: the sync restores a
    /// task deleted with its source when the source is connected again, and the
    /// connector settings page's Restore deleted tasks restores every deleted task
    /// of a connected target, after asking (ADR 0020, §5).
    /// </para></summary>
    public Result MarkDeleted()
    {
        if (DeletedAt is not null) return Result.Success();
        Touch();
        DeletedAt = UpdatedAt;
        return Result.Success();
    }

    /// <summary>Brings a tombstoned task back: live again, and stamped as the
    /// latest version of itself.
    /// <para>
    /// What resurrecting a task means once the other machines have been told it is
    /// gone is the same thing an edit after a deletion means: the later version
    /// wins. The restamp is the whole of it — the live copy is later than the
    /// tombstone, so the replica keeps it, the person's other machines take it over
    /// the tombstone they hold, and the store's expiry for tombstones no longer
    /// applies to it. Restoring without restamping would lose to the very deletion
    /// it undoes.
    /// </para>
    /// <para>
    /// Restoring a live task says nothing new and leaves the stamp alone, as
    /// deleting a deleted one does.
    /// </para></summary>
    public Result Restore()
    {
        if (DeletedAt is null) return Result.Success();
        TaskRules.RestoreStampsAfterTombstone.Apply(this, 0, static (task, _) => task.Touch());
        DeletedAt = null;
        return Result.Success();
    }

    /// <summary>Makes this task — an earlier version of itself, rebuilt from the change
    /// journal — the latest version, over the one the store holds now (local ADR 0071
    /// §4).
    /// <para>
    /// It takes the held version's stamps, as the version it is saved against, then
    /// moves past them the way any edit does, so the restore beats the copy it replaces
    /// on every device. The earlier version's deletion state comes back with it: a held
    /// tombstone of a task that was live comes back through <see cref="Restore"/>, and a
    /// live task that was a tombstone is deleted again through <see cref="MarkDeleted"/>.
    /// </para></summary>
    /// <param name="heldUpdatedAt">The stamp the store holds now.</param>
    /// <param name="heldDeletedAt">The deletion the store holds now, or null.</param>
    public Result Supersede(DateTimeOffset heldUpdatedAt, DateTimeOffset? heldDeletedAt)
    {
        var wasDeleted = DeletedAt is not null;

        UpdatedAt = heldUpdatedAt;
        DeletedAt = heldDeletedAt;
        LoadedUpdatedAt = heldUpdatedAt;

        return !wasDeleted && DeletedAt is not null
            ? Restore()
            : wasDeleted && DeletedAt is null
                ? MarkDeleted()
                : Touched();
    }

    // --- Sub-items ----------------------------------------------------------

    // Every change to a sub-item is applied by the task, through
    // TaskRules.SubItemsChangeThroughTask: SubItem's constructor and setters are
    // internal, so nothing outside this assembly can make or change one. A
    // sub-item id the task does not hold is refused with SubItemNotFoundCode.

    public SubItem AddSubItem(string title, string? notes = null)
    {
        var subItem = new SubItem(Guid.NewGuid(), title, _subItems.Count, notes);
        TaskRules.SubItemsChangeThroughTask.Apply(_subItems, subItem, static (held, added) => held.Add(added));
        Touch();
        return subItem;
    }

    public Result RemoveSubItem(Guid subItemId)
    {
        if (FindSubItem(subItemId) is not { } subItem) return SubItemNotFound(subItemId);

        TaskRules.SubItemsChangeThroughTask.Apply(this, subItem, static (task, removed) =>
        {
            task._subItems.Remove(removed);
            task.Reindex();
        });
        Touch();
        return Result.Success();
    }

    public Result ToggleSubItem(Guid subItemId)
    {
        if (FindSubItem(subItemId) is not { } subItem) return SubItemNotFound(subItemId);

        TaskRules.SubItemsChangeThroughTask.Apply(subItem, 0, static (step, _) =>
            step.Status = step.Status == SubItemStatus.Done ? SubItemStatus.Pending : SubItemStatus.Done);
        Touch();
        return Result.Success();
    }

    public Result SetSubItemStatus(Guid subItemId, SubItemStatus status)
    {
        if (FindSubItem(subItemId) is not { } subItem) return SubItemNotFound(subItemId);

        TaskRules.SubItemsChangeThroughTask.Apply(subItem, status, static (step, value) => step.Status = value);
        Touch();
        return Result.Success();
    }

    public Result UpdateSubItem(Guid subItemId, string title, string? notes)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Sub-item title is required.", nameof(title));
        if (FindSubItem(subItemId) is not { } subItem) return SubItemNotFound(subItemId);

        TaskRules.SubItemsChangeThroughTask.Apply(subItem, (Title: title, Notes: notes), static (step, edit) =>
        {
            step.Title = edit.Title;
            step.Notes = edit.Notes;
        });
        Touch();
        return Result.Success();
    }

    /// <summary>Number of completed sub-items.</summary>
    public int CompletedSubItemCount => _subItems.Count(s => s.Status == SubItemStatus.Done);

    /// <summary>Total number of sub-items.</summary>
    public int TotalSubItemCount => _subItems.Count;

    /// <summary>Fraction of sub-items completed (0..1). Zero when there are none.</summary>
    public double Progress => TaskRules.ProgressFollowsSubItems.Check(_subItems.Count)
        ? (double)CompletedSubItemCount / _subItems.Count
        : 0d;

    // --- Usage & projections ------------------------------------------------

    /// <summary>Records that the task was used, and deliberately does
    /// <em>not</em> restamp <see cref="UpdatedAt"/>.
    /// <para>
    /// A usage event is an immutable audit record of a prompt being copied or
    /// used. Using a task is not the task changing, and <see cref="UpdatedAt"/> is
    /// defined as the moment it last changed — so handing an entry to an agent on
    /// one machine must not make that machine's copy win last-write-wins over a
    /// genuine edit made on the other.
    /// </para>
    /// <para>
    /// The consequence, accepted rather than overlooked: a usage event recorded on
    /// its own never travels, and can be overwritten on its own device by a later
    /// inbound document. Whole-document last-write-wins already accepts losing
    /// this kind of detail.
    /// </para></summary>
    public UsageEvent RecordUsage(string action)
    {
        var usageEvent = new UsageEvent(DateTimeOffset.UtcNow, action);
        TaskRules.UsageEventsChangeThroughTask.Apply(_usageEvents, usageEvent, static (held, recorded) => held.Add(recorded));
        return usageEvent;
    }

    public Result AddProjectionRef(ProjectionRef projectionRef)
    {
        ArgumentNullException.ThrowIfNull(projectionRef);
        TaskRules.ProjectionRefsChangeThroughTask.Apply(_projectionRefs, projectionRef, static (held, added) => held.Add(added));
        Touch();
        return Result.Success();
    }

    /// <summary>Forgets every link to the one external artifact named — the
    /// counterpart of <see cref="AddProjectionRef"/>. The repository and the external
    /// id are compared without regard to case, because GitHub is case-preserving but
    /// not case-sensitive and a session id is matched that way everywhere; the external
    /// id is trimmed on both sides, as it is when a link is read. With
    /// <paramref name="anyRepository"/> the repository is not compared at all — a
    /// session is one link whatever repository it was recorded under. Nothing removed is
    /// not an edit: it changes nothing and is answered as the rule's error
    /// (<see cref="TaskRules.UnlinkOfNothingChangesNothing"/>,
    /// <c>work.task.unlink-of-nothing-changes-nothing</c>), so a caller writes nothing.</summary>
    public Result RemoveProjectionRef(ProjectionRef projectionRef, bool anyRepository = false)
    {
        ArgumentNullException.ThrowIfNull(projectionRef);

        var removed = _projectionRefs.RemoveAll(existing =>
            !TaskRules.UnlinkRemovesTheNamedArtifact.Check((existing, projectionRef, anyRepository)));

        var verdict = TaskRules.UnlinkOfNothingChangesNothing.Enforce(removed);
        if (verdict is Error or Failure) return verdict;

        Touch();
        return Result.Success();
    }

    /// <summary>Records where the task came from, replaces it with what the source
    /// says now, or clears it.
    /// <para>
    /// Restamps, because a changed reference is the source having said something
    /// new — an assignee, a state, a flag the sync set — and the person's other
    /// machine has to hear it. Which is also why the sync calls this only when the
    /// reference it would write differs from the one held: a sync that restamped
    /// every task it read would make an idle machine win last-write-wins over real
    /// edits made elsewhere (ADR 0020, §5).
    /// </para></summary>
    public Result SetSourceRef(SourceRef? sourceRef)
    {
        SourceRef = sourceRef;
        Touch();
        return Result.Success();
    }

    // Rehydration helpers for storage: populate owned collections without
    // re-running command-side logic.
    public Result LoadSubItem(SubItem subItem)
    {
        _subItems.Add(subItem);
        return Result.Success();
    }

    public SubItem CreateSubItemForLoad(Guid id, string title, SubItemStatus status, string? notes, int order)
        => new(id, title, order, notes, status);

    public Result LoadUsageEvent(UsageEvent usageEvent)
    {
        _usageEvents.Add(usageEvent);
        return Result.Success();
    }

    /// <summary>Restores the stamps a persisted task was written with, without
    /// treating the load as an edit.
    /// <para>
    /// <b>Storage must call this last.</b> Rehydration does not go through a
    /// separate load-only path: the adapter replays a stored task by calling the
    /// ordinary command-side setters (<see cref="SetOrder"/>, <see cref="SetArea"/>,
    /// <see cref="AddProjectionRef"/> and the rest), and every one of those
    /// restamps <see cref="UpdatedAt"/> to now. So a read that ended anywhere but
    /// here would quietly destroy the very column it had just read, and every task
    /// would look as though it had been edited the moment it was loaded.
    /// </para></summary>
    public Result LoadStamps(DateTimeOffset updatedAt, DateTimeOffset? deletedAt)
    {
        UpdatedAt = updatedAt;
        DeletedAt = deletedAt;
        return Result.Success();
    }

    /// <summary>Records that the store now holds this task as it stands — called
    /// by storage after a read, and after a save it applied, so the same instance
    /// can be saved again. Not an edit: <see cref="UpdatedAt"/> stays where it is.
    /// See <see cref="LoadedUpdatedAt"/>.</summary>
    public Result MarkPersisted()
    {
        LoadedUpdatedAt = UpdatedAt;
        return Result.Success();
    }

    /// <summary>Refuses a change built on another version than the one the store
    /// handed out: when <paramref name="expected"/> is set and is not
    /// <see cref="LoadedUpdatedAt"/>, answers a conflict coded
    /// <see cref="StaleWriteCode"/> before anything is applied, which the use case
    /// raises as <see cref="StaleTaskWriteException"/>. Null asks nothing.
    /// <para>
    /// What carries <see cref="LoadedUpdatedAt"/>'s guard back past the use case's own
    /// read to the caller's: checked here against the version just loaded, and the
    /// save that follows is conditional on that same version, so the check and the
    /// write cannot be split by another writer.
    /// </para></summary>
    public Result RequireLoadedAt(DateTimeOffset? expected) =>
        expected is { } version && LoadedUpdatedAt != version
            ? Error.Conflict(StaleWriteCode, $"Task {Id} changed since the version it was read at.")
            : Result.Success();

    /// <summary>The code <see cref="RequireLoadedAt"/> refuses a stale change with.</summary>
    public const string StaleWriteCode = "tasks.stale_write";

    /// <summary>The code a sub-item mutator refuses an id the task does not hold with.</summary>
    public const string SubItemNotFoundCode = "tasks.sub_item_not_found";

    // --- Internals ----------------------------------------------------------

    /// <summary>Records that the task just changed.
    /// <para>
    /// Called by hand from every mutator, because there is nowhere to hook it:
    /// this context has no mediator to intercept, no EF change tracker to ask, and
    /// publishes no domain events. Twenty-odd explicit calls are the honest cost of
    /// that, and <c>TaskItemStampTests</c> keeps the list from drifting — it fails
    /// when a mutator is added without deciding whether it restamps.
    /// </para>
    /// <para>
    /// Now, unless the stamp already carried is later — then one tick past it.
    /// The replica keeps whichever copy is stamped later, and stamps come from
    /// each machine's own clock; a copy pulled from a machine whose clock runs
    /// ahead is stamped in this machine's future, and an edit of it stamped "now"
    /// here would compare older than what it edits, be refused as stale, and be
    /// lost with nothing said. An edit is later than the copy it edits, so its
    /// stamp says so whatever the clocks think.
    /// </para></summary>
    private void Touch() =>
        TaskRules.EveryEditRestamps.Apply(this, DateTimeOffset.UtcNow, static (task, now) =>
            task.UpdatedAt = now > task.UpdatedAt ? now : task.UpdatedAt.AddTicks(1));

    private Result Touched()
    {
        Touch();
        return Result.Success();
    }

    private SubItem? FindSubItem(Guid subItemId) => _subItems.FirstOrDefault(s => s.Id == subItemId);

    private static Error SubItemNotFound(Guid subItemId) =>
        Error.NotFound(SubItemNotFoundCode, $"Sub-item {subItemId} not found.");

    private void Reindex()
    {
        for (var i = 0; i < _subItems.Count; i++)
            _subItems[i].Order = i;
    }
}
