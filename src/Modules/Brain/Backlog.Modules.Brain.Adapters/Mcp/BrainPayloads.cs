namespace Backlog.Modules.Brain.Adapters.Mcp;

/// <summary>
/// A note <c>capture_note</c> wrote into the Brain's inbox area.
/// </summary>
/// <param name="Path">The note's path relative to the Brain's root, with <c>/</c>
/// between segments (<c>_inbox/ideas-for-the-sync.md</c>) — the spelling
/// <c>read_knowledge_chapter</c> takes under <c>#brain</c>, so a session can read
/// back what it wrote without translating it.</param>
/// <param name="Title">The title as the note's heading carries it: one line, the
/// whitespace the writer folds already folded.</param>
public sealed record CapturedNotePayload(string Path, string Title);

/// <summary>What <c>list_brain_reviews</c> answers (local ADR 0054 §6).</summary>
/// <param name="On">The day the review dates were compared against, <c>YYYY-MM-DD</c>.</param>
/// <param name="Due">The notes whose review date is that day or earlier, oldest first.</param>
/// <param name="Warnings">The notes whose <c>review</c> value is no date, left out of <paramref name="Due"/>.</param>
/// <param name="ToArchive">The project notes of finished plans still in the projects
/// area, to move to the archive (local ADR 0092 §12); empty where no Brain or no plan
/// reads them.</param>
public sealed record BrainReviewsPayload(
    string On,
    IReadOnlyList<BrainReviewPayload> Due,
    IReadOnlyList<BrainReviewWarningPayload> Warnings,
    IReadOnlyList<BrainArchiveCandidatePayload>? ToArchive = null);

/// <summary>A finished plan's project note, still in the Brain's projects area.</summary>
/// <param name="Path">The note's path from the Brain's root.</param>
/// <param name="Title">The note's title.</param>
/// <param name="Plan">The title of the finished plan that gathers it.</param>
public sealed record BrainArchiveCandidatePayload(string Path, string Title, string Plan);

/// <summary>One Brain note whose review date has come.</summary>
/// <param name="Path">The note's path from the Brain's root, as <c>read_knowledge_chapter</c> takes it under <c>#brain</c>.</param>
/// <param name="Title">The note's title.</param>
/// <param name="Review">The date its <c>review</c> field names, <c>YYYY-MM-DD</c>.</param>
public sealed record BrainReviewPayload(string Path, string Title, string Review);

/// <summary>One Brain note whose <c>review</c> value does not read as a date.</summary>
/// <param name="Path">The note's path from the Brain's root.</param>
/// <param name="Title">The note's title.</param>
/// <param name="Value">The value as the note writes it.</param>
/// <param name="Message">The warning in words.</param>
public sealed record BrainReviewWarningPayload(string Path, string Title, string Value, string Message);
