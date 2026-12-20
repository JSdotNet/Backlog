using Backlog.Modules.Devbook.Abstractions;

using Microsoft.AspNetCore.Components;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// A devbook the pane can show besides a repository's, supplied by another context
/// (local ADR 0040 §2: the supplier publishes, the other context conforms). Devbook
/// draws the pane, its tabs, menu, search and atlas frame; the mode supplies the
/// source and the parts that are its own. Resolved, not injected: a host that
/// composes none draws no such mode.
/// </summary>
public interface IDevbookPaneMode
{
    /// <summary>The devbook the mode shows.</summary>
    IDevbookPersonalSource Source { get; }

    /// <summary>Whether the person has chosen the folder: false draws
    /// <see cref="RenderStatus"/> with <see cref="DevbookPaneModeStatus.NotSetUp"/>;
    /// null when the host cannot say.</summary>
    bool? IsSetUp { get; }

    /// <summary>Whether the tabs include <see cref="IDevbookPersonalSource.HiddenTabs"/>.</summary>
    bool ShowsHidden { get; }

    /// <summary>Raised, on whichever thread moved it, when
    /// <see cref="ShowsHidden"/> changes.</summary>
    event Action? ShowsHiddenChanged;

    /// <summary>The control at the end of the menu heading
    /// (<c>DevbookMenuTreeView.HeadingTrailing</c>); null draws none.</summary>
    RenderFragment? MenuHeadingTrailing { get; }

    /// <summary>The strip's first action while the mode is shown; null draws none.</summary>
    RenderFragment? StripAction(DevbookPaneModeContext context);

    /// <summary>The controls right of the tab strip while the mode is shown — the
    /// Brain's life lens and its setup; null draws none, as it does by default.
    /// Handed the same context as <see cref="StripAction"/>, so a control there can
    /// open a file of <see cref="Source"/> in the pane.</summary>
    RenderFragment? StripTrailing(DevbookPaneModeContext context) => null;

    /// <summary>Which notes of <see cref="Source"/> the tabs' trees and the
    /// search show, by path from its root — the Brain's life lens; null shows
    /// every note, as it does by default. Asked off the render thread.</summary>
    Func<string, bool>? NoteFilter => null;

    /// <summary>Raised, on whichever thread moved it, when what
    /// <see cref="NoteFilter"/> lets through changes. Never raised by
    /// default.</summary>
    event Action? NoteFilterChanged
    {
        add { }
        remove { }
    }

    /// <summary>One tab's panel.</summary>
    RenderFragment RenderTab(DevbookPaneModeTab tab);

    /// <summary>Whether the mode draws <paramref name="tab"/> whole — a view of its
    /// own in place of the chapter tree and the chapter beside it, as the Brain's
    /// Books shelf is (<c>.devbook/domain/brain/features.md#books</c>) and its inbox's clarify queue (local ADR
    /// 0054). The pane then draws no menu for it, and
    /// <see cref="RenderTab"/> is handed the tab. None by default.</summary>
    bool DrawsWholeTab(DevbookTab tab) => false;

    /// <summary>What <paramref name="tab"/>'s title carries after its name — the
    /// Brain inbox's to-clarify count; null draws nothing, as it does by
    /// default.</summary>
    RenderFragment? TabTrailing(DevbookTab tab) => null;

    /// <summary>The body while there is no tab to show.</summary>
    RenderFragment RenderStatus(DevbookPaneModeStatus status, string? message);

    /// <summary>Under a repository chapter: this devbook's notes that link to it;
    /// null draws none.</summary>
    RenderFragment? BelowRepositoryChapter(string repositoryAlias, string chapterPath, EventCallback<string> onOpenNote);

    /// <summary>Every link this devbook's notes hold into the repository
    /// <paramref name="repositoryAlias"/>, one per note, chapter file and heading —
    /// what the Domain view reads once to show each unit, feature and term the
    /// notes linking to it (local ADR 0090 §4). None by default.</summary>
    Task<IReadOnlyList<DevbookChapterNote>> ChapterNotesAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DevbookChapterNote>>([]);

    /// <summary>The box listing <paramref name="notes"/>, already read through
    /// <see cref="ChapterNotesAsync"/>, under a Domain view page; null draws none,
    /// as it does by default.</summary>
    RenderFragment? NotesBox(string repositoryAlias, IReadOnlyList<DevbookNote> notes, EventCallback<string> onOpenNote) => null;

    /// <summary>The atlas over this devbook.</summary>
    Task<DevbookAtlasGraph> ReadAtlasAsync(CancellationToken cancellationToken = default);

    /// <summary>The repository chapter a raw cross-corpus link in the atlas names,
    /// or null.</summary>
    DevbookRepositoryChapter? RepositoryChapterFor(string raw);
}

/// <summary>One link from a note of the mode's devbook into a repository chapter
/// (<see cref="IDevbookPaneMode.ChapterNotesAsync"/>).</summary>
/// <param name="ChapterPath">The chapter file, repository-relative, as the note
/// writes it, in either devbook layout's spelling.</param>
/// <param name="Slug">The heading linked to; null for the whole file.</param>
/// <param name="Note">The note that links.</param>
public sealed record DevbookChapterNote(string ChapterPath, string? Slug, DevbookNote Note);

/// <summary>A note of the mode's devbook as a Domain view page lists it.</summary>
/// <param name="NotePath">Its path from the devbook's root.</param>
/// <param name="Title">Its title.</param>
/// <param name="Heading">The note heading the link sits under; null for the note
/// as a whole.</param>
public sealed record DevbookNote(string NotePath, string Title, string? Heading);

/// <summary>What the pane hands <see cref="IDevbookPaneMode.StripAction"/> and
/// <see cref="IDevbookPaneMode.StripTrailing"/>.</summary>
/// <param name="Readable">Whether the pane can read the source now.</param>
/// <param name="OpenNoteAsync">Selects the tab whose folder is the first argument
/// and the note at the second (its path from the source's root), closes search,
/// reloads the menu and re-renders the pane.</param>
public sealed record DevbookPaneModeContext(bool Readable, Func<string, string, Task> OpenNoteAsync)
{
    /// <summary>Shows the file at its path from the source's root in the pane's
    /// reader and editor, outside every tab — a file no tab lists, such as one in
    /// a folder the mode keeps out of the tabs. The tab strip keeps its tab, the
    /// tree beside it selects nothing, and pressing a tab or a tree row goes back.
    /// Closes search, the atlas and the review, and re-renders the pane. Null where
    /// the pane offers no such view.</summary>
    public Func<string, Task>? OpenFileAsync { get; init; }
}

/// <summary>What the pane hands <see cref="IDevbookPaneMode.RenderTab"/>.</summary>
/// <param name="SelectedPath">The note the tab has open, from the source's root;
/// null for none.</param>
/// <param name="OnOpenRepositoryChapter">Raised when the reader follows a link into
/// a repository chapter.</param>
/// <param name="TaskTitleFor">The title of a task by id, or null when the backlog
/// holds none.</param>
/// <param name="OnOpenTask">Raised with a task id the reader follows.</param>
public sealed record DevbookPaneModeTab(
    string? SelectedPath,
    EventCallback<DevbookRepositoryChapter> OnOpenRepositoryChapter,
    Func<string, string?>? TaskTitleFor,
    EventCallback<string> OnOpenTask)
{
    /// <summary>The tab on screen, as the source listed it; null when the pane
    /// does not know it.</summary>
    public DevbookTab? Tab { get; init; }

    /// <summary>Selects the tab whose folder is the first argument and the note at
    /// the second, as <see cref="DevbookPaneModeContext.OpenNoteAsync"/> does — so a
    /// tab the mode draws whole can hand a note to another tab. Null where the pane
    /// offers no such move.</summary>
    public Func<string, string, Task>? OpenNoteAsync { get; init; }

    /// <summary>Shows a file outside every tab, as <see cref="DevbookPaneModeContext.OpenFileAsync"/>
    /// does — for a note no tab lists, or one only a tab the mode draws whole lists.
    /// Null where the pane offers no such view.</summary>
    public Func<string, Task>? OpenFileAsync { get; init; }
}

/// <summary>Why <see cref="IDevbookPaneMode.RenderStatus"/> is asked.</summary>
public enum DevbookPaneModeStatus
{
    /// <summary>The tabs are still being read.</summary>
    Reading,

    /// <summary>No folder is chosen yet.</summary>
    NotSetUp,

    /// <summary>A folder is set and cannot be read.</summary>
    Unavailable,
}
