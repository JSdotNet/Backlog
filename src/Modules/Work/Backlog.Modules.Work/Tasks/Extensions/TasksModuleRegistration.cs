using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.Tasks.Extensions;

/// <summary>
/// The module's composition root: a host calls this once and gets every use case
/// the context offers, never registering a handler or seeing the aggregate.
/// </summary>
/// <remarks><see cref="ITaskRepository"/> and <see cref="ITaskReads"/> are deliberately not
/// registered here: which adapter implements those internal ports is the host's decision.</remarks>
public static class TasksModuleRegistration
{
    public static IServiceCollection AddTasksModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // What a task's events reach after the commit (local ADR 0086 §6): the notice its
        // readers re-read on and the sync loop's ear, each one for the process, so a write in
        // one scope is heard in every other. TryAdd so a test that composed its own keeps it.
        services.TryAddSingleton<TaskChangeNotice>();
        services.TryAddSingleton<ITaskChangeNotice>(sp => sp.GetRequiredService<TaskChangeNotice>());
        services.TryAddSingleton<LocalTaskChanges>();
        services.AddEventHandlers(handlers => handlers
            .AddTaskChangeReaction<AnnounceTaskChange>()
            .AddTaskChangeReaction<ForwardTaskChangeToSync>());

        // The metadata of the [ValidatableType] commands Work.Contracts publishes, which the
        // pipeline's validation step reads (local ADR 0085 §12). Registered by that assembly:
        // the generator registers the metadata of the assembly whose code calls AddValidation.
        services.AddWorkContractsValidation();

        services.AddHandlers(handlers =>
        {
            // The published use cases: the screens, the tools and other modules inject these
            // handlers by their Contracts request and response (local ADR 0085 §6, §7).
            handlers.AddScoped<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>, ListTasksHandler>();
            handlers.AddScoped<IQueryHandler<GetTask.Query, TaskView?>, GetTaskHandler>();
            handlers.AddScoped<IQueryHandler<GetTaskVersion.Query, DateTimeOffset?>, GetTaskVersionHandler>();
            handlers.AddScoped<IQueryHandler<CountTasks.Query, int>, CountTasksHandler>();
            handlers.AddScoped<ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>, SaveTaskFromTextHandler>();
            handlers.AddScoped<ICommandHandler<CreateTaskIfAbsent.Command, Result<CreateTaskIfAbsent.Response>>, CreateTaskIfAbsentHandler>();
            handlers.AddScoped<ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>>, LinkTaskToIssueHandler>();
            handlers.AddScoped<ICommandHandler<UnlinkTaskFromIssue.Command, Result<UnlinkTaskFromIssue.Response>>, UnlinkTaskFromIssueHandler>();
            handlers.AddScoped<ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>>, SetDevbookReferencesHandler>();
            handlers.AddScoped<ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>>, SetPlannedHoursHandler>();
            handlers.AddScoped<ICommandHandler<SetTaskDue.Command, Result<SetTaskDue.Response>>, SetTaskDueHandler>();
            handlers.AddScoped<ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>>, ChangeTaskStatusHandler>();
            handlers.AddScoped<ICommandHandler<DeleteTask.Command, Result>, DeleteTaskHandler>();
            handlers.AddScoped<ICommandHandler<ReorderTasks.Command, Result>, ReorderTasksHandler>();
            handlers.AddScoped<ICommandHandler<RecordTaskUsage.Command>, RecordTaskUsageHandler>();
            handlers.AddScoped<ICommandHandler<ImportPlan.Command, Result<ImportPlan.Response>>, ImportPlanHandler>();
            handlers.AddScoped<ICommandHandler<ReconcileRepositoryIds.Command, Result<ReconcileRepositoryIds.Response>>, ReconcileRepositoryIdsHandler>();
            handlers.AddScoped<ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>>, RenameRepositoryHandler>();
            handlers.AddScoped<ICommandHandler<RefileRepositoryTasks.Command, Result<RefileRepositoryTasks.Response>>, RefileRepositoryTasksHandler>();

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
            handlers.AddScoped<ICommandHandler<ImportPlanForAgent.Command, ImportPlanForAgent.Response>, ImportPlanForAgent.Handler>();
            handlers.AddScoped<ICommandHandler<SetItemDevbookReferences.Command, DevbookReferencesPayload>, SetItemDevbookReferences.Handler>();
            handlers.AddScoped<ICommandHandler<StartEntrySession.Command, StartEntrySession.Response>, StartEntrySession.Handler>();
        });

        // The refile's drop stamps today's date; TryAdd so a host or a test that
        // registered its own clock keeps it.
        services.TryAddSingleton(TimeProvider.System);

        // A port of its own, for the Sessions adapter that files the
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
