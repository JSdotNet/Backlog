using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;

namespace Backlog.Modules.Sync.Api.Endpoints;

/// <summary>
/// Turns the two failures the replica raises as exceptions — the store still starting, a
/// continuation older than the feed still reaches — into the problem body every other failure gets.
/// <para>
/// Exceptions, not results, because no handler can act on them and a failure union would add noise
/// to four port signatures; caught here rather than by <c>UseExceptionHandler</c> because they are
/// expected, coded conditions a client branches on, not unhandled 500s.
/// </para>
/// <para>
/// The attachment store raises its one expected failure, unreachable, the same way, so the
/// attachment endpoints sit behind this filter too.
/// </para>
/// </summary>
internal sealed class ReplicaFaultFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (SyncReplicaException fault)
        {
            if (fault.Code is SyncErrorCodes.SyncCursorExpired)
            {
                // Counted beside the codec's own rejections, so one query
                // answers "how often is a cursor turned away, and why" without
                // having to know which layer noticed.
                SyncTelemetry.CursorRejected.Add(1, new KeyValuePair<string, object?>(
                    SyncTelemetry.ReasonTag, fault.Code));
            }

            return SyncResults.From(
                context.HttpContext,
                Result.Failure(new Error(fault.Code, fault.Message, ErrorTypeFor(fault.Code))),
                () => Results.Empty);
        }
    }

    /// <summary>An expired cursor is input the caller can fix by dropping it;
    /// an unavailable replica is not, and its status comes from the code rather
    /// than from the type — there is no <c>ErrorType</c> for "try again
    /// later" and adding one for a single case would be a shared-kernel change
    /// for a host's convenience.</summary>
    private static ErrorType ErrorTypeFor(string code) =>
        code is SyncErrorCodes.SyncCursorExpired ? ErrorType.Validation : ErrorType.Unexpected;
}
