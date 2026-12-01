using System.Globalization;
using System.Text.RegularExpressions;

namespace Backlog.Mobile.UI.Notes;

/// <summary>
/// The line the phone writes into a day's journal note (local ADR 0076 §7):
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

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
