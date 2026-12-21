using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// The published <see cref="IDeletedLinkedTasks"/> port, wired to this slice's
/// query and command. Nothing but mapping, as <c>DisconnectedLinkedTasks</c> is.
/// </summary>
internal sealed class DeletedLinkedTasks(
    IQueryHandler<ListDeletedLinkedSources.Query, IReadOnlyList<DeletedLinkedSource>> list,
    ICommandHandler<RestoreDeletedLinkedTasks.Command, Result<RestoreDeletedLinkedTasks.Response>> restore) : IDeletedLinkedTasks
{
    public Task<IReadOnlyList<DeletedLinkedSource>> ListAsync(CancellationToken cancellationToken = default) =>
        list.Handle(new ListDeletedLinkedSources.Query(), cancellationToken);

    public async Task<Result<int>> RestoreAsync(string connectorId, string target, CancellationToken cancellationToken = default) =>
        await restore.Handle(new RestoreDeletedLinkedTasks.Command(connectorId, target), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RestoreDeletedLinkedTasks.Response>(var restored) => restored.Restored,
            Failure failure => failure.Error,
            _ => throw new InvalidOperationException("A result is either a value or a failure."),
        };
}
