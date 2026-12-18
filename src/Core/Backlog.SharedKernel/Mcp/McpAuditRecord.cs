namespace Backlog.SharedKernel.Mcp;

/// <summary>
/// One MCP tool call, as the audit log keeps it (local ADR 0058, Phase 0).
/// </summary>
/// <param name="At">When the call was answered, in UTC.</param>
/// <param name="Caller">Who made it: the grant's name for a grant token, else the host's
/// caller, <see cref="McpAudit.SharedTokenCaller"/> or <see cref="McpAudit.HarnessCaller"/>.</param>
/// <param name="Tool">The tool name the call asked for, as sent.</param>
/// <param name="TargetId">The id the call was about — its <c>id</c> argument, else the
/// first <c>…Id</c> argument not the caller's own — or null when it named none.</param>
/// <param name="Outcome">How the call ended.</param>
/// <param name="CorrelationId">The request's trace id when one is running, else a fresh id.</param>
public sealed record McpAuditRecord(
    DateTimeOffset At,
    string Caller,
    string Tool,
    string? TargetId,
    McpCallOutcome Outcome,
    string CorrelationId);
