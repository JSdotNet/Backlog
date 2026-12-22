using System.ComponentModel;
using System.Globalization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Brain.Mcp;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Brain;

/// <summary>
/// <c>list_brain_reviews</c>: the notes whose review date has come, read from the Brain's database, and the
/// project notes of finished plans still to archive (local ADR 0100 §6, local ADR 0092 §12).
/// </summary>
/// <remarks>Rule: .devbook/domain/brain/features.md#mcp-brain-scope. Brain-only, as <c>capture_note</c> is, so it
/// takes no repository: no repository note has a review date.</remarks>
public static class ListBrainReviews
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string? On = null);

    /// <summary>Reads the review dates against the day asked for, today by default.</summary>
    /// <param name="brain">The Brain's folder; null where the host composed no Brain, and then the tool refuses.</param>
    /// <param name="reviews">The review dates over the Brain's database; null likewise.</param>
    /// <param name="clock">What "today" is; optional so a test can pin it.</param>
    /// <param name="projectNotes">The finished plans' project notes; null in a host without a roadmap.</param>
    public sealed class Handler(
        IDevbookPersonalSource? brain = null,
        IBrainReviewDates? reviews = null,
        TimeProvider? clock = null,
        IRoadmapProjectNoteArchive? projectNotes = null) : IQueryHandler<Query, BrainReviewsPayload>
    {
        public async Task<BrainReviewsPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var on = query.On;

            if (reviews is null || brain is null)
            {
                throw McpFailure.From(Error.NotFound("brain.unavailable", BrainMcpTools.NoBrainHere));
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

            var answer = await reviews.DueAsync(today, cancellationToken).ConfigureAwait(false);

            // A finished plan's project note still in the projects area (local ADR 0092
            // §12): offered once in the app, and listed here every week until it moves.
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

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, BrainReviewsPayload> handler)
    {
        public const string Name = "list_brain_reviews";

        // Read-only and idempotent: it reads the Brain's database and nothing else,
        // and no writer of the Brain sets the field it reads (local ADR 0100 §6).
        // Closed, because the Brain is a folder on this machine.
        [McpServerTool(Name = Name, Title = "List the Brain notes due for review", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Lists the Brain notes whose review date has come — the review: YYYY-MM-DD a note's top meta block names, "
            + "on or before the given day — oldest date first, each with its path from the Brain's root, which "
            + "devbook_read_chapter takes under " + BrainNoteAddress.Scope + ". A note whose review value is no date is "
            + "listed under warnings and left out of the due list; it is never an error. toArchive lists the project "
            + "notes of finished plans still in the projects area, to move to the archive. Read-only: nothing sets a "
            + "review date but the person and their agent, editing the note.")]
        public Task<BrainReviewsPayload> ListBrainReviewsAsync(
            [Description("The day to compare against, as YYYY-MM-DD. Optional: today, on this machine's clock.")]
            string? on = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(on), cancellationToken);
    }
}
