namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// Where a journal note's lines go once the desktop has it (local ADR 0076 §7,
/// <c>.devbook/domain/inbox/features.md#journal-on-the-phone</c>): the phone writes
/// one day's <c>- HH:MM</c> lines into a journal note, the note syncs as any note
/// does, and the desktop hands it here after every pull that created or changed it.
/// <para>
/// The Brain answers it, appending each line the day's file does not hold yet; the
/// Inbox only says the note arrived, and leaves it where it is, on the phone. A host
/// without a Brain registers none and the lines wait in the note: the next change
/// to it hands it over again, whole.
/// </para>
/// </summary>
public interface IInboxJournalSink
{
    /// <summary>Takes the lines of <paramref name="note"/> that have not reached the
    /// day's file yet. Never throws for a Brain that is missing or unreadable: the
    /// note is handed over again on its next change.</summary>
    Task DeliverAsync(InboxJournalNote note, CancellationToken cancellationToken = default);
}

/// <summary>A journal note as the desktop received it.</summary>
/// <param name="Id">The note's id.</param>
/// <param name="Title">Its title: the day, <c>yyyy-MM-dd</c>, as the phone names it.</param>
/// <param name="BodyMd">Its body: the day's <c>- HH:MM</c> lines.</param>
/// <param name="CapturedAt">When the phone created it, the day when the title names none.</param>
public sealed record InboxJournalNote(Guid Id, string Title, string? BodyMd, DateTimeOffset CapturedAt);
