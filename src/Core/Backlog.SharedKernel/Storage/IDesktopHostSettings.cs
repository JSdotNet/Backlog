namespace Backlog.SharedKernel.Storage;

/// <summary>
/// The desktop host's own choices kept in the workspace settings file, as the MCP server settings
/// page reads and writes them (local ADR 0093, local ADR 0085 §5 and §9): whether the app keeps
/// running in the tray, which scopes the MCP listener grants a caller that brings no token, and the
/// herdr account folders Backlog registers itself in.
/// <c>Backlog.Infrastructure.FileSystem</c>'s workspace settings store answers it.
/// </summary>
public interface IDesktopHostSettings
{
    /// <summary>Whether closing the window keeps the app running in the tray.</summary>
    bool KeepRunningInTray { get; }

    /// <summary>Raised after the tray choice changed.</summary>
    event Action? TrayChanged;

    /// <summary>Changes the tray choice. Null when saved, else why not.</summary>
    string? SetKeepRunningInTray(bool keepRunning);

    /// <summary>The scopes the MCP listener grants a caller without a token.</summary>
    IReadOnlyList<string> McpServerUnauthenticatedScopes { get; }

    /// <summary>Raised after the MCP server settings changed.</summary>
    event Action? McpChanged;

    /// <summary>Changes the scopes granted without a token. Null when saved, else why not.</summary>
    string? SetMcpServerUnauthenticatedScopes(IEnumerable<string> scopes);

    /// <summary>The herdr account folders Backlog registers itself in, as the person wrote them:
    /// each a <c>CLAUDE_CONFIG_DIR</c>, a <c>%NAME%</c> left unread (local ADR 0103 §4).</summary>
    IReadOnlyList<string> McpServerHerdrAccounts { get; }

    /// <summary>Changes the herdr account folders. Null when saved, else why not.</summary>
    string? SetMcpServerHerdrAccounts(IEnumerable<string> folders);
}
