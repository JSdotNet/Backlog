using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using InboxRenameRepository = Backlog.Modules.Inbox.Contracts.RenameRepository;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// Repositories' <see cref="IRepositoryFollowers"/>, answered by the shell that sees every
/// context: Work's <see cref="RenameRepository"/>, <see cref="ListTasks"/> and
/// <see cref="RefileRepositoryTasks"/>, and the Inbox's <see cref="InboxRenameRepository"/>.
/// Each handler is read off the provider, so a host that composes no Work or Inbox module
/// answers nought for it.
/// </summary>
/// <remarks>Decision: local ADR 0085 §5</remarks>
public sealed class ShellRepositoryFollowers(IServiceProvider services) : IRepositoryFollowers
{
    private ICommandHandler<RefileRepositoryTasks.Command, Result<RefileRepositoryTasks.Response>>? Refile =>
        services.GetService<ICommandHandler<RefileRepositoryTasks.Command, Result<RefileRepositoryTasks.Response>>>();

    public bool CanRefile => Refile is not null;

    public async Task<int> CountOpenTasksAsync(string repositoryId, CancellationToken cancellationToken = default)
    {
        if (services.GetService<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>() is not { } tasks)
        {
            return 0;
        }

        var entries = await tasks.Handle(new ListTasks.Query(), cancellationToken);
        return entries.Count(entry =>
            entry.Status is EntryStatus.Draft or EntryStatus.Ready or EntryStatus.InProgress
            && (entry.RepoIds ?? []).Any(id => string.Equals(id, repositoryId, StringComparison.OrdinalIgnoreCase)));
    }

    public async Task<Result<int>> RefileOpenTasksAsync(string repositoryId, string? moveTo, bool drop, CancellationToken cancellationToken = default)
    {
        if (Refile is not { } refile) return 0;

        return await refile.Handle(new RefileRepositoryTasks.Command(repositoryId, moveTo, drop), cancellationToken) switch
        {
            Ok<RefileRepositoryTasks.Response>({ Changed: var changed }) => changed,
            Failure { Error: var error } => error,
        };
    }

    public async Task<RepositoryRenameFollowed> FollowRenameAsync(string oldId, string newId, CancellationToken cancellationToken = default)
    {
        Result<int> tasks = 0;
        if (services.GetService<ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>>>() is { } work)
        {
            tasks = await work.Handle(new RenameRepository.Command(oldId, newId), cancellationToken) switch
            {
                Ok<RenameRepository.Response>({ Changed: var changed }) => changed,
                Failure { Error: var error } => error,
            };
        }

        Result<int> items = 0;
        if (services.GetService<ICommandHandler<InboxRenameRepository.Command, Result<InboxRenameRepository.Response>>>() is { } inbox)
        {
            items = await inbox.Handle(new InboxRenameRepository.Command(oldId, newId), cancellationToken) switch
            {
                Ok<InboxRenameRepository.Response>({ Changed: var changed }) => changed,
                Failure { Error: var error } => error,
            };
        }

        return new RepositoryRenameFollowed(tasks, items);
    }
}
