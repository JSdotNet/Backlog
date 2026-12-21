using System.Text.RegularExpressions;

namespace Backlog.Modules.Work.Contracts.Tasks.Services;

/// <summary>
/// Commenting on a backlog entry: a dated line appended to the entry's own
/// prose, its steps left where they are, and a usage event recorded beside it.
/// <para>
/// One rule for every caller, the MCP <c>comment</c> tool included: pure text in, text out,
/// so a caller saves the result through the text save it already holds (local ADR 0085 §7).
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
    /// The entry text <paramref name="rawText"/> with <paramref name="text"/>, dated
    /// <paramref name="today"/>, appended to its own notes, its steps left where they are.
    /// Ask <see cref="Refusal"/> first: this does not judge the comment.
    /// <para>
    /// Spliced with <c>GetParentText</c> and <c>ReplaceParentText</c>, defined in terms of each
    /// other so they cannot disagree about where the sub-items start.
    /// </para>
    /// </summary>
    public static string Append(string rawText, string? text, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(rawText);

        var parent = EntryTextParser.GetParentText(rawText).TrimEnd('\n');
        var dated = $"{EntryTextParser.DateToken(today)}: {Normalize(text)}";

        // A blank line between the date line and whatever precedes it, so the
        // note reads as markdown rather than running on into the last paragraph
        // - and no bullet in front of it, because `- [ ]` is a sub-item in this
        // grammar and a comment is not a step somebody has to tick.
        var appended = parent.Length == 0 ? dated : $"{parent}\n\n{dated}";

        return EntryTextParser.ReplaceParentText(rawText, appended);
    }

    private static string Normalize(string? text) =>
        (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
}
