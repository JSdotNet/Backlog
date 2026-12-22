using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Brain.Storage;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Brain.Extensions;

/// <summary>
/// The adapters behind the Brain's ports (local ADR 0092 §7), registered in one
/// place so every host that composes the Brain composes the same thing with the
/// same lifetimes.
/// </summary>
public static class BrainAdapterRegistration
{
    /// <summary>
    /// Registers the Brain's adapters: its settings file, its folder source under
    /// the Brain's port and Devbook's personal-source port, the note writer and the
    /// link writer, the backlink and task-link readers, the folder watch, Show hidden, the
    /// Inbox's To Brain target and journal sink, Events' note-link read and its harvest of Talk notes. Call after the
    /// <see cref="IDevbookDatabaseRefresher"/> is registered, which the watch
    /// resolves; each head starts the watch after <c>Build()</c>.
    /// </summary>
    /// <param name="services">The host's services.</param>
    /// <param name="settings">Where this host keeps the Brain setting.</param>
    public static IServiceCollection AddBrainAdapters(this IServiceCollection services, Func<IServiceProvider, BrainSettingsStore> settings)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);

        // The Brain folder (local ADR 0092 §1): where it is, kept per user and never in
        // the folder, and the file-system work of setting one up that the Settings
        // card does. The folder picker behind its Browse is the desktop head's
        // alone; a host that registers none types the folder instead.
        services.AddSingleton(settings);
        services.AddSingleton<IBrainSettings>(sp => sp.GetRequiredService<BrainSettingsStore>());
        services.AddSingleton(_ => new BrainFolderSetup());
        services.AddSingleton<IBrainFolderCard>(sp => sp.GetRequiredService<BrainFolderSetup>());

        // The Brain setup popover on the pane's tab row: the templates, the
        // convention, the collections and the hidden folders, and Create
        // conventions through the setup above — its only write.
        services.AddSingleton<IBrainSetup>(sp => new BrainSetupReader(sp.GetRequiredService<IBrainFolderSource>(), sp.GetRequiredService<BrainFolderSetup>()));

        // Show hidden (local ADR 0092 §2): whether the Brain's ignored folders and
        // dot-folders show as tabs, kept per device in the shell's navigation file —
        // never in the Brain folder, never on the Brain setting whose change reloads
        // the Brain.
        services.AddSingleton<IBrainShowHidden>(sp =>
            new BrainShowHidden(sp.GetService<ShellNavigationStore>()));

        // The life lens (.devbook/domain/brain/features.md#life-lens): All, Work or Personal, kept per device
        // in the same file as Show hidden, and each note's life as the Brain's
        // database carries it.
        services.AddSingleton<IBrainLifeLensChoice>(sp =>
            new BrainLifeLensChoice(sp.GetService<ShellNavigationStore>()));
        services.AddSingleton<IBrainLives>(sp => new BrainLifeReader(sp.GetRequiredService<IBrainFolderSource>()));

        // The Brain's folder, asked of the person's setting on every resolve, under
        // a port of its own — registering it as a second IDevbookFolderSource would
        // replace the repository source every search, reference and annotation
        // reader resolves. Devbook reads the same folder as its personal source
        // (local ADR 0092 §8): beside the repository source, never as one.
        services.AddSingleton(sp =>
        {
            var brainSettings = sp.GetRequiredService<IBrainSettings>();
            return new BrainFolderSource(() => brainSettings.BrainFolder);
        });
        services.AddSingleton<IBrainFolderSource>(sp => sp.GetRequiredService<BrainFolderSource>());
        services.AddSingleton<IDevbookPersonalSource>(sp => sp.GetRequiredService<BrainFolderSource>());

        // The one writer of a new note into the Brain's inbox area: the pane's
        // Capture, triage's To Brain and the capture tool all go through it.
        services.AddSingleton<IBrainNoteWriter>(sp => new BrainNoteWriter(sp.GetRequiredService<BrainFolderSource>()));

        // The second writer (local ADR 0092 §11): a link appended to an existing note's
        // tasks or roadmap list, and a finished project note moved to the archive.
        services.AddSingleton<IBrainNoteLinkWriter>(sp => new BrainNoteLinkWriter(sp.GetRequiredService<BrainFolderSource>()));

        // The third (local ADR 0092 §14): the inbox tab's clarify queue, which files
        // a note at a home, adds it to today's journal or sets it aside, and moves
        // the stamped original to archive/processed/ as tend-brain does.
        services.AddSingleton<IBrainInbox>(sp => new BrainInbox(sp.GetRequiredService<BrainFolderSource>(), sp.GetService<TimeProvider>(), sp.GetRequiredService<IBrainJournal>()));

        // The Books shelf (.devbook/domain/brain/features.md#books): every book note, and the rating,
        // note, Mark as read and Add book it writes into a book's own file.
        services.AddSingleton<IBrainBookShelf>(sp => new BrainBookShelf(sp.GetRequiredService<BrainFolderSource>(), sp.GetService<TimeProvider>()));

        // The Meetings collection (.devbook/domain/brain/features.md#meetings): every
        // meeting note, to process or processed, and the one note New meeting writes
        // into the inbox area.
        services.AddSingleton<IBrainMeetings>(sp => new BrainMeetingStore(sp.GetRequiredService<BrainFolderSource>()));

        // The People collection (.devbook/domain/brain/features.md#people): every
        // person note, the meetings that name them and the notes that link to them,
        // and the one note Add person writes into the people area.
        services.AddSingleton<IBrainPeople>(sp => new BrainPeopleStore(sp.GetRequiredService<BrainFolderSource>(), sp.GetRequiredService<IBrainMeetings>()));

        // The Events collection (.devbook/domain/brain/features.md#events): every
        // conference session and the conference notes they name. Read only; a slide
        // photo opens outside the app.
        services.AddSingleton<IBrainEvents>(sp => new BrainEventsStore(sp.GetRequiredService<BrainFolderSource>()));

        // The Brain notes that link to a repository chapter, read in reverse from
        // the Brain's own database (local ADR 0092 §10) — so the repository's
        // devbook shows its owner "From your Brain" and nothing is written there.
        services.AddSingleton<IBrainBacklinks>(sp => new BrainBacklinkReader(sp.GetRequiredService<IBrainFolderSource>()));
        services.AddSingleton<IBrainTaskLinks>(sp => new BrainTaskLinkReader(sp.GetRequiredService<IBrainFolderSource>()));

        // The notes whose review date has come (local ADR 0100 §6): list_brain_reviews
        // reads it today, and the weekly review is to. Read only: no writer sets it.
        services.AddSingleton<IBrainReviewDates>(sp => new BrainReviewDateReader(sp.GetRequiredService<IBrainFolderSource>()));

        // The notes a roadmap item gathers (local ADR 0092 §13), from the same database.
        // Replace rather than TryAdd, as for To Brain below: the roadmap's
        // cross-context registration leaves an empty answer for a host without a
        // Brain, and whichever of the two runs first, this one wins. A singleton, as
        // that one is: it holds no scoped service.
        services.Replace(ServiceDescriptor.Singleton<IRoadmapBrainNotes>(sp =>
            new BrainRoadmapNoteReader(sp.GetRequiredService<IBrainFolderSource>())));

        // A finished plan's project note and its move to the archive (local ADR 0092
        // §12), through the link writer above. Work's plan port; absent in a host with no
        // Brain, where no plan is ever offered the move.
        services.AddSingleton<IRoadmapProjectNotes>(sp =>
            new BrainRoadmapProjectNotes(sp.GetRequiredService<BrainFolderSource>(), sp.GetRequiredService<IBrainNoteLinkWriter>()));

        // The journal (local ADR 0092 §15): one file a day, its appender and its
        // end-of-day send. A task line goes to the Inbox as a manual capture in a
        // scope of its own, the Inbox's port being scoped; a host without the Inbox
        // composes the journal and its send refuses. The send time is kept per
        // device beside the lens, and each head starts the end-of-day check after
        // Build().
        services.AddSingleton<IBrainJournal>(sp =>
        {
            var scopes = sp.GetRequiredService<IServiceScopeFactory>();
            return new BrainJournalStore(sp.GetRequiredService<BrainFolderSource>(), async (title, notes, cancellationToken) =>
            {
                using var scope = scopes.CreateScope();
                // Through the Inbox's own capture: the module announces it once it commits, so an open Inbox reloads.
                if (scope.ServiceProvider.GetService<ICommandHandler<CaptureItem.Command, Result<InboxItemDto>>>() is not { } capture) return BrainJournalStore.NoInbox;

                var captured = await capture.Handle(new CaptureItem.Command(title, notes, BrainJournalStore.InboxChannel), cancellationToken).ConfigureAwait(false);
                return captured is JSdotNet.Results.Failure { Error: var failed } ? failed.Message : null;
            });
        });
        // The phone's journal lines (local ADR 0092 §15): the Inbox hands each journal
        // note it pulls to this sink, which appends the lines the day's file lacks as
        // the phone's. A host that composes the Inbox without a Brain registers none,
        // and the lines wait in the note.
        services.AddSingleton<BrainJournalPhoneLines>(sp => new BrainJournalPhoneLines(
            sp.GetRequiredService<IBrainJournal>(),
            sp.GetService<ILogger<BrainJournalPhoneLines>>()));
        services.Replace(ServiceDescriptor.Singleton<IInboxJournalSink>(sp => sp.GetRequiredService<BrainJournalPhoneLines>()));
        services.AddSingleton<IBrainJournalSchedule>(sp =>
            new BrainJournalSchedule(sp.GetService<ShellNavigationStore>()));
        services.AddSingleton(sp => new BrainJournalEndOfDay(
            sp.GetRequiredService<IBrainJournal>(),
            sp.GetRequiredService<IBrainJournalSchedule>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<BrainJournalEndOfDay>>()));

        // The watch ties the setting to the refresher; each head starts it after Build().
        services.AddSingleton(sp => new BrainFolderWatch(
            sp.GetRequiredService<IBrainSettings>(),
            sp.GetRequiredService<BrainFolderSource>(),
            sp.GetRequiredService<IDevbookDatabaseRefresher>(),
            sp.GetService<ILogger<BrainFolderWatch>>()));

        // To Brain, over the note writer above. Replace rather than TryAdd: the
        // Inbox's cross-context registration leaves a refusing target for a host
        // without a Brain, and whichever of the two runs first, this one wins.
        services.Replace(ServiceDescriptor.Scoped<IInboxBrainTarget>(sp =>
            new InboxBrainTarget(
                sp.GetRequiredService<IBrainNoteWriter>(),
                sp.GetService<IDevbookPersonalSource>(),
                sp.GetService<IBrainFolderSource>(),
                sp.GetRequiredService<ICommandHandler<WriteNote.Command, BrainNoteWrite>>())));

        // Work picked up from a note — Create task — over the backlog and the link
        // writer above. Scoped, as To Brain is: the backlog it writes to is a scoped
        // service. The backlog is optional, so a host without one composes, and the
        // pane's action reads as unavailable with the reason.
        services.TryAddScoped<IBrainPickup>(sp => new BrainPickup(
            sp.GetService<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>(),
            sp.GetService<IQueryHandler<GetTask.Query, TaskView?>>(),
            sp.GetService<ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>>(),
            sp.GetService<ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>>>(),
            sp.GetRequiredService<IBrainFolderSource>(),
            sp.GetRequiredService<IBrainNoteLinkWriter>(),
            sp.GetService<IRepositoryDirectory>()));

        // Events' note links, read over the Brain's folder and database. Replace, for the
        // reason above: the Events registration leaves an every-note-missing stand-in.
        services.Replace(ServiceDescriptor.Singleton<IEventBrainNotes>(sp =>
            new EventsBrainNotes(sp.GetRequiredService<IBrainFolderSource>())));

        // A harvested event's Talk notes, written into the Brain's inbox through the note
        // writer above and archived in the Inbox (local ADR 0085 §3). Replace, for the same
        // reason: the Events registration leaves a stand-in that keeps every note where it is.
        // Scoped, for the Inbox's scoped handlers it holds; a host without the Inbox keeps every
        // note where it is.
        services.Replace(ServiceDescriptor.Scoped<IEventTalkNotes>(sp => new EventsTalkNotes(
            sp.GetService<IQueryHandler<GetInbox.Query, InboxSnapshotDto>>(),
            sp.GetRequiredService<ICommandHandler<WriteNote.Command, BrainNoteWrite>>(),
            sp.GetService<ICommandHandler<ArchiveItem.Command, Result>>())));

        // The use cases the pane, To Brain and the Talk notes send, over the stores above.
        return services.AddBrainUseCases();
    }
}
