using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks.DomainModels;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// Builds and applies the fields a <see cref="EntryTextParser.ParsedEntry"/>
/// carries on to a <see cref="TaskItem"/>.
/// <para>
/// Shared behaviour behind <c>SaveTaskFromText</c> and Import: both take a block
/// of entry text and either construct a new aggregate from it or bring an
/// existing one up to date, and per this module's own
/// <c>Features/README.md</c> rule a slice does not call another slice — so the
/// logic neither owns lives here rather than in either one.
/// </para>
/// </summary>
internal static class TaskEntryFields
{
    /// <summary>
    /// A text save that moves My Day drops the slot carried along: an agenda time is kept
    /// unless the save changes the My Day date and leaves <c>at:</c> and <c>for:</c> as the
    /// task held them, which makes them the old day's slot rather than the person's
    /// (local ADR 0079).
    /// </summary>
    public static readonly Guard<(DateOnly? HeldDay, DateOnly? SavedDay, AgendaTime? HeldSlot, AgendaTime? SavedSlot)> MyDayMoveDropsCarriedSlot =
        Rule.Guard<(DateOnly? HeldDay, DateOnly? SavedDay, AgendaTime? HeldSlot, AgendaTime? SavedSlot)>(
            "work.task.my-day-move-drops-carried-slot",
            save => save.HeldDay == save.SavedDay || save.SavedSlot != save.HeldSlot,
            "The slot on the line is the old day's, carried along unedited.");

    /// <summary>The local calendar date a status change is made on, which the
    /// aggregate stamps as <see cref="TaskItem.StartedOn"/> on the first move into
    /// progress. Read here, once for the module's saves, so the aggregate itself
    /// reads no clock. The handler's <see cref="TimeProvider"/> says what today is
    /// (app-defaults ADR 0005).</summary>
    public static DateOnly LocalToday(TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>Constructs a new entry from a parsed segment, at the given manual
    /// rank. Mirrors what a fresh <c>SaveTaskFromText</c> create used to do
    /// inline: born at <see cref="EntryStatus.Draft"/> unless the text itself
    /// says otherwise, then every other field applied on top.
    /// <para>
    /// <paramref name="sourceInboxId"/> is the one field that only birth can
    /// set: it is constructor-only on the aggregate, provenance rather than
    /// content, so it goes through the full constructor here and nowhere in
    /// <see cref="ApplyToExisting"/>. Null for every hand-typed entry; the inbox
    /// item's id when the Inbox routed one.
    /// </para>
    /// <para>
    /// <paramref name="id"/> is the caller's, for a task filed under an id it derived; null
    /// draws a random one, as every hand-typed entry has.
    /// </para></summary>
    public static TaskItem CreateFrom(EntryTextParser.ParsedEntry parsed, int order, TimeProvider clock, string? sourceInboxId = null, Guid? id = null)
    {
        var entry = new TaskItem(
            id ?? Guid.NewGuid(),
            parsed.Title,
            parsed.Body,
            parsed.Type ?? EntryType.Task,
            EntryStatus.Draft,
            parsed.Priority ?? Priority.Medium,
            repoIds: null,
            tags: parsed.Tags,
            sourceInboxId,
            createdAt: clock.GetUtcNow());

        // New entries are born at Draft. A status typed into the meta line is
        // applied as the direct value rather than stepped through the lifecycle,
        // so writing `!done` on a fresh entry means what it says.
        // The started stamp goes on first so the status below can fill it in.
        ApplyStarted(entry, parsed);
        if (parsed.Status is { } initialStatus) entry.SetStatus(initialStatus, LocalToday(clock));

        entry.SetOrder(Math.Max(order, 0));
        entry.SetArea(parsed.Area);
        ApplyScheduling(entry, parsed);
        ApplyPresentation(entry, parsed);
        TaskTextSync.SyncSubItems(entry, parsed.SubItems);

        return entry;
    }

    /// <summary>Brings an existing entry's fields up to date from a parsed
    /// segment. Deliberately does not touch status or record the completion of a
    /// repeat — those stay the caller's own decision, the way
    /// <c>SaveTaskFromTextCommand.UpdateAsync</c> keeps them, because "was this
    /// save the one that finished a repeating entry" is a question only that
    /// caller can answer.</summary>
    public static void ApplyToExisting(TaskItem entry, EntryTextParser.ParsedEntry parsed)
    {
        // A title that has momentarily been deleted is not an instruction to
        // rename the entry to nothing — the aggregate would refuse anyway.
        if (!string.IsNullOrWhiteSpace(parsed.Title)) entry.Rename(parsed.Title);

        entry.UpdateContent(parsed.Body);
        entry.ChangeType(parsed.Type ?? entry.Type);
        entry.ChangePriority(parsed.Priority ?? entry.Priority);
        entry.SetTags(parsed.Tags);
        entry.SetArea(parsed.Area);
        ApplyScheduling(entry, parsed);
        ApplyPresentation(entry, parsed);
        ApplyStarted(entry, parsed);

        TaskTextSync.SyncSubItems(entry, parsed.SubItems);
    }

    /// <summary>
    /// Writes the <c>started:</c> token on unconditionally, like the tick.
    /// <para>
    /// Kept out of <see cref="ApplyScheduling"/> because its position matters:
    /// every caller applies status <em>after</em> this, so a save that moves an
    /// entry into <see cref="EntryStatus.InProgress"/> with no token still gets the
    /// aggregate's automatic stamp, while a text that carries a token keeps its
    /// date — the aggregate never moves a stamp it already holds.
    /// </para>
    /// </summary>
    private static void ApplyStarted(TaskItem entry, EntryTextParser.ParsedEntry parsed) =>
        entry.SetStartedOn(parsed.StartedOn);

    /// <summary>
    /// Writes the scheduling and dependency fields on unconditionally, so a token
    /// that is no longer on the metadata line clears the field it named. This
    /// follows <c>SetTags</c> and <c>SetArea</c> rather than the
    /// <c>?? entry.Type</c> fallback that Type and Priority use, and the
    /// difference is deliberate: type and priority are values an entry always has,
    /// while these fields are absent by default — and "delete the token to clear
    /// the due date" is only true if an absent token means absent.
    /// </summary>
    private static void ApplyScheduling(TaskItem entry, EntryTextParser.ParsedEntry parsed)
    {
        entry.SetDueOn(parsed.DueOn);
        entry.SetReminder(parsed.RemindAt);
        entry.SetRecurrence(parsed.Recurrence);
        // A save that changes the My Day date drops the agenda time with it
        // (.devbook/design/content-editing.md): `at:` and `for:` left on the line
        // unedited while `myday:` moved are the old day's slot carried along, not
        // a new one. A slot typed or edited in the same save is the person's, and
        // stays — which is also what a fresh entry's text always is.
        var agendaTime = parsed.AgendaTime;
        if (!MyDayMoveDropsCarriedSlot.Check((entry.InMyDayOn, parsed.InMyDayOn, entry.AgendaTime, agendaTime))) agendaTime = null;

        entry.SetInMyDayOn(parsed.InMyDayOn);
        entry.SetAgendaTime(agendaTime);
        entry.SetDependsOn(parsed.DependsOn ?? []);

        // The tick. Not scheduling either, and unconditional for the same reason:
        // deleting the `completed:` token is how an entry is unticked. Written
        // here rather than beside the status because it is not a lifecycle step
        // — the aggregate takes any value at any status, and the caller that
        // spawns a repeat's successor reads the before-and-after of this field,
        // not of the status (SaveTaskFromTextCommand.UpdateAsync).
        entry.SetCompletedOn(parsed.CompletedOn);

        // The hand-set block, beside the tick and on the same terms: not
        // scheduling and not a lifecycle step, and unconditional because deleting
        // the `blocked:` token is how an entry is unblocked. Unconditional here,
        // that is: Import's update path keeps a block its plan text says nothing
        // about, because the plan is not the person's editor.
        entry.SetBlockedSince(parsed.BlockedSince);

        // Who the task waits on, on the same terms: deleting the `waiting:` token is
        // how the waiting-for is cleared (.devbook/domain/work/domain.md#waiting-for).
        entry.SetWaitingFor(parsed.WaitingFor);

        // Not scheduling, and here anyway. What is attached is a fact about the
        // work like the fields above it — set once, cleared by deleting the
        // token — and the alternative was a method of one line whose only claim
        // was that a folder is not a date. Unconditional for the same reason
        // they are: deleting `files:` is how a reader detaches, which is only
        // true while an absent token means absent.
        entry.SetAttachment(parsed.Attachment);

        // A size is a fact about the work too, and clearable the same way: deleting
        // the `effort:` token is how an estimate is retracted, so it is written
        // unconditionally like the fields above rather than merged, which would let
        // a token that is gone leave a stale estimate behind. The aggregate refuses
        // a negative, but the parser never hands one up — an unreadable value
        // arrives here as null.
        _ = entry.SetEffort(parsed.Effort) switch
        {
            Ok => true,
            Error refused => throw new InvalidOperationException($"The parser handed up an effort the task refuses: {refused}"),
            Failure { Error: var refused } => throw new InvalidOperationException($"The parser handed up an effort the task refuses: {refused}"),
        };

        // `repo:` and `id:` round-trip the same way every other named token
        // does — general grammar, not Import-specific, per ADR 0007: an entry
        // saved through the ordinary text-save path carries them exactly as
        // one saved through Import does.
        entry.SetRepoIds(parsed.RepoIds ?? []);
        entry.SetImportItemId(parsed.ImportItemId);
    }

    /// <summary>
    /// Writes the one token on the metadata line that is about the reader rather
    /// than about the work: which reading of the body they last asked for.
    /// <para>
    /// Its own method rather than a line in <see cref="ApplyScheduling"/>,
    /// because grouping it with the due date would quietly claim it is the same kind
    /// of fact. A due date is a promise about the work; this is a preference about
    /// looking at it, and the only reason the aggregate holds it at all is that the
    /// canonical rewrite composes the metadata line from the entry — see
    /// <see cref="EntryView"/>.
    /// </para>
    /// <para>
    /// Unconditional for the same reason the scheduling fields are: deleting the
    /// token is how a reader goes back to having expressed no preference, and that
    /// is only true if an absent token means absent.
    /// </para>
    /// </summary>
    private static void ApplyPresentation(TaskItem entry, EntryTextParser.ParsedEntry parsed) =>
        entry.SetView(parsed.View);
}
