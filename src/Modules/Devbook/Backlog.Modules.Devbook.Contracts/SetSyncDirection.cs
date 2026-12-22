using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>A sync direction stated in a repository's direction map at one block, or cleared
/// (<see cref="IDevbookSyncDirectionStore.Set"/>). Answers the statement, or null once cleared;
/// a direction the map does not know throws <see cref="ArgumentException"/>, as the store does.</summary>
public static class SetSyncDirection
{
    /// <summary>The block's folder-qualified address, the direction (null to clear it), and who set it.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(string? RepositoryAlias, string Address, string? Direction, string By);
}
