using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="ReplyToRemark.Command"/> over the remark store.</summary>
public sealed class ReplyToRemarkHandler(IDevbookAnnotationStore annotations) : ICommandHandler<ReplyToRemark.Command, DevbookAnnotation?>
{
    public Task<DevbookAnnotation?> Handle(ReplyToRemark.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(DevbookRemarkReplies.Append(annotations, command.RemarkId, command.By, command.At, command.Said));
    }
}
