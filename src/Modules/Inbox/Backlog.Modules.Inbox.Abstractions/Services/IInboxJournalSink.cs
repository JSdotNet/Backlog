namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// Where a journal note's lines go once the desktop has it (local ADR 0092 §15,
/// <c>.devbook/domain/inbox/features.md#journal-on-the-phone</c>): handed here after every pull that brings it, and once
/// more on every start. The Brain answers it, appending each line the day's file lacks; a host without a Brain
/// registers none, and the lines wait in the note.
/// </summary>
public interface IInboxJournalSink
{
    /// <summary>Takes the lines of <paramref name="note"/> that have not reached the
    /// day's file yet. Never throws for a Brain that is missing or unreadable: the
    /// note is handed over again on its next pull or the next start.</summary>
    Task DeliverAsync(InboxJournalNote note, CancellationToken cancellationToken = default);
}

/// <summary>A journal note as the desktop received it.</summary>
/// <param name="Id">The note's id.</param>
/// <param name="Title">Its title: the day, <c>yyyy-MM-dd</c>, as the phone names it.</param>
/// <param name="BodyMd">Its body: the day's <c>- HH:MM</c> lines.</param>
/// <param name="CapturedAt">When the phone created it, the day when the title names none.</param>
public sealed record InboxJournalNote(Guid Id, string Title, string? BodyMd, DateTimeOffset CapturedAt)
{
    /// <summary>The files the note carries. The phone attaches a photo sent with a
    /// line under a name that starts with that line's time, <c>HH-mm</c>.</summary>
    public IReadOnlyList<InboxJournalFile> Files { get; init; } = [];
}

/// <summary>One file of a journal note, as this desktop holds it.</summary>
/// <param name="Name">The name the phone gave it: <c>HH-mm &lt;file&gt;</c> for a
/// photo sent with a line.</param>
/// <param name="ContentType">Its declared type.</param>
/// <param name="LocalPath">Where it is on this machine; null while it is not.</param>
public sealed record InboxJournalFile(string Name, string ContentType, string? LocalPath);
