using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.Adapters.Work;

/// <summary>
/// Moves a run's Backlog entry along its lifecycle through Work's published surface, as the
/// <c>transition</c> tool does: the task moves itself, so a move the lifecycle does not draw is
/// refused by the task and changes nothing, a status the entry already holds writes nothing, and
/// sub-items are left alone. Work's entries are scoped to a window, so each move resolves them in a
/// scope of its own.
/// </summary>
public sealed class WorkEntryStatus(IServiceScopeFactory scopes) : IEntryStatusMover
{
    /// <inheritdoc />
    public async Task<string?> MoveAsync(Guid entryId, string status, CancellationToken cancellationToken = default)
    {
        var scope = scopes.CreateAsyncScope();

        await using (scope.ConfigureAwait(false))
        {
            if (scope.ServiceProvider.GetService<IQueryHandler<GetTask.Query, TaskView?>>() is not { } get
                || scope.ServiceProvider.GetService<ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>>>() is not { } changeStatus)
            {
                return "This host composed no Tasks.";
            }

            return await MoveAsync(get, changeStatus, entryId, status, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Moves <paramref name="entryId"/> to <paramref name="status"/> through
    /// <paramref name="changeStatus"/>; the refusal, or null once it holds the status.</summary>
    internal static async Task<string?> MoveAsync(
        IQueryHandler<GetTask.Query, TaskView?> get,
        ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>> changeStatus,
        Guid entryId,
        string status,
        CancellationToken cancellationToken)
    {
        EntryStatus target;
        try
        {
            target = EnumMap.ParseStatus(status);
        }
        catch (FormatException)
        {
            return $"'{status}' is not a status.";
        }

        if (await get.Handle(new GetTask.Query(entryId), cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return $"No entry {entryId:D}.";
        }

        if (entry.Status == target) return null;

        var moved = await changeStatus.Handle(new ChangeTaskStatus.Command(entry.Id, target), cancellationToken).ConfigureAwait(false);

        return moved switch
        {
            Ok<ChangeTaskStatus.Response> => null,
            Failure { Error: var error } => error.Message,
        };
    }
}
