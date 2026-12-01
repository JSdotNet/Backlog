using Backlog.Mobile.UI.TalkNotes;

namespace Backlog.Mobile.UI.Notes;

/// <summary>
/// The Journal composer's unsent words, held outside the page
/// (<c>.devbook/domain/inbox/features.md#journal-on-the-phone</c>). One rule: a draft
/// belongs to the day it was written for. Leaving the tab keeps it, and coming back
/// to that day brings it back; another day opens on its own draft, empty until
/// something is written there. Send clears the day's draft.
/// <para>
/// The Router remounts a page on every tab switch, and reuses it when only the day in
/// its address changes, so words kept in the page's fields were lost on the first and
/// carried to another day on the second. Scoped, as <see cref="TalkNoteDraft"/> is: it
/// lives as long as the app's circuit or web view, background time included. The
/// composer's life is one choice across days — a person jots a run of work lines — so
/// it is kept here too, beside the drafts.
/// </para>
/// </summary>
public sealed class JournalDrafts
{
    private readonly Dictionary<DateOnly, JournalDraft> _drafts = [];

    /// <summary>The composer's life, <c>work</c> or <c>personal</c>; work until switched.</summary>
    public string Life { get; set; } = "work";

    /// <summary>The draft of <paramref name="day"/>, made empty on first ask.</summary>
    public JournalDraft For(DateOnly day)
    {
        if (!_drafts.TryGetValue(day, out var draft))
        {
            draft = new JournalDraft();
            _drafts[day] = draft;
        }

        return draft;
    }
}

/// <summary>One day's unsent line: its words, whether it is a task, and the photo
/// staged to go with it.</summary>
public sealed class JournalDraft
{
    public string Text { get; set; } = string.Empty;

    public bool IsTask { get; set; }

    public DraftAttachment? Photo { get; set; }

    /// <summary>Empties it once its line is kept.</summary>
    public void Clear()
    {
        Text = string.Empty;
        IsTask = false;
        Photo = null;
    }
}
