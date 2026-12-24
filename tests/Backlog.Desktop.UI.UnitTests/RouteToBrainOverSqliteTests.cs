using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Brain;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Brain.Extensions;
using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Inbox;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Extensions;
using Backlog.Modules.Inbox.Storage;
using Backlog.SharedKernel.Handlers;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// To Brain over a Brain folder that cannot be written for a while, sent through the registered
/// handlers of the Inbox and the Brain over one <c>backlog.db</c>.
/// </summary>
/// <remarks>Rule: .devbook/domain/inbox/features.md#routing</remarks>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class RouteToBrainOverSqliteTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan[] BothPauses = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200)];

    private readonly TemporaryDirectory _temp = new("route-to-brain-over-sqlite");
    private readonly PauselessClock _clock = new(Now);
    private readonly ServiceProvider _provider;
    private int _failingTries;
    private int _announced;

    public RouteToBrainOverSqliteTests()
    {
        Directory.CreateDirectory(Brain);
        var brain = new BrainFolderSource(() => Brain);

        _provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(_clock)
            .AddInboxSqlite(_ => _temp.Path)
            .AddSqlite(_ => _temp.Path)
            .AddInboxModule()
            .AddSingleton<IBrainNoteWriter>(new BrainNoteWriter(brain, CreateNote))
            .AddBrainUseCases()
            .AddScoped<IInboxBrainTarget>(sp => new InboxBrainTarget(
                sp.GetRequiredService<IBrainNoteWriter>(),
                write: sp.GetRequiredService<ICommandHandler<WriteNote.Command, BrainNoteWrite>>()))
            .BuildServiceProvider();

        _provider.GetRequiredService<IInboxChangeNotice>().Changed += () => _announced++;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Brain => _temp.Combine("Brain");

    /// <summary>The Brain's inbox folder; while a file holds its name, no note can be written into it.</summary>
    private string BrainInbox => Path.Combine(Brain, "_inbox");

    private IEnumerable<string?> Notes => Directory.EnumerateFiles(BrainInbox).Select(Path.GetFileName);

    private string DatabasePath => SqliteDatabaseFile.PathFor(_temp.Path);

    [Fact]
    public async Task A_note_that_cannot_be_written_refuses_the_route_and_leaves_the_item_as_it_was()
    {
        var id = await CaptureAsync("Standup");
        var before = await RowAsync(id);
        var journalled = await JournalRows.ReadAsync(DatabasePath, Token);
        _failingTries = int.MaxValue;

        var routed = await RouteAsync(id);

        var error = Assert.IsType<Failure>(routed.Value).Error;
        Assert.Equal((InboxErrors.BrainUnavailableCode, "Could not write the note into _inbox: The disk said no."), (error.Code, error.Message));
        Assert.Equal(before, await RowAsync(id));
        Assert.Equal(journalled, await JournalRows.ReadAsync(DatabasePath, Token));
        Assert.Empty(Notes);
        Assert.Equal(BothPauses, _clock.Pauses);
        Assert.Equal(0, _announced);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_made_refuses_the_route_in_words_after_the_last_try()
    {
        var id = await CaptureAsync("Standup");
        await File.WriteAllTextAsync(BrainInbox, "in the way", Token);

        var routed = await RouteAsync(id);

        var error = Assert.IsType<Failure>(routed.Value).Error;
        Assert.Equal(InboxErrors.BrainUnavailableCode, error.Code);
        Assert.StartsWith("Could not write the note into _inbox: ", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("_inbox: Could not", error.Message, StringComparison.Ordinal);
        Assert.Null((await ItemAsync(id)).Routing);
        Assert.Equal(BothPauses, _clock.Pauses);
    }

    [Fact]
    public async Task A_note_whose_write_fails_twice_is_written_once_and_the_item_routed_once()
    {
        var id = await CaptureAsync("Standup");
        _failingTries = 2;

        var routed = await RouteAsync(id);

        Assert.Equal("_inbox/standup.md", Assert.IsType<Ok<RouteToBrain.Response>>(routed.Value).Value.NotePath);
        Assert.Equal(["standup.md"], Notes);
        Assert.Equal(RoutingDomain.Devbook, (await ItemAsync(id)).Routing!.Domain);
        Assert.Equal(BothPauses, _clock.Pauses);
        Assert.Equal(1, _announced);

        Assert.IsType<Failure>((await RouteAsync(id)).Value);
        Assert.Equal(["standup.md"], Notes);
    }

    [Fact]
    public async Task The_routed_item_is_journalled_under_the_persons_triage()
    {
        var id = await CaptureAsync("Standup");

        Assert.IsType<Ok<RouteToBrain.Response>>((await RouteAsync(id)).Value);

        var row = (await JournalRows.ReadAsync(DatabasePath, Token))[^1];
        Assert.Equal((id.ToString(), "Triage of Standup", "person"), (row.DocumentId, row.Label, row.ActorKind));
    }

    [Fact]
    public async Task An_item_whose_save_failed_after_its_note_was_written_is_routed_later_to_that_note()
    {
        var id = await CaptureAsync("Standup");
        await ExecuteAsync("CREATE TRIGGER no_save BEFORE UPDATE ON inbox_items BEGIN SELECT RAISE(ABORT, 'no save'); END;");

        Assert.IsType<Failure>((await RouteAsync(id)).Value);

        Assert.Equal(["standup.md"], Notes);
        Assert.Equal(InboxStatus.Unprocessed, (await ItemAsync(id)).Status);

        await ExecuteAsync("DROP TRIGGER no_save;");
        var again = await RouteAsync(id);

        Assert.Equal("_inbox/standup.md", Assert.IsType<Ok<RouteToBrain.Response>>(again.Value).Value.NotePath);
        Assert.Equal(["standup.md"], Notes);
        Assert.Equal(RoutingDomain.Devbook, (await ItemAsync(id)).Routing!.Domain);
    }

    [Fact]
    public async Task A_rename_while_the_note_is_being_written_is_kept()
    {
        var id = await CaptureAsync("Standup");
        _failingTries = 1;
        _clock.OnPause = _ => ExecuteAsync("UPDATE inbox_items SET title = 'Standup, Monday';").GetAwaiter().GetResult();

        Assert.IsType<Ok<RouteToBrain.Response>>((await RouteAsync(id)).Value);

        var item = await ItemAsync(id);
        Assert.Equal(RoutingDomain.Devbook, item.Routing!.Domain);
        Assert.Equal("Standup, Monday", item.Title);
    }

    [Fact]
    public async Task An_item_archived_while_the_note_is_being_written_stays_archived()
    {
        var id = await CaptureAsync("Standup");
        _failingTries = 1;
        _clock.OnPause = _ => ExecuteAsync("UPDATE inbox_items SET status = 'archived';").GetAwaiter().GetResult();

        Assert.IsType<Failure>((await RouteAsync(id)).Value);

        var item = await ItemAsync(id);
        Assert.Equal(InboxStatus.Archived, item.Status);
        Assert.Null(item.Routing);
    }

    public void Dispose()
    {
        _provider.Dispose();
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private FileStream CreateNote(string path) => _failingTries-- > 0
        ? throw new IOException("The disk said no.")
        : new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

    private async Task<Guid> CaptureAsync(string title)
    {
        await using var scope = _provider.CreateAsyncScope();
        var captured = await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<CaptureItem.Command, Result<InboxItemDto>>>()
            .Handle(new CaptureItem.Command(title, "Shipped sync."), Token);
        _announced = 0;
        return Assert.IsType<Ok<InboxItemDto>>(captured.Value).Value.Id;
    }

    private async Task<Result<RouteToBrain.Response>> RouteAsync(Guid id)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<RouteToBrain.Command, Result<RouteToBrain.Response>>>()
            .Handle(new RouteToBrain.Command(id), Token);
    }

    private async Task<InboxItemDto> ItemAsync(Guid id)
    {
        await using var scope = _provider.CreateAsyncScope();
        var inbox = await scope.ServiceProvider.GetRequiredService<IQueryHandler<GetInbox.Query, InboxSnapshotDto>>().Handle(new GetInbox.Query(), Token);
        return inbox.Items.Single(item => item.Id == id);
    }

    /// <summary>Every column of the item's row, as stored.</summary>
    private async Task<string> RowAsync(Guid id)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM inbox_items WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        await using var reader = await command.ExecuteReaderAsync(Token);
        Assert.True(await reader.ReadAsync(Token));
        return string.Join('\n', Enumerable.Range(0, reader.FieldCount).Select(column => $"{reader.GetName(column)}={reader.GetValue(column)}"));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Token);
    }

    private async Task<SqliteConnection> OpenAsync()
    {
        var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        await connection.OpenAsync(Token);
        return connection;
    }
}
