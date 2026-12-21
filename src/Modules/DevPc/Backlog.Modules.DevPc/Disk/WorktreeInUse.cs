namespace Backlog.Modules.DevPc.Disk;

/// <summary>Whether somebody is working in a worktree, so it is never offered for removal.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#worktrees-in-use</remarks>
public static class WorktreeInUse
{
    /// <summary>How far back a write keeps a worktree in use.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>Whether its newest file or any of its session logs was written within <see cref="Window"/>
    /// of <paramref name="now"/>, the bound included.</summary>
    /// <param name="newestFileWrite">When a file in the worktree was last written; null when it holds none.</param>
    /// <param name="sessionLogWrites">When its Claude and Copilot session logs were written.</param>
    /// <param name="now">The clock's time now.</param>
    public static bool IsInUse(DateTimeOffset? newestFileWrite, IEnumerable<DateTimeOffset> sessionLogWrites, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sessionLogWrites);

        return sessionLogWrites
            .Prepend(newestFileWrite ?? DateTimeOffset.MinValue)
            .Any(write => now - write <= Window);
    }
}
