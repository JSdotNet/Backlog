namespace Backlog.SharedKernel;

/// <summary>
/// Opens a folder, or one file in it, on this machine in the user's code editor.
/// <para>
/// In the kernel for the reason <see cref="IAppFeatureSettings"/> is: a devbook chapter,
/// a repository clone and a session worktree all ask, and none owns the answer. Which
/// editor and how it starts is the file-system adapter's.
/// </para>
/// </summary>
public interface IFolderEditorLauncher
{
    Task OpenFolderAsync(string folderPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens one file in the same editor — the C4 zoom navigation's "Open in editor" on a
    /// type of the Code level. Fails the way <see cref="OpenFolderAsync"/> does.
    /// </summary>
    Task OpenFileAsync(string filePath, CancellationToken cancellationToken = default);
}

/// <summary>
/// The folder was not opened, and the message says why in terms a user can act
/// on. Deliberately domain-neutral: a caller that wants to report the failure in
/// its own vocabulary catches this and rethrows its own, which keeps the
/// launcher from having to know who asked.
/// </summary>
public sealed class FolderEditorLaunchException : Exception
{
    public FolderEditorLaunchException(string message) : base(message) { }

    public FolderEditorLaunchException(string message, Exception innerException) : base(message, innerException) { }
}
