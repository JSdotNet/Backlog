namespace Backlog.Modules.Sessions.Contracts;

/// <summary>
/// How often Claude Code reruns <c>otelHeadersHelper</c> for the logs exporter that points at
/// this app: what the pasted settings block and the MCP channel's token retirement both write.
/// </summary>
/// <remarks>Decision: local ADR 0093 §8</remarks>
public static class ClaudeCodeTelemetryHeaders
{
    /// <summary>The environment key that sets how often Claude Code reruns
    /// <c>otelHeadersHelper</c>.</summary>
    public const string RefreshKey = "CLAUDE_CODE_OTEL_HEADERS_HELPER_DEBOUNCE_MS";

    /// <summary>How often it reruns it here, in milliseconds: under the 15-minute life of a grant
    /// token, where Claude Code's own default of 29 minutes would leave every export refused for
    /// the second half of each interval.</summary>
    public const int RefreshMilliseconds = 10 * 60 * 1000;
}
