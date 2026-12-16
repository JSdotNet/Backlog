namespace Backlog.Modules.Sessions.Adapters.UnitTests;

/// <summary>
/// Whether a deny-ListDirectory rule a test just wrote actually holds. Administrators
/// can list a folder they denied themselves — an elevated CI runner does — and there an
/// unreadable-folder test would prove nothing and fail anyway, so it skips instead. The
/// folder is probed rather than the token checked, because whether the deny takes effect
/// is the one fact the test depends on.
/// </summary>
internal static class ListingDenial
{
    /// <summary>Skips the test when <paramref name="folder"/> still lists. Call it after
    /// the deny, inside the <c>try</c> whose <c>finally</c> lifts it.</summary>
    internal static void SkipUnlessItHolds(DirectoryInfo folder)
    {
        try
        {
            _ = Directory.EnumerateFileSystemEntries(folder.FullName).Any();
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        Assert.Skip(
            $"Denying ListDirectory on '{folder.FullName}' had no effect; the process is likely " +
            "elevated, so a folder cannot be made unreadable to it.");
    }
}
