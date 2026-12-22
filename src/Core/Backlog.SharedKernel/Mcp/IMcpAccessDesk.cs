namespace Backlog.SharedKernel.Mcp;

/// <summary>
/// The person's side of the agent access requests (local ADR 0093 §12): what the request window
/// and the Agents card read and answer. The MCP channel's access desk answers it; a screen reaches
/// the channel through this port alone.
/// </summary>
public interface IMcpAccessDesk
{
    /// <summary>Raised after a request is made or answered.</summary>
    event Action? Changed;

    /// <summary>The requests waiting for the person, oldest first.</summary>
    IReadOnlyList<McpAccessRequest> Waiting();

    /// <summary>The request with <paramref name="id"/>, or null.</summary>
    McpAccessRequest? Find(string id);

    /// <summary>The person allows <paramref name="requestId"/> with <paramref name="scopes"/> — the
    /// scopes it asked for, or fewer — after Windows Hello confirms it.</summary>
    Task<McpAccessOutcome> AllowAsync(string requestId, IReadOnlyList<string> scopes, CancellationToken cancellationToken = default);

    /// <summary>The person declines <paramref name="requestId"/>.</summary>
    Task<McpAccessOutcome> DeclineAsync(string requestId, CancellationToken cancellationToken = default);
}

/// <summary>What the desk answered: the request and grant it touched, or a refusal's code and
/// sentence.</summary>
/// <param name="Request">The request it touched, or null.</param>
/// <param name="Grant">The grant it touched, or null.</param>
/// <param name="Refusal">The refusal's code, or null when nothing was refused.</param>
/// <param name="Message">The sentence the person or the agent is told.</param>
/// <param name="WindowOpened">Whether the request window was put on screen.</param>
public sealed record McpAccessOutcome(
    McpAccessRequest? Request,
    McpGrant? Grant,
    string? Refusal,
    string Message,
    bool WindowOpened = false)
{
    /// <summary>Whether it was refused.</summary>
    public bool Refused => Refusal is not null;
}
