using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>
/// The outbox of a <see cref="DurableAttribute"/> handler in <c>backlog.db</c> (local ADR 0086 §6): its
/// row is written in the command's unit of work and goes with a rollback, it outlives the process
/// that wrote it, the <see cref="OutboxDispatcher"/> runs it when a commit wakes it and again when a
/// retry falls due, and a host with no durable handler has no outbox table at all.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class OutboxTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly TemporaryDirectory _temp = new("backlog-outbox");
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public sealed record Ping : IDomainEvent;

    public sealed record Pong(Guid Id, string Word) : IDomainEvent;

    public sealed record Say(string Word);

    /// <summary>An aggregate whose one behaviour raises <see cref="Pong"/>.</summary>
    public sealed class Speaker() : AggregateRoot<Guid>(Guid.NewGuid())
    {
        public Result Speak(string word)
        {
            Raise(new Pong(Id, word));
            return Result.Success();
        }
    }

    /// <summary>Has a speaker say the word, and tracks it as a store would.</summary>
    private sealed class SayHandler : ICommandHandler<Say, Result>
    {
        public Task<Result> Handle(Say command, CancellationToken cancellationToken = default)
        {
            var speaker = new Speaker();
            _ = speaker.Speak(command.Word);
            UnitOfWork.Track(speaker, "speaker", speaker.Id.ToString());
            return Task.FromResult(command.Word == "fail" ? Result.Failure(Error.Validation("test.refused", "Refused.")) : Result.Success());
        }
    }

    /// <summary>Every word the durable handler heard, and a wait for the next.</summary>
    public sealed class Heard
    {
        private readonly Lock _gate = new();
        private readonly List<string> _words = [];
        private TaskCompletionSource _next = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int FailuresLeft { get; set; }

        public IReadOnlyList<string> Words
        {
            get
            {
                lock (_gate) return [.. _words];
            }
        }

        public Task Next
        {
            get
            {
                lock (_gate) return _next.Task;
            }
        }

        public void Add(string word)
        {
            TaskCompletionSource done;
            lock (_gate)
            {
                _words.Add(word);
                done = _next;
                _next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            done.SetResult();
        }
    }

    [Durable]
    private sealed class Pushes(Heard heard) : IDomainEventHandler<Pong>
    {
        public Task<Result> Handle(Pong domainEvent, CancellationToken cancellationToken)
        {
            heard.Add(domainEvent.Word);
            if (heard.FailuresLeft > 0)
            {
                heard.FailuresLeft--;
                return Task.FromResult(Result.Failure(Error.Unexpected("test.away", "The other system is away.")));
            }

            return Task.FromResult(Result.Success());
        }
    }

    /// <summary>One run of the app: the pipeline over this test's <c>backlog.db</c>, with the durable
    /// handler registered when <paramref name="durable"/> says so.</summary>
    private ServiceProvider Start(Heard heard, bool durable = true)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton(heard);
        services.AddSqlite(_ => _temp.Path);
        if (durable) services.AddEventHandlers(events => events.AddScoped<IDomainEventHandler<Pong>, Pushes>());
        services.AddHandlers(handlers => handlers.AddScoped<ICommandHandler<Say, Result>, SayHandler>());
        return services.BuildServiceProvider();
    }

    private static async Task<Result> SayAsync(IServiceProvider provider, string word)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICommandHandler<Say, Result>>().Handle(new Say(word), Token);
    }

    [Fact]
    public async Task A_durable_handler_survives_a_restart()
    {
        var heard = new Heard();
        await using (var first = Start(heard))
        {
            Assert.IsType<Ok>((await SayAsync(first, "hello")).Value);
            Assert.Equal(1, await RowsAsync());
        }

        Assert.Empty(heard.Words);

        await using var second = Start(heard);
        var dispatcher = second.GetRequiredService<OutboxDispatcher>();
        var idle = IdleOnceHeard(dispatcher, heard, words: 1);
        dispatcher.Start();
        await idle.WaitAsync(Patience, Token);

        Assert.Equal(["hello"], heard.Words);
        Assert.Equal(0, await RowsAsync());
    }

    [Fact]
    public async Task A_rolled_back_command_leaves_no_outbox_row_and_wakes_nothing()
    {
        var heard = new Heard();
        await using var provider = Start(heard);

        Assert.IsType<Failure>((await SayAsync(provider, "fail")).Value);

        Assert.Equal(0, await RowsAsync());
        Assert.Empty(heard.Words);
    }

    [Fact]
    public async Task A_commit_wakes_the_dispatcher_and_a_retry_runs_when_it_falls_due()
    {
        var heard = new Heard { FailuresLeft = 1 };
        await using var provider = Start(heard);
        var dispatcher = provider.GetRequiredService<OutboxDispatcher>();
        var retryPlanned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Waiting = next =>
        {
            if (next is not null) retryPlanned.TrySetResult();
            else if (heard.Words.Count == 2) idle.TrySetResult();
        };
        dispatcher.Start();

        // The fake clock never moves on its own, so only the commit's wake can run the row.
        var first = heard.Next;
        Assert.IsType<Ok>((await SayAsync(provider, "hello")).Value);
        await first.WaitAsync(Patience, Token);

        var retried = heard.Next;
        Assert.False(retried.IsCompleted);
        await retryPlanned.Task.WaitAsync(Patience, Token);
        _clock.Advance(TimeSpan.FromSeconds(2));
        await idle.Task.WaitAsync(Patience, Token);

        Assert.Equal(["hello", "hello"], heard.Words);
        Assert.Equal(0, await RowsAsync());
    }

    [Fact]
    public async Task A_host_without_a_durable_handler_starts_nothing_and_has_no_outbox_table()
    {
        var heard = new Heard();
        await using var provider = Start(heard, durable: false);
        var dispatcher = provider.GetRequiredService<OutboxDispatcher>();
        dispatcher.Start();

        Assert.IsType<Ok>((await SayAsync(provider, "hello")).Value);

        Assert.True(dispatcher.Completion.IsCompleted);
        Assert.False(await HasOutboxAsync());
    }

    // Completes once the dispatcher has heard that many words and found nothing more to run: the
    // row it ran is then deleted.
    private static Task IdleOnceHeard(OutboxDispatcher dispatcher, Heard heard, int words)
    {
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Waiting = next =>
        {
            if (next is null && heard.Words.Count >= words) idle.TrySetResult();
        };
        return idle.Task;
    }

    private async Task<int> RowsAsync()
    {
        await using var connection = await OpenAsync();
        if (!await HasOutboxAsync(connection)) return 0;

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM outbox;";
        return Convert.ToInt32(await command.ExecuteScalarAsync(Token), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<bool> HasOutboxAsync()
    {
        await using var connection = await OpenAsync();
        return await HasOutboxAsync(connection);
    }

    private static async Task<bool> HasOutboxAsync(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'outbox';";
        return Convert.ToInt32(await command.ExecuteScalarAsync(Token), System.Globalization.CultureInfo.InvariantCulture) == 1;
    }

    private async Task<SqliteConnection> OpenAsync()
    {
        var connection = new SqliteConnection(SqliteSchema.ConnectionString(SqliteDatabaseFile.PathFor(_temp.Path)));
        await connection.OpenAsync(Token);
        return connection;
    }

    public void Dispose() => _temp.Dispose();
}
