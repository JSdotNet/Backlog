namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// Which of the two places a resolved devbook folder came from.
/// <para>
/// It rides on the location rather than being asked of the settings again,
/// because the question every caller actually has is not "how is this repository
/// configured?" but "may I write to the folder I was just handed?" — and only
/// the resolution knows that. A repository configured to read a branch but
/// holding a clone still resolves to the branch; a repository configured for its
/// local folder with no clone on this machine still resolves to the branch.
/// </para>
/// <para>
/// <see cref="LocalFolder"/> is the default on <c>DevbookFolderLocation</c>
/// so that every construction predating branch loading — the test fakes —
/// keeps meaning what it meant: a real folder somebody may edit.
/// </para>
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
