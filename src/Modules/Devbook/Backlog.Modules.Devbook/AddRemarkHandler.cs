using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="AddRemark.Command"/> over the remark store.</summary>
public sealed class AddRemarkHandler(IDevbookAnnotationStore annotations) : ICommandHandler<AddRemark.Command, DevbookAnnotation>
{
    public Task<DevbookAnnotation> Handle(AddRemark.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(annotations.Add(
            command.RepositoryAlias, command.ChapterPath, command.BlockIndex, command.Author,
            command.BlockHash, command.Kind, command.Branch, command.Quote));
    }
}
