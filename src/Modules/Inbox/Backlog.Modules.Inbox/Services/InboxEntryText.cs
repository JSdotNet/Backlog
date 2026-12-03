using System.Text;
using System.Text.RegularExpressions;

using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks;

namespace Backlog.Modules.Inbox.Services;

/// <summary>
/// An inbox item as backlog entry text (local ADR 0074 §3): the title line, the metadata
/// line and the body an item routed to the backlog becomes, and the comment a capture
/// merged into a task leaves. The Inbox decides what its item says as work; it writes
/// that in Work's published grammar (local ADR 0002, ADR 0007) through Work's own token
/// and prose writers, so a spelling only the grammar knows is never repeated here.
/// <para>
/// One entry per repository. The Tasks vocabulary lets an entry name several
/// repositories, but an inbox item assigned to two of them is two pieces of work — one
/// per codebase — rather than one piece of work about both, and a person routing it
/// expects to see two rows. The <c>repo:</c> token carries the registry id verbatim.
/// </para>
/// <para>
/// Siblings know about each other. When an item goes to two or more repositories, each
/// entry's body opens with a "Same capture in:" line for every other entry made from it,
/// and all of them carry the general tag <c>#from-inbox-</c> plus the last eight hex
/// digits of the item's id — a <c>#</c> tag, never a <c>+</c> plan tag, because the
/// siblings are one capture and not a plan. One repository or none writes neither.
/// </para>
/// <para>
/// Known and accepted: a title containing <c>#word</c> or <c>@name</c> is read by the
/// parser as a tag or a person, because that is what those sigils mean on a title line.
/// The capture said it; the entry keeps it.
/// </para>
/// </summary>
public static partial class InboxEntryText
{
    /// <summary>
    /// The item as entry text: title line, one metadata line, body, and the
    /// source URL as a trailing line the reader can follow — and, when the item
    /// arrived with files, its folder as the entry's attachment. Born a draft — the
    /// Inbox has decided the thought is work, and the backlog decides when it
    /// is ready. Tags go on as the metadata line writes them, bare and
    /// lower-case, and only those the grammar can read back as a tag (a tag
    /// opens with a letter); the rest would parse as unreadable tokens and be
    /// dropped on the next save, so they are not written at all.
    /// <para>
    /// The title is one line by the grammar's definition — the parser reads
    /// line two as the metadata line — so every run of whitespace in it,
    /// line breaks included, is written as one space. The aggregate stores a
    /// title that way already; this is the composition refusing to depend on it,
    /// because the layout it writes is its own to keep.
    /// </para>
    /// <para>
    /// The type word is the request's entry type, <c>task</c> when it names
    /// none. The captures attached to the item — archived as its duplicates —
    /// go ahead of the notes, one line each with their title and link, through
    /// Work's prose writer as the sibling lines do.
    /// </para>
    /// <para>
    /// A due date and a My Day date on the request become the <c>due:</c> and
    /// <c>myday:</c> tokens, on every entry the request makes; without them the
    /// metadata line is the plain route's.
    /// </para>
    /// <para>
    /// A completed date on the request — Done now — makes the entry <c>!done</c>
    /// and writes the tick as <c>completed:</c>, instead of <c>!draft</c>.
    /// </para>
    /// <para>
    /// A waiting-for on the request — Waiting for — becomes the
    /// <c>waiting:</c> and <c>followup:</c> tokens on every entry it makes.
    /// </para>
    /// </summary>
    public static string Compose(
        InboxRouteRequestDto request,
        string? repo,
        string? planTag = null,
        string? importItemId = null,
        IReadOnlyList<string>? after = null)
    {
        var text = new StringBuilder();

        var title = WhitespaceRun().Replace(request.Title.Trim(), " ");
        var siblings = Siblings(request, repo);

        text.Append("# ").Append(title).Append('\n');
        // Done now's entry is born over and ticked, the way the Tasks pane's
        // checkbox leaves one: `!done` and `completed:` the day it was decided.
        text.Append('`').Append(TypeWord(request.EntryType)).Append(request.CompletedOn is null ? "` `!draft`" : "` `!done`");

        IEnumerable<string> tags = request.Tags;
        if (siblings.Count > 0) tags = tags.Append(SiblingTag(request.InboxItemId));

        foreach (var tag in tags
                     .Select(tag => tag.Trim().TrimStart('#').ToLowerInvariant())
                     .Where(tag => tag.Length > 0 && char.IsAsciiLetter(tag[0]))
                     .Distinct(StringComparer.Ordinal))
        {
            text.Append(" `#").Append(tag).Append('`');
        }

        // A batch's tokens: the plan the entry belongs to, sigil and all, the
        // name it goes by inside the batch's document, and what it comes after.
        if (!string.IsNullOrWhiteSpace(planTag)) text.Append(" `").Append(planTag.Trim()).Append('`');
        if (!string.IsNullOrWhiteSpace(repo)) text.Append(" `repo:").Append(repo.Trim()).Append('`');
        if (!string.IsNullOrWhiteSpace(importItemId)) text.Append(" `id:").Append(importItemId).Append('`');
        foreach (var value in after ?? []) text.Append(" `after:").Append(value).Append('`');

        // A single route's schedule, in the grammar's own date spelling: the
        // due date, and the day the entry was picked for in My Day.
        if (request.DueOn is { } dueOn) text.Append(" `due:").Append(EntryTextParser.DateToken(dueOn)).Append('`');
        if (request.InMyDayOn is { } inMyDayOn) text.Append(" `myday:").Append(EntryTextParser.DateToken(inMyDayOn)).Append('`');
        if (request.CompletedOn is { } completedOn) text.Append(" `completed:").Append(EntryTextParser.DateToken(completedOn)).Append('`');

        // Waiting for: who the entry waits on and the follow-up day, through
        // Work's own token writer so the spelling is the one its parser reads.
        if (request.WaitingFor is { } waitingFor && WaitingFor.From(waitingFor.Who, waitingFor.FollowUpOn) is { } waiting)
        {
            foreach (var token in EntryTextParser.WaitingForTokens(waiting)) text.Append(" `").Append(token).Append('`');
        }

        text.Append('\n');

        // Ahead of the person's notes rather than after them: notes ending in an
        // open fence or a `##` chapter would otherwise swallow the lines, as
        // fenced text or as a sub-item's note. And through Work's own prose
        // writer, so nothing a title carries can make one a heading, a step or
        // a fence.
        if (siblings.Count > 0)
        {
            text.Append('\n')
                .Append(EntryTextParser.AsProse(string.Join("\n\n", siblings.Select(sibling => $"Same capture in: {sibling} — {title}"))))
                .Append('\n');
        }

        // A capture's title is what arrived and may hold anything: one line
        // each, through the same prose writer, so none of it becomes a heading,
        // a step or a fence.
        var attached = (request.Attached ?? [])
            .Select(AttachedLine)
            .Where(line => line.Length > 0)
            .ToList();
        if (attached.Count > 0)
        {
            text.Append('\n')
                .Append(EntryTextParser.AsProse(string.Join("\n\n", attached)))
                .Append('\n');
        }

        var body = request.BodyMd.Trim();
        if (body.Length > 0) text.Append('\n').Append(body).Append('\n');

        if (!string.IsNullOrWhiteSpace(request.SourceUrl))
        {
            text.Append('\n').Append("Source: ").Append(request.SourceUrl.Trim()).Append('\n');
        }

        // The attachment through Work's own writer rather than a token spelled
        // here: how a path is written on the metadata line is the grammar's
        // business, and a workspace under "My Documents" has spaces in it.
        return Attachment.From(request.AttachmentPath) is { } attachment
            ? EntryTextParser.WithAttachment(text.ToString(), attachment)
            : text.ToString();
    }

    /// <summary>The metadata line's type word for a route's entry type: the
    /// type itself when it is one a route may make, else <c>task</c>. The
    /// module refuses any other; this is the composition not letting a word
    /// it did not check reach the metadata line.</summary>
    private static string TypeWord(string? entryType) => InboxTriagePassDto.EntryTypeOf(entryType) ?? "task";

    /// <summary>One attached capture as a line of prose: its title, and its
    /// link after a dash when it arrived with one. Every whitespace run is one
    /// space, so the line stays one line.</summary>
    private static string AttachedLine(InboxAttachedDuplicateDto duplicate)
    {
        var title = WhitespaceRun().Replace((duplicate.Title ?? string.Empty).Trim(), " ");
        var link = WhitespaceRun().Replace((duplicate.SourceUrl ?? string.Empty).Trim(), " ");

        if (title.Length == 0) return link.Length == 0 ? string.Empty : $"Attached: {link}";

        return link.Length == 0 ? $"Attached: {title}" : $"Attached: {title} — {link}";
    }

    /// <summary>
    /// The capture as one comment: its title, then its link when it has one,
    /// then its notes after a blank line — the order the merge promises. The
    /// title is one line, every whitespace run in it one space, as
    /// <see cref="Compose"/> writes a routed entry's; the notes go as they were
    /// captured, and Work's comment rule decides whether they can be prose.
    /// </summary>
    public static string MergeComment(InboxMergeRequestDto request)
    {
        var text = new StringBuilder(WhitespaceRun().Replace(request.Title.Trim(), " "));

        if (!string.IsNullOrWhiteSpace(request.SourceUrl)) text.Append('\n').Append(request.SourceUrl.Trim());

        var notes = request.BodyMd.Trim();
        if (notes.Length > 0) text.Append("\n\n").Append(notes);

        return text.ToString();
    }

    /// <summary>The other repositories an entry for <paramref name="repo"/> has
    /// siblings in, in the item's order — empty for an untargeted entry or an
    /// item with one repository, which have none.</summary>
    private static List<string> Siblings(InboxRouteRequestDto request, string? repo)
    {
        if (string.IsNullOrWhiteSpace(repo) || request.RepoIds.Count < 2) return [];

        var own = repo.Trim();
        return [.. request.RepoIds
            .Select(other => other.Trim())
            .Where(other => other.Length > 0 && !string.Equals(other, own, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>The general tag every sibling of one item shares:
    /// <c>from-inbox-</c> and the last eight hex digits of the item's id.</summary>
    public static string SiblingTag(Guid inboxItemId) => "from-inbox-" + inboxItemId.ToString("N")[^8..];

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRun();
}
