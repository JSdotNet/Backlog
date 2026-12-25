namespace Backlog.Modules.Devbook.Contracts;

/// <summary>
/// Answers which folder on this machine a pick in the Devbook menu stands for, so it can
/// be opened. Asked of the disk and never of a branch's listing, which names folders that
/// have not been fetched yet.
/// </summary>
public interface IDevbookFolderFinder
{
    /// <summary>The folder at <paramref name="relativePath"/> beneath a resolved area.</summary>
    /// <param name="area">An available location, as <see cref="IDevbookFolderSource.Resolve"/>
    /// or the personal devbook answered it.</param>
    /// <param name="relativePath">Relative to the area, with forward slashes; null or blank
    /// for the area's own folder.</param>
    DevbookFoundFolder Find(DevbookFolderLocation area, string? relativePath = null);
}

/// <summary>What <see cref="IDevbookFolderFinder"/> found.</summary>
/// <param name="State">Whether the folder may be opened, or why not.</param>
/// <param name="FullPath">The folder; when it is missing, where it was expected; when it is
/// outside the area, where the path led.</param>
public sealed record DevbookFoundFolder(DevbookFoundFolderState State, string FullPath);

/// <summary>Whether a found folder may be opened.</summary>
public enum DevbookFoundFolderState
{
    /// <summary>It is on disk.</summary>
    Found,

    /// <summary>It is not on disk.</summary>
    Missing,

    /// <summary>The path leaves the area, so it is not opened whether or not it exists.</summary>
    OutsideRoot
}
