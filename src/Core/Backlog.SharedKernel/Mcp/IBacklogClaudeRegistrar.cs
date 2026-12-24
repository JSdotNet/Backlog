namespace Backlog.SharedKernel.Mcp;

/// <summary>
/// Backlog's own registration in this machine's Claude folders, as Settings › MCP server shows and
/// writes it (local ADR 0093 §3, local ADR 0103): this user's folder first, then each herdr account
/// folder in the order the settings hold them.
/// </summary>
/// <remarks>A port because the MCP channel writes the files and the shell never references it
/// (local ADR 0085 §2).</remarks>
public interface IBacklogClaudeRegistrar
{
    /// <summary>Each folder's state, read without writing.</summary>
    Task<IReadOnlyList<BacklogClaudeOutcome>> DescribeAllAsync(CancellationToken ct = default);

    /// <summary>Registers Backlog in every folder, or takes it out of every one; one outcome each.</summary>
    Task<IReadOnlyList<BacklogClaudeOutcome>> ApplyAllAsync(bool register, CancellationToken ct = default);
}

/// <summary>Where a Claude folder stands with Backlog's registration.</summary>
public enum BacklogClaudeState
{
    /// <summary>No user-scope <c>backlog</c> server.</summary>
    NotRegistered,

    /// <summary>The server and the five hooks are exactly what Backlog writes.</summary>
    Registered,

    /// <summary>A user-scope <c>backlog</c> server is there, but its address or helper differ, or
    /// the hooks are missing or run another build's script.</summary>
    PointsElsewhere,

    /// <summary>No user-scope server, but a project registers <c>backlog</c> itself; left alone.</summary>
    ProjectScope,

    /// <summary>A file could not be read or written; <see cref="BacklogClaudeOutcome.Problem"/> says which.</summary>
    Failed
}

/// <summary>One folder's state after a read or a write.</summary>
/// <param name="Folder">How Settings names it: this user, or the herdr account folder as the person wrote it.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Problem">Why it <see cref="BacklogClaudeState.Failed"/>; null otherwise.</param>
public sealed record BacklogClaudeOutcome(string Folder, BacklogClaudeState State, string? Problem = null);
