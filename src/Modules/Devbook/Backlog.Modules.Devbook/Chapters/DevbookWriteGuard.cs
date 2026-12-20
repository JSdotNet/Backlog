using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Chapters;

/// <summary>
/// The check every knowledge write makes before it touches a file: the folder
/// resolved, it has a path, and it is one this app may write to.
/// <para>
/// One helper, so no writer forgets a condition and writes into a branch snapshot. It
/// throws rather than returning a result: the panels hide the control, and this is the
/// backstop behind them.
/// </para>
/// </summary>
internal static class DevbookWriteGuard
{
    /// <summary>The folder path to write into.</summary>
    /// <exception cref="InvalidOperationException">The folder is unavailable, has
    /// no path, or is read-only.</exception>
    public static string WritablePath(this DevbookFolderLocation location, string areaLabel)
    {
        ArgumentNullException.ThrowIfNull(location);

        if (!location.Available) throw new InvalidOperationException(location.Message ?? $"{areaLabel} is unavailable.");
        if (location.FullPath is null) throw new InvalidOperationException($"{areaLabel} folder path is unavailable.");

        location.EnsureNotArchived(areaLabel);

        if (!location.CanEdit)
        {
            throw new InvalidOperationException(
                $"{areaLabel} is read-only because it was read from a branch snapshot. "
                + "Configure a local clone directory for this repository to make changes.");
        }

        return location.FullPath;
    }

    /// <summary>The archived half of <see cref="WritablePath"/>.</summary>
    /// <exception cref="InvalidOperationException">The repository is
    /// archived.</exception>
    public static void EnsureNotArchived(this DevbookFolderLocation location, string areaLabel)
    {
        ArgumentNullException.ThrowIfNull(location);

        if (location.RepositoryArchived) throw new InvalidOperationException(ArchivedMessage(areaLabel));
    }

    /// <summary>
    /// What an archived repository's refusal says — thrown by a file write here,
    /// and answered as an outcome by a subject-state write, which changes no file.
    /// Unlike the branch-snapshot refusal, it applies to the store too (local ADR 0102 §2).
    /// </summary>
    public static string ArchivedMessage(string areaLabel) =>
        $"{areaLabel} is read-only because its repository is archived. Unarchive it in Settings to make changes.";
}
