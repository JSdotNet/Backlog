using System.Text;
using System.Text.RegularExpressions;

using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks;

namespace Backlog.Modules.Inbox.Services;

/// <summary>
/// An inbox item as backlog entry text (local ADR 0085 §10), written in Work's published grammar (local ADR 0096,
/// local ADR 0096) through Work's own token and prose writers. One entry per repository, siblings naming each
/// other (.devbook/domain/inbox/requirements.md#requirement-sibling-tasks-name-each-other-and-share-a-tag); the
/// <c>repo:</c> token carries the registry id verbatim. Accepted: a <c>#word</c> or <c>@name</c> in the title is read
/// by the parser as a tag or a person — the capture said it, and the entry keeps it.
/// </summary>
public static partial class InboxEntryText
{
    /// <summary>
    /// The item as entry text: title line, one metadata line, body, and the source URL as a trailing line —
    /// and, when the item has files, its folder as the entry's attachment. Born <c>!draft</c>, or <c>!done</c> with
    /// <c>completed:</c> for Done now. Only tags the grammar reads back as tags (opening with a letter) are written.
    /// The title is written as one line whatever the aggregate stored, since the layout is this writer's to keep.
    /// The type word is the request's entry type, <c>task</c> by default; attached duplicates go ahead of the notes,
    /// one line each; the request's due, My Day and waiting-for become <c>due:</c>, <c>myday:</c>, <c>waiting:</c>
    /// and <c>followup:</c> tokens on every entry it makes.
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
    private static string TypeWord(string? entryType) => InboxEntryTypes.Of(entryType) ?? "task";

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
