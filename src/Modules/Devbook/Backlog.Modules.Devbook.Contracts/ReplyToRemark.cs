using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>A reply folded under the remark it answers (<see cref="DevbookRemarkReplies.Append"/>).
/// Answers the remark as stored, or null when nothing was written.</summary>
public static class ReplyToRemark
{
    /// <summary>The remark, who replied, when, and what they said.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(Guid RemarkId, string By, DateTimeOffset At, string Said);
}
