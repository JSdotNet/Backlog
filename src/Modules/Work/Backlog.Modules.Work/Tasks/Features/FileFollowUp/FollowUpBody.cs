using System.Text.RegularExpressions;

namespace Backlog.Modules.Work.Tasks.Features.FileFollowUp;

/// <summary>
/// The person's words as a follow-up's body: kept as plain text, never read back as structure.
/// <para>
/// Escaped, never refused: the answer was already sent, and nobody is there to be told.
/// A backslash goes before what <c>EntryTextParser</c> would read as structure; ordinary
/// prose such as <c>C#</c> or <c>2+2</c> is left as typed.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-the-persons-words-stay-body-text</remarks>
internal static partial class FollowUpBody
{
    /// <summary>The words, line endings normalised and trimmed, each line escaped
    /// where the grammar would read it as more than text.</summary>
    public static string From(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim().Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = Escape(lines[i]);
        }

        return string.Join('\n', lines);
    }

    private static string Escape(string line)
    {
        var indent = line.Length - line.TrimStart().Length;
        var lead = line[..indent];
        var rest = line[indent..];

        // A line of backtick tokens: every backtick is escaped, so the line is no
        // metadata line to the grammar and no row of code spans to the read view —
        // escaping the first alone would leave "` `" between two tokens as a span.
        if (MetadataLine().IsMatch(rest)) return lead + rest.Replace("`", "\\`", StringComparison.Ordinal);

        // A fence: the opening backtick (or tilde) is escaped, so the line does not
        // start the way the grammar looks for, and what is left is too short to open
        // a code span or a strikethrough.
        if (rest.StartsWith("```", StringComparison.Ordinal) || rest.StartsWith("~~~", StringComparison.Ordinal))
        {
            return lead + "\\" + rest;
        }

        // A list item that opens with a checkbox: the marker is escaped, so the line
        // is a paragraph that reads "- [ ] …" rather than a step.
        if (ChecklistLine().IsMatch(rest)) rest = "\\" + rest;

        // A heading — any level, which also covers the `# ` that would start a second
        // entry — and every tag token: each `#` or `+` that opens a word with nothing
        // welded to its left.
        return lead + TagSigil().Replace(rest, "\\$1");
    }

    [GeneratedRegex(@"^(\s*`[^`\n]+`\s*)+$")]
    private static partial Regex MetadataLine();

    [GeneratedRegex(@"^[-*+][ \t]+\[( |x|X)\]")]
    private static partial Regex ChecklistLine();

    /// <summary>A <c>#</c> at the start of the text or after whitespace — a heading
    /// marker or a general tag — or a <c>+</c> there that opens a word, a plan tag.</summary>
    [GeneratedRegex(@"(?<!\S)(#|\+(?=[A-Za-z]))")]
    private static partial Regex TagSigil();
}
