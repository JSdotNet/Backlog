using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;

namespace Backlog.Infrastructure.FileSystem.UnitTests;

/// <summary>
/// The phone's journal lines reaching the Brain's day file (local ADR 0076 §7,
/// <c>.devbook/domain/inbox/features.md#journal-on-the-phone</c>): each line of a
/// journal note is appended once, marked <c>#phone</c>, whatever how often the note
/// is handed over, and the day's file is the only ledger.
/// </summary>
public sealed class BrainJournalPhoneLinesTests : IDisposable
{
    private const string DayFile = "journal/2026/12/2026-12-01.md";

    private readonly TemporaryDirectory _temp = new("backlog-brain-journal-phone-tests");

    private string Brain => _temp.Combine("Brain");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public BrainJournalPhoneLinesTests() => Directory.CreateDirectory(Brain);

    private BrainJournalStore NewJournal() =>
        new(new BrainFolderSource(() => Brain), (_, _, _) => Task.FromResult<string?>(null));

    [Fact]
    public async Task Each_line_of_the_note_is_appended_to_the_day_s_file_as_the_phone_s()
    {
        using var sink = new BrainJournalPhoneLines(NewJournal());

        await sink.DeliverAsync(Note("- 09:12 coffee with Sam #personal\n- 10:40 [ ] call the bank #work"), Cancellation);

        Assert.EndsWith(
            "- 09:12 coffee with Sam #personal #phone\n- 10:40 [ ] call the bank #work #phone\n",
            Read(DayFile),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_line_is_appended_once_however_often_the_note_is_handed_over()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);

        await sink.DeliverAsync(Note("- 09:12 coffee"), Cancellation);
        await sink.DeliverAsync(Note("- 09:12 coffee"), Cancellation);
        await sink.DeliverAsync(Note("- 09:12 coffee\n- 11:00 lunch"), Cancellation);

        // A second desktop on the same synced Brain reads the same file.
        using var other = new BrainJournalPhoneLines(NewJournal());
        await other.DeliverAsync(Note("- 09:12 coffee\n- 11:00 lunch"), Cancellation);

        var lines = journal.ReadDay(new DateOnly(2026, 12, 1)).Lines;
        Assert.Equal(["coffee", "lunch"], lines.Select(line => line.Text));
        Assert.All(lines, line => Assert.Equal(BrainJournalSource.Phone, line.Source));
    }

    [Fact]
    public async Task A_task_sent_to_the_inbox_since_is_still_held()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);
        await sink.DeliverAsync(Note("- 10:40 [ ] call the bank"), Cancellation);
        File.WriteAllText(Path.Combine(Brain, DayFile), Read(DayFile).Replace("[ ]", "[>]", StringComparison.Ordinal));

        await sink.DeliverAsync(Note("- 10:40 [ ] call the bank\n- 18:00 home"), Cancellation);

        var lines = journal.ReadDay(new DateOnly(2026, 12, 1)).Lines;
        Assert.Equal(2, lines.Count);
        Assert.Equal(BrainJournalTask.Sent, lines[0].Task);
    }

    [Fact]
    public async Task A_line_reworded_on_the_phone_after_it_arrived_is_not_appended_again()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);
        await sink.DeliverAsync(Note("- 09:12 cofee with Sam\n- 09:12 [ ] call the bank"), Cancellation);

        await sink.DeliverAsync(Note("- 09:12 coffee with Sam #personal\n- 09:12 call the bank\n- 10:00 standup"), Cancellation);

        Assert.Equal(
            ["cofee with Sam", "call the bank", "standup"],
            journal.ReadDay(new DateOnly(2026, 12, 1)).Lines.Select(line => line.Text));
    }

    [Fact]
    public async Task A_phone_line_edited_in_the_brain_file_is_not_appended_again()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);
        await sink.DeliverAsync(Note("- 09:12 cofee with Sam"), Cancellation);
        File.WriteAllText(
            Path.Combine(Brain, DayFile),
            Read(DayFile).Replace("- 09:12 cofee with Sam #phone", "- 09:12 [ ] Coffee with Sam, ask about the van #work #phone", StringComparison.Ordinal));

        await sink.DeliverAsync(Note("- 09:12 cofee with Sam"), Cancellation);

        var line = Assert.Single(journal.ReadDay(new DateOnly(2026, 12, 1)).Lines);
        Assert.Equal("Coffee with Sam, ask about the van", line.Text);
    }

    [Fact]
    public async Task Two_identical_lines_need_two_in_the_file_and_desktop_lines_never_count()
    {
        var journal = NewJournal();
        await journal.AppendAsync(new BrainJournalEntry(new DateTime(2026, 12, 1, 9, 0, 0), "water"), Cancellation);
        using var sink = new BrainJournalPhoneLines(journal);

        await sink.DeliverAsync(Note("- 09:00 water\n- 09:00 water"), Cancellation);
        await sink.DeliverAsync(Note("- 09:00 water\n- 09:00 water"), Cancellation);

        var lines = journal.ReadDay(new DateOnly(2026, 12, 1)).Lines;
        Assert.Equal(1, lines.Count(line => line.Source is BrainJournalSource.Desktop));
        Assert.Equal(2, lines.Count(line => line.Source is BrainJournalSource.Phone));
    }

    [Fact]
    public async Task The_day_is_the_note_s_title_and_a_stamp_without_words_is_skipped()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);

        await sink.DeliverAsync(Note("- 23:50 late\n- 23:55\nnot an entry") with { Title = "2026-11-30" }, Cancellation);

        Assert.Equal(["late"], journal.ReadDay(new DateOnly(2026, 11, 30)).Lines.Select(line => line.Text));
        Assert.False(File.Exists(Path.Combine(Brain, DayFile)));
    }

    [Fact]
    public void A_note_without_a_day_for_a_title_takes_the_day_it_was_created()
    {
        var created = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(
            DateOnly.FromDateTime(created.ToLocalTime().DateTime),
            BrainJournalPhoneLines.DayOf(new InboxJournalNote(Guid.NewGuid(), "Journal", null, created)));
    }

    [Fact]
    public async Task Without_a_brain_nothing_is_written_and_nothing_throws()
    {
        var journal = new BrainJournalStore(new BrainFolderSource(() => null), (_, _, _) => Task.FromResult<string?>(null));
        using var sink = new BrainJournalPhoneLines(journal);

        await sink.DeliverAsync(Note("- 09:12 coffee"), Cancellation);

        Assert.False(Directory.Exists(Path.Combine(Brain, "journal")));
    }

    [Fact]
    public async Task A_photo_sent_with_a_line_is_copied_beside_the_day_and_ends_its_line()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);
        var photo = Photo("12-30 IMG_0042.jpg", [1, 2, 3]);

        await sink.DeliverAsync(Note("- 09:12 coffee\n- 12:30 Lunch walk #work") with { Files = [photo] }, Cancellation);

        Assert.EndsWith(
            "- 09:12 coffee #phone\n- 12:30 Lunch walk #work #phone ![](att/2026-12-01-1230.jpg)\n",
            Read(DayFile),
            StringComparison.Ordinal);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(Brain, "journal/2026/12/att/2026-12-01-1230.jpg")));

        var line = journal.ReadDay(new DateOnly(2026, 12, 1)).Lines[1];
        Assert.Equal("Lunch walk", line.Text);
        Assert.Equal("work", line.Life);
        Assert.Equal(BrainJournalSource.Phone, line.Source);
        Assert.Equal(["att/2026-12-01-1230.jpg"], line.Photos);
    }

    [Fact]
    public async Task A_photo_reaches_the_day_once_however_often_the_note_is_handed_over()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);
        var note = Note("- 12:30 Lunch walk") with { Files = [Photo("12-30 IMG_0042.jpg", [1, 2, 3])] };

        await sink.DeliverAsync(note, Cancellation);
        await sink.DeliverAsync(note, Cancellation);

        // A second line in the same minute, written later, does not take the photo again.
        await sink.DeliverAsync(note with { BodyMd = "- 12:30 Lunch walk\n- 12:30 back at the desk" }, Cancellation);

        var lines = journal.ReadDay(new DateOnly(2026, 12, 1)).Lines;
        Assert.Equal(["Lunch walk", "back at the desk"], lines.Select(line => line.Text));
        Assert.Equal(["att/2026-12-01-1230.jpg"], lines[0].Photos);
        Assert.Empty(lines[1].Photos);
        Assert.Single(Directory.GetFiles(Path.Combine(Brain, "journal/2026/12/att")));
    }

    [Fact]
    public async Task A_different_photo_in_the_same_minute_gets_its_own_name()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);

        await sink.DeliverAsync(Note("- 12:30 one") with { Files = [Photo("12-30 a.jpg", [1])] }, Cancellation);
        await sink.DeliverAsync(Note("- 12:30 one\n- 12:30 two") with { Files = [Photo("12-30 a.jpg", [1]), Photo("12-30 b.jpg", [2])] }, Cancellation);

        var lines = journal.ReadDay(new DateOnly(2026, 12, 1)).Lines;
        Assert.Equal(["att/2026-12-01-1230.jpg"], lines[0].Photos);
        Assert.Equal(["att/2026-12-01-1230-2.jpg"], lines[1].Photos);
        Assert.Equal([2], File.ReadAllBytes(Path.Combine(Brain, "journal/2026/12/att/2026-12-01-1230-2.jpg")));
    }

    [Fact]
    public async Task A_file_that_is_no_photo_or_not_here_leaves_the_line_words_only()
    {
        var journal = NewJournal();
        using var sink = new BrainJournalPhoneLines(journal);
        var pdf = Photo("12-30 receipt.pdf", [9], "application/pdf");
        var missing = new InboxJournalFile("12-30 IMG.jpg", "image/jpeg", LocalPath: null);
        var otherTime = Photo("12-31 IMG.jpg", [7]);

        await sink.DeliverAsync(Note("- 12:30 Lunch walk") with { Files = [pdf, missing, otherTime] }, Cancellation);

        Assert.EndsWith("- 12:30 Lunch walk #phone\n", Read(DayFile), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(Brain, "journal/2026/12/att")));
    }

    private InboxJournalFile Photo(string name, byte[] bytes, string contentType = "image/jpeg")
    {
        var path = _temp.Combine("inbox-" + Guid.NewGuid().ToString("N") + Path.GetExtension(name));
        File.WriteAllBytes(path, bytes);
        return new InboxJournalFile(name, contentType, path);
    }

    private static InboxJournalNote Note(string body) =>
        new(Guid.Parse("0193a1f0-0000-7000-8000-000000000001"), "2026-12-01", body, new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));

    private string Read(string relative) => File.ReadAllText(Path.Combine(Brain, relative));

    public void Dispose() => _temp.Dispose();
}
