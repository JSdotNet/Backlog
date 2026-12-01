namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// The Brain's inbox area as a clarify queue
/// (<c>.devbook/domain/brain/features.md#clarify-queue</c>, local ADR 0054, ADR 0076
/// §5): the notes waiting in it, and the three moves a clarify decision makes with
/// one — filed at a home, added to today's journal, or set aside as processed. Each
/// move ends the same way tend-brain ends one: the original is stamped
/// <c>filed: YYYY-MM-DD</c> and moved, words unchanged, to
/// <see cref="BrainInboxNotes.ProcessedFolder"/>.
/// <para>
/// A Brain that is not set up, a note that is not in the inbox area, a home that is
/// not one of the Brain's areas or a folder below one, or a file that cannot be
/// written is answered as a refusal in words, never thrown. A host that composes
/// none keeps the inbox tab a folder of notes like any other.
/// </para>
/// </summary>
public interface IBrainInbox
{
    /// <summary>The notes in the inbox area, its subfolders included, dot-folders
    /// left out. Empty while the Brain is not set up. Never throws.</summary>
    Task<IReadOnlyList<BrainInboxNote>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes the note's copy into <paramref name="folder"/> (from the
    /// Brain's root) as <see cref="BrainInboxNotes.Copy"/> shapes it, then stamps
    /// the original and moves it to the processed folder.</summary>
    Task<BrainInboxMove> FileAsync(string notePath, string folder, CancellationToken cancellationToken = default);

    /// <summary>Appends the note to today's journal day, creating the day when it
    /// is the first, then stamps the original and moves it.</summary>
    Task<BrainInboxMove> JournalAsync(string notePath, CancellationToken cancellationToken = default);

    /// <summary>Stamps the original and moves it to the processed folder: Trash,
    /// kept findable.</summary>
    Task<BrainInboxMove> ProcessAsync(string notePath, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a clarify move did: where the copy or the journal day is (null for a plain
/// processing), where the original went, or why nothing moved.
/// </summary>
public sealed record BrainInboxMove
{
    private BrainInboxMove(string? written, string? processed, string? error)
    {
        Written = written;
        Processed = processed;
        Error = error;
    }

    /// <summary>The copy or the journal day written, from the Brain's root; null when none was.</summary>
    public string? Written { get; }

    /// <summary>Where the stamped original now is; null when refused.</summary>
    public string? Processed { get; }

    /// <summary>Why nothing moved; null when the move was made.</summary>
    public string? Error { get; }

    /// <summary>Whether the move was made.</summary>
    public bool Moved => Error is null;

    public static BrainInboxMove Done(string? written, string processed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(processed);
        return new BrainInboxMove(written, processed, null);
    }

    public static BrainInboxMove Refused(string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        return new BrainInboxMove(null, null, error);
    }
}
