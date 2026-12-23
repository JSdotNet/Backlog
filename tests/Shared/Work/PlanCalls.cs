using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Tests;

/// <summary>
/// Sends the published plan use cases to the handlers <paramref name="services"/> resolves, one call
/// per use case, each answer unwrapped to the item or milestone it carries: a test's shorthand for
/// "send this command", so a scenario reads as the person's steps. It maps nothing a screen relies
/// on; the screens inject the handlers themselves (local ADR 0085 §6, §7).
/// </summary>
public sealed class PlanCalls(IServiceProvider services)
{
    /// <summary>Every handler type the screens resolve, plus the notice: what <see cref="AddTo"/>
    /// forwards into a component host.</summary>
    private static readonly Type[] Published =
    [
        typeof(IPlanChangeNotice),
        typeof(IQueryHandler<GetPlan.Query, RoadmapPlanDto>),
        typeof(ICommandHandler<AddItem.Command, Result<AddItem.Response>>),
        typeof(ICommandHandler<UpdateItem.Command, Result<UpdateItem.Response>>),
        typeof(ICommandHandler<RescheduleItem.Command, Result<RescheduleItem.Response>>),
        typeof(ICommandHandler<PinItemEnd.Command, Result<PinItemEnd.Response>>),
        typeof(ICommandHandler<UnpinItemEnd.Command, Result<UnpinItemEnd.Response>>),
        typeof(ICommandHandler<CompleteItem.Command, Result<CompleteItem.Response>>),
        typeof(ICommandHandler<ReopenItem.Command, Result<ReopenItem.Response>>),
        typeof(ICommandHandler<PrioritiseItem.Command, Result<PrioritiseItem.Response>>),
        typeof(ICommandHandler<PutPlanOnMyDay.Command, Result<PutPlanOnMyDay.Response>>),
        typeof(ICommandHandler<RemoveItem.Command, Result>),
        typeof(ICommandHandler<AddMilestone.Command, Result<AddMilestone.Response>>),
        typeof(ICommandHandler<UpdateMilestone.Command, Result<UpdateMilestone.Response>>),
        typeof(ICommandHandler<RemoveMilestone.Command, Result>),
        typeof(ICommandHandler<AddDependency.Command, Result>),
        typeof(ICommandHandler<RemoveDependency.Command, Result>),
        typeof(ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>>),
        typeof(ICommandHandler<KeepUpWithWork.Command, KeepUpWithWork.Response>),
    ];

    /// <summary>The provider the calls resolve their handlers from.</summary>
    public IServiceProvider Services { get; } = services;

    /// <summary>Raised after a plan is stored: <see cref="IPlanChangeNotice"/>.</summary>
    public event Action? Changed
    {
        add => Services.GetRequiredService<IPlanChangeNotice>().Changed += value;
        remove => Services.GetRequiredService<IPlanChangeNotice>().Changed -= value;
    }

    /// <summary>Hands this plan's handlers and notice to a component host's <paramref name="target"/>,
    /// so a screen there reaches the same stored plan these calls write.</summary>
    public void AddTo(IServiceCollection target) => AddTo(target, _ => this);

    /// <summary>Registers in <paramref name="target"/> the plan <paramref name="create"/> builds when
    /// first asked for — as <see cref="PlanCalls"/> itself, and its handlers and notice — for a host
    /// whose storage root is only known once its own services resolve.</summary>
    public static void AddTo(IServiceCollection target, Func<IServiceProvider, PlanCalls> create)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(create);

        target.AddSingleton(create);
        foreach (var type in Published)
        {
            target.AddSingleton(type, sp => sp.GetRequiredService<PlanCalls>().Services.GetRequiredService(type));
        }
    }

    /// <summary>A join or adapter over this plan's handlers and notice, built as the container
    /// builds it: what a test reaches for where the code under test injects the handlers.</summary>
    public T Create<T>(params object[] arguments) => ActivatorUtilities.CreateInstance<T>(Services, arguments);

    public Task<RoadmapPlanDto> GetPlanAsync(CancellationToken cancellationToken = default) =>
        Query<GetPlan.Query, RoadmapPlanDto>().Handle(new GetPlan.Query(), cancellationToken);

    public async Task<Result<RoadmapItemDto>> AddItemAsync(
        string title,
        DateOnly start,
        DateOnly end,
        PlanningPriority priority = PlanningPriority.Medium,
        IReadOnlyList<string>? repositoryAliases = null,
        string? lane = null,
        Guid? taskId = null,
        string? notes = null,
        string? tag = null,
        IReadOnlyList<string>? knowledgeRefs = null,
        CancellationToken cancellationToken = default) =>
        Answer(await Command<AddItem.Command, Result<AddItem.Response>>()
            .Handle(new AddItem.Command(title, start, end, priority, repositoryAliases, lane, taskId, notes, tag, knowledgeRefs), cancellationToken), added => added.Item);

    public async Task<Result<RoadmapItemDto>> UpdateItemAsync(
        Guid itemId,
        string title,
        DateOnly start,
        DateOnly end,
        PlanningPriority priority,
        IReadOnlyList<string>? repositoryAliases = null,
        string? lane = null,
        Guid? taskId = null,
        string? notes = null,
        string? tag = null,
        IReadOnlyList<string>? knowledgeRefs = null,
        CancellationToken cancellationToken = default) =>
        Answer(await Command<UpdateItem.Command, Result<UpdateItem.Response>>()
            .Handle(new UpdateItem.Command(itemId, title, start, end, priority, repositoryAliases, lane, taskId, notes, tag, knowledgeRefs), cancellationToken), updated => updated.Item);

    public async Task<Result<RoadmapItemDto>> RescheduleItemAsync(
        Guid itemId,
        DateOnly start,
        DateOnly end,
        string? lane = null,
        CancellationToken cancellationToken = default) =>
        Answer(await Command<RescheduleItem.Command, Result<RescheduleItem.Response>>()
            .Handle(new RescheduleItem.Command(itemId, start, end, lane), cancellationToken), moved => moved.Item);

    public async Task<Result<RoadmapItemDto>> PinItemEndAsync(Guid itemId, DateOnly end, CancellationToken cancellationToken = default) =>
        Answer(await Command<PinItemEnd.Command, Result<PinItemEnd.Response>>()
            .Handle(new PinItemEnd.Command(itemId, end), cancellationToken), pinned => pinned.Item);

    public async Task<Result<RoadmapItemDto>> UnpinItemEndAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        Answer(await Command<UnpinItemEnd.Command, Result<UnpinItemEnd.Response>>()
            .Handle(new UnpinItemEnd.Command(itemId), cancellationToken), unpinned => unpinned.Item);

    public async Task<Result<RoadmapItemDto>> CompleteItemAsync(Guid itemId, DateOnly on, CancellationToken cancellationToken = default) =>
        Answer(await Command<CompleteItem.Command, Result<CompleteItem.Response>>()
            .Handle(new CompleteItem.Command(itemId, on), cancellationToken), completed => completed.Item);

    public async Task<Result<IReadOnlyList<RoadmapItemDto>>> PutPlanOnMyDayAsync(string tag, DateOnly? on, CancellationToken cancellationToken = default) =>
        Answer(await Command<PutPlanOnMyDay.Command, Result<PutPlanOnMyDay.Response>>()
            .Handle(new PutPlanOnMyDay.Command(tag, on), cancellationToken), put => put.Items);

    public async Task<Result<RoadmapItemDto>> ReopenItemAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        Answer(await Command<ReopenItem.Command, Result<ReopenItem.Response>>()
            .Handle(new ReopenItem.Command(itemId), cancellationToken), reopened => reopened.Item);

    public async Task<Result<RoadmapItemDto>> PrioritiseItemAsync(Guid itemId, PlanningPriority priority, CancellationToken cancellationToken = default) =>
        Answer(await Command<PrioritiseItem.Command, Result<PrioritiseItem.Response>>()
            .Handle(new PrioritiseItem.Command(itemId, priority), cancellationToken), prioritised => prioritised.Item);

    public Task<Result> RemoveItemAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        Command<RemoveItem.Command, Result>().Handle(new RemoveItem.Command(itemId), cancellationToken);

    public async Task<Result<RoadmapMilestoneDto>> AddMilestoneAsync(
        string title,
        DateOnly on,
        MilestoneKind kind = MilestoneKind.Release,
        IReadOnlyList<string>? repositoryAliases = null,
        string? lane = null,
        bool isPlanWide = false,
        CancellationToken cancellationToken = default) =>
        Answer(await Command<AddMilestone.Command, Result<AddMilestone.Response>>()
            .Handle(new AddMilestone.Command(title, on, kind, repositoryAliases, lane, isPlanWide), cancellationToken), added => added.Milestone);

    public async Task<Result<RoadmapMilestoneDto>> UpdateMilestoneAsync(
        Guid milestoneId,
        string title,
        DateOnly on,
        MilestoneKind kind,
        IReadOnlyList<string>? repositoryAliases = null,
        string? lane = null,
        bool isPlanWide = false,
        CancellationToken cancellationToken = default) =>
        Answer(await Command<UpdateMilestone.Command, Result<UpdateMilestone.Response>>()
            .Handle(new UpdateMilestone.Command(milestoneId, title, on, kind, repositoryAliases, lane, isPlanWide), cancellationToken), updated => updated.Milestone);

    public Task<Result> RemoveMilestoneAsync(Guid milestoneId, CancellationToken cancellationToken = default) =>
        Command<RemoveMilestone.Command, Result>().Handle(new RemoveMilestone.Command(milestoneId), cancellationToken);

    public Task<Result> AddDependencyAsync(Guid nodeId, Guid dependsOnId, CancellationToken cancellationToken = default) =>
        Command<AddDependency.Command, Result>().Handle(new AddDependency.Command(nodeId, dependsOnId), cancellationToken);

    public Task<Result> RemoveDependencyAsync(Guid nodeId, Guid dependsOnId, CancellationToken cancellationToken = default) =>
        Command<RemoveDependency.Command, Result>().Handle(new RemoveDependency.Command(nodeId, dependsOnId), cancellationToken);

    public Task<Result<ImportPlanItems.Response>> ImportPlanItemsAsync(
        IReadOnlyList<PlanImportEntryDto> entries,
        IReadOnlyList<PlanTagEffortDto>? gatheredEffort = null,
        IReadOnlyList<PlanImportEntryDto>? createIfMissing = null,
        CancellationToken cancellationToken = default) =>
        Command<ImportPlanItems.Command, Result<ImportPlanItems.Response>>()
            .Handle(new ImportPlanItems.Command(entries, gatheredEffort, createIfMissing), cancellationToken);

    public async Task<IReadOnlyList<RoadmapItemScheduledDto>> KeepUpWithWorkAsync(DateOnly today, CancellationToken cancellationToken = default) =>
        (await Command<KeepUpWithWork.Command, KeepUpWithWork.Response>().Handle(new KeepUpWithWork.Command(today), cancellationToken)).Moved;

    private IQueryHandler<TQuery, TResult> Query<TQuery, TResult>() => Services.GetRequiredService<IQueryHandler<TQuery, TResult>>();

    private ICommandHandler<TCommand, TResult> Command<TCommand, TResult>() => Services.GetRequiredService<ICommandHandler<TCommand, TResult>>();

    private static Result<T> Answer<TResponse, T>(Result<TResponse> written, Func<TResponse, T> answer) => written switch
    {
        Ok<TResponse>(var response) => Result.Success(answer(response)),
        Failure failure => failure,
    };
}
