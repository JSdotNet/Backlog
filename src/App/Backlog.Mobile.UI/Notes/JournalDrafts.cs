namespace Backlog.Mobile.UI.Notes;

/// <summary>
/// The unsent words of the Inbox's journal field, held outside the page: a glance at
/// another tab keeps them, and coming back brings them back. They belong to the day
/// they were written for, and the phone writes only today's journal, so a draft of
/// another day is dropped on the first ask for today. Send clears it.
/// </summary>
/// <remarks>Outside the page because the Router remounts a page on every tab switch. Scoped:
/// it lives as long as the app's circuit or web view, background time included.
/// Rule: .devbook/domain/inbox/requirements.md#requirement-unsent-words-wait-while-another-tab-is-open</remarks>
public sealed class JournalDrafts
{
    private JournalDraft? _draft;

    /// <summary>The draft of <paramref name="day"/>, today's: made empty on the first
    /// ask, and again once the day it was kept for has passed.</summary>
    public JournalDraft For(DateOnly day)
    {
        if (_draft is null || _draft.Day != day) _draft = new JournalDraft(day);

        return _draft;
    }
}

/// <summary>One day's unsent line.</summary>
public sealed class JournalDraft(DateOnly day)
{
    /// <summary>The day the words were written for.</summary>
    public DateOnly Day { get; } = day;

    public string Text { get; set; } = string.Empty;
}
