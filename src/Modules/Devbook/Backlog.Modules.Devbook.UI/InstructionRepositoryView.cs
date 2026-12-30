using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;

namespace Backlog.Modules.Devbook.UI;

/// <summary>One configured repository's instruction documents, as the
/// instructions screens show them: the listing
/// <see cref="InstructionSourceDiscovery"/> read, with the repository it was read
/// for.</summary>
/// <param name="CanEdit">Whether these documents may be written to. False for a
/// branch snapshot, which is a copy of somebody's commit — an edit to it would
/// survive exactly until the next fetch. Defaults to true so that every caller
/// predating branch loading keeps offering the edit it always offered.</param>
/// <param name="UnreadablePaths">The files found but not readable, so missing from
/// <paramref name="Documents"/>; null or empty when there were none.</param>
public sealed record InstructionRepositoryView(
    GitHubRepositoryRef Repository,
    string? LocalRoot,
    IReadOnlyList<InstructionDocument> Documents,
    string? Message,
    bool CanEdit = true,
    IReadOnlyList<string>? UnreadablePaths = null);

/// <summary>
/// Discovery over the configured repositories. The reading is the adapter's;
/// the adapter does not know the GitHub settings' repository record,
/// so this maps each repository in and its listing back out.
/// </summary>
public static class InstructionRepositoryDiscovery
{
    /// <summary>
    /// Reads each repository's instruction documents. <paramref name="folders"/> finds the
    /// root of a repository read from a branch (the instructions area's folder is the root);
    /// without it the clone is read.
    /// </summary>
    public static IReadOnlyList<InstructionRepositoryView> Discover(
        this InstructionSourceDiscovery discovery,
        IEnumerable<GitHubRepositoryRef> repositories,
        IDevbookFolderSource? folders = null)
    {
        ArgumentNullException.ThrowIfNull(discovery);
        ArgumentNullException.ThrowIfNull(repositories);

        return
        [
            .. repositories.Select(repository =>
            {
                var listing = discovery.Read(
                    new InstructionRepository(repository.Alias, repository.CloneDirectory, repository.DevbookFolders),
                    folders);

                return new InstructionRepositoryView(
                    repository,
                    listing.LocalRoot,
                    listing.Documents,
                    listing.Message,
                    listing.CanEdit,
                    listing.UnreadablePaths);
            })
        ];
    }
}
