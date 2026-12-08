using System.Text.Json;

namespace Backlog.Infrastructure.Claude.Transcripts;

/// <summary>
/// What a Claude transcript says about the work a session did, gathered on the same
/// pass that counts its turns: where it ran, the pull requests it linked, the tokens
/// it spent per model, and how full its context was and how often it was compacted.
/// <para>
/// Every line is tested with a substring before it is parsed, the way the turn count is:
/// three lines in four are none of these, and parsing every line of a large transcript is
/// the cost the facts cache exists to pay once rather than on every read.
/// </para>
/// </summary>
public sealed class ClaudeTranscriptWork
{
    private readonly Dictionary<string, ClaudePullRequestLink> _pullRequests;

    /// <summary>The last usage seen per message id — the lines of one message repeat it.</summary>
    private readonly Dictionary<string, (string Model, long Input, long Output, long CacheCreation, long CacheRead)> _messages;

    /// <summary>The id of the main-chain message the latest usage line belonged to: the
    /// context now is that message's, at its last usage.</summary>
    private string? _lastMessage;

    private int _compactions;
    private string? _lastCompactionTrigger;
    private long? _lastCompactionPreTokens;

    /// <summary>Whether a main-chain compaction came after the last main-chain message: until
    /// the next message, the context now is the size it was compacted to.</summary>
    private bool _compactedSinceLastMessage;
    private long? _lastCompactionPostTokens;

    public ClaudeTranscriptWork()
    {
        _pullRequests = new(StringComparer.OrdinalIgnoreCase);
        _messages = new(StringComparer.Ordinal);
    }

    private ClaudeTranscriptWork(ClaudeTranscriptWork other)
    {
        _pullRequests = new(other._pullRequests, StringComparer.OrdinalIgnoreCase);
        _messages = new(other._messages, StringComparer.Ordinal);
        Entrypoint = other.Entrypoint;
        _lastMessage = other._lastMessage;
        _compactions = other._compactions;
        _lastCompactionTrigger = other._lastCompactionTrigger;
        _lastCompactionPreTokens = other._lastCompactionPreTokens;
        _compactedSinceLastMessage = other._compactedSinceLastMessage;
        _lastCompactionPostTokens = other._lastCompactionPostTokens;
    }

    public string? Entrypoint { get; private set; }

    /// <summary>A copy to observe further lines with, leaving this one as it is — so a
    /// read resumed from where the last one stopped carries every first-wins and
    /// last-wins choice the earlier lines made, and a read that fails part way changes
    /// nothing the last complete one left.</summary>
    public ClaudeTranscriptWork Clone() => new(this);

    public void Observe(string line)
    {
        if (line.Length == 0 || line[0] is not '{') return;

        var entrypoint = Entrypoint is null && line.Contains("\"entrypoint\":\"", StringComparison.Ordinal);
        var pullRequest = line.Contains("\"type\":\"pr-link\"", StringComparison.Ordinal);
        var usage = line.Contains("\"type\":\"assistant\"", StringComparison.Ordinal) && line.Contains("\"usage\":{", StringComparison.Ordinal);
        var compaction = line.Contains("\"subtype\":\"compact_boundary\"", StringComparison.Ordinal);

        if (!entrypoint && !pullRequest && !usage && !compaction) return;

        try
        {
            using var document = JsonDocument.Parse(line);

            var root = document.RootElement;

            if (root.ValueKind is not JsonValueKind.Object) return;

            if (entrypoint) Entrypoint = ClaudeJson.NonBlankText(root, "entrypoint");
            if (pullRequest) PullRequest(root);
            if (usage) Usage(root);
            if (compaction) Compaction(root);
        }
        catch (JsonException)
        {
            // A half-written last line: it costs this line's facts and nothing else.
        }
    }

    public IReadOnlyList<ClaudePullRequestLink> PullRequests =>
        [.. _pullRequests.Values.OrderBy(pullRequest => pullRequest.LinkedAt ?? DateTimeOffset.MaxValue)];

    public IReadOnlyList<ClaudeModelUsage> ModelUsage =>
    [
        .. _messages.Values
            .GroupBy(message => message.Model, StringComparer.Ordinal)
            .Select(model => new ClaudeModelUsage(
                model.Key,
                model.Sum(message => message.Input),
                model.Sum(message => message.Output),
                model.Sum(message => message.CacheCreation),
                model.Sum(message => message.CacheRead)))
            .OrderBy(model => model.Model, StringComparer.Ordinal)
    ];

    /// <summary>
    /// How full the session's context was: the last main-chain message's input, cache read
    /// and cache creation, the largest that sum got, and the compactions — or null where no
    /// main-chain message reported usage. Never a reading of zero standing in for none.
    /// <para>
    /// The same sum the delivery run gauge samples: everything the model was sent for that
    /// answer. After a compaction the next message carries the compacted context, so the
    /// reading now is the latest message's and never the size before it. Between a
    /// compaction and the next message it is the size the boundary's <c>postTokens</c>
    /// says the context was compacted to, or unknown where the boundary states none.
    /// </para>
    /// </summary>
    public ClaudeContextReading? Context =>
        _lastMessage is null || !_messages.TryGetValue(_lastMessage, out var last)
            ? null
            : new ClaudeContextReading(
                _compactedSinceLastMessage ? _lastCompactionPostTokens : ContextOf(last),
                _messages.Values.Max(ContextOf))
            {
                Compactions = _compactions,
                LastCompactionTrigger = _lastCompactionTrigger,
                LastCompactionPreTokens = _lastCompactionPreTokens
            };

    private static long ContextOf((string Model, long Input, long Output, long CacheCreation, long CacheRead) message) =>
        message.Input + message.CacheRead + message.CacheCreation;

    private void PullRequest(JsonElement root)
    {
        if (ClaudeJson.NonBlankText(root, "type") is not "pr-link") return;

        var url = ClaudeJson.NonBlankText(root, "prUrl");
        var repository = ClaudeJson.NonBlankText(root, "prRepository");

        if (url is null || repository is null) return;
        if (!root.TryGetProperty("prNumber", out var number) || number.ValueKind is not JsonValueKind.Number || !number.TryGetInt32(out var value)) return;

        var at = root.TryGetProperty("timestamp", out var stamp) && stamp.ValueKind is JsonValueKind.String && stamp.TryGetDateTimeOffset(out var parsed)
            ? parsed
            : (DateTimeOffset?)null;

        // The first time a pull request was linked is when the session took it on; a
        // later line naming it again is the same link.
        _pullRequests.TryAdd(url, new ClaudePullRequestLink(repository, value, url, at));
    }

    private void Usage(JsonElement root)
    {
        if (ClaudeJson.NonBlankText(root, "type") is not "assistant") return;

        // A sidechain's spend is its own agent's, and written to its own transcript too.
        if (root.TryGetProperty("isSidechain", out var sidechain) && sidechain.ValueKind is JsonValueKind.True) return;

        if (!root.TryGetProperty("message", out var message) || message.ValueKind is not JsonValueKind.Object) return;

        // "<synthetic>" is the assistant's own bookkeeping — a refusal, an interruption —
        // and every figure on it is zero.
        var model = ClaudeJson.NonBlankText(message, "model");
        var id = ClaudeJson.NonBlankText(message, "id");

        if (model is null || id is null || model.StartsWith('<')) return;
        if (!message.TryGetProperty("usage", out var usage) || usage.ValueKind is not JsonValueKind.Object) return;

        _messages[id] = (
            model,
            Count(usage, "input_tokens"),
            Count(usage, "output_tokens"),
            Count(usage, "cache_creation_input_tokens"),
            Count(usage, "cache_read_input_tokens"));
        _lastMessage = id;
        _compactedSinceLastMessage = false;
    }

    private void Compaction(JsonElement root)
    {
        if (ClaudeJson.NonBlankText(root, "type") is not "system" || ClaudeJson.NonBlankText(root, "subtype") is not "compact_boundary") return;

        // A sidechain's context is its own agent's, as its usage is.
        if (root.TryGetProperty("isSidechain", out var sidechain) && sidechain.ValueKind is JsonValueKind.True) return;

        _compactions++;
        _compactedSinceLastMessage = true;

        if (root.TryGetProperty("compactMetadata", out var metadata) && metadata.ValueKind is JsonValueKind.Object)
        {
            _lastCompactionTrigger = ClaudeJson.NonBlankText(metadata, "trigger");
            _lastCompactionPreTokens = Tokens(metadata, "preTokens");
            _lastCompactionPostTokens = Tokens(metadata, "postTokens");
        }
        else
        {
            _lastCompactionTrigger = null;
            _lastCompactionPreTokens = null;
            _lastCompactionPostTokens = null;
        }
    }

    private static long? Tokens(JsonElement metadata, string name) =>
        metadata.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.Number && value.TryGetInt64(out var tokens)
            ? tokens
            : null;

    private static long Count(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.Number && value.TryGetInt64(out var count) ? count : 0;
}
