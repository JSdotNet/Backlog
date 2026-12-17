using System.Text.Json;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// What a run's stage executions say about the session that owned the run: only an
/// <b>inline</b> stage's recorded effort is the owner session's. The one place that reads
/// it, so the row and the detail panel agree. <see cref="TelemetryEffort"/> is read first
/// where the session's requests are in; with neither, a surface says "not recorded".
/// </summary>
public static class DeliveryRunExecutions
{
    /// <summary>
    /// The effort the owner session ran at, as its own requests reported it: the most
    /// recent main-loop request of <paramref name="sessionId"/> that carried an effort,
    /// or null where none did. Main loop is <c>query_source</c> <c>repl_main_thread</c> or
    /// <c>sdk</c>, on <paramref name="model"/> where given: a sub-agent's or a side query's
    /// effort says nothing about the session.
    /// </summary>
    public static string? TelemetryEffort(string? sessionId, IEnumerable<ClaudeApiRequest> requests, string? model = null)
    {
        ArgumentNullException.ThrowIfNull(requests);

        if (string.IsNullOrWhiteSpace(sessionId)) return null;

        var label = string.IsNullOrWhiteSpace(model) ? null : AgentModels.Label(model);

        return requests
            .Where(request => string.Equals(request.SessionId, sessionId, StringComparison.Ordinal)
                && IsMainLoop(request)
                && (label is null || (request.Model is { } used && string.Equals(AgentModels.Label(used), label, StringComparison.OrdinalIgnoreCase)))
                && !string.IsNullOrWhiteSpace(request.Effort))
            .OrderByDescending(request => request.Timestamp)
            .Select(request => request.Effort!.Trim())
            .FirstOrDefault();
    }

    private static bool IsMainLoop(ClaudeApiRequest request) =>
        DeliveryRunCosts.SubAgentOf(request) is null
        && request.QuerySource?.Trim() is { } source
        && (source.StartsWith("repl_main_thread", StringComparison.OrdinalIgnoreCase)
            || string.Equals(source, "sdk", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The effort the owner session ran at, as the latest inline stage that recorded
    /// one says, or null where none did.
    /// <para>
    /// Latest, because a session's effort can be changed while it runs and the most
    /// recent stage is the nearest thing to "now". A stage that names no mode and no
    /// agent is read as inline: it ran where the run did. Anything that is not an
    /// object, or not JSON at all, is no record.
    /// </para>
    /// </summary>
    public static string? OwnerEffort(DeliveryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        for (var index = run.Stages.Count - 1; index >= 0; index--)
        {
            if (InlineEffort(run.Stages[index].Execution) is { } effort) return effort;
        }

        return null;
    }

    private static string? InlineEffort(string? execution)
    {
        if (string.IsNullOrWhiteSpace(execution)) return null;

        try
        {
            using var document = JsonDocument.Parse(execution);
            var root = document.RootElement;

            if (root.ValueKind is not JsonValueKind.Object) return null;

            var mode = Text(root, "mode");
            var inline = mode is not null
                ? string.Equals(mode, "inline", StringComparison.OrdinalIgnoreCase)
                : Text(root, "agent") is null;

            return inline ? Text(root, "effort") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && value.ValueKind is JsonValueKind.String
        && value.GetString() is { } text
        && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;
}

/// <summary>
/// What a model is called on screen.
/// </summary>
public static partial class AgentModels
{
    /// <summary>
    /// A Claude model id as a reader names it — <c>claude-opus-5-5</c> reads "Opus 5.5",
    /// a dated snapshot drops its date, a bare alias is capitalised, and a context
    /// suffix such as <c>[1m]</c> stays. Any other id is returned as written: guessing
    /// at another vendor's naming would be inventing a name.
    /// </summary>
    public static string Label(string model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var match = ClaudeId().Match(model.Trim());
        if (!match.Success) return model.Trim();

        var family = match.Groups["family"].Value;
        var name = char.ToUpperInvariant(family[0]) + family[1..].ToLowerInvariant();
        var version = match.Groups["version"].Success
            ? " " + string.Join('.', match.Groups["version"].Value.Split('-', StringSplitOptions.RemoveEmptyEntries))
            : string.Empty;
        var suffix = match.Groups["suffix"].Success ? " " + match.Groups["suffix"].Value : string.Empty;

        return name + version + suffix;
    }

    [GeneratedRegex(@"^(?:claude-)?(?<family>opus|sonnet|haiku|fable)(?:-(?<version>\d{1,2}(?:-\d{1,2})?))?(?:-\d{8})?(?<suffix>\[[^\]]+\])?$", RegexOptions.IgnoreCase)]
    private static partial Regex ClaudeId();
}
