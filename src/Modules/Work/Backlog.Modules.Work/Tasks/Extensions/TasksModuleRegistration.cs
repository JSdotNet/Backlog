using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Features.ChangeStatus;
using Backlog.Modules.Work.Tasks.Features.CountTasks;
using Backlog.Modules.Work.Tasks.Features.CreateTaskIfAbsent;
using Backlog.Modules.Work.Tasks.Features.DeleteTask;
using Backlog.Modules.Work.Tasks.Features.FileFollowUp;
using Backlog.Modules.Work.Tasks.Features.GetTask;
using Backlog.Modules.Work.Tasks.Features.GetTaskVersion;
using Backlog.Modules.Work.Tasks.Features.ImportPlan;
using Backlog.Modules.Work.Tasks.Features.LinkTaskToIssue;
using Backlog.Modules.Work.Tasks.Features.ListTasks;
using Backlog.Modules.Work.Tasks.Features.ReconcileRepositoryIds;
using Backlog.Modules.Work.Tasks.Features.RefileRepositoryTasks;
using Backlog.Modules.Work.Tasks.Features.RenameRepository;
using Backlog.Modules.Work.Tasks.Features.RecordTaskUsage;
using Backlog.Modules.Work.Tasks.Features.ReorderTasks;
using Backlog.Modules.Work.Tasks.Features.SaveTaskFromText;
using Backlog.Modules.Work.Tasks.Features.SetDevbookReferences;
using Backlog.Modules.Work.Tasks.Features.SetPlannedHours;
using Backlog.Modules.Work.Tasks.Features.SetTaskDue;
using Backlog.Modules.Work.Tasks.Features.UnlinkTaskFromIssue;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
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
            handlers.AddScoped<IQueryHandler<ListTasksQuery, IReadOnlyList<TaskItemDto>>, ListTasksQueryHandler>();
            handlers.AddScoped<IQueryHandler<GetTaskQuery, TaskItemDto?>, GetTaskQueryHandler>();
            handlers.AddScoped<IQueryHandler<GetTaskVersionQuery, DateTimeOffset?>, GetTaskVersionQueryHandler>();
            handlers.AddScoped<IQueryHandler<CountTasksQuery, int>, CountTasksQueryHandler>();
            handlers.AddScoped<ICommandHandler<SaveTaskFromTextCommand, Result<SavedTaskDto>>, SaveTaskFromTextCommandHandler>();
            handlers.AddScoped<ICommandHandler<CreateTaskIfAbsentCommand, Result<bool>>, CreateTaskIfAbsentCommandHandler>();
            handlers.AddScoped<ICommandHandler<LinkTaskToIssueCommand, Result<TaskItemDto>>, LinkTaskToIssueCommandHandler>();
            handlers.AddScoped<ICommandHandler<UnlinkTaskFromIssueCommand, Result<TaskItemDto>>, UnlinkTaskFromIssueCommandHandler>();
            handlers.AddScoped<ICommandHandler<SetDevbookReferencesCommand, Result<TaskItemDto>>, SetDevbookReferencesCommandHandler>();
            handlers.AddScoped<ICommandHandler<SetPlannedHoursCommand, Result<TaskItemDto>>, SetPlannedHoursCommandHandler>();
            handlers.AddScoped<ICommandHandler<SetTaskDueCommand, Result<TaskItemDto>>, SetTaskDueCommandHandler>();
            handlers.AddScoped<ICommandHandler<ChangeTaskStatusCommand, Result<TaskItemDto>>, ChangeTaskStatusCommandHandler>();
            handlers.AddScoped<ICommandHandler<DeleteTaskCommand>, DeleteTaskCommandHandler>();
            handlers.AddScoped<ICommandHandler<ReorderTasksCommand>, ReorderTasksCommandHandler>();
            handlers.AddScoped<ICommandHandler<RecordTaskUsageCommand>, RecordTaskUsageCommandHandler>();
            handlers.AddScoped<ICommandHandler<ImportPlanCommand, Result<ImportPlanResultDto>>, ImportPlanCommandHandler>();
            handlers.AddScoped<ICommandHandler<ReconcileRepositoryIdsCommand, Result<int>>, ReconcileRepositoryIdsCommandHandler>();
            handlers.AddScoped<ICommandHandler<RenameRepositoryCommand, Result<int>>, RenameRepositoryCommandHandler>();
            handlers.AddScoped<ICommandHandler<RefileRepositoryTasksCommand, Result<int>>, RefileRepositoryTasksCommandHandler>();
        });

        // The refile's drop stamps today's date; TryAdd so a host or a test that
        // registered its own clock keeps it.
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<ITaskItems, TaskItems>();

        // A port of its own beside ITaskItems, for the Sessions adapter that files the
        // follow-up an Approve + follow-up answer asks for; it reads the same clock.
        services.AddScoped<ITaskFollowUps, FileFollowUpHandler>();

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
