using System.Text;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>What <see cref="BrainNoteLinks.SetField"/> or
/// <see cref="BrainNoteLinks.SetBody"/> made of a note's text: the new text, or the
/// reason it refused. An edit that changes nothing answers the text as it was.</summary>
/// <param name="Text">The note's text after the edit; null when refused.</param>
/// <param name="Error">Why the note is not edited; null when it is.</param>
public sealed record BrainFieldEdit(string? Text, string? Error)
{
    /// <summary>Whether the edit was made.</summary>
    public bool Edited => Error is null;
}

/// <summary>
/// The scalar fields and the body of a note — what the Books shelf reads and writes
/// (<c>.devbook/domain/brain/features.md#books</c>). Every edit keeps the rules <see cref="Append"/> keeps: the
/// top block is found and read strictly, only the field's line — or its line and the
/// block list items under it — changes, every other line and ending is put back as
/// it was read, and a block the app cannot read whole is refused rather than
/// written.
/// </summary>
public static partial class BrainNoteLinks
{
    /// <summary>
    /// The scalar fields of the note's top <c>meta</c> block, by key, each value
    /// trimmed and unquoted; a field with no value, or a list, reads as its raw
    /// text after the colon. Empty when the note has no block or the block does
    /// not parse.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ReadFields(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var lines = Split(text);
        var block = FindBlock(lines);
        if (block.Error is not null) return fields;

        for (var i = block.Open + 1; i < block.Close; i++)
        {
            var trimmed = JsTrim(lines[i].Text);
            if (trimmed.Length == 0 || trimmed[0] is '#' or '-') continue;

            var colon = trimmed.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0) continue;

            var name = JsTrim(trimmed[..colon]);
            if (name.Length == 0 || fields.ContainsKey(name)) continue;
            fields[name] = StripQuotes(JsTrim(trimmed[(colon + 1)..]));
        }

        return fields;
    }

    /// <summary>
    /// <paramref name="text"/> with the field <paramref name="key"/> of its top
    /// <c>meta</c> block set to <paramref name="value"/> — written as it is, so a
    /// flow list is passed as <c>[a, b]</c> — or emptied when it is null or blank.
    /// A field the block lacks becomes its last line; a block list under the field
    /// is replaced by the value. A value holding a line break or a control
    /// character is refused, as is a block the app cannot read whole.
    /// </summary>
    public static BrainFieldEdit SetField(string text, string key, string? value)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var item = JsTrim(value ?? string.Empty);
        if (item.Any(char.IsControl)) return new BrainFieldEdit(null, $"`{key}` cannot hold a line break.");

        var lines = Split(text);
        var block = FindBlock(lines);
        if (block.Error is { } blockError) return new BrainFieldEdit(null, blockError);

        var parsed = ParseBlock(lines, block.Open + 1, block.Close, key);
        if (parsed.Error is { } error) return new BrainFieldEdit(null, error);

        var written = item.Length == 0 ? $"{key}:" : $"{key}: {item}";
        if (parsed.KeyLine < 0)
        {
            lines.Insert(block.Close, new BrainTextLine(written, lines[block.Open].Ending));
            return Joined(lines);
        }

        // The field's own indentation is kept; its items, if it had a block list,
        // give way to the value.
        var keyLine = lines[parsed.KeyLine];
        var indent = keyLine.Text[..(keyLine.Text.Length - keyLine.Text.TrimStart().Length)];
        lines[parsed.KeyLine] = keyLine with { Text = indent + written };
        foreach (var entry in parsed.Items.OrderByDescending(entry => entry.LineIndex)) lines.RemoveAt(entry.LineIndex);

        return Joined(lines);
    }

    /// <summary>
    /// The note's body: what follows its top <c>meta</c> block, past blank lines,
    /// with its own line endings; empty when there is nothing after the block or
    /// the note has no block.
    /// </summary>
    public static string ReadBody(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var lines = Split(text);
        var block = FindBlock(lines);
        if (block.Error is not null) return string.Empty;

        var from = block.Close + 1;
        while (from < lines.Count && JsTrim(lines[from].Text).Length == 0) from++;

        var body = new StringBuilder();
        for (var i = from; i < lines.Count; i++) body.Append(lines[i].Text).Append(lines[i].Ending);
        return body.ToString().TrimEnd();
    }

    /// <summary>
    /// <paramref name="text"/> with everything after its top <c>meta</c> block
    /// replaced by <paramref name="body"/>, one blank line between, in the block's
    /// line ending and ending on one. A blank body leaves the note ending at the
    /// block. Everything up to and including the block is kept as it was read.
    /// </summary>
    public static BrainFieldEdit SetBody(string text, string? body)
    {
        ArgumentNullException.ThrowIfNull(text);

        var lines = Split(text);
        var block = FindBlock(lines);
        if (block.Error is { } blockError) return new BrainFieldEdit(null, blockError);

        var ending = lines[block.Open].Ending.Length == 0 ? "\n" : lines[block.Open].Ending;
        var kept = new StringBuilder();
        for (var i = 0; i < block.Close; i++) kept.Append(lines[i].Text).Append(lines[i].Ending);
        kept.Append(lines[block.Close].Text).Append(ending);

        var note = (body ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimEnd();
        if (note.Trim().Length > 0)
        {
            kept.Append(ending).Append(note.Replace("\n", ending, StringComparison.Ordinal)).Append(ending);
        }

        return new BrainFieldEdit(kept.ToString(), null);
    }

    /// <summary>
    /// <paramref name="text"/> with its title heading — the first level-1 heading
    /// outside a fence — reading <paramref name="title"/>, guarded as a new note's
    /// heading is (<see cref="BrainNoteText.GuardHeading"/>).
    /// </summary>
    public static BrainFieldEdit SetTitle(string text, string title)
    {
        ArgumentNullException.ThrowIfNull(text);
        var heading = BrainNoteText.TitleOf(title);
        if (heading is null) return new BrainFieldEdit(null, "A note needs a title.");

        var lines = Split(text);
        string? fence = null;
        for (var i = 0; i < lines.Count; i++)
        {
            var marker = FenceMarker().Match(lines[i].Text);
            if (fence is not null)
            {
                var closer = marker.Groups[1].Value;
                if (marker.Success && closer[0] == fence[0] && closer.Length >= fence.Length) fence = null;
                continue;
            }

            if (marker.Success)
            {
                fence = marker.Groups[1].Value;
                continue;
            }

            var match = Heading().Match(lines[i].Text);
            if (!match.Success || match.Groups[1].Length != 1) continue;

            lines[i] = lines[i] with { Text = "# " + BrainNoteText.GuardHeading(heading) };
            return Joined(lines);
        }

        return new BrainFieldEdit(null, "The note has no title heading.");
    }

    private static BrainFieldEdit Joined(List<BrainTextLine> lines)
    {
        var text = new StringBuilder();
        foreach (var line in lines) text.Append(line.Text).Append(line.Ending);
        return new BrainFieldEdit(text.ToString(), null);
    }
}
