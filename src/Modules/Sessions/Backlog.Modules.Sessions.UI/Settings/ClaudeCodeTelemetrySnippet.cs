using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Backlog.Modules.Sessions.UI;

/// <summary>
/// The Claude Code settings block that points its OpenTelemetry logs exporter at this app, for
/// the person to paste. It holds no token, so the block is no secret. HTTP protobuf, because
/// Claude Code applies <c>otelHeadersHelper</c>'s headers to HTTP alone.
/// </summary>
/// <remarks>Decision: local ADR 0093 §8</remarks>
public static class ClaudeCodeTelemetrySnippet
{
    /// <summary>The path OTLP/HTTP fixes for logs, relative to a listener's root.</summary>
    public const string LogsPath = "v1/logs";

    /// <summary><see cref="Contracts.ClaudeCodeTelemetryHeaders.RefreshKey"/>.</summary>
    public const string HeadersRefreshKey = Contracts.ClaudeCodeTelemetryHeaders.RefreshKey;

    /// <summary><see cref="Contracts.ClaudeCodeTelemetryHeaders.RefreshMilliseconds"/>.</summary>
    public const int HeadersRefreshMilliseconds = Contracts.ClaudeCodeTelemetryHeaders.RefreshMilliseconds;

    /// <summary>The block, as indented JSON, for <paramref name="endpoint"/> and — when the host
    /// asks for a token — the <paramref name="headersHelper"/> command that fetches one.</summary>
    public static string Settings(Uri endpoint, string? headersHelper)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        var env = new JsonObject
        {
            ["CLAUDE_CODE_ENABLE_TELEMETRY"] = "1",
            ["OTEL_LOGS_EXPORTER"] = "otlp",
            ["OTEL_EXPORTER_OTLP_LOGS_PROTOCOL"] = "http/protobuf",
            ["OTEL_EXPORTER_OTLP_LOGS_ENDPOINT"] = endpoint.ToString(),
            // Without it Claude Code redacts each request's agent.name and skill.name,
            // so no request can be told to a stage's sub-agent and a stage's reported
            // cost would be its main loop alone.
            ["OTEL_LOG_TOOL_DETAILS"] = "1"
        };

        var root = new JsonObject();

        if (!string.IsNullOrEmpty(headersHelper))
        {
            env[HeadersRefreshKey] = HeadersRefreshMilliseconds.ToString(CultureInfo.InvariantCulture);
            root["otelHeadersHelper"] = headersHelper;
        }

        root["env"] = env;

        // Relaxed escaping, so the block reads as a person would type it: the default encoder
        // writes the command's quotes as escapes.
        return root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }
}
