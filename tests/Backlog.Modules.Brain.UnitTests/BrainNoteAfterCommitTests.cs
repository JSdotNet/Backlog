using Backlog.Infrastructure.FileSystem;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.UnitTests;

/// <summary>
/// A Brain note is a file, which no transaction holds (local ADR 0086 §5): <see cref="WriteNote"/> sent
/// from inside another command's unit of work — To Brain, a harvested Talk note — answers where the
/// note will go and writes it only once that unit of work commits, in the order it was asked, tried
/// again on a failure; a rollback writes nothing. Sent alone, it writes at once, as before.
/// </summary>
[Collection(CorpusRegistryCollection.Name)]
public sealed class BrainNoteAfterCommitTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-note-after-commit-tests");

    private string Brain => _temp.Combine("Brain");

    private CancellationToken Token => TestContext.Current.CancellationToken;

    public BrainNoteAfterCommitTests() => Directory.CreateDirectory(Brain);

    public void Dispose() => _temp.Dispose();

    private RecordingWriter Writer(int failFirstTries = 0) =>
        new(new BrainNoteWriter(new BrainFolderSource(() => Brain)), failFirstTries);

    private static WriteNote.Command Note(string title, string body) =>
        new(new BrainNoteDraft(title, body, BrainNoteSource.Manual));

    [Fact]
    public async Task Sent_alone_the_note_is_written_at_once()
    {
        var handler = new WriteNoteHandler(Writer());

        var written = await handler.Handle(Note("Standup", "Alone."), Token);

        Assert.Equal("_inbox/standup.md", written.RelativePath);
        Assert.True(File.Exists(Path.Combine(Brain, "_inbox", "standup.md")));
    }

    [Fact]
    public async Task Inside_a_unit_of_work_the_notes_wait_for_the_commit_and_are_written_in_order()
    {
        var writer = Writer();
        var handler = new WriteNoteHandler(writer);

        await using var work = new TestUnitOfWork();
        var first = await handler.Handle(Note("Standup", "First."), Token);
        var second = await handler.Handle(Note("Standup", "Second."), Token);

        // Planned now — the same title takes the next name although neither file exists yet.
        Assert.Equal("_inbox/standup.md", first.RelativePath);
        Assert.Equal("_inbox/standup-2.md", second.RelativePath);
        Assert.False(Directory.Exists(Path.Combine(Brain, "_inbox")) && Directory.EnumerateFiles(Path.Combine(Brain, "_inbox")).Any());

        await work.CommitAsync(Token);

        Assert.Equal(["_inbox/standup.md", "_inbox/standup-2.md"], writer.Written);
        Assert.Contains("First.", await File.ReadAllTextAsync(Path.Combine(Brain, "_inbox", "standup.md"), Token), StringComparison.Ordinal);
        Assert.Contains("Second.", await File.ReadAllTextAsync(Path.Combine(Brain, "_inbox", "standup-2.md"), Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_write_that_fails_after_the_commit_is_tried_again()
    {
        var writer = Writer(failFirstTries: 1);
        var handler = new WriteNoteHandler(writer);

        await using var work = new TestUnitOfWork();
        await handler.Handle(Note("Standup", "Retried."), Token);
        await work.CommitAsync(Token);

        Assert.Equal(2, writer.Tries);
        Assert.Equal(["_inbox/standup.md"], writer.Written);
        Assert.True(File.Exists(Path.Combine(Brain, "_inbox", "standup.md")));
    }

    [Fact]
    public async Task A_rolled_back_unit_of_work_writes_no_note()
    {
        var writer = Writer();
        var handler = new WriteNoteHandler(writer);

        await using (var work = new TestUnitOfWork())
        {
            await handler.Handle(Note("Standup", "Never."), Token);
        }

        Assert.Equal(0, writer.Tries);
        Assert.False(File.Exists(Path.Combine(Brain, "_inbox", "standup.md")));
    }

    [Fact]
    public async Task A_write_whose_answer_is_read_is_refused_inside_a_unit_of_work()
    {
        await using var work = new TestUnitOfWork();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            BrainNoteFiles.WriteNowAsync(nameof(AddPerson), _ => Task.FromResult(0), Token));
    }

    /// <summary>A unit of work over nothing: what it commits is what was queued after it.</summary>
    private sealed class TestUnitOfWork : UnitOfWork
    {
        protected override Task CommitCoreAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override ValueTask RollbackCoreAsync() => ValueTask.CompletedTask;
    }

    /// <summary>The real writer, recording each planned write it made and failing the first tries asked of it.</summary>
    private sealed class RecordingWriter(BrainNoteWriter inner, int failFirstTries) : IBrainNoteWriter, IBrainNotePlanner
    {
        private int _failuresLeft = failFirstTries;

        public List<string> Written { get; } = [];

        public int Tries { get; private set; }

        public Task<IReadOnlyList<BrainNoteDestination>> ListDestinationsAsync(CancellationToken cancellationToken = default) =>
            inner.ListDestinationsAsync(cancellationToken);

        public Task<BrainNoteWrite> WriteAsync(BrainNoteDraft draft, CancellationToken cancellationToken = default) =>
            inner.WriteAsync(draft, cancellationToken);

        public BrainNotePlan Plan(BrainNoteDraft draft, ISet<string> reserved) => ((IBrainNotePlanner)inner).Plan(draft, reserved);

        public async Task<BrainNoteWrite> WritePlannedAsync(BrainNotePlan plan, CancellationToken cancellationToken)
        {
            Tries++;
            if (_failuresLeft-- > 0) throw new IOException("The disk said no, once.");

            var written = await ((IBrainNotePlanner)inner).WritePlannedAsync(plan, cancellationToken);
            Written.Add(written.RelativePath!);
            return written;
        }
    }
}
