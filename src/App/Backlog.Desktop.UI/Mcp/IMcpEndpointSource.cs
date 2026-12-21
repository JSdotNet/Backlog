namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// This machine's own MCP server (local ADR 0012 §1), as far as the Settings screen's MCP server
/// page needs to know it: Backlog's registration in every Claude folder is written from
/// <see cref="Port"/> and <see cref="HeadersHelper"/> (local ADR 0103).
/// </summary>
/// <remarks>A port because the worker lives in the desktop head, which no test project references.
/// The worker builds <see cref="Endpoint"/> with the helper a registration is written with, so the
/// two cannot move apart.</remarks>
public interface IMcpEndpointSource
{
    /// <summary>The configured port, which is not the same thing as a bound one.
    /// It is what the registration is written from — see the note on the
    /// interface — and it is answerable while the server is stopped.</summary>
    int Port { get; }

    /// <summary>Why nothing is listening, in the words the worker already has for it — a
    /// port somebody else holds, most often — or nothing when there is nothing
    /// wrong. A sentence rather than a flag, because the page shows it and the
    /// operator is the one who has to act on it.</summary>
    string? Unavailable { get; }

    /// <summary>True while the listener holds its port. False while it is being
    /// started, after a bind failed, and while a port change rebinds it; which of
    /// those it is, <see cref="Unavailable"/> says.</summary>
    bool IsListening { get; }

    /// <summary>Where the listener answers — loopback, the bound port and the
    /// endpoint path — or <see langword="null"/> while nothing is listening.
    /// Bound rather than configured, unlike <see cref="Port"/>: it is the answer
    /// to "is it there", and a screen showing where the server would be uses
    /// <see cref="Port"/>.</summary>
    Uri? Endpoint { get; }

    /// <summary>
    /// Moves the server to another loopback port, or answers why not in a
    /// sentence fit to show beside the field — a port outside the usable range,
    /// or one chosen but not saved for next time. <see langword="null"/> when it
    /// was taken.
    /// </summary>
    /// <remarks>The listener rebinds on its own once the port moves, off the
    /// calling thread, and <see cref="Changed"/> says when it has. Every
    /// registration names the port, so each has to change with it.</remarks>
    string? SetPort(int port);

    /// <summary>
    /// Tries the configured port again after a bind that failed — once whatever
    /// held it has let go. Does nothing while the listener is running or still
    /// starting. Never on the calling thread: the outcome arrives through
    /// <see cref="Changed"/>.
    /// </summary>
    void Retry();

    /// <summary>
    /// The <c>BACKLOG_MCP_TOKEN</c> escape hatch's token where a debug setting switched it on
    /// (local ADR 0058, Phase 1), else <see langword="null"/>. Nothing is minted: since the
    /// shared token was retired a registration names a grant, which the MCP server's own
    /// Settings page makes.
    /// </summary>
    /// <remarks>A method rather than a property, because it is the moment a caller asks for a
    /// secret.</remarks>
    string? EnsureToken();

    /// <summary>
    /// The command a registration's <c>headersHelper</c> is written with: node on the app's
    /// installed headers helper's absolute path, then <c>--grant &lt;id&gt;</c> for its
    /// "Backlog delivery" grant (local ADR 0058 §3) — or <see langword="null"/> while the app
    /// has recorded no such grant. A grant id is a label, not a secret.
    /// </summary>
    string? HeadersHelper => null;

    /// <summary>The same token, read for masking rather than registering: a value that has
    /// to be kept out of what is written down, such as the last run's transcript.</summary>
    string? CurrentToken { get; }

    /// <summary>Raised when any of the above has changed, so a pane that drew
    /// them can draw them again. The port is a setting a person edits while the
    /// pane is open.</summary>
    event Action? Changed;
}
