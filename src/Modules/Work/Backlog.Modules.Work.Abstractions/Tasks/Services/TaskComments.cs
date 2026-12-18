using System.Text.RegularExpressions;

using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// Commenting on a backlog entry: a dated line appended to the entry's own
/// prose, its steps left where they are, and a usage event recorded beside it.
/// <para>
/// One rule for every caller, the MCP <c>comment</c> tool included. Written over
/// <see cref="ITaskItems"/> rather than on it, so every host's test double keeps composing.
/// </para>
/// </summary>
public static class TaskComments
{
    /// <summary>Asked when no entry has the id.</summary>
    public const string NotFoundCode = "item.not_found";

    /// <summary>Asked when the comment says nothing.</summary>
    public const string RequiredCode = "comment.required";

    /// <summary>Asked when a line of the comment would become structure.</summary>
    public const string NotProseCode = "comment.not_prose";

    /// <summary>The line shapes a comment may not contain: a heading, a checklist item and an opening
    /// fence, which would swallow every chapter below it. Refused rather than escaped, so the entry
    /// never stores something other than what the caller said. <c>#deploy</c> is a tag, not a heading.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-comment-cannot-change-a-tasks-steps</remarks>
    private static readonly Regex Structure = new(
        @"^(?:#{1,6}[ \t]|[-*][ \t]+\[[ xX]\][ \t]|```)",
        RegexOptions.Compiled);

    /// <summary>
    /// Why <paramref name="text"/> cannot be a comment, or null when it can.
    /// Needs no entry, so a caller about to change something of its own can ask
    /// it before it does.
    /// </summary>
    public static Error? Refusal(string? text)
    {
        var note = Normalize(text);

        if (note.Length == 0)
        {
            return Error.Validation(RequiredCode, "A comment needs something to say.");
        }

        if (Array.Find(note.Split('\n'), line => Structure.IsMatch(line.TrimStart())) is { } structural)
        {
            return Error.Validation(
                NotProseCode,
                $"A comment is prose, and this line would become part of the entry itself: '{structural.Trim()}'. "
                + "Headings, checklist items and fences are how chapters and sub-items are written, so a note "
                + "carrying one would restructure the entry rather than annotate it. Say it without the marker.");
        }

        return null;
    }

    /// <summary>
    /// Appends <paramref name="text"/>, dated <paramref name="today"/>, to the
    /// entry <paramref name="id"/>'s notes and records <paramref name="usageAction"/>
    /// as a use of it. Answers the entry as saved.
    /// <para>
    /// Spliced with <c>GetParentText</c> and <c>ReplaceParentText</c>, defined in terms of each
    /// other so they cannot disagree about where the sub-items start. Usage is recorded only
    /// after a save that succeeded.
    /// </para>
    /// </summary>
    public static Task<Result<TaskItemDto>> CommentAsync(
        this ITaskItems entries,
        Guid id,
        string? text,
        DateOnly today,
        string usageAction,
        CancellationToken cancellationToken = default) =>
        entries.CommentAsync(id, text, today, usageAction, expectedUpdatedAt: null, cancellationToken);

    /// <summary>
    /// Comments as the overload above does, saved only while the store still holds
    /// <paramref name="expectedUpdatedAt"/> — the <see cref="ITaskItems.GetUpdatedAtAsync"/>
    /// the caller read before it decided what to say — and refused with
    /// <see cref="StaleTaskWrites.StaleWrite"/> otherwise. Null saves on whatever the
    /// store holds.
    /// </summary>
    public static async Task<Result<TaskItemDto>> CommentAsync(
        this ITaskItems entries,
        Guid id,
        string? text,
        DateOnly today,
        string usageAction,
        DateTimeOffset? expectedUpdatedAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentException.ThrowIfNullOrWhiteSpace(usageAction);

        // The entry first, then the text: a comment on nothing is answered as
        // nothing, whatever it said.
        if (await entries.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return Result.Failure<TaskItemDto>(Error.NotFound(NotFoundCode, $"No backlog entry has the id '{id}'."));
        }

        if (Refusal(text) is { } refused) return Result.Failure<TaskItemDto>(refused);

        var raw = EntryTextParser.ToRawText(entry);
        var parent = EntryTextParser.GetParentText(raw).TrimEnd('\n');
        var note = Normalize(text);
        var dated = $"{EntryTextParser.DateToken(today)}: {note}";

        // A blank line between the date line and whatever precedes it, so the
        // note reads as markdown rather than running on into the last paragraph
        // - and no bullet in front of it, because `- [ ]` is a sub-item in this
        // grammar and a comment is not a step somebody has to tick.
        var appended = parent.Length == 0 ? dated : $"{parent}\n\n{dated}";

        var commented = EntryTextParser.ReplaceParentText(raw, appended);

        var saved = await (expectedUpdatedAt is { } version
                ? entries.SaveFromTextAsync(entry.Id, commented, entry.Order, version, cancellationToken)
                : entries.SaveFromTextAsync(entry.Id, commented, entry.Order, cancellationToken: cancellationToken))
            .ConfigureAwait(false);

        return saved switch
        {
            Ok<SavedTaskDto>(var savedTask) => await RecordedAsync(savedTask).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<TaskItemDto>> RecordedAsync(SavedTaskDto savedTask)
        {
            await entries.RecordUsageAsync(entry.Id, usageAction, cancellationToken).ConfigureAwait(false);

            return savedTask.Entry;
        }
    }

    private static string Normalize(string? text) =>
        (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
}
