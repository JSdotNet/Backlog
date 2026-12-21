using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Brain.Abstractions;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// The Brain's journal on the desktop (local ADR 0076 §7,
/// <c>.devbook/domain/brain/features.md#journal</c>): one file a day under
/// <c>journal/YYYY/MM/</c>, created from the Brain's template on the day's first
/// entry, lines appended with their time, life and task mark, the days listed newest
/// first, and the task lines sent to the Inbox once — each marked <c>[&gt;]</c>, every
/// other byte of the file left as it was.
/// </summary>
public sealed class BrainJournalTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-brain-journal-tests");
    private readonly List<(string Title, string Notes)> _captures = [];

    private string Brain => _temp.Combine("Brain");

    private BrainJournalStore NewJournal(Func<string, string, string?>? capture = null) =>
        new(new BrainFolderSource(() => Brain), (title, notes, _) =>
        {
            var refused = capture?.Invoke(title, notes);
            if (refused is null) _captures.Add((title, notes));
            return Task.FromResult(refused);
        });

    public BrainJournalTests() => Directory.CreateDirectory(Brain);

    [Fact]
    public void A_line_parses_into_its_time_words_life_task_and_source()
    {
        var lines = BrainJournalText.Parse("""
            # 2026-11-30

            ```meta
            type: journal
            ```

            - 07:40 Slept badly #personal
            - 10:05 [ ] Ask Amsterdam about the cut-off #work #phone
            - 11:00 [>] Sent already
            Not an entry
            - 12:30 Lunch walk
            """);

        Assert.Collection(
            lines,
            line =>
            {
                Assert.Equal(new TimeOnly(7, 40), line.Time);
                Assert.Equal("Slept badly", line.Text);
                Assert.Equal(BrainLife.Personal, line.Life);
                Assert.Equal(BrainJournalTask.None, line.Task);
                Assert.Equal(BrainJournalSource.Desktop, line.Source);
            },
            line =>
            {
                Assert.Equal("Ask Amsterdam about the cut-off", line.Text);
                Assert.Equal(BrainLife.Work, line.Life);
                Assert.Equal(BrainJournalTask.Open, line.Task);
                Assert.Equal(BrainJournalSource.Phone, line.Source);
                Assert.Equal(8, line.LineNumber);
            },
            line => Assert.Equal(BrainJournalTask.Sent, line.Task),
            line => Assert.Null(line.Life));
    }

    [Fact]
    public void A_line_is_written_with_its_time_task_mark_and_lens_tag_on_one_line()
    {
        Assert.Equal("- 09:05 Standup moved #work", BrainJournalText.FormatLine(new TimeOnly(9, 5), "Standup moved", BrainLife.Work, isTask: false));
        Assert.Equal("- 15:48 [ ] Buy a hinge", BrainJournalText.FormatLine(new TimeOnly(15, 48), "  Buy a\n hinge ", life: null, isTask: true));
        Assert.Equal("- 15:48 Call home #personal #phone", BrainJournalText.FormatLine(new TimeOnly(15, 48), "Call home", BrainLife.Personal, isTask: false, BrainJournalSource.Phone));
        Assert.Null(BrainJournalText.FormatLine(new TimeOnly(1, 0), "  \n ", life: null, isTask: false));
    }

    [Fact]
    public void A_photo_link_ends_the_line_and_is_read_off_before_the_tags()
    {
        Assert.Equal(
            "- 12:30 Lunch walk #work #phone ![](att/2026-11-30-1230.jpg)",
            BrainJournalText.FormatLine(new TimeOnly(12, 30), "Lunch walk", BrainLife.Work, isTask: false, BrainJournalSource.Phone, ["att/2026-11-30-1230.jpg"]));

        var line = BrainJournalText.ParseLine("- 12:30 Lunch walk #work #phone ![](att/2026-11-30-1230.jpg) ![](att/2026-11-30-1230-2.jpg)", 3)!;
        Assert.Equal("Lunch walk", line.Text);
        Assert.Equal(BrainLife.Work, line.Life);
        Assert.Equal(BrainJournalSource.Phone, line.Source);
        Assert.Equal(["att/2026-11-30-1230.jpg", "att/2026-11-30-1230-2.jpg"], line.Photos);

        // The design's own line: a photo and no tag.
        var bare = BrainJournalText.ParseLine("- 12:30 Lunch walk ![](att/1230.jpg)", 1)!;
        Assert.Equal("Lunch walk", bare.Text);
        Assert.Equal(["att/1230.jpg"], bare.Photos);

        Assert.Empty(BrainJournalText.ParseLine("- 07:40 Slept badly", 1)!.Photos);
    }

    [Fact]
    public void A_day_s_file_is_named_by_its_year_month_and_date()
    {
        Assert.Equal("journal/2026/11/att/2026-11-30-1230.jpg", BrainJournalText.AttachmentFolder(new DateOnly(2026, 11, 30)) + "/2026-11-30-1230.jpg");
        Assert.Equal("journal/2026/11/2026-11-30.md", BrainJournalText.DayPath(new DateOnly(2026, 11, 30)));
        Assert.Equal(new DateOnly(2026, 11, 30), BrainJournalText.DayOf("journal\\2026\\11\\2026-11-30.md"));
        Assert.Null(BrainJournalText.DayOf("journal/2026/12/2026-11-30.md"));
        Assert.Null(BrainJournalText.DayOf("projects/2026-11-30.md"));
    }

    [Fact]
    public async Task The_first_entry_creates_the_day_from_the_brain_s_own_template()
    {
        Write("_templates/journal.md", "# Day YYYY-MM-DD\n\n```meta\ntype: journal\ndate: YYYY-MM-DD\n```\n");
        var journal = NewJournal();

        var appended = await journal.AppendAsync(new BrainJournalEntry(new DateTime(2026, 11, 30, 9, 12, 0), "Standup", BrainLife.Work), TestContext.Current.CancellationToken);

        Assert.True(appended.Written);
        Assert.True(appended.Created);
        Assert.Equal("journal/2026/11/2026-11-30.md", appended.RelativePath);
        Assert.Equal(
            "# Day 2026-11-30\n\n```meta\ntype: journal\ndate: 2026-11-30\n```\n- 09:12 Standup #work\n",
            Read("journal/2026/11/2026-11-30.md"));
    }

    [Fact]
    public async Task Without_a_template_of_its_own_the_shipped_one_is_used_and_later_entries_append()
    {
        var journal = NewJournal();

        await journal.AppendAsync(new BrainJournalEntry(new DateTime(2026, 11, 30, 9, 0, 0), "First"), TestContext.Current.CancellationToken);
        var second = await journal.AppendAsync(new BrainJournalEntry(new DateTime(2026, 11, 30, 10, 5, 0), "Ask about SEPA", IsTask: true), TestContext.Current.CancellationToken);

        Assert.False(second.Created);
        var text = Read("journal/2026/11/2026-11-30.md");
        Assert.StartsWith("# 2026-11-30\n", text, StringComparison.Ordinal);
        Assert.Contains("type: journal\ndate: 2026-11-30\n", text, StringComparison.Ordinal);
        Assert.EndsWith("- 09:00 First\n- 10:05 [ ] Ask about SEPA\n", text, StringComparison.Ordinal);
    }

    /// <summary>The view reads the day again on every change the journal raises, so the next
    /// entry is often typed while that read still has the file open.</summary>
    [Fact]
    public async Task An_entry_made_while_the_day_is_being_read_is_written()
    {
        var journal = NewJournal();
        var day = new DateOnly(2026, 11, 30);
        await journal.AppendAsync(new BrainJournalEntry(new DateTime(2026, 11, 30, 9, 0, 0), "First"), TestContext.Current.CancellationToken);

        using var stop = new CancellationTokenSource();
        var reading = Task.Run(
            () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    journal.ReadDay(day);
                    journal.Days();
                }
            },
            TestContext.Current.CancellationToken);

        var appended = new List<BrainJournalAppend>();
        try
        {
            for (var minute = 1; minute <= 40; minute++)
            {
                appended.Add(await journal.AppendAsync(new BrainJournalEntry(new DateTime(2026, 11, 30, 9, minute, 0), $"Entry {minute}"), TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            await stop.CancelAsync();
            await reading;
        }

        Assert.All(appended, append => Assert.Null(append.Error));
        Assert.Equal(41, journal.ReadDay(day).Lines.Count);
    }

    [Fact]
    public async Task Nothing_is_written_without_a_brain_folder_or_without_words()
    {
        var unset = new BrainJournalStore(new BrainFolderSource(() => null));
        var refused = await unset.AppendAsync(new BrainJournalEntry(new DateTime(2026, 11, 30, 9, 0, 0), "Text"), TestContext.Current.CancellationToken);
        Assert.False(refused.Written);
        Assert.Equal(BrainFolderSource.NoBrainFolder, refused.Error);

        var blank = await NewJournal().AppendAsync(new BrainJournalEntry(new DateTime(2026, 11, 30, 9, 0, 0), "   "), TestContext.Current.CancellationToken);
        Assert.Equal(BrainJournalStore.NothingToWrite, blank.Error);
        Assert.False(Directory.Exists(Path.Combine(Brain, "journal")));
    }

    [Fact]
    public void The_days_list_newest_first_with_their_entry_counts()
    {
        Write("journal/2026/11/2026-11-27.md", "# 27\n\n- 08:00 One\n- 09:00 Two\n- 10:00 [ ] Three\n");
        Write("journal/2026/11/2026-11-30.md", "# 30\n\n- 08:00 One\n");
        Write("journal/2026/10/2026-10-31.md", "# 31\n");
        Write("journal/2026/11/notes.md", "# Not a day\n\n- 08:00 Not counted\n");

        var days = NewJournal().Days();

        Assert.Equal(
            [(new DateOnly(2026, 11, 30), 1), (new DateOnly(2026, 11, 27), 3), (new DateOnly(2026, 10, 31), 0)],
            days.Select(day => (day.Day, day.EntryCount)));
    }

    /// <summary>ADR 0076 Verification 8: one capture per unsent task line, each
    /// marked sent; a second press makes none, and nothing else in the file changes.</summary>
    [Fact]
    public async Task A_task_line_is_sent_once_and_only_its_mark_changes()
    {
        const string Day = "# 30\r\n\r\n- 07:40 Slept badly #personal\r\n- 10:05 [ ] Ask Amsterdam  about it #work\r\n- 11:00 [>] Sent yesterday\r\n- 15:48 [ ] Buy a hinge\r\n";
        Write("journal/2026/11/2026-11-30.md", Day);
        var journal = NewJournal();
        var changes = 0;
        journal.Changed += () => changes++;

        var first = await journal.SendTasksToInboxAsync(new DateOnly(2026, 11, 30), TestContext.Current.CancellationToken);
        var second = await journal.SendTasksToInboxAsync(new DateOnly(2026, 11, 30), TestContext.Current.CancellationToken);

        Assert.Equal(new BrainJournalSend(2, null), first);
        Assert.Equal(new BrainJournalSend(0, null), second);
        Assert.Equal(1, changes);
        Assert.Equal(
            Day.Replace("- 10:05 [ ]", "- 10:05 [>]", StringComparison.Ordinal).Replace("- 15:48 [ ]", "- 15:48 [>]", StringComparison.Ordinal),
            Read("journal/2026/11/2026-11-30.md"));
        Assert.Equal(["Ask Amsterdam  about it", "Buy a hinge"], _captures.Select(capture => capture.Title));
        Assert.Equal(
            "From the journal of Monday 30 November 2026, line 4 at 10:05: #brain:journal/2026/11/2026-11-30.md",
            _captures[0].Notes);
    }

    [Fact]
    public async Task A_capture_that_fails_leaves_its_line_open_and_later_days_wait()
    {
        Write("journal/2026/11/2026-11-29.md", "- 10:00 [ ] Sent\n- 11:00 [ ] Refused\n");
        Write("journal/2026/11/2026-11-30.md", "- 09:00 [ ] Today\n");
        var journal = NewJournal((title, _) => title == "Refused" ? "The Inbox is busy." : null);

        var sent = await journal.SendTasksToInboxAsync(new DateOnly(2026, 11, 30), TestContext.Current.CancellationToken);

        Assert.Equal(new BrainJournalSend(1, "The Inbox is busy."), sent);
        Assert.Equal("- 10:00 [>] Sent\n- 11:00 [ ] Refused\n", Read("journal/2026/11/2026-11-29.md"));
        Assert.Equal("- 09:00 [ ] Today\n", Read("journal/2026/11/2026-11-30.md"));
    }

    [Fact]
    public async Task A_day_after_the_one_asked_for_is_not_sent()
    {
        Write("journal/2026/12/2026-12-01.md", "- 09:00 [ ] Tomorrow\n");

        var sent = await NewJournal().SendTasksToInboxAsync(new DateOnly(2026, 11, 30), TestContext.Current.CancellationToken);

        Assert.Equal(0, sent.Sent);
        Assert.Empty(_captures);
    }

    [Fact]
    public async Task Without_an_inbox_the_send_refuses()
    {
        Write("journal/2026/11/2026-11-30.md", "- 09:00 [ ] Task\n");
        var journal = new BrainJournalStore(new BrainFolderSource(() => Brain));

        var sent = await journal.SendTasksToInboxAsync(new DateOnly(2026, 11, 30), TestContext.Current.CancellationToken);

        Assert.Equal(new BrainJournalSend(0, BrainJournalStore.NoInbox), sent);
        Assert.Equal("- 09:00 [ ] Task\n", Read("journal/2026/11/2026-11-30.md"));
    }

    [Fact]
    public void The_send_time_is_18_00_until_set_and_kept_per_device()
    {
        var shellPath = Path.Combine(_temp.Combine("data"), "shell-navigation.json");
        var store = new ShellNavigationStore(shellPath);
        using var schedule = new BrainJournalSchedule(store);
        var changes = 0;
        schedule.Changed += () => changes++;

        Assert.Equal(new TimeOnly(18, 0), schedule.SendAt);

        schedule.SetSendAt(new TimeOnly(17, 30));
        store.Flush();

        Assert.Equal(1, changes);
        Assert.Contains("\"brainJournalSendAt\": \"17:30\"", File.ReadAllText(shellPath), StringComparison.Ordinal);
        using var restarted = new BrainJournalSchedule(new ShellNavigationStore(shellPath));
        Assert.Equal(new TimeOnly(17, 30), restarted.SendAt);
    }

    [Fact]
    public async Task The_end_of_day_sends_once_after_the_set_time()
    {
        Write("journal/2026/11/2026-11-30.md", "- 09:00 [ ] Task\n");
        var clock = new FakeTimeProvider();
        clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        clock.SetUtcNow(new DateTimeOffset(2026, 11, 30, 17, 59, 0, TimeSpan.Zero));
        using var schedule = new BrainJournalSchedule(store: null);
        using var endOfDay = new BrainJournalEndOfDay(NewJournal(), schedule, clock);

        Assert.False(await endOfDay.TickAsync(TestContext.Current.CancellationToken));
        Assert.Empty(_captures);

        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(await endOfDay.TickAsync(TestContext.Current.CancellationToken));
        Assert.False(await endOfDay.TickAsync(TestContext.Current.CancellationToken));

        Assert.Equal(["Task"], _captures.Select(capture => capture.Title));
        Assert.Equal("- 09:00 [>] Task\n", Read("journal/2026/11/2026-11-30.md"));
    }

    private void Write(string relative, string content)
    {
        var path = Path.Combine(Brain, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private string Read(string relative) => File.ReadAllText(Path.Combine(Brain, relative));

    public void Dispose() => _temp.Dispose();
}
