
using ModelContextProtocol;

namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// An <see cref="Error"/> as the failure a client sees: an <see cref="McpException"/>
/// carrying <c>Error.ToString</c> (<c>code: message</c>), the one exception text the SDK
/// lets reach a client. Every tool group asks it (local ADR 0085 §8).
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
            Failure { Error: var error } => throw From(error),
        };
}
