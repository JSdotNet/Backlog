using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Brain.Mcp;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Brain.Extensions;

/// <summary>
/// The module's composition root for its use cases (local ADR 0085 §6): every write the pane, the
/// Inbox's To Brain and a harvested Talk note send, and each tool's handler, under its handler
/// interface and wrapped in the pipeline — transient, as each takes only the stores the host composed,
/// which <see cref="BrainAdapterRegistration"/> registers, or a test's own.
/// </summary>
public static class BrainUseCaseRegistration
{
    public static IServiceCollection AddBrainUseCases(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The handlers are added, not tried, as each comes wrapped in its pipeline: a second call adds
        // none of them twice.
        if (services.Any(descriptor => descriptor.ServiceType == typeof(ICommandHandler<WriteNote.Command, BrainNoteWrite>))) return services;

        return services.AddHandlers(handlers =>
        {
            handlers.AddTransient<ICommandHandler<WriteNote.Command, BrainNoteWrite>, WriteNoteHandler>();
            handlers.AddTransient<ICommandHandler<FileInboxNote.Command, BrainInboxMove>, FileInboxNoteHandler>();
            handlers.AddTransient<ICommandHandler<JournalInboxNote.Command, BrainInboxMove>, JournalInboxNoteHandler>();
            handlers.AddTransient<ICommandHandler<ProcessInboxNote.Command, BrainInboxMove>, ProcessInboxNoteHandler>();
            handlers.AddTransient<ICommandHandler<RateBook.Command, BrainBookWrite>, RateBookHandler>();
            handlers.AddTransient<ICommandHandler<SetBookNote.Command, BrainBookWrite>, SetBookNoteHandler>();
            handlers.AddTransient<ICommandHandler<MarkBookRead.Command, BrainBookWrite>, MarkBookReadHandler>();
            handlers.AddTransient<ICommandHandler<AddBook.Command, BrainBookWrite>, AddBookHandler>();
            handlers.AddTransient<ICommandHandler<AddMeeting.Command, BrainNoteWrite>, AddMeetingHandler>();
            handlers.AddTransient<ICommandHandler<AddPerson.Command, BrainNoteWrite>, AddPersonHandler>();
            handlers.AddTransient<ICommandHandler<CreateConventions.Command, CreateConventions.Response>, CreateConventionsHandler>();
            handlers.AddTransient<ICommandHandler<CreateTaskFromNote.Command, BrainPickupResult>, CreateTaskFromNoteHandler>();
            handlers.AddTransient<ICommandHandler<CreateTasksFromNote.Command, BrainPickupResult>, CreateTasksFromNoteHandler>();
            handlers.AddTransient<ICommandHandler<RepointNoteTasks.Command, RepointNoteTasks.Response>, RepointNoteTasksHandler>();
            handlers.AddTransient<ICommandHandler<AppendJournalEntry.Command, BrainJournalAppend>, AppendJournalEntryHandler>();
            handlers.AddTransient<ICommandHandler<SendJournalTasksToInbox.Command, BrainJournalSend>, SendJournalTasksToInboxHandler>();

            BrainMcpTools.AddToolHandlers(handlers);
        });
    }
}
