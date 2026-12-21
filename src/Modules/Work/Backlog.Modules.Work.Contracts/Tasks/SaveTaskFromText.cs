namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>SaveTaskFromText</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>SaveTaskFromTextHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SaveTaskFromText
{
    /// <summary>
    /// Writes one block of entry markdown down as an entry — creating it when
    /// <paramref name="Id"/> is null, updating it otherwise. This module, not the editor, reads
    /// the text, because the format is the context's published language (local ADR 0096).
    /// </summary>
    /// <param name="SourceInboxId">The inbox item this entry was routed from, or null for an
    /// entry typed by hand. Read on create only: an update keeps the stored provenance.</param>
    /// <param name="ExpectedUpdatedAt">The version the caller read the entry at, or
    /// null to save on whatever the store holds. Read on update only: another version
    /// refuses the save (<c>TaskItem.RequireLoadedAt</c>).</param>
    public sealed record Command(
        Guid? Id,
        string RawText,
        int Order,
        string? SourceInboxId = null,
        DateTimeOffset? ExpectedUpdatedAt = null);

    /// <summary>
    /// What a save did: the entry as it now stands, and — when the save was the one
    /// that completed a repeating occurrence — the id of the successor it created.
    /// Reported because nothing in the saved entry names the successor, so a caller
    /// showing a list need not re-query or re-derive the spawn rule. Null otherwise,
    /// a re-save of an entry already finished included.
    /// </summary>
    /// <param name="Entry">The entry as it was written down.</param>
    /// <param name="SpawnedOccurrenceId">The successor this save created, or null.</param>
    public sealed record Response(TaskView Entry, Guid? SpawnedOccurrenceId = null);
}
