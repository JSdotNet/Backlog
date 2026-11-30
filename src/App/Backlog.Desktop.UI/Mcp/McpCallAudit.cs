using System.Diagnostics;
using System.Text.Json;

using Backlog.SharedKernel.Mcp;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The call-tool filter that writes one <see cref="McpAuditRecord"/> per
/// <c>tools/call</c> (local ADR 0058, Phase 0), installed by
/// <c>BacklogMcpServerRegistration</c> in both hosts.
/// <para>
/// <b>Outermost.</b> It is registered before the feature gates and the argument check, so
/// a call those refuse is recorded too. A refusal is an <see cref="McpException"/>, the
/// SDK's way of handing a reason to the client; the gates, the argument check and the
/// tools' own refusals (<c>RepositoryScope.Failure</c>) all throw one. So an
/// <see cref="McpException"/> is <see cref="McpCallOutcome.Refused"/>, and this filter turns
/// it into the <c>isError</c> answer itself, logged at Information, rather than let the SDK
/// log an expected refusal at Error as an unhandled exception. Anything else
/// the call ends in — an answer already marked <c>isError</c>, which is how the SDK answers
/// any other exception a tool throws, or such an exception itself — is
/// <see cref="McpCallOutcome.Failed"/>.
/// </para>
/// <para>
/// <b>A write that fails never fails the call.</b> The log is written after the answer is
/// known and before it is returned, and a refused write goes to the host's log instead:
/// an audit file that is locked or full is not a reason to stop every session's tools.
/// </para>
/// </summary>
public static partial class McpCallAudit
{
    /// <summary>The longest target id a record keeps; anything longer is cut, so an
    /// argument a client filled with prose cannot grow the log without bound.</summary>
    internal const int MaxTargetLength = 200;

    /// <summary>Arguments that name the caller rather than what the call is about: a
    /// session passes its own id to <c>link_session</c>, <c>ask</c> and the delivery
    /// surface, and it is never the call's target.</summary>
    private static readonly HashSet<string> CallerIds = new(StringComparer.Ordinal) { "sessionId" };

    private static readonly AsyncLocal<string?> s_correlation = new();

    /// <summary>The correlation id of the call this flow runs inside, as its audit record
    /// carries it — what an MCP write's change set keeps (local ADR 0071 §3). Null outside a
    /// call.</summary>
    internal static string? CurrentCorrelationId => s_correlation.Value;

    /// <summary>Runs <paramref name="call"/> as a call whose record carries
    /// <paramref name="correlationId"/> — what the filter does for every call — and puts the
    /// flow back as it was when it ends.</summary>
    internal static async Task<T> WithCorrelationAsync<T>(string correlationId, Func<Task<T>> call)
    {
        s_correlation.Value = correlationId;
        return await call().ConfigureAwait(false);
    }

    /// <summary>Wraps <paramref name="next"/> so its outcome is recorded against the
    /// caller the request's principal names (<see cref="McpScopePolicies.CallerOf"/>) — a
    /// grant by its name and id, a static token by its own name — or
    /// <paramref name="caller"/> when it names none. A host whose container has no
    /// <see cref="IMcpAuditLog"/> passes the call on unrecorded.</summary>
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next,
        string caller)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentException.ThrowIfNullOrWhiteSpace(caller);

        return async (request, cancellationToken) =>
        {
            // Set for the call's own flow, which an async lambda restores on return, so the
            // filters inside — the change set's — read the id this record carries.
            var correlation = CorrelationId();
            s_correlation.Value = correlation;

            var log = request.Services?.GetService<IMcpAuditLog>();

            // Read before the call: the argument check may replace the arguments.
            var tool = request.Params?.Name ?? string.Empty;
            var target = log is null ? null : TargetId(request.Params?.Arguments);
            var outcome = McpCallOutcome.Failed;

            try
            {
                var result = await next(request, cancellationToken).ConfigureAwait(false);
                outcome = result.IsError == true ? McpCallOutcome.Failed : McpCallOutcome.Succeeded;
                return result;
            }
            catch (McpException refusal) when (IsRefusal(refusal))
            {
                outcome = McpCallOutcome.Refused;

                if (request.Services?.GetService<ILoggerFactory>()?.CreateLogger(typeof(McpCallAudit)) is { } logger)
                    LogRefused(logger, tool, refusal.Message);

                return Refused(tool, refusal);
            }
            catch (McpException)
            {
                outcome = McpCallOutcome.Refused;
                throw;
            }
            finally
            {
                // The host's clock (app-defaults ADR 0005); a container without one is a test's.
                var time = request.Services?.GetService<TimeProvider>() ?? TimeProvider.System;

                if (log is not null)
                {
                    await WriteAsync(
                        log,
                        new McpAuditRecord(time.GetUtcNow(), McpScopePolicies.CallerOf(request.User) ?? caller, tool, target, outcome, correlation),
                        request.Services).ConfigureAwait(false);
                }
            }
        };
    }

    /// <summary>
    /// Whether <paramref name="exception"/> is a refusal this server gives — the gates', the
    /// scope check's, the argument check's, Windows Hello's and the tools' own
    /// (<c>RepositoryScope.Failure</c>, <c>ToolArguments</c>), all a plain
    /// <see cref="McpException"/>. A subclass is the SDK's, such as a protocol error it
    /// answers as a JSON-RPC error, and is left to it.
    /// </summary>
    internal static bool IsRefusal(McpException exception) =>
        exception.GetType() == typeof(McpException);

    /// <summary>
    /// The answer a refusal gets, worded as the SDK words the one it builds from an
    /// <see cref="McpException"/>, so a client reads what it always read. Built here because
    /// the SDK logs every exception a tool call ends in at Error, as an unhandled exception:
    /// an expected refusal such as <c>tasks.stale_write</c> is not one.
    /// </summary>
    internal static CallToolResult Refused(string tool, McpException refusal) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = $"An error occurred invoking '{tool}': {refusal.Message}" }],
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "The MCP call to {Tool} was refused: {Reason}")]
    private static partial void LogRefused(ILogger logger, string tool, string reason);

    /// <summary>
    /// The id a call is about: its <c>id</c> argument, else the first argument whose name
    /// ends in <c>Id</c>, as text. Null when it named none, or only an empty one.
    /// <para>
    /// The tools name their subject <c>id</c> where they have one (an entry, a goal, an
    /// impediment) and <c>runId</c>, <c>noteId</c> and the like where they do not, so the
    /// two rules cover them without a per-tool list to drift from the tools.
    /// </para>
    /// </summary>
    internal static string? TargetId(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || arguments.Count == 0) return null;

        if (arguments.TryGetValue("id", out var id) && Text(id) is { } named) return named;

        foreach (var (name, value) in arguments)
        {
            if (name.Length > 2
                && name.EndsWith("Id", StringComparison.Ordinal)
                && !CallerIds.Contains(name)
                && Text(value) is { } text)
            {
                return text;
            }
        }

        return null;
    }

    /// <summary>The request's W3C trace id when a trace is running, so a record joins
    /// the request's logs and spans; else a fresh id that is at least unique.</summary>
    internal static string CorrelationId() =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
            ? activity.TraceId.ToHexString()
            : Guid.NewGuid().ToString("N");

    private static string? Text(JsonElement value)
    {
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };

        if (string.IsNullOrWhiteSpace(text)) return null;

        text = text.Trim();
        return text.Length <= MaxTargetLength ? text : text[..MaxTargetLength];
    }

    private static async Task WriteAsync(IMcpAuditLog log, McpAuditRecord record, IServiceProvider? services)
    {
        try
        {
            // Not the call's token: a call its client gave up on still happened.
            await log.AppendAsync(record, CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The audit write must never be the reason a call fails.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (services?.GetService<ILoggerFactory>()?.CreateLogger(typeof(McpCallAudit)) is { } logger)
                LogAuditWriteFailed(logger, ex, record.Tool);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The MCP call to {Tool} could not be written to the audit log.")]
    private static partial void LogAuditWriteFailed(ILogger logger, Exception exception, string tool);
}
