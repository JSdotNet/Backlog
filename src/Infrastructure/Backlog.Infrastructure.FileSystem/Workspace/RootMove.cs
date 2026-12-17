namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// What came of asking <see cref="WorkspaceSettingsStore.TryMoveRoot"/> to take
/// the backlog to another folder.
/// Not a plain error string, because a success has two true sentences: the backlog
/// was copied and the source folder keeps its copy, or there was nothing to copy and
/// the app was pointed. <see cref="Error"/> can accompany a success: the move happened
/// but the choice could not be saved for next launch.
/// </summary>
public sealed record RootMove(bool Moved, bool CopiedData, string? Error)
{
    /// <summary>The database and the rest of the folder were copied and the app now reads
    /// from the new folder; the source folder was left as it was.</summary>
    public static RootMove Copied { get; } = new(true, true, null);

    /// <summary>There was no backlog yet to carry, so the app was pointed at the
    /// folder and nothing was copied.</summary>
    public static RootMove Pointed { get; } = new(true, false, null);

    /// <summary>Nothing changed, for the reason given.</summary>
    public static RootMove Failed(string error) => new(false, false, error);
}
