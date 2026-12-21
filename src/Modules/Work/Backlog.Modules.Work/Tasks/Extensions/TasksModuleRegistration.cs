using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Tasks.Extensions;

/// <summary>
/// The module's composition root: a host calls this once and gets every use case
/// the context offers, never registering a handler or seeing the aggregate.
/// </summary>
/// <remarks><see cref="ITaskRepository"/> is deliberately not registered here: which
/// adapter implements that internal port is the host's decision.</remarks>
public static class TasksModuleRegistration
{
    public static IServiceCollection AddTasksModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The repository is the host's, but the signal its adapter raises is the
        // module's: one singleton, so the repository that raises it and the loop
        // that hears it are talking about the same event. TryAdd so a test that
        // composed its own keeps it.
        services.TryAddSingleton<ITaskChangeSignal, TaskChangeSignal>();

        // The metadata of this assembly's [ValidatableType] commands, which the pipeline's
        // validation step reads (local ADR 0085 §12). The call has to be made from this
        // assembly: the generator registers the metadata of the assembly whose code calls it.
        services.AddValidation();

        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskItemDto>>, ListTasks.Handler>();
            handlers.AddScoped<IQueryHandler<GetTask.Query, TaskItemDto?>, GetTask.Handler>();
            handlers.AddScoped<IQueryHandler<GetTaskVersion.Query, DateTimeOffset?>, GetTaskVersion.Handler>();
            handlers.AddScoped<IQueryHandler<CountTasks.Query, int>, CountTasks.Handler>();
            handlers.AddScoped<ICommandHandler<SaveTaskFromText.Command, Result<SavedTaskDto>>, SaveTaskFromText.Handler>();
            handlers.AddScoped<ICommandHandler<CreateTaskIfAbsent.Command, Result<bool>>, CreateTaskIfAbsent.Handler>();
            handlers.AddScoped<ICommandHandler<LinkTaskToIssue.Command, Result<TaskItemDto>>, LinkTaskToIssue.Handler>();
            handlers.AddScoped<ICommandHandler<UnlinkTaskFromIssue.Command, Result<TaskItemDto>>, UnlinkTaskFromIssue.Handler>();
            handlers.AddScoped<ICommandHandler<SetDevbookReferences.Command, Result<TaskItemDto>>, SetDevbookReferences.Handler>();
            handlers.AddScoped<ICommandHandler<SetPlannedHours.Command, Result<TaskItemDto>>, SetPlannedHours.Handler>();
            handlers.AddScoped<ICommandHandler<SetTaskDue.Command, Result<TaskItemDto>>, SetTaskDue.Handler>();
            handlers.AddScoped<ICommandHandler<ChangeTaskStatus.Command, Result<TaskItemDto>>, ChangeTaskStatus.Handler>();
            handlers.AddScoped<ICommandHandler<DeleteTask.Command>, DeleteTask.Handler>();
            handlers.AddScoped<ICommandHandler<ReorderTasks.Command>, ReorderTasks.Handler>();
            handlers.AddScoped<ICommandHandler<RecordTaskUsage.Command>, RecordTaskUsage.Handler>();
            handlers.AddScoped<ICommandHandler<ImportPlan.Command, Result<ImportPlanResultDto>>, ImportPlan.Handler>();
            handlers.AddScoped<ICommandHandler<ReconcileRepositoryIds.Command, Result<int>>, ReconcileRepositoryIds.Handler>();
            handlers.AddScoped<ICommandHandler<RenameRepository.Command, Result<int>>, RenameRepository.Handler>();
            handlers.AddScoped<ICommandHandler<RefileRepositoryTasks.Command, Result<int>>, RefileRepositoryTasks.Handler>();

            // The agent operations, each the handler its MCP tool calls (local ADR 0085 §6). They answer
            // the tool's payload and refuse with an McpException, as the tools did, so the pipeline's
            // errors step lets the refusal through. The Sessions and Devbook ports they read are the
            // host's: every host that calls this registers them, but only one that composes those ports, as an
            // MCP host does, can resolve them.
            handlers.AddScoped<IQueryHandler<FindItem.Query, EntryRefPayload>, FindItem.Handler>();
            handlers.AddScoped<IQueryHandler<ReadItem.Query, ReadItem.Response>, ReadItem.Handler>();
            handlers.AddScoped<IQueryHandler<ListEntries.Query, ListEntries.Response>, ListEntries.Handler>();
            handlers.AddScoped<IQueryHandler<GetPlanItems.Query, GetPlanItems.Response>, GetPlanItems.Handler>();
            handlers.AddScoped<IQueryHandler<ListItemDevbookReferences.Query, DevbookReferencesPayload>, ListItemDevbookReferences.Handler>();
            handlers.AddScoped<ICommandHandler<TransitionItem.Command, TransitionItem.Response>, TransitionItem.Handler>();
            handlers.AddScoped<ICommandHandler<SetItemBlocked.Command, SetItemBlocked.Response>, SetItemBlocked.Handler>();
            handlers.AddScoped<ICommandHandler<CommentOnItem.Command, CommentOnItem.Response>, CommentOnItem.Handler>();
            handlers.AddScoped<ICommandHandler<LinkChange.Command, LinkChange.Response>, LinkChange.Handler>();
            handlers.AddScoped<ICommandHandler<LinkSession.Command, LinkSession.Response>, LinkSession.Handler>();
            handlers.AddScoped<ICommandHandler<CreateItem.Command, EntryRefPayload>, CreateItem.Handler>();
            handlers.AddScoped<ICommandHandler<SetItemDevbookReferences.Command, DevbookReferencesPayload>, SetItemDevbookReferences.Handler>();
            handlers.AddScoped<ICommandHandler<StartEntrySession.Command, StartEntrySession.Response>, StartEntrySession.Handler>();
        });

        // The refile's drop stamps today's date; TryAdd so a host or a test that
        // registered its own clock keeps it.
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<ITaskItems, TaskItems>();

        // A port of its own beside ITaskItems, for the Sessions adapter that files the
        // follow-up an Approve + follow-up answer asks for; it reads the same clock.
        services.AddScoped<ITaskFollowUps, FileFollowUp.Handler>();

        return services;
    }

    /// <summary>
    /// Registers <see cref="ITaskLookup"/>, which answers the shell's other screens which
    /// task a session or a pull request belongs to (local ADR 0102, V8), over the
    /// <see cref="ITaskLookupCandidates"/> the host registers for the window's Tasks
    /// state. It lives as long as that state does, so the host passes the same lifetime:
    /// one window's rows are matched by one lookup.
    /// </summary>
    public static IServiceCollection AddTaskLookup(this IServiceCollection services, ServiceLifetime windowLifetime)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Add(new ServiceDescriptor(
            typeof(ITaskLookup),
            provider => new TaskLookup(provider.GetRequiredService<ITaskLookupCandidates>()),
            windowLifetime));

        return services;
    }
}
