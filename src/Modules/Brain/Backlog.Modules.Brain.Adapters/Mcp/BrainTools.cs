using System.ComponentModel;
using System.Globalization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Results;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Brain.Adapters.Mcp;

/// <summary>
/// The Brain's own two tools: <c>capture_note</c>, a new note in the Brain's inbox area, and
/// <c>list_brain_reviews</c>, the notes whose review date has come (local ADR 0054 §6).
/// <para>
/// The Brain is otherwise a scope of the devbook tools — <c>#brain</c> on every tool that
/// takes a repository — and those stay the Devbook's, read through
/// <see cref="IDevbookPersonalSource"/>, which this module answers. These two need the
/// Brain's own ports, so they ship from the Brain's adapters (local ADR 0074 §2) and the
/// Devbook names no Brain concept (local ADR 0040). A group of their own, always listed as
/// the devbook tools are: the Brain has no switch of its own.
/// </para>
/// <para>
/// <see cref="CaptureNoteAsync"/> writes through <see cref="IBrainNoteWriter"/> — the writer
/// the pane's Capture and Inbox triage's To Brain go through — which creates a file and never
/// opens an existing one, so no chapter and no fence is touched by it.
/// </para>
/// </summary>
[McpServerToolType]
public sealed class BrainTools(
    IDevbookPersonalSource? brain = null,
    IBrainNoteWriter? brainNotes = null,
    IBrainReviewDates? brainReviews = null,
    TimeProvider? clock = null,
    IRoadmapProjectNoteArchive? projectNotes = null)
{
    internal const string CaptureNote = "capture_note";
    internal const string ListBrainReviews = "list_brain_reviews";

    /// <summary>What a Brain answer says when this host composed no Brain.</summary>
    private const string NoBrainHere = "The Brain is not available in this host.";

    // A write, and neither idempotent nor destructive. Not idempotent because a
    // second call with the same title is a second note — the writer never
    // overwrites, it takes the next free name — so a client must not retry one
    // that may have landed. Not destructive for the same reason: nothing that was
    // there is changed. Closed, because the Brain is a folder on this machine and
    // nothing on this path can reach GitHub.
    [McpServerTool(
        Name = CaptureNote,
        Title = "Capture a note into the Brain",
        ReadOnly = false,
        Idempotent = false,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Writes a new note into the Brain's inbox area — the person's own notes outside every repository — with the "
        + "title as its heading and the body below it, as the app's own Capture does. Never overwrites: a title whose "
        + "file name is taken gets the next free one, so calling this twice writes two notes. Answers the note's path "
        + "from the Brain's root, which read_knowledge_chapter takes under " + BrainNoteAddress.Scope + ". For an action "
        + "the person still has to clarify, use the Inbox's capture_to_inbox instead.")]
    public async Task<CapturedNotePayload> CaptureNoteAsync(
        [Description("The note's title: one line, which is also what its file name is made from.")]
        string title,
        [Description("The note's body, in Markdown. Optional. A line that would become a heading or a fence is kept as text.")]
        string? body = null,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        if (brainNotes is null)
        {
            throw McpFailure.From(Error.NotFound("brain.unavailable", NoBrainHere));
        }

        // Manual: BrainNoteSource names the pane's Capture and an assistant's
        // capture tool as one source, because both are somebody deciding to write
        // a note rather than a note arriving from somewhere else.
        var written = await brainNotes
            .WriteAsync(new BrainNoteDraft(title, body, BrainNoteSource.Manual), cancellationToken)
            .ConfigureAwait(false);

        // In the writer's own words: a blank title, no Brain set, a folder that
        // cannot be written are each something the person can fix, and the
        // writer already says how. Checked here rather than before the call, so
        // the guard on the text stays the one the pane's Capture meets.
        if (written.RelativePath is not { } path)
        {
            throw McpFailure.From(Error.Validation(
                "brain.capture_refused",
                written.Error ?? "The note was not written."));
        }

        return new CapturedNotePayload(path, BrainNoteText.TitleOf(title) ?? title);
    }

    // Read-only and idempotent: it reads the Brain's database and nothing else,
    // and no writer of the Brain sets the field it reads (local ADR 0054 §6).
    // Closed, because the Brain is a folder on this machine. Brain-only, as
    // capture_note is, so it takes no repository: no repository note has a review
    // date.
    [McpServerTool(Name = ListBrainReviews, Title = "List the Brain notes due for review", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "Lists the Brain notes whose review date has come — the review: YYYY-MM-DD a note's top meta block names, "
        + "on or before the given day — oldest date first, each with its path from the Brain's root, which "
        + "read_knowledge_chapter takes under " + BrainNoteAddress.Scope + ". A note whose review value is no date is "
        + "listed under warnings and left out of the due list; it is never an error. toArchive lists the project "
        + "notes of finished plans still in the projects area, to move to the archive. Read-only: nothing sets a "
        + "review date but the person and their agent, editing the note.")]
    public async Task<BrainReviewsPayload> ListBrainReviewsAsync(
        [Description("The day to compare against, as YYYY-MM-DD. Optional: today, on this machine's clock.")]
        string? on = null,
        CancellationToken cancellationToken = default)
    {
        if (brainReviews is null || brain is null)
        {
            throw McpFailure.From(Error.NotFound("brain.unavailable", NoBrainHere));
        }

        if (string.IsNullOrWhiteSpace(brain.Root))
        {
            throw McpFailure.From(Error.NotFound(
                "brain.not_set",
                "No Brain folder is set. The person chooses one in Backlog's Brain pane or Settings."));
        }

        DateOnly today;
        if (string.IsNullOrWhiteSpace(on))
        {
            today = DateOnly.FromDateTime((clock ?? TimeProvider.System).GetLocalNow().DateTime);
        }
        else if (BrainReviewDate.Parse(on) is { } asked)
        {
            today = asked;
        }
        else
        {
            throw McpFailure.From(Error.Validation(
                "brain.review_day_invalid",
                $"\"{on}\" is not a YYYY-MM-DD date. Leave it out for today."));
        }

        var answer = await brainReviews.DueAsync(today, cancellationToken).ConfigureAwait(false);

        // A finished plan's project note still in the projects area (local ADR 0052
        // §5): offered once in the app, and listed here every week until it moves.
        var finished = projectNotes is null
            ? []
            : await projectNotes.FinishedAsync(cancellationToken).ConfigureAwait(false);

        return new BrainReviewsPayload(
            today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            [.. answer.Due.Select(note => new BrainReviewPayload(note.NotePath, note.Title, note.Review.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))],
            [.. answer.Unreadable.Select(note => new BrainReviewWarningPayload(note.NotePath, note.Title, note.Value, note.Message))],
            [.. finished.Select(note => new BrainArchiveCandidatePayload(note.NotePath, note.NoteTitle, note.PlanTitle))]);
    }
}
