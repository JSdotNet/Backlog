using System;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Abstractions;

/// <summary>
/// Dev PCs' own MCP server as Settings shows it: where it answers, or why it does not
/// (local ADR 0103 §6). The app head's listener answers it; the harness answers for the
/// endpoint it maps on its own port.
/// </summary>
public interface IDevPcsMcpServer
{
    /// <summary>Where the endpoint is, or null while nothing is listening.</summary>
    Uri? Address { get; }

    /// <summary>Why the server is not listening, most often a port in use; null when it is.</summary>
    string? LastError { get; }

    /// <summary>Raised when <see cref="Address"/> or <see cref="LastError"/> changed, on whatever
    /// thread produced it.</summary>
    event Action? Changed;
}

/// <summary>Where Claude's user settings stand with Dev PCs' registration.</summary>
public enum DevPcsClaudeState
{
    /// <summary>No user-scope <c>dev-pcs</c> server.</summary>
    NotRegistered,

    /// <summary>The user-scope server is exactly what Dev PCs writes.</summary>
    Registered,

    /// <summary>A user-scope <c>dev-pcs</c> server is there with another address or header.</summary>
    PointsElsewhere,

    /// <summary>The settings file could not be read or written; the outcome's message says why.</summary>
    Failed
}

/// <summary>What a read or a write of the registration left.</summary>
/// <param name="State">Where Claude's settings stand.</param>
/// <param name="Message">What Settings says about it, in one sentence.</param>
public sealed record DevPcsClaudeOutcome(DevPcsClaudeState State, string Message);

/// <summary>
/// Registers Dev PCs' MCP server in Claude's user settings and takes it out again, from Dev PCs'
/// Settings (local ADR 0103 §6). Only the user-scope <c>dev-pcs</c> entry is Dev PCs'; every other
/// entry in the file is the person's and is left as it was.
/// </summary>
public interface IDevPcsClaudeRegistration
{
    /// <summary>Where the file stands, read without writing.</summary>
    Task<DevPcsClaudeOutcome> DescribeAsync(CancellationToken ct = default);

    /// <summary>Writes the entry for the server's address.</summary>
    Task<DevPcsClaudeOutcome> RegisterAsync(CancellationToken ct = default);

    /// <summary>Takes the entry out.</summary>
    Task<DevPcsClaudeOutcome> RemoveAsync(CancellationToken ct = default);
}
