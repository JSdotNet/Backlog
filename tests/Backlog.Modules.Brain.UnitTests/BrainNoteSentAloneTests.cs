using Backlog.Infrastructure.FileSystem;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Brain.UnitTests;

/// <summary>
/// A command that writes a Brain note writes at once when sent alone, and is refused inside another
/// command's unit of work, where nothing is written.
/// </summary>
/// <remarks>Decision: local ADR 0086 §5</remarks>
[Collection(CorpusRegistryCollection.Name)]
public sealed class BrainNoteSentAloneTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-note-sent-alone-tests");
    private readonly BrainNoteWriter _writer;

    public BrainNoteSentAloneTests()
    {
        Directory.CreateDirectory(Brain);
        _writer = new BrainNoteWriter(new BrainFolderSource(() => Brain));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Brain => _temp.Combine("Brain");

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sent_alone_the_note_is_written_at_once(bool retried)
    {
        var written = await new WriteNoteHandler(_writer).Handle(Note(retried), Token);

        Assert.Equal("_inbox/standup.md", written.RelativePath);
        Assert.True(File.Exists(Path.Combine(Brain, "_inbox", "standup.md")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Inside_a_unit_of_work_a_note_is_refused_and_nothing_is_written(bool retried)
    {
        var services = new ServiceCollection().AddLogging().AddSingleton<IBrainNoteWriter>(_writer);
        services.AddBrainUseCases();
        await using var provider = services.BuildServiceProvider();
        var handler = provider.GetRequiredService<ICommandHandler<WriteNote.Command, BrainNoteWrite>>();

        await using (var work = new TestUnitOfWork())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(Note(retried), Token));
            await work.CommitAsync(Token);
        }

        Assert.Empty(Directory.EnumerateFileSystemEntries(Brain));
    }

    [Fact]
    public async Task Inside_a_unit_of_work_an_assistants_note_is_refused_and_nothing_is_written()
    {
        await using (new TestUnitOfWork())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new CaptureNote.Handler(_writer).Handle(new CaptureNote.Command("Standup"), Token));
        }

        Assert.Empty(Directory.EnumerateFileSystemEntries(Brain));
    }

    [Fact]
    public async Task Inside_a_unit_of_work_every_other_write_is_refused()
    {
        await using var work = new TestUnitOfWork();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            BrainNoteFiles.WriteNowAsync(nameof(AddPerson), _ => Task.FromResult(0), Token));
    }

    private static WriteNote.Command Note(bool retried) => new(new BrainNoteDraft("Standup", "Alone.", BrainNoteSource.Manual), retried);

    /// <summary>A unit of work over nothing.</summary>
    private sealed class TestUnitOfWork : UnitOfWork
    {
        protected override Task CommitCoreAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override ValueTask RollbackCoreAsync() => ValueTask.CompletedTask;
    }
}
