using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.Mcp;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Devbook.Extensions;

/// <summary>
/// The Devbook's use cases — the writes its panes send and its MCP tools' handlers — registered in
/// one place (local ADR 0085 §6, "One registration"), each wrapped in its kind's pipeline.
/// </summary>
public static class DevbookUseCaseRegistration
{
    /// <summary>
    /// Registers every Devbook handler under the interface a caller asks for. Idempotent, so the
    /// module's registration and a host that needs the handlers alone can both call it.
    /// </summary>
    /// <param name="services">The host's services.</param>
    public static IServiceCollection AddDevbookUseCases(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IQueryHandler<ListContexts.Query, KnowledgeContextsPayload>))) return services;

        return services.AddHandlers(handlers =>
        {
            // What the panes send: the remarks, the subjects' workflow state, the sync directions.
            handlers.AddTransient<ICommandHandler<AddRemark.Command, DevbookAnnotation>, AddRemarkHandler>();
            handlers.AddTransient<ICommandHandler<EditRemark.Command>, EditRemarkHandler>();
            handlers.AddTransient<ICommandHandler<SetRemarkResolved.Command>, SetRemarkResolvedHandler>();
            handlers.AddTransient<ICommandHandler<DeleteRemark.Command>, DeleteRemarkHandler>();
            handlers.AddTransient<ICommandHandler<ReplyToRemark.Command, DevbookAnnotation?>, ReplyToRemarkHandler>();
            handlers.AddTransient<ICommandHandler<RemoveResolvedRemarks.Command, IReadOnlyList<Guid>>, RemoveResolvedRemarksHandler>();
            handlers.AddTransient<ICommandHandler<SetSubjectState.Command, DevbookSubjectOutcome>, SetSubjectStateHandler>();
            handlers.AddTransient<ICommandHandler<ApproveSubject.Command, DevbookSubjectOutcome>, ApproveSubjectHandler>();
            handlers.AddTransient<ICommandHandler<AcceptSubject.Command, DevbookSubjectOutcome>, AcceptSubjectHandler>();
            handlers.AddTransient<ICommandHandler<SetSyncDirection.Command, DevbookSyncStatement?>, SetSyncDirectionHandler>();

            DevbookMcpTools.AddToolHandlers(handlers);
        });
    }
}
