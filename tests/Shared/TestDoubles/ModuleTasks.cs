using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Tests;

/// <summary>
/// The Tasks module's real handlers, composed the way a host composes them, behind the
/// <see cref="TaskHandlersDouble"/> shape a test reads and writes the backlog through. Every
/// member sends the use case's command to the handler the module registered, pipeline and all.
/// </summary>
internal sealed class ModuleTasks(IServiceProvider services) : TaskHandlersDouble
{
    /// <summary>The provider the module's handlers were composed in.</summary>
    public IServiceProvider Services { get; } = services;

    /// <summary>The handler the module registered for <typeparamref name="T"/>.</summary>
    public T Handler<T>() where T : notnull => Of<T>(Services);

    public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
        Send<ListTasks.Query, IReadOnlyList<TaskView>>(new ListTasks.Query(), cancellationToken);

    public override Task<TaskView?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Send<GetTask.Query, TaskView?>(new GetTask.Query(id), cancellationToken);

    public override Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Send<CountTasks.Query, int>(new CountTasks.Query(), cancellationToken);

    public override Task<DateTimeOffset?> GetUpdatedAtAsync(Guid id, CancellationToken cancellationToken = default) =>
        Send<GetTaskVersion.Query, DateTimeOffset?>(new GetTaskVersion.Query(id), cancellationToken);

    public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default) =>
        Command<SaveTaskFromText.Command, SaveTaskFromText.Response>(new SaveTaskFromText.Command(id, rawText, order, sourceInboxId), cancellationToken);

    public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid id, string rawText, int order, DateTimeOffset expectedUpdatedAt, CancellationToken cancellationToken = default) =>
        Command<SaveTaskFromText.Command, SaveTaskFromText.Response>(new SaveTaskFromText.Command(id, rawText, order, ExpectedUpdatedAt: expectedUpdatedAt), cancellationToken);

    public override async Task<Result<bool>> CreateFromTextIfAbsentAsync(Guid id, string rawText, int order, CancellationToken cancellationToken = default) =>
        await Command<CreateTaskIfAbsent.Command, CreateTaskIfAbsent.Response>(new CreateTaskIfAbsent.Command(id, rawText, order), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<CreateTaskIfAbsent.Response>(var created) => created.Created,
            Failure failure => failure.Error,
            _ => throw new InvalidOperationException("A result is either a value or a failure."),
        };

    public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        Of<ICommandHandler<DeleteTask.Command, Result>>(Services).Handle(new DeleteTask.Command(id), cancellationToken);

    public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) =>
        Of<ICommandHandler<ReorderTasks.Command, Result>>(Services).Handle(new ReorderTasks.Command(idsInOrder), cancellationToken);

    public override async Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
        Entry(await Command<LinkTaskToIssue.Command, LinkTaskToIssue.Response>(new LinkTaskToIssue.Command(id, repoId, externalId, targetType), cancellationToken).ConfigureAwait(false), linked => linked.Entry);

    public override async Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, DateTimeOffset expectedUpdatedAt, CancellationToken cancellationToken = default) =>
        Entry(await Command<LinkTaskToIssue.Command, LinkTaskToIssue.Response>(new LinkTaskToIssue.Command(id, repoId, externalId, targetType, expectedUpdatedAt), cancellationToken).ConfigureAwait(false), linked => linked.Entry);

    public override async Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
        Entry(await Command<UnlinkTaskFromIssue.Command, UnlinkTaskFromIssue.Response>(new UnlinkTaskFromIssue.Command(id, repoId, externalId, targetType), cancellationToken).ConfigureAwait(false), unlinked => unlinked.Entry);

    public override async Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) =>
        Entry(await Command<SetDevbookReferences.Command, SetDevbookReferences.Response>(new SetDevbookReferences.Command(id, references), cancellationToken).ConfigureAwait(false), set => set.Entry);

    public override async Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, DateTimeOffset expectedUpdatedAt, CancellationToken cancellationToken = default) =>
        Entry(await Command<SetDevbookReferences.Command, SetDevbookReferences.Response>(new SetDevbookReferences.Command(id, references, expectedUpdatedAt), cancellationToken).ConfigureAwait(false), set => set.Entry);

    public override async Task<Result<TaskView>> SetPlannedHoursAsync(Guid id, IReadOnlyList<PlannedHoursDto> blocks, CancellationToken cancellationToken = default) =>
        Entry(await Command<SetPlannedHours.Command, SetPlannedHours.Response>(new SetPlannedHours.Command(id, blocks), cancellationToken).ConfigureAwait(false), set => set.Entry);

    public override async Task<Result<TaskView>> SetDueAsync(Guid id, DateOnly? dueOn, CancellationToken cancellationToken = default) =>
        Entry(await Command<SetTaskDue.Command, SetTaskDue.Response>(new SetTaskDue.Command(id, dueOn), cancellationToken).ConfigureAwait(false), set => set.Entry);

    public override async Task<Result<TaskView>> ChangeStatusAsync(Guid id, EntryStatus to, DateTimeOffset? expectedUpdatedAt = null, CancellationToken cancellationToken = default) =>
        Entry(await Command<ChangeTaskStatus.Command, ChangeTaskStatus.Response>(new ChangeTaskStatus.Command(id, to, expectedUpdatedAt), cancellationToken).ConfigureAwait(false), moved => moved.Entry);

    public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) =>
        Of<ICommandHandler<RecordTaskUsage.Command>>(Services).Handle(new RecordTaskUsage.Command(id, action), cancellationToken);

    public override async Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) =>
        Changed(await Command<ReconcileRepositoryIds.Command, ReconcileRepositoryIds.Response>(new ReconcileRepositoryIds.Command(), cancellationToken).ConfigureAwait(false), done => done.Changed);

    public override async Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) =>
        Changed(await Command<RenameRepository.Command, RenameRepository.Response>(new RenameRepository.Command(oldId, newId), cancellationToken).ConfigureAwait(false), done => done.Changed);

    public override async Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) =>
        Changed(await Command<RefileRepositoryTasks.Command, RefileRepositoryTasks.Response>(new RefileRepositoryTasks.Command(repositoryId, moveToId, drop), cancellationToken).ConfigureAwait(false), done => done.Changed);

    public override Task<Result<ImportPlan.Response>> ImportPlanAsync(
        string rawText,
        string? defaultRepo = null,
        IReadOnlyDictionary<string, string>? repoMatches = null,
        string? sourceInboxId = null,
        IReadOnlyDictionary<string, string>? sourceInboxIds = null,
        bool layOutOnRoadmap = false,
        CancellationToken cancellationToken = default) =>
        Command<ImportPlan.Command, ImportPlan.Response>(new ImportPlan.Command(rawText, defaultRepo, repoMatches, sourceInboxId, layOutOnRoadmap, sourceInboxIds), cancellationToken);

    private static T Of<T>(IServiceProvider services) where T : notnull => services.GetRequiredService<T>();

    private Task<TResult> Send<TQuery, TResult>(TQuery query, CancellationToken cancellationToken) =>
        Of<IQueryHandler<TQuery, TResult>>(Services).Handle(query, cancellationToken);

    private Task<Result<TResponse>> Command<TCommand, TResponse>(TCommand command, CancellationToken cancellationToken) =>
        Of<ICommandHandler<TCommand, Result<TResponse>>>(Services).Handle(command, cancellationToken);

    private static Result<TaskView> Entry<T>(Result<T> result, Func<T, TaskView> entry) => result switch
    {
        Ok<T>(var value) => entry(value),
        Failure failure => failure.Error,
        _ => throw new InvalidOperationException("A result is either a value or a failure."),
    };

    private static Result<int> Changed<T>(Result<T> result, Func<T, int> changed) => result switch
    {
        Ok<T>(var value) => changed(value),
        Failure failure => failure.Error,
        _ => throw new InvalidOperationException("A result is either a value or a failure."),
    };
}
