using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Tests;

/// <summary>
/// A test double of every Tasks handler Work.Contracts publishes, in one object, so a test
/// fakes the backlog once and hands it to every port that sends a task command or query.
/// <para>
/// Each handler answers through a virtual method a double overrides; one it leaves alone
/// refuses, or reads through <see cref="ListAsync"/>, as the module's handlers would answer a
/// host that cannot do the thing. A versioned command goes to the versioned overload, which
/// checks <see cref="GetUpdatedAtAsync"/> first and refuses a mismatch as stale.
/// </para>
/// </summary>
internal abstract class TaskHandlersDouble :
    IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>,
    IQueryHandler<GetTask.Query, TaskView?>,
    IQueryHandler<CountTasks.Query, int>,
    IQueryHandler<GetTaskVersion.Query, DateTimeOffset?>,
    ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>,
    ICommandHandler<CreateTaskIfAbsent.Command, Result<CreateTaskIfAbsent.Response>>,
    ICommandHandler<DeleteTask.Command, Result>,
    ICommandHandler<ReorderTasks.Command, Result>,
    ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>>,
    ICommandHandler<UnlinkTaskFromIssue.Command, Result<UnlinkTaskFromIssue.Response>>,
    ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>>,
    ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>>,
    ICommandHandler<SetTaskDue.Command, Result<SetTaskDue.Response>>,
    ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>>,
    ICommandHandler<RecordTaskUsage.Command>,
    ICommandHandler<ReconcileRepositoryIds.Command, Result<ReconcileRepositoryIds.Response>>,
    ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>>,
    ICommandHandler<RefileRepositoryTasks.Command, Result<RefileRepositoryTasks.Response>>,
    ICommandHandler<ImportPlan.Command, Result<ImportPlan.Response>>
{
    /// <summary>Every handler interface this double answers, for registering it under each.</summary>
    public static IReadOnlyList<Type> HandlerTypes { get; } =
        [.. typeof(TaskHandlersDouble).GetInterfaces().Where(type => type.IsGenericType)];

    public abstract Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default);

    public virtual async Task<TaskView?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(entry => entry.Id == id);

    public virtual async Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken).ConfigureAwait(false)).Count;

    public virtual Task<DateTimeOffset?> GetUpdatedAtAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<DateTimeOffset?>(null);

    public virtual Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(
        Guid? id,
        string rawText,
        int order,
        string? sourceInboxId = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<SaveTaskFromText.Response>>(Unavailable("entry.save_unavailable"));

    public virtual async Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(
        Guid id,
        string rawText,
        int order,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        await GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false) == expectedUpdatedAt
            ? await SaveFromTextAsync(id, rawText, order, cancellationToken: cancellationToken).ConfigureAwait(false)
            : StaleTaskWrites.StaleWrite;

    public virtual Task<Result<bool>> CreateFromTextIfAbsentAsync(Guid id, string rawText, int order, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<bool>>(Error.Validation(
            "entry.create_under_id_unavailable",
            "An entry cannot be created under a given id here."));

    public virtual Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success());

    public virtual Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success());

    public virtual Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskView>>(Unavailable("entry.link_unavailable"));

    public virtual async Task<Result<TaskView>> LinkToIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        await GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false) == expectedUpdatedAt
            ? await LinkToIssueAsync(id, repoId, externalId, targetType, cancellationToken).ConfigureAwait(false)
            : StaleTaskWrites.StaleWrite;

    public virtual Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskView>>(Unavailable("entry.unlink_unavailable"));

    public virtual Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskView>>(Unavailable("entry.devbook_references_unavailable"));

    public virtual async Task<Result<TaskView>> SetDevbookReferencesAsync(
        Guid id,
        IReadOnlyList<string> references,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        await GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false) == expectedUpdatedAt
            ? await SetDevbookReferencesAsync(id, references, cancellationToken).ConfigureAwait(false)
            : StaleTaskWrites.StaleWrite;

    public virtual Task<Result<TaskView>> SetPlannedHoursAsync(Guid id, IReadOnlyList<PlannedHoursDto> blocks, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskView>>(Error.Validation(
            "entry.planned_hours_unavailable",
            "Planned hours cannot be kept here."));

    public virtual Task<Result<TaskView>> SetDueAsync(Guid id, DateOnly? dueOn, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskView>>(Error.Validation(
            "entry.due_unavailable",
            "A due date cannot be set here."));

    public virtual Task<Result<TaskView>> ChangeStatusAsync(
        Guid id,
        EntryStatus to,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskView>>(Error.Validation(
            "entry.status_change_unavailable",
            "A status cannot be changed here."));

    public virtual Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public virtual Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<int>>(0);

    public virtual Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<int>>(0);

    public virtual Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<int>>(0);

    public virtual Task<Result<ImportPlan.Response>> ImportPlanAsync(
        string rawText,
        string? defaultRepo = null,
        IReadOnlyDictionary<string, string>? repoMatches = null,
        string? sourceInboxId = null,
        IReadOnlyDictionary<string, string>? sourceInboxIds = null,
        bool layOutOnRoadmap = false,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<ImportPlan.Response>>(Unavailable("entry.import_unavailable"));

    /// <summary>Registers this double under every Tasks handler interface, replacing what the
    /// module registered, so a host composed with it sends every task command here.</summary>
    public IServiceCollection RegisterIn(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        foreach (var type in HandlerTypes)
        {
            services.AddSingleton(type, this);
        }

        return services;
    }

    private static Error Unavailable(string code) => Error.Validation(code, "This test double does not answer that.");

    private static async Task<Result<T>> Answer<T>(Task<Result<TaskView>> write, Func<TaskView, T> response)
    {
        var result = await write.ConfigureAwait(false);
        return result switch
        {
            Ok<TaskView>(var entry) => response(entry),
            Failure failure => failure.Error,
            _ => throw new InvalidOperationException("A result is either a value or a failure."),
        };
    }

    private static async Task<Result<T>> Answer<T>(Task<Result<int>> write, Func<int, T> response)
    {
        var result = await write.ConfigureAwait(false);
        return result switch
        {
            Ok<int>(var changed) => response(changed),
            Failure failure => failure.Error,
            _ => throw new InvalidOperationException("A result is either a value or a failure."),
        };
    }

    Task<IReadOnlyList<TaskView>> IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>.Handle(ListTasks.Query query, CancellationToken cancellationToken) =>
        ListAsync(cancellationToken);

    Task<TaskView?> IQueryHandler<GetTask.Query, TaskView?>.Handle(GetTask.Query query, CancellationToken cancellationToken) =>
        GetAsync(query.Id, cancellationToken);

    Task<int> IQueryHandler<CountTasks.Query, int>.Handle(CountTasks.Query query, CancellationToken cancellationToken) =>
        CountAsync(cancellationToken);

    Task<DateTimeOffset?> IQueryHandler<GetTaskVersion.Query, DateTimeOffset?>.Handle(GetTaskVersion.Query query, CancellationToken cancellationToken) =>
        GetUpdatedAtAsync(query.Id, cancellationToken);

    Task<Result<SaveTaskFromText.Response>> ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>.Handle(SaveTaskFromText.Command command, CancellationToken cancellationToken) =>
        command is { Id: { } id, ExpectedUpdatedAt: { } version }
            ? SaveFromTextAsync(id, command.RawText, command.Order, version, cancellationToken)
            : SaveFromTextAsync(command.Id, command.RawText, command.Order, command.SourceInboxId, cancellationToken);

    async Task<Result<CreateTaskIfAbsent.Response>> ICommandHandler<CreateTaskIfAbsent.Command, Result<CreateTaskIfAbsent.Response>>.Handle(CreateTaskIfAbsent.Command command, CancellationToken cancellationToken)
    {
        var created = await CreateFromTextIfAbsentAsync(command.Id, command.RawText, command.Order, cancellationToken).ConfigureAwait(false);
        return created switch
        {
            Ok<bool>(var made) => new CreateTaskIfAbsent.Response(made),
            Failure failure => failure.Error,
            _ => throw new InvalidOperationException("A result is either a value or a failure."),
        };
    }

    Task<Result> ICommandHandler<DeleteTask.Command, Result>.Handle(DeleteTask.Command command, CancellationToken cancellationToken) =>
        DeleteAsync(command.Id, cancellationToken);

    Task<Result> ICommandHandler<ReorderTasks.Command, Result>.Handle(ReorderTasks.Command command, CancellationToken cancellationToken) =>
        ReorderAsync(command.IdsInOrder, cancellationToken);

    Task<Result<LinkTaskToIssue.Response>> ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>>.Handle(LinkTaskToIssue.Command command, CancellationToken cancellationToken) =>
        Answer(
            command.ExpectedUpdatedAt is { } version
                ? LinkToIssueAsync(command.Id, command.RepoId, command.ExternalId, command.TargetType, version, cancellationToken)
                : LinkToIssueAsync(command.Id, command.RepoId, command.ExternalId, command.TargetType, cancellationToken),
            entry => new LinkTaskToIssue.Response(entry));

    Task<Result<UnlinkTaskFromIssue.Response>> ICommandHandler<UnlinkTaskFromIssue.Command, Result<UnlinkTaskFromIssue.Response>>.Handle(UnlinkTaskFromIssue.Command command, CancellationToken cancellationToken) =>
        Answer(UnlinkFromIssueAsync(command.Id, command.RepoId, command.ExternalId, command.TargetType, cancellationToken), entry => new UnlinkTaskFromIssue.Response(entry));

    Task<Result<SetDevbookReferences.Response>> ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>>.Handle(SetDevbookReferences.Command command, CancellationToken cancellationToken) =>
        Answer(
            command.ExpectedUpdatedAt is { } version
                ? SetDevbookReferencesAsync(command.Id, command.References, version, cancellationToken)
                : SetDevbookReferencesAsync(command.Id, command.References, cancellationToken),
            entry => new SetDevbookReferences.Response(entry));

    Task<Result<SetPlannedHours.Response>> ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>>.Handle(SetPlannedHours.Command command, CancellationToken cancellationToken) =>
        Answer(SetPlannedHoursAsync(command.Id, command.Blocks, cancellationToken), entry => new SetPlannedHours.Response(entry));

    Task<Result<SetTaskDue.Response>> ICommandHandler<SetTaskDue.Command, Result<SetTaskDue.Response>>.Handle(SetTaskDue.Command command, CancellationToken cancellationToken) =>
        Answer(SetDueAsync(command.Id, command.DueOn, cancellationToken), entry => new SetTaskDue.Response(entry));

    Task<Result<ChangeTaskStatus.Response>> ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>>.Handle(ChangeTaskStatus.Command command, CancellationToken cancellationToken) =>
        Answer(ChangeStatusAsync(command.TaskId, command.To, command.ExpectedUpdatedAt, cancellationToken), entry => new ChangeTaskStatus.Response(entry));

    Task ICommandHandler<RecordTaskUsage.Command>.Handle(RecordTaskUsage.Command command, CancellationToken cancellationToken) =>
        RecordUsageAsync(command.Id, command.Action, cancellationToken);

    Task<Result<ReconcileRepositoryIds.Response>> ICommandHandler<ReconcileRepositoryIds.Command, Result<ReconcileRepositoryIds.Response>>.Handle(ReconcileRepositoryIds.Command command, CancellationToken cancellationToken) =>
        Answer(ReconcileRepositoryIdsAsync(cancellationToken), changed => new ReconcileRepositoryIds.Response(changed));

    Task<Result<RenameRepository.Response>> ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>>.Handle(RenameRepository.Command command, CancellationToken cancellationToken) =>
        Answer(RenameRepositoryAsync(command.OldId, command.NewId, cancellationToken), changed => new RenameRepository.Response(changed));

    Task<Result<RefileRepositoryTasks.Response>> ICommandHandler<RefileRepositoryTasks.Command, Result<RefileRepositoryTasks.Response>>.Handle(RefileRepositoryTasks.Command command, CancellationToken cancellationToken) =>
        Answer(RefileRepositoryTasksAsync(command.RepositoryId, command.MoveToId, command.Drop, cancellationToken), changed => new RefileRepositoryTasks.Response(changed));

    Task<Result<ImportPlan.Response>> ICommandHandler<ImportPlan.Command, Result<ImportPlan.Response>>.Handle(ImportPlan.Command command, CancellationToken cancellationToken) =>
        ImportPlanAsync(command.RawText, command.DefaultRepo, command.RepoMatches, command.SourceInboxId, command.SourceInboxIds, command.LayOutOnRoadmap, cancellationToken);
}
