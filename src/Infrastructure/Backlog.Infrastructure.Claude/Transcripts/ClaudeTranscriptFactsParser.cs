using System.Text.Json;

namespace Backlog.Infrastructure.Claude.Transcripts;

/// <summary>
/// What the session list reads out of a Claude transcript, folded one line at a time:
/// the folder and branch from the first lines that state them, how many human turns the
/// person took, and — through <see cref="ClaudeTranscriptWork"/> — the entry point,
/// the pull requests and the tokens per model.
/// <para>
/// A fold rather than a pass, so a transcript that is being written to can be read
/// from where the last read stopped: everything a later line's meaning depends on is
/// a field here. Most of it is order-dependent — the folder and branch are first-wins
/// and line-counted, a message's usage is last-wins per id and its lines can straddle
/// two reads, a pull request is first-wins per URL — so a resumed read is only right
/// if it continues this state rather than starting a new one. <see cref="Clone"/> is
/// what makes that safe: a reader keeps the state its last read left untouched, folds
/// the new lines into a copy, and keeps the copy only when the read completes.
/// </para>
/// </summary>
public sealed class ClaudeTranscriptFactsParser
{
    /// <summary>How far into a transcript to look for the folder it ran in. The
    /// first few lines are queued prompts and hooks, which carry no <c>cwd</c>; the
    /// first real turn does, and that is within a handful of lines. A cap so a
    /// transcript that never states one costs a few reads rather than its whole
    /// length.</summary>
    private const int HeaderLines = 40;

    private readonly ClaudeTranscriptWork _work;
    private string _folder = string.Empty;
    private string? _branch;
    private readonly ClaudeHumanTurns _human;

    /// <summary>The instant of every human turn so far: counted distinct, as the activity
    /// record's human turns are, so the count is that list's length.</summary>
    private readonly HashSet<DateTimeOffset> _turns;

    private int _line;

    public ClaudeTranscriptFactsParser()
    {
        _work = new ClaudeTranscriptWork();
        _human = new ClaudeHumanTurns();
        _turns = [];
    }

    private ClaudeTranscriptFactsParser(ClaudeTranscriptFactsParser other)
    {
        _work = other._work.Clone();
        _folder = other._folder;
        _branch = other._branch;
        _human = other._human.Clone();
        _turns = [.. other._turns];
        _line = other._line;
    }

    /// <summary>A copy to fold further lines into, leaving this one as it is.</summary>
    public ClaudeTranscriptFactsParser Clone() => new(this);

    /// <summary>One line of the transcript, in the order the file holds it.</summary>
    public void Observe(string text)
    {
        // The header is still only looked for in the first lines, and still only until
        // it is found. Widening the read to the whole file is about the count; a cwd
        // stated three thousand lines in would be a different session's, from a resume
        // this record has no way to attribute.
        if (_folder.Length == 0 && _line++ < HeaderLines)
        {
            var (lineFolder, lineBranch) = Header(text);

            _folder = lineFolder ?? string.Empty;
            _branch ??= lineBranch;
        }

        if (HumanTurnAt(text) is { } at) _turns.Add(at);

        _work.Observe(text);
    }

    /// <summary>
    /// What the lines folded so far establish.
    /// <para>
    /// Zero human turns is reported as absent, never as 0. A count of 0 claims a person
    /// opened this session and never spoke in it; what a transcript with nothing
    /// countable in it actually supports is that there is nothing here to count. See
    /// <c>AgentSession.TurnCount</c>, and the Session Log's invariant behind it.
    /// </para>
    /// </summary>
    public ClaudeTranscriptFacts Facts() =>
        new(_folder, _branch, _turns.Count == 0 ? null : _turns.Count)
        {
            Entrypoint = _work.Entrypoint,
            PullRequests = _work.PullRequests,
            ModelUsage = _work.ModelUsage
        };

    /// <summary>
    /// What a read that was cut short may still say.
    /// <para>
    /// Null rather than the turns counted so far. A count interrupted at line nine of
    /// ninety is not a nearly-right number, it is a wrong one with nothing on the row
    /// to say so, and a reader comparing two sessions would be comparing one real count
    /// against one lost race. The folder and branch are kept because they are complete
    /// or absent, never half-read.
    /// </para>
    /// </summary>
    public ClaudeTranscriptFacts Interrupted() =>
        new(_folder, _branch, null) { Entrypoint = _work.Entrypoint };

    /// <summary>
    /// The instant of this line when it is a human turn — the classification
    /// <see cref="ClaudeTranscriptEvents"/> lifts the activity record's human turns with,
    /// on the same terms: a conversation turn with a timestamp. Null for every other line.
    /// <para>
    /// Two substring scans before the line is parsed at all, because most lines of a
    /// transcript are neither a user turn nor a question asked, and parsing every line of
    /// 64 MB to count part of it is the version of this that is too slow to ship. Claude
    /// writes compact JSON, so these are the exact bytes such a line carries; a future
    /// format that spaced its separators would fail the filter and the count would go
    /// absent rather than wrong.
    /// </para>
    /// </summary>
    private DateTimeOffset? HumanTurnAt(string line)
    {
        if (line.Length == 0 || line[0] is not '{') return null;

        if (!line.Contains("\"type\":\"user\"", StringComparison.Ordinal)
            && !line.Contains("AskUserQuestion", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(line);

            var root = document.RootElement;

            if (root.ValueKind is not JsonValueKind.Object) return null;

            if (!root.TryGetProperty("timestamp", out var stamp)
                || stamp.ValueKind is not JsonValueKind.String
                || !stamp.TryGetDateTimeOffset(out var at))
            {
                return null;
            }

            return _human.Observe(root, ClaudeJson.Text(root, "type")) ? at : null;
        }
        catch (JsonException)
        {
            // A half-written last line, or a line this reader does not understand. It
            // is not counted, which loses at most one turn off a running session's
            // count and never invents one.
            return null;
        }
    }

    private static (string? Folder, string? Branch) Header(string line)
    {
        if (line.Length == 0 || line[0] is not '{') return (null, null);

        try
        {
            using var document = JsonDocument.Parse(line);

            return document.RootElement.ValueKind is JsonValueKind.Object
                ? (ClaudeJson.Text(document.RootElement, "cwd"), ClaudeJson.Text(document.RootElement, "gitBranch"))
                : (null, null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }
}
