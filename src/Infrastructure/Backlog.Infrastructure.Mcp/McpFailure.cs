
using ModelContextProtocol;

namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// An <see cref="Error"/> as the failure a client sees.
/// <para>
/// A tool returns its payload and throws for everything else, which is the
/// SDK's own division: an <see cref="McpException"/>'s message is the one
/// exception text that reaches the client, and anything else comes back as a
/// generic error so a stack trace cannot leak. So the domain error keeps
/// being the single source of the code and the wording — <c>Error.ToString</c>
/// is <c>code: message</c> — and this is only the crossing. Every tool group asks
/// it, whichever module's adapters ship the group (local ADR 0074 §2).
/// </para>
/// </summary>
public static class McpFailure
{
    /// <summary>The failure a client sees for <paramref name="error"/>.</summary>
    public static McpException From(Error error) => new(error.ToString());

    /// <summary>The value, or the failure thrown. For a tool whose whole body is
    /// "resolve this, then answer".</summary>
    public static T ValueOrThrow<T>(this Result<T> result) =>
        result switch
        {
            Ok<T>(var value) => value,
            Error error => throw From(error),
            Failure { Error: var error } => throw From(error),
        };
}
