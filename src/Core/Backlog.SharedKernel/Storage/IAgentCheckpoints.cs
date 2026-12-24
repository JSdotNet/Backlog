namespace Backlog.SharedKernel.Storage;

/// <summary>One checkpoint on disk: when it was taken, how much it holds, and where.</summary>
public sealed record AgentCheckpoint(DateTimeOffset TakenAt, long SizeBytes, string FolderPath);

/// <summary>
/// The checkpoints taken before an agent's first write (local ADR 0086 §12 and §13), as the
/// Storage settings page lists them: where they are kept, how often and how many, and Show in
/// folder. Read-only: putting one back is a file copy a person makes.
/// <c>Backlog.Infrastructure.FileSystem</c>'s checkpoints answer it (local ADR 0085 §5).
/// </summary>
public interface IAgentCheckpoints
{
    /// <summary>The folder the checkpoints are kept in.</summary>
    string Directory { get; }

    /// <summary>How many of the newest are kept.</summary>
    int Keep { get; }

    /// <summary>The least time between two checkpoints.</summary>
    TimeSpan MinimumInterval { get; }

    /// <summary>The folder inside a checkpoint that holds the settings files.</summary>
    string SettingsFolderName { get; }

    /// <summary>Raised after a checkpoint is taken or dropped.</summary>
    event Action? Changed;

    /// <summary>The checkpoints on disk, the newest first.</summary>
    IReadOnlyList<AgentCheckpoint> List();

    /// <summary>Opens the checkpoint's folder. Null when it opened, else why not.</summary>
    string? ShowInFolder(AgentCheckpoint checkpoint);
}
