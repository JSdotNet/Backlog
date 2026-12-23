using System.Globalization;
using System.Text.RegularExpressions;

namespace Backlog.Mobile.UI.Notes;

/// <summary>
/// The line the phone writes into a day's journal note (local ADR 0092 §15):
/// <c>- HH:MM [ ] text #work</c>, the shape the desktop's Brain journal reads
/// (<c>.devbook/domain/brain/features.md#journal</c>). The phone sees no Brain
/// project, so the shape is restated here; the desktop adds <c>#phone</c> when it
/// appends the line to the day's file.
/// </summary>
public static partial class JournalLine
{
    /// <summary>A journal note's title: its day, <c>yyyy-MM-dd</c>, which the desktop
    /// reads to pick the day's file.</summary>
    public static string TitleOf(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// The line for <paramref name="text"/> written at <paramref name="time"/>: one
    /// line, its breaks and runs of whitespace folded into single spaces, with
    /// <c>[ ]</c> after the time for a task and a trailing <c>#work</c> or
    /// <c>#personal</c> for a life the words do not already end with. Null for words
    /// that are blank once folded.
    /// </summary>
    public static string? Format(TimeOnly time, string? text, string? life = null, bool isTask = false)
    {
        var words = string.IsNullOrWhiteSpace(text) ? string.Empty : Whitespace().Replace(text.Trim(), " ");
        if (words.Length == 0) return null;

        var line = "- " + time.ToString("HH:mm", CultureInfo.InvariantCulture) + " " + (isTask ? "[ ] " : string.Empty) + words;

        var tag = life?.Trim().ToLowerInvariant() switch
        {
            "work" => "#work",
            "personal" => "#personal",
            _ => null,
        };

        if (tag is not null && !words.EndsWith(tag, StringComparison.OrdinalIgnoreCase)) line += " " + tag;
        return line;
    }

    /// <summary>
    /// The name a photo sent with a journal line is attached under: the line's time,
    /// <c>HH-mm</c>, then the file's own name. The line itself names no photo — the
    /// desktop appends only the words to the day's Brain file — so the name is what
    /// ties the photo to its line on the phone's timeline (<see cref="PhotoTimes"/>).
    /// </summary>
    public static string PhotoName(TimeOnly time, string? name) =>
        time.ToString("HH-mm", CultureInfo.InvariantCulture) + " " + (string.IsNullOrWhiteSpace(name) ? "photo" : name.Trim());

    /// <summary>The times, <c>HH:mm</c>, of the lines a journal note's files were sent
    /// with, read back from the names <see cref="PhotoName"/> gave them.</summary>
    public static IReadOnlySet<string> PhotoTimes(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);

        return names
            .Select(name => PhotoStamp().Match(name ?? string.Empty))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value + ":" + match.Groups[2].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The lines of a journal note's body as the phone's timeline shows them, in the
    /// order written: each <c>- HH:MM</c> line's time, its words with the task mark and
    /// the trailing tags taken off, its life, and whether it is a task still to reach
    /// the Inbox (<c>[ ]</c>). Any other line — an indented continuation, a blank — is
    /// not an entry and is skipped.
    /// </summary>
    public static IReadOnlyList<JournalEntry> Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return [];

        var entries = new List<JournalEntry>();

        foreach (var raw in body.Split('\n'))
        {
            var match = Entry().Match(raw.TrimEnd('\r'));
            if (!match.Success) continue;

            var mark = match.Groups["mark"].Value;
            var words = match.Groups["words"].Value.Trim();
            string? life = null;

            // The tags trail the words: #phone, which the desktop adds, and the life.
            // Each is taken off once; a second life tag stays in the words.
            while (Trailing().Match(words) is { Success: true } tag)
            {
                var name = tag.Groups[1].Value.ToLowerInvariant();
                if (name != "phone")
                {
                    if (life is not null) break;
                    life = name;
                }

                words = words[..tag.Index].TrimEnd();
            }

            entries.Add(new JournalEntry(match.Groups["time"].Value, words, life, IsTask: mark == "[ ]", IsSent: mark == "[>]"));
        }

        return entries;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^-\s+(?<time>\d{2}:\d{2})\s+(?:(?<mark>\[[ >xX]\])\s+)?(?<words>.*)$")]
    private static partial Regex Entry();

    [GeneratedRegex(@"\s*#(work|personal|phone)$", RegexOptions.IgnoreCase)]
    private static partial Regex Trailing();

    [GeneratedRegex(@"^(\d{2})-(\d{2}) ")]
    private static partial Regex PhotoStamp();
}

/// <summary>One line of a journal day as the phone's timeline shows it.</summary>
/// <param name="Time">Its stamp, <c>HH:mm</c>.</param>
/// <param name="Text">Its words, without the task mark and the trailing tags.</param>
/// <param name="Life"><c>work</c>, <c>personal</c>, or null for a line with neither tag.</param>
/// <param name="IsTask">Written with <c>[ ]</c>: it reaches the Inbox at the end of the day.</param>
/// <param name="IsSent">Marked <c>[&gt;]</c>: it has already reached the Inbox.</param>
public sealed record JournalEntry(string Time, string Text, string? Life, bool IsTask, bool IsSent = false);
