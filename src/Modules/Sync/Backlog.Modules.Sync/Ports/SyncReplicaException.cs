using Backlog.Modules.Sync.Abstractions;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// The replica could not answer, for a reason the calling device is entitled to
/// be told about.
/// <para>
/// An exception rather than a <c>Result</c>: "still starting up" and "continuation older than
/// the feed" answer no question about an owner's documents, and the handlers cannot act on
/// them. The host catches this in one place and renders <see cref="Code"/> as the problem body.
/// </para>
/// <para>
/// Not a catch-all: anything else the store throws is an unclassified failure for the 500.
/// </para>
/// <para>
/// The handler pipeline's errors step lets it through to that one place
/// (<see cref="IExpectedHandlerException"/>).
/// </para>
/// </summary>
/// <param name="code">One of <see cref="SyncErrorCodes"/>. The parameterless and
/// message-only constructors are left off on purpose: an instance without a code
/// could not be rendered.</param>
/// <param name="message">What to tell the device, safe to show a person.</param>
/// <param name="innerException">The store's own failure, for the trace.</param>
public sealed class SyncReplicaException(string code, string message, Exception? innerException = null)
    : Exception(message, innerException), IExpectedHandlerException
{
    /// <summary>The stable code the host maps to a status and a problem type —
    /// one of <see cref="SyncErrorCodes.SyncCursorExpired"/> or
    /// <see cref="SyncErrorCodes.ReplicaUnavailable"/>.</summary>
    public string Code { get; } = code;
}
