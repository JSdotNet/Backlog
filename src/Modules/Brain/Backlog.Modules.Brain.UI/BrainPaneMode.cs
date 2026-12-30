using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.UI;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Brain.UI;

/// <summary>The Brain as a mode of the Devbook pane (local ADR 0092 §8): Devbook draws the pane, and this draws the note panel, Capture, Show hidden,
/// the status bodies and the Brain's atlas.</summary>
/// <remarks>The optional Brain ports, all singletons, are resolved on every ask rather than injected: a host that composes no writer offers no Capture,
/// one with no Show hidden draws no switch.</remarks>
internal sealed class BrainPaneMode(IServiceProvider services, IDevbookPersonalSource source) : IDevbookPaneMode
{
    public IDevbookPersonalSource Source { get; } = source ?? throw new ArgumentNullException(nameof(source));

    private IBrainFolderSource? Brain => services.GetService<IBrainFolderSource>();

    private IBrainShowHidden? ShowHidden => services.GetService<IBrainShowHidden>();

    private IBrainNoteWriter? Writer => services.GetService<IBrainNoteWriter>();

    private BrainAtlas Atlas => services.GetService<BrainAtlas>() ?? new BrainAtlas(services.GetRequiredService<IDevbookFolderSource>());

    public bool? IsSetUp => services.GetService<IBrainSettings>()?.IsSet;

    public bool ShowsHidden => ShowHidden?.Shown == true;

    public event Action? ShowsHiddenChanged
    {
        add
        {
            if (ShowHidden is { } showHidden) showHidden.Changed += value;
        }
        remove
        {
            if (ShowHidden is { } showHidden) showHidden.Changed -= value;
        }
    }

    private IBrainLifeLensChoice? LifeLens => services.GetService<IBrainLifeLensChoice>();

    private IBrainLives? Lives => services.GetService<IBrainLives>();

    private IBrainSetup? Setup => services.GetService<IBrainSetup>();

    /// <summary>Right of the tab strip: the All / Work / Personal lens (<c>.devbook/domain/brain/features.md#life-lens</c>), where the host composed the choice, then <b>Setup</b> at the
    /// row's right end, where it composed the setup port — the templates, the
    /// conventions, the collections and the hidden folders, each file opened
    /// through the pane outside its tabs.</summary>
    public RenderFragment? StripTrailing(DevbookPaneModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var lens = LifeLens;
        var setup = Setup;
        if (lens is null && setup is null) return null;

        return builder =>
        {
            if (lens is not null)
            {
                builder.OpenComponent<BrainLifeLensSwitch>(0);
                builder.AddComponentParameter(1, nameof(BrainLifeLensSwitch.Choice), lens);
                builder.CloseComponent();
            }

            if (setup is not null)
            {
                builder.OpenComponent<BrainSetupPopover>(2);
                builder.AddComponentParameter(3, nameof(BrainSetupPopover.Setup), setup);
                builder.AddComponentParameter(4, nameof(BrainSetupPopover.OpenFile), context.OpenFileAsync);
                builder.CloseComponent();
            }
        };
    }

    /// <summary>On Work or Personal, the notes of that life — the database's,
    /// else the folders' (<see cref="IBrainLives"/>); on All, or with no lens
    /// composed, every note.</summary>
    /// <remarks>The same delegate while the lens and the lives stand, so a parent
    /// render does not read as a new lens to a view that remembers what it drew
    /// under the last one; a new one when the lens moves or the lives are read
    /// again.</remarks>
    public Func<string, bool>? NoteFilter
    {
        get
        {
            if (LifeLens?.Lens is not { } lens || lens == BrainLifeLens.All) return null;

            var lives = Lives;
            lock (_gate)
            {
                if (_filter is { } kept && _filterLens == lens && ReferenceEquals(_filterLives, lives)) return kept;

                _filterLens = lens;
                _filterLives = lives;
                return _filter = path => lens.Shows(lives is null ? BrainLife.FromPath(path) : lives.LifeOf(path));
            }
        }
    }

    /// <summary>Guards the filter kept and the count of its listeners: every pane listens and
    /// reads through this one instance, on its own window's thread.</summary>
    private readonly Lock _gate = new();
    private Func<string, bool>? _filter;
    private BrainLifeLens? _filterLens;
    private IBrainLives? _filterLives;
    private int _filterListeners;

    /// <summary>The lives were read again: the next <see cref="NoteFilter"/> is a
    /// new delegate. Subscribed ahead of every listener, so they read a new one.</summary>
    private void ForgetFilter()
    {
        lock (_gate) _filter = null;
    }

    /// <summary>The lens moved, or the lives were read again after a rebuild —
    /// so a tree the source's own notice reloaded before the lives were cleared
    /// is read once more under the fresh ones.</summary>
    public event Action? NoteFilterChanged
    {
        add
        {
            var lives = Lives;
            lock (_gate)
            {
                if (_filterListeners++ == 0 && lives is not null) lives.Changed += ForgetFilter;
            }

            if (LifeLens is { } lens) lens.Changed += value;
            if (lives is not null) lives.Changed += value;
        }
        remove
        {
            var lives = Lives;
            if (LifeLens is { } lens) lens.Changed -= value;
            if (lives is not null) lives.Changed -= value;
            lock (_gate)
            {
                if (_filterListeners > 0 && --_filterListeners == 0 && lives is not null) lives.Changed -= ForgetFilter;
            }
        }
    }

    public RenderFragment? MenuHeadingTrailing => ShowHidden is { } showHidden
        ? builder =>
        {
            builder.OpenComponent<BrainShowHiddenSwitch>(0);
            builder.AddComponentParameter(1, nameof(BrainShowHiddenSwitch.ShowHidden), showHidden);
            builder.CloseComponent();
        }
        : null;

    /// <summary>
    /// Capture, first on the Brain's side of the strip: getting a thought in is the
    /// thing a person most often comes to the Brain for, and a note is written into
    /// its inbox area whichever tab is open. Only on a Brain the pane can read, and
    /// only where the host composed the writer.
    /// </summary>
    public RenderFragment? StripAction(DevbookPaneModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Readable || Writer is null) return null;

        // No receiver: the pane's OpenNoteAsync re-renders the pane itself.
        var onCaptured = new EventCallback<BrainNoteWrite>(null, (Func<BrainNoteWrite, Task>)(written => OnCapturedAsync(written, context)));

        return builder =>
        {
            builder.OpenComponent<BrainCaptureDialog>(0);
            builder.AddComponentParameter(1, nameof(BrainCaptureDialog.OnCaptured), onCaptured);
            builder.CloseComponent();
        };
    }

    /// <summary>A note was captured: the pane opens it, on its inbox area's tab.</summary>
    private Task OnCapturedAsync(BrainNoteWrite written, DevbookPaneModeContext context) =>
        written.RelativePath is { } path ? OpenInInboxAsync(path, context.OpenNoteAsync) : Task.CompletedTask;

    /// <summary>Opens the note at <paramref name="path"/> on the inbox area's tab —
    /// the clarify queue where the host composed it — through the pane's
    /// <paramref name="openNoteAsync"/>.</summary>
    private async Task OpenInInboxAsync(string path, Func<string, string, Task> openNoteAsync)
    {
        if (Brain is not { } brain) return;

        // The inbox the writer filed it in, worked out the way the writer works
        // it out. On the pool: the areas are a disk walk, the Ignore list a read.
        var inbox = await Task.Run(() => BrainNoteText.InboxArea(brain.Areas(), BrainConventions.ReadIgnored(brain.BrainRoot)));
        await openNoteAsync(inbox.Folder, path);
    }

    private IBrainBookShelf? Shelf => services.GetService<IBrainBookShelf>();

    private IBrainMeetings? Meetings => services.GetService<IBrainMeetings>();

    private IBrainPeople? People => services.GetService<IBrainPeople>();

    private IBrainEvents? Events => services.GetService<IBrainEvents>();

    private IBrainInbox? Inbox => services.GetService<IBrainInbox>();

    private IBrainJournal? Journal => services.GetService<IBrainJournal>();

    /// <summary>Whether <paramref name="tab"/> is drawn whole, with no chapter tree: the Books shelf (<c>.devbook/domain/brain/features.md#books</c>), the Meetings, People and Events views
    /// (<c>.devbook/domain/brain/features.md#collections</c>), the journal (local ADR 0092 §15), and the inbox area as a clarify queue (local ADR 0092 §14),
    /// that area picked as <see cref="BrainNoteText.InboxArea"/> picks it. Each only where the host composed its port.</summary>
    /// <remarks>Asked on every render: a name compare, no disk walk.</remarks>
    public bool DrawsWholeTab(DevbookTab tab) => IsShelf(tab) || IsMeetings(tab) || IsPeople(tab) || IsEvents(tab) || IsJournal(tab) || IsInboxQueue(tab);

    private bool IsEvents(DevbookTab? tab) =>
        tab is not null && Events is not null && string.Equals(tab.NoteType, BrainEvents.NoteType, StringComparison.OrdinalIgnoreCase);

    private bool IsShelf(DevbookTab? tab) =>
        tab is not null && Shelf is not null && string.Equals(tab.NoteType, BrainBooks.NoteType, StringComparison.OrdinalIgnoreCase);

    private bool IsMeetings(DevbookTab? tab) =>
        tab is not null && Meetings is not null && string.Equals(tab.NoteType, BrainMeetings.NoteType, StringComparison.OrdinalIgnoreCase);

    private bool IsPeople(DevbookTab? tab) =>
        tab is not null && People is not null && string.Equals(tab.NoteType, BrainPeople.NoteType, StringComparison.OrdinalIgnoreCase);

    private bool IsJournal(DevbookTab? tab) =>
        tab is not null && Journal is not null && string.Equals(tab.NoteType, BrainJournalText.NoteType, StringComparison.OrdinalIgnoreCase);

    private bool IsInboxQueue(DevbookTab? tab) =>
        tab is { NoteType: null, ListsFolder: true } && Inbox is not null && BrainNoteText.IsInbox(new BrainArea(tab.Label, tab.Folder, 0));

    /// <summary>
    /// The to-clarify count on the inbox tab itself, as the artboards "Inbox —
    /// clarify queue" and "Structure" draw it: the notes in the inbox area the
    /// life lens lets through, the number the queue's header counts. None on any
    /// other tab, or while the host composed no inbox.
    /// </summary>
    public RenderFragment? TabTrailing(DevbookTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (!IsInboxQueue(tab) || Inbox is not { } inbox) return null;

        var filter = NoteFilter;
        return builder =>
        {
            builder.OpenComponent<BrainInboxTabCount>(0);
            builder.AddComponentParameter(1, nameof(BrainInboxTabCount.Inbox), inbox);
            builder.AddComponentParameter(2, nameof(BrainInboxTabCount.Brain), Source);
            builder.AddComponentParameter(3, nameof(BrainInboxTabCount.NoteFilter), filter);
            builder.CloseComponent();
        };
    }

    public RenderFragment RenderTab(DevbookPaneModeTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);

        if (IsShelf(tab.Tab) && Shelf is { } shelf)
        {
            var filter = NoteFilter;
            return builder =>
            {
                builder.OpenComponent<BrainBookShelfView>(0);
                builder.AddComponentParameter(1, nameof(BrainBookShelfView.Shelf), shelf);
                builder.AddComponentParameter(2, nameof(BrainBookShelfView.Source), Source);
                builder.AddComponentParameter(3, nameof(BrainBookShelfView.NoteFilter), filter);
                builder.CloseComponent();
            };
        }

        if (IsMeetings(tab.Tab) && Meetings is { } meetings)
        {
            // Process meeting hands the note to the inbox tab's clarify queue; a
            // pane that offers no such move draws no button.
            var open = tab.OpenNoteAsync;
            Func<string, Task>? process = open is null ? null : path => OpenInInboxAsync(path, open);
            return builder =>
            {
                builder.OpenComponent<BrainMeetingsView>(0);
                builder.AddComponentParameter(1, nameof(BrainMeetingsView.Meetings), meetings);
                builder.AddComponentParameter(2, nameof(BrainMeetingsView.Source), Source);
                builder.AddComponentParameter(3, nameof(BrainMeetingsView.LifeLens), LifeLens);
                builder.AddComponentParameter(4, nameof(BrainMeetingsView.ShowHidden), ShowsHidden);
                builder.AddComponentParameter(5, nameof(BrainMeetingsView.Clock), services.GetService<TimeProvider>() ?? TimeProvider.System);
                builder.AddComponentParameter(6, nameof(BrainMeetingsView.OnProcess), process);
                builder.AddComponentParameter(7, nameof(BrainMeetingsView.TaskTitleFor), tab.TaskTitleFor);
                builder.CloseComponent();
            };
        }

        if (IsPeople(tab.Tab) && People is { } people)
        {
            // A Met or Mentioned in row opens its note on the tab that lists it,
            // else outside every tab; a pane that offers neither move leaves the
            // rows unpressable.
            var openNote = NoteOpener(tab);
            return builder =>
            {
                builder.OpenComponent<BrainPeopleView>(0);
                builder.AddComponentParameter(1, nameof(BrainPeopleView.People), people);
                builder.AddComponentParameter(2, nameof(BrainPeopleView.Source), Source);
                builder.AddComponentParameter(3, nameof(BrainPeopleView.LifeLens), LifeLens);
                builder.AddComponentParameter(4, nameof(BrainPeopleView.ShowHidden), ShowsHidden);
                builder.AddComponentParameter(5, nameof(BrainPeopleView.OnOpenNote), openNote);
                builder.CloseComponent();
            };
        }

        if (IsEvents(tab.Tab) && Events is { } events)
        {
            return builder =>
            {
                builder.OpenComponent<BrainEventsView>(0);
                builder.AddComponentParameter(1, nameof(BrainEventsView.Events), events);
                builder.AddComponentParameter(2, nameof(BrainEventsView.Source), Source);
                builder.AddComponentParameter(3, nameof(BrainEventsView.LifeLens), LifeLens);
                builder.AddComponentParameter(4, nameof(BrainEventsView.ShowHidden), ShowsHidden);
                builder.CloseComponent();
            };
        }

        if (IsJournal(tab.Tab) && Journal is { } journal)
        {
            return builder =>
            {
                builder.OpenComponent<BrainJournalView>(0);
                builder.AddComponentParameter(1, nameof(BrainJournalView.Journal), journal);
                builder.AddComponentParameter(2, nameof(BrainJournalView.Schedule), services.GetService<IBrainJournalSchedule>());
                builder.AddComponentParameter(3, nameof(BrainJournalView.LifeLens), LifeLens);
                builder.AddComponentParameter(4, nameof(BrainJournalView.Clock), services.GetService<TimeProvider>() ?? TimeProvider.System);
                builder.CloseComponent();
            };
        }

        if (IsInboxQueue(tab.Tab) && Inbox is { } inbox)
        {
            var filter = NoteFilter;
            return builder =>
            {
                builder.OpenComponent<BrainInboxQueue>(0);
                builder.AddComponentParameter(1, nameof(BrainInboxQueue.Inbox), inbox);
                builder.AddComponentParameter(2, nameof(BrainInboxQueue.Brain), Source);
                builder.AddComponentParameter(3, nameof(BrainInboxQueue.NoteFilter), filter);
                builder.AddComponentParameter(4, nameof(BrainInboxQueue.SelectedPath), tab.SelectedPath);
                builder.CloseComponent();
            };
        }

        return builder =>
        {
            builder.OpenComponent<BrainDevbookPanel>(0);
            builder.AddComponentParameter(1, nameof(BrainDevbookPanel.Brain), Source);
            builder.AddComponentParameter(2, nameof(BrainDevbookPanel.SelectedPath), tab.SelectedPath);
            builder.AddComponentParameter(3, nameof(BrainDevbookPanel.OnOpenRepositoryChapter), tab.OnOpenRepositoryChapter);
            builder.AddComponentParameter(4, nameof(BrainDevbookPanel.TaskTitleFor), tab.TaskTitleFor);
            builder.AddComponentParameter(5, nameof(BrainDevbookPanel.OnOpenTask), tab.OnOpenTask);
            builder.CloseComponent();
        };
    }

    /// <summary>
    /// Opens a note, by its path from the Brain's root, where the reader would find
    /// it: on the tab that lists it most closely (<see cref="BrainNoteTabs.TabFolderFor"/>)
    /// — a lens folder's note on the area it merges into — else, for a note no tab
    /// lists or only a tab drawn whole lists, such as the inbox's clarify queue or a
    /// note under an ignored folder, outside every tab. Null when the pane offers
    /// neither move.
    /// </summary>
    private Func<string, Task>? NoteOpener(DevbookPaneModeTab tab)
    {
        var openNote = tab.OpenNoteAsync;
        var openFile = tab.OpenFileAsync;
        if (openNote is null && openFile is null) return null;

        // On the pool: the tabs are a walk of the Brain's folder names.
        return path => BrainNoteTabs.OpenAsync(() => Task.Run(Source.Tabs), path, DrawsWholeTab, openNote, openFile);
    }

    public RenderFragment RenderStatus(DevbookPaneModeStatus status, string? message) => builder =>
    {
        builder.OpenComponent<BrainPaneStatus>(0);
        builder.AddComponentParameter(1, nameof(BrainPaneStatus.Status), status);
        builder.AddComponentParameter(2, nameof(BrainPaneStatus.Message), message);
        builder.CloseComponent();
    };

    public Task<DevbookAtlasGraph> ReadAtlasAsync(CancellationToken cancellationToken = default) =>
        Brain is { } brain
            ? Atlas.ReadBrainAsync(brain, cancellationToken)
            : Task.FromResult(DevbookAtlasGraph.Unavailable(BrainAtlas.NoBrainFolder));

    public DevbookRepositoryChapter? RepositoryChapterFor(string raw) =>
        BrainRepoLink.Parse(raw) is { } link ? new DevbookRepositoryChapter(link.Alias, link.Reference) : null;
}
