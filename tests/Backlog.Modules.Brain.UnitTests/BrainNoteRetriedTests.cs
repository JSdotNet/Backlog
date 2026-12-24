using Backlog.Infrastructure.FileSystem;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Brain.UnitTests;

/// <summary>
/// <see cref="WriteNote"/> sent alone and asked to try again, as a harvested Talk note is: a write that
/// broke half way is made again at the name it chose, never beside it, and only a folder that cannot be
/// written is tried again.
/// </summary>
[Collection(CorpusRegistryCollection.Name)]
public sealed class BrainNoteRetriedTests : IDisposable
{
    private const string Body = "Dashboards first, then the traces.";

    private readonly TemporaryDirectory _temp = new("brain-note-retried-tests");
    private readonly PauselessClock _clock = new();
    private readonly List<FileStream> _held = [];
    private int _creates;

    public BrainNoteRetriedTests() => Directory.CreateDirectory(Brain);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Brain => _temp.Combine("Brain");

    private string Inbox => Path.Combine(Brain, "_inbox");

    private IEnumerable<string?> Files => Directory.EnumerateFiles(Inbox).Select(Path.GetFileName).Order(StringComparer.Ordinal);

    public void Dispose()
    {
        Release();
        _temp.Dispose();
    }

    [Fact]
    public async Task A_write_that_broke_half_way_and_could_not_be_taken_back_is_finished_under_its_own_name()
    {
        _clock.OnPause = Release;

        var written = await Handler(BreakingHalfWay(times: 1)).Handle(TalkNote(), Token);

        Assert.Equal("_inbox/keynote.md", written.RelativePath);
        Assert.Equal(["keynote.md"], Files);
        Assert.Equal(
            BrainNoteText.Compose("Keynote", Body, BrainNoteSource.Inbox),
            await File.ReadAllTextAsync(Path.Combine(Inbox, "keynote.md"), Token));
    }

    [Fact]
    public async Task A_half_written_note_that_stays_locked_fails_the_write_rather_than_leaving_a_second_one()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => Handler(BreakingHalfWay(times: int.MaxValue, FileAccess.Write)).Handle(TalkNote(), Token));

        Assert.DoesNotContain("keynote-2.md", Files);
        Assert.Equal(2, _clock.Pauses);
    }

    [Fact]
    public async Task A_complete_note_that_cannot_be_read_back_yet_is_not_written_beside_itself()
    {
        _clock.OnPause = () => { if (_clock.Pauses == 2) Release(); };
        var source = new BrainFolderSource(() => Brain);
        source.Changed += () =>
        {
            if (_held.Count > 0 || _clock.Pauses > 0) return;

            // As a sync client might: the finished note is locked, and the one who was told fails.
            _held.Add(new FileStream(Path.Combine(Inbox, "keynote.md"), FileMode.Open, FileAccess.Read, FileShare.None));
            throw new IOException("The note is there, but the try failed after it.");
        };

        var written = await Handler(new BrainNoteWriter(source)).Handle(TalkNote(), Token);

        Assert.Equal("_inbox/keynote.md", written.RelativePath);
        Assert.Equal(["keynote.md"], Files);
    }

    [Fact]
    public async Task A_note_somebody_else_put_at_the_name_meanwhile_is_kept()
    {
        _clock.OnPause = () =>
        {
            Release();
            File.WriteAllText(Path.Combine(Inbox, "keynote.md"), "someone else's");
        };

        var written = await Handler(BreakingHalfWay(times: 1)).Handle(TalkNote(), Token);

        Assert.Equal("_inbox/keynote-2.md", written.RelativePath);
        Assert.Equal("someone else's", await File.ReadAllTextAsync(Path.Combine(Inbox, "keynote.md"), Token));
    }

    /// <summary>One handle on the half-written file, opened before the second try, reads the whole note after
    /// it: the file was added to, so there was no moment in which text saved into it could be deleted.</summary>
    [Fact]
    public async Task A_half_written_note_is_finished_in_its_own_file_never_deleted()
    {
        _clock.OnPause = () =>
        {
            Release();
            _held.Add(new FileStream(Path.Combine(Inbox, "keynote.md"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        };

        await Handler(BreakingHalfWay(times: 1)).Handle(TalkNote(), Token);

        using var reader = new StreamReader(_held.Single());
        Assert.Equal(BrainNoteText.Compose("Keynote", Body, BrainNoteSource.Inbox), await reader.ReadToEndAsync(Token));
    }

    [Fact]
    public async Task A_half_written_note_somebody_has_open_for_writing_is_kept_with_what_they_save()
    {
        const string Theirs = "Somebody else's words, saved after the write broke.";
        _clock.OnPause = () =>
        {
            var editor = _held.Single();
            editor.SetLength(0);
            editor.Write(System.Text.Encoding.UTF8.GetBytes(Theirs));
            Release();
        };

        var written = await Handler(BreakingHalfWay(times: 1, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)).Handle(TalkNote(), Token);

        Assert.Equal("_inbox/keynote-2.md", written.RelativePath);
        Assert.Equal(Theirs, await File.ReadAllTextAsync(Path.Combine(Inbox, "keynote.md"), Token));
    }

    [Fact]
    public async Task An_empty_file_put_at_the_name_meanwhile_becomes_the_note()
    {
        _clock.OnPause = () =>
        {
            Release();
            File.WriteAllText(Path.Combine(Inbox, "keynote.md"), string.Empty);
        };

        var written = await Handler(BreakingHalfWay(times: 1)).Handle(TalkNote(), Token);

        Assert.Equal("_inbox/keynote.md", written.RelativePath);
        Assert.Equal(["keynote.md"], Files);
        Assert.Equal(BrainNoteText.Compose("Keynote", Body, BrainNoteSource.Inbox), await File.ReadAllTextAsync(Path.Combine(Inbox, "keynote.md"), Token));
    }

    [Fact]
    public async Task A_refusal_is_answered_at_once()
    {
        var written = await Handler(new BrainNoteWriter(new BrainFolderSource(() => null))).Handle(TalkNote(), Token);

        Assert.False(written.Written);
        Assert.Equal(0, _clock.Pauses);
    }

    [Fact]
    public async Task A_cancelled_write_is_not_tried_again()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var writer = new BrainNoteWriter(new BrainFolderSource(() => Brain), _ =>
        {
            _creates++;
            cancel.Cancel();
            throw new IOException("The disk said no.");
        });

        await Assert.ThrowsAnyAsync<Exception>(() => Handler(writer).Handle(TalkNote(), cancel.Token));

        Assert.Equal((1, 0), (_creates, _clock.Pauses));
    }

    private static WriteNote.Command TalkNote() => new(new BrainNoteDraft("Keynote", Body, BrainNoteSource.Inbox), Retried: true);

    private WriteNoteHandler Handler(BrainNoteWriter writer) => new(writer, _clock);

    private void Release()
    {
        foreach (var held in _held) held.Dispose();
        _held.Clear();
    }

    /// <summary>The real writer, whose first <paramref name="times"/> files take half the note and then
    /// fail, held open by somebody else until <see cref="Release"/>; the default holder keeps the writer, on
    /// Windows, from deleting them.</summary>
    private BrainNoteWriter BreakingHalfWay(int times, FileAccess access = FileAccess.Read, FileShare share = FileShare.ReadWrite) => new(new BrainFolderSource(() => Brain), path =>
    {
        if (_creates++ >= times) return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        var file = new HalfWrittenFile(path);
        _held.Add(new FileStream(path, FileMode.Open, access, share));
        return file;
    });

    private sealed class HalfWrittenFile(string path) : FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite)
    {
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await base.WriteAsync(buffer[..(buffer.Length / 2)], cancellationToken);
            throw new IOException("The disk went away half way.");
        }
    }

    /// <summary>A clock whose timers are due at once, counting them.</summary>
    private sealed class PauselessClock : FakeTimeProvider
    {
        public int Pauses { get; private set; }

        public Action? OnPause { get; set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Pauses++;
            OnPause?.Invoke();
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }
}
