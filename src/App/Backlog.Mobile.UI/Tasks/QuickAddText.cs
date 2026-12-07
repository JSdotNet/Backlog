using System.Globalization;
using System.Text.RegularExpressions;

namespace Backlog.Mobile.UI.Tasks;

/// <summary>
/// Reads what was typed into Today's quick add: a title and, where the words name a
/// clock time, the start of the task's agenda block today.
/// <para>
/// Times only, for today: <c>3pm</c>, <c>3 pm</c>, <c>3:30pm</c>, <c>15:00</c>,
/// <c>12am</c> and <c>12pm</c>, with an <c>at</c>, <c>by</c> or <c>on</c> right before the
/// time taken off with it. A day word such as "Friday" is not read and stays in the
/// title, so nothing here sets a date. When the words name more than one time the last
/// one is the start, the way a sentence ends on its time.
/// </para>
/// <para>
/// The title is never emptied: a time typed on its own is kept as the title and starts
/// nothing, so the person sees what they typed rather than an "Untitled" task.
/// </para>
/// </summary>
public static partial class QuickAddText
{
    /// <summary>Splits <paramref name="text"/> into the task's title and its start, or
    /// no start when the text names no clock time. Blank text gives a blank title,
    /// which the caller refuses.</summary>
    public static (string Title, TimeOnly? Start) Parse(string text)
    {
        var tidy = Tidy(text);
        if (tidy.Length == 0) return (string.Empty, null);

        var match = Times().Matches(tidy).LastOrDefault();
        if (match is null || StartOf(match) is not { } start) return (tidy, null);

        var title = Tidy(string.Concat(tidy.AsSpan(0, match.Index), " ", tidy.AsSpan(match.Index + match.Length)));

        return title.Length == 0 ? (tidy, null) : (title, start);
    }

    private static TimeOnly? StartOf(Match match)
    {
        var hour = int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture);
        var minute = match.Groups["minute"].Success
            ? int.Parse(match.Groups["minute"].Value, CultureInfo.InvariantCulture)
            : 0;

        if (match.Groups["meridiem"].Success)
        {
            // 12am is midnight and 12pm noon; every other hour adds twelve after noon.
            var pm = match.Groups["meridiem"].Value.Equals("pm", StringComparison.OrdinalIgnoreCase);
            hour = hour % 12 + (pm ? 12 : 0);
        }

        return new TimeOnly(hour, minute);
    }

    private static string Tidy(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : Spaces().Replace(text.Trim(), " ");

    /// <summary>A twelve-hour time with its am or pm (1 to 12, minutes optional), or a
    /// 24-hour <c>HH:mm</c> (00:00 to 23:59), each a word of its own so the 3 in "13pm"
    /// or the 5:00 in "25:00" is never read; with the connector word before it.</summary>
    [GeneratedRegex(
        @"(?:\b(?:at|by|on)\s+)?(?:\b(?<hour>1[0-2]|0?[1-9])(?::(?<minute>[0-5]\d))?\s?(?<meridiem>am|pm)\b|\b(?<hour>[01]?\d|2[0-3]):(?<minute>[0-5]\d)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex Times();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
