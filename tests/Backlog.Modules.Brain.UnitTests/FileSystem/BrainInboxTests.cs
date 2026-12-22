using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Brain.UnitTests.FileSystem;

/// <summary>
/// The clarify queue's moves against a real Brain folder (local ADR 0092 §14,
/// <c>.devbook/domain/brain/features.md#clarify-queue</c>): File does what
/// tend-brain does — the copy at the home, the original stamped and moved to
/// <c>archive/processed/</c> — Journal appends to today's day, Trash only stamps
/// and moves, and a note outside the inbox or a home outside the areas is refused.
/// </summary>
public sealed class BrainInboxTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-inbox-tests");

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 5, 0, TimeSpan.Zero);

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BrainInbox Inbox()
    {
        var clock = new FakeTimeProvider(Now);
        clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        return new(new BrainFolderSource(() => _temp.Path), clock);
    }

    private string Write(string relativePath, string text)
    {
        var path = _temp.Combine(relativePath.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private string Read(string relativePath) => File.ReadAllText(_temp.Combine(relativePath.Split('/')));

    private bool Exists(string relativePath) => File.Exists(_temp.Combine(relativePath.Split('/')));

    private const string Note = "# Gutter\n\n```meta\ntype: capture\nsuggested: areas/home\n```\n\nCall the roofer!\n";

    [Fact]
    public async Task List_reads_every_note_in_the_inbox_area_and_its_subfolders_but_dot_folders()
    {
        Write("_inbox/a.md", Note);
        Write("_inbox/amsterdam/meeting.md", "# Meeting\n");
        Write("_inbox/.drafts/hidden.md", "# Hidden\n");
        Write("areas/home.md", "# Home\n");

        var notes = await Inbox().ListAsync(Ct);

        Assert.Equal(["_inbox/a.md", "_inbox/amsterdam/meeting.md"], notes.Select(n => n.Path).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task File_writes_the_copy_at_the_home_then_stamps_and_moves_the_original()
    {
        Write("_inbox/gutter.md", Note);
        Directory.CreateDirectory(_temp.Combine("areas", "home"));

        var move = await Inbox().FileAsync("_inbox/gutter.md", "areas/home/", Ct);

        Assert.True(move.Moved, move.Error);
        Assert.Equal("areas/home/gutter.md", move.Written);
        Assert.Equal("archive/processed/gutter.md", move.Processed);
        Assert.False(Exists("_inbox/gutter.md"));
        Assert.Equal(Note.Replace("areas/home\n```", "areas/home\nfiled: 2026-12-01\n```", StringComparison.Ordinal), Read("archive/processed/gutter.md"));

        var copy = Read("areas/home/gutter.md");
        Assert.Contains("source: archive/processed/gutter.md", copy, StringComparison.Ordinal);
        Assert.DoesNotContain("suggested", copy, StringComparison.Ordinal);
        Assert.EndsWith("Call the roofer!\n", copy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_taken_name_gets_the_next_free_one_at_both_ends()
    {
        Write("_inbox/gutter.md", Note);
        Write("areas/home/gutter.md", "# Already here\n");
        Write("archive/processed/gutter.md", "# Processed before\n");

        var move = await Inbox().FileAsync("_inbox/gutter.md", "areas/home", Ct);

        Assert.Equal("areas/home/gutter-2.md", move.Written);
        Assert.Equal("archive/processed/gutter-2.md", move.Processed);
        Assert.Equal("# Already here\n", Read("areas/home/gutter.md"));
    }

    [Fact]
    public async Task A_home_outside_the_areas_is_refused_and_nothing_moves()
    {
        Write("_inbox/gutter.md", Note);

        var move = await Inbox().FileAsync("_inbox/gutter.md", "../outside", Ct);

        Assert.False(move.Moved);
        Assert.Equal(Note, Read("_inbox/gutter.md"));
        Assert.False(Exists("archive/processed/gutter.md"));
    }

    [Fact]
    public async Task A_home_under_a_lens_folder_is_taken_though_it_is_no_area()
    {
        Write("_inbox/gutter.md", Note);
        Directory.CreateDirectory(_temp.Combine("Work"));

        var move = await Inbox().FileAsync("_inbox/gutter.md", "Work/customers/amsterdam/meetings/", Ct);

        Assert.True(move.Moved, move.Error);
        Assert.Equal("Work/customers/amsterdam/meetings/gutter.md", move.Written);
    }

    [Fact]
    public async Task A_note_outside_the_inbox_is_refused()
    {
        Write("areas/home.md", Note);

        var move = await Inbox().ProcessAsync("areas/home.md", Ct);

        Assert.Equal(BrainInbox.NotInInbox, move.Error);
        Assert.True(Exists("areas/home.md"));
    }

    [Fact]
    public async Task Trash_stamps_and_moves_the_original_and_writes_nothing_else()
    {
        Write("_inbox/gutter.md", Note);

        var move = await Inbox().ProcessAsync("_inbox/gutter.md", Ct);

        Assert.True(move.Moved);
        Assert.Null(move.Written);
        Assert.Contains("filed: 2026-12-01", Read("archive/processed/gutter.md"), StringComparison.Ordinal);
        Assert.False(Exists("_inbox/gutter.md"));
    }

    [Fact]
    public async Task Journal_starts_todays_day_appends_the_note_and_moves_the_original()
    {
        Write("_inbox/gutter.md", Note);

        var move = await Inbox().JournalAsync("_inbox/gutter.md", Ct);

        Assert.True(move.Moved, move.Error);
        Assert.Equal("journal/2026/12/2026-12-01.md", move.Written);
        var day = Read("journal/2026/12/2026-12-01.md");
        // The day is the journal's to start (local ADR 0092 §15): from the shipped
        // template, the note's lines appended after it.
        Assert.StartsWith("# 2026-12-01\n\n```meta\ntype: journal\ndate: 2026-12-01\n```\n", day, StringComparison.Ordinal);
        Assert.Contains("-->\n- 09:05 Gutter", day, StringComparison.Ordinal);
        Assert.Contains(" Gutter ([note](../../../archive/processed/gutter.md))\n  Call the roofer!\n", day, StringComparison.Ordinal);
        Assert.False(Exists("_inbox/gutter.md"));
    }

    [Fact]
    public async Task Journal_retried_after_a_failed_stamp_adds_the_entry_once()
    {
        Write("_inbox/gutter.md", Note);
        // A file where the processed folder goes: the entry lands, the stamp cannot.
        Write("archive/processed", "in the way");

        var failed = await Inbox().JournalAsync("_inbox/gutter.md", Ct);

        Assert.False(failed.Moved);
        Assert.True(Exists("_inbox/gutter.md"));
        Assert.Single(Entries());

        File.Delete(_temp.Combine("archive", "processed"));
        var retried = await Inbox().JournalAsync("_inbox/gutter.md", Ct);

        Assert.True(retried.Moved, retried.Error);
        Assert.Equal("journal/2026/12/2026-12-01.md", retried.Written);
        Assert.Single(Entries());
        Assert.Contains("filed: 2026-12-01", Read("archive/processed/gutter.md"), StringComparison.Ordinal);
        Assert.False(Exists("_inbox/gutter.md"));

        string[] Entries() => [.. Read("journal/2026/12/2026-12-01.md").Split('\n').Where(line => line.Contains("Gutter ([note]", StringComparison.Ordinal))];
    }

    [Fact]
    public async Task Journal_appends_to_a_day_already_there_keeping_its_lines()
    {
        Write("_inbox/gutter.md", Note);
        Write("journal/2026/12/2026-12-01.md", "# 2026-12-01\n\n- 08:00 coffee");

        await Inbox().JournalAsync("_inbox/gutter.md", Ct);

        Assert.StartsWith("# 2026-12-01\n\n- 08:00 coffee\n- ", Read("journal/2026/12/2026-12-01.md"), StringComparison.Ordinal);
    }
}
