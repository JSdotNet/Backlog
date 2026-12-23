namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// Which of the two places a resolved devbook folder came from (local ADR 0089 §3).
/// It rides on the location because only the resolution knows whether the folder
/// handed over may be written: a configured local folder with no clone here still
/// resolves to the branch. <see cref="LocalFolder"/> is the default on
/// <c>DevbookFolderLocation</c>, so a construction that names none is an editable folder.
/// </summary>
public enum DevbookSourceKind
{
    /// <summary>A working folder on this machine: a clone. Readable and
    /// writable.</summary>
    LocalFolder,

    /// <summary>A snapshot of a repository branch, fetched and cached. Readable
    /// only.</summary>
    Branch
}
