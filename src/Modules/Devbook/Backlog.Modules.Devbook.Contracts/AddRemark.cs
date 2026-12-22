using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>A person's new remark on one block of a chapter, as a pane's Comment starts it
/// (<see cref="IDevbookAnnotationStore.Add"/>): an empty draft until they type into it.</summary>
public static class AddRemark
{
    /// <summary>Where the remark goes and who left it. <paramref name="Branch"/> is null for the
    /// default branch; <paramref name="Quote"/> the selected passage, if any.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(
        string? RepositoryAlias,
        string ChapterPath,
        int BlockIndex,
        string Author,
        string? BlockHash = null,
        DevbookAnnotationKind Kind = DevbookAnnotationKind.Comment,
        string? Branch = null,
        string? Quote = null);
}
