using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.SharedKernel.UnitTests.Handlers;

/// <summary>
/// The pipeline's unit-of-work step and the unit of work it begins (local ADR 0085 §12, local ADR
/// 0086 §5): one per outermost command, committed on success, rolled back on a failure or an
/// exception, and what runs after its commit.
/// </summary>
public sealed class UnitOfWorkStepTests
{
    private static readonly Error Refused = Error.Validation("test.refused", "Refused.");

    public sealed record Ping(string Text);

    [OutsideUnitOfWork("The test's handler stands for one that calls out between its writes.")]
    public sealed record Outside(string Text);

    private sealed class Recorded(TimeProvider? clock = null) : UnitOfWork(clock: clock)
    {
        public int Commits { get; private set; }

        public int Rollbacks { get; private set; }

        protected override Task CommitCoreAsync(CancellationToken cancellationToken)
        {
            Commits++;
            return Task.CompletedTask;
        }

        protected override ValueTask RollbackCoreAsync()
        {
            Rollbacks++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Factory : IUnitOfWorkFactory
    {
        public List<Recorded> Begun { get; } = [];

        public UnitOfWork Begin()
        {
            var work = new Recorded();
            Begun.Add(work);
            return work;
        }
    }

    private sealed class Answers<TRequest>(Func<TRequest, Task<Result<string>>> answer) : ICommandHandler<TRequest, Result<string>>
    {
        public Task<Result<string>> Handle(TRequest command, CancellationToken cancellationToken = default) => answer(command);
    }

    private sealed class Runs(Func<Task> run) : ICommandHandler<Ping>
    {
        public Task Handle(Ping command, CancellationToken cancellationToken = default) => run();
    }

    private static ServiceProvider Compose(Factory? factory, Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        if (factory is not null) services.AddSingleton<IUnitOfWorkFactory>(factory);
        return services.AddHandlers(register).BuildServiceProvider();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_command_that_succeeds_runs_in_one_unit_of_work_that_commits()
    {
        var factory = new Factory();
        UnitOfWork? during = null;
        using var services = Compose(factory, handlers => handlers.AddSingleton<ICommandHandler<Ping, Result<string>>>(
            new Answers<Ping>(ping =>
            {
                during = UnitOfWork.Current;
                return Task.FromResult<Result<string>>(ping.Text);
            })));

        var result = await services.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("ok"), Token);

        Assert.Null(ResultShape<Result<string>>.FailureOf(result));
        var work = Assert.Single(factory.Begun);
        Assert.Same(work, during);
        Assert.Equal((1, 0), (work.Commits, work.Rollbacks));
        Assert.Null(UnitOfWork.Current);
    }

    [Fact]
    public async Task A_command_that_answers_a_failure_or_throws_rolls_its_unit_of_work_back()
    {
        var factory = new Factory();
        using var refusing = Compose(factory, handlers => handlers.AddSingleton<ICommandHandler<Ping, Result<string>>>(
            new Answers<Ping>(_ => Task.FromResult<Result<string>>(Refused))));
        using var throwing = Compose(factory, handlers => handlers.AddSingleton<ICommandHandler<Ping>>(
            new Runs(() => throw new InvalidOperationException("second write failed"))));

        var refused = await refusing.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("no"), Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            throwing.GetRequiredService<ICommandHandler<Ping>>().Handle(new Ping("boom"), Token));

        Assert.Equal(Refused, ResultShape<Result<string>>.FailureOf(refused)?.Error);
        Assert.All(factory.Begun, work => Assert.Equal((0, 1), (work.Commits, work.Rollbacks)));
        Assert.Equal(2, factory.Begun.Count);
    }

    /// <summary>The errors step is outside the unit-of-work step, so an exception it turns into
    /// the unexpected failure has rolled the writes back first.</summary>
    [Fact]
    public async Task An_exception_the_errors_step_turns_into_a_failure_has_rolled_back_first()
    {
        var factory = new Factory();
        using var services = Compose(factory, handlers => handlers.AddSingleton<ICommandHandler<Ping, Result<string>>>(
            new Answers<Ping>(_ => throw new InvalidOperationException("second write failed"))));

        var result = await services.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("boom"), Token);

        Assert.Equal(HandlerTelemetry.Unexpected, ResultShape<Result<string>>.FailureOf(result)?.Error);
        Assert.Equal((0, 1), (Assert.Single(factory.Begun).Commits, factory.Begun[0].Rollbacks));
    }

    [Fact]
    public async Task A_command_sent_inside_another_joins_its_unit_of_work_and_only_the_outer_one_commits()
    {
        var factory = new Factory();
        using var services = Compose(factory, handlers => handlers
            .AddSingleton<ICommandHandler<Ping>>(new Runs(() => Task.CompletedTask))
            .AddSingleton<ICommandHandler<Ping, Result<string>>>(sp => new Answers<Ping>(async ping =>
            {
                await sp.GetRequiredService<ICommandHandler<Ping>>().Handle(ping, Token);
                return ping.Text;
            })));

        await services.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("outer"), Token);

        Assert.Equal((1, 0), (Assert.Single(factory.Begun).Commits, factory.Begun[0].Rollbacks));
    }

    /// <summary>A nested command that fails, or is marked outside, still runs in the outer unit of
    /// work: what to make of its failure is the outer handler's answer.</summary>
    [Fact]
    public async Task A_nested_command_that_fails_or_is_marked_outside_stays_in_the_outer_unit_of_work()
    {
        var factory = new Factory();
        var inner = new List<UnitOfWork?>();
        using var services = Compose(factory, handlers => handlers
            .AddSingleton<ICommandHandler<Outside, Result<string>>>(new Answers<Outside>(_ =>
            {
                inner.Add(UnitOfWork.Current);
                return Task.FromResult<Result<string>>(Refused);
            }))
            .AddSingleton<ICommandHandler<Ping, Result<string>>>(sp => new Answers<Ping>(async ping =>
            {
                await sp.GetRequiredService<ICommandHandler<Outside, Result<string>>>().Handle(new Outside(ping.Text), Token);
                return ping.Text;
            })));

        await services.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("outer"), Token);

        var work = Assert.Single(factory.Begun);
        Assert.Same(work, Assert.Single(inner));
        Assert.Equal((1, 0), (work.Commits, work.Rollbacks));
    }

    [Fact]
    public async Task A_command_marked_outside_and_one_in_a_host_without_a_factory_begin_none()
    {
        var factory = new Factory();
        bool? outsideHadOne = null;
        bool? unhostedHadOne = null;

        using var marked = Compose(factory, handlers => handlers.AddSingleton<ICommandHandler<Outside, Result<string>>>(
            new Answers<Outside>(command =>
            {
                outsideHadOne = UnitOfWork.Current is not null;
                return Task.FromResult<Result<string>>(command.Text);
            })));
        using var bare = Compose(null, handlers => handlers.AddSingleton<ICommandHandler<Ping, Result<string>>>(
            new Answers<Ping>(ping =>
            {
                unhostedHadOne = UnitOfWork.Current is not null;
                return Task.FromResult<Result<string>>(ping.Text);
            })));

        await marked.GetRequiredService<ICommandHandler<Outside, Result<string>>>().Handle(new Outside("own"), Token);
        await bare.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("own"), Token);

        Assert.Empty(factory.Begun);
        Assert.False(outsideHadOne);
        Assert.False(unhostedHadOne);
    }

    [Fact]
    public async Task What_runs_after_commit_runs_in_order_once_it_commits_and_never_after_a_rollback()
    {
        var heard = new List<string>();
        var committed = new Recorded();
        await using (committed)
        {
            UnitOfWork.AfterCommit(() => heard.Add("signal"));
            await UnitOfWork.AfterCommitAsync(_ =>
            {
                heard.Add("note");
                return Task.CompletedTask;
            }, Token);
            Assert.Empty(heard);

            await committed.CommitAsync(Token);
        }

        var rolledBack = new Recorded();
        await using (rolledBack)
        {
            UnitOfWork.AfterCommit(() => heard.Add("never"));
        }

        UnitOfWork.AfterCommit(() => heard.Add("at once"));

        Assert.Equal(["signal", "note", "at once"], heard);
        Assert.Equal((0, 1), (rolledBack.Commits, rolledBack.Rollbacks));
    }

    [Fact]
    public async Task A_write_after_commit_that_fails_is_tried_again_and_a_last_failure_keeps_the_commit()
    {
        var clock = new FakeTimeProvider();
        var tries = 0;
        var later = new List<string>();
        var work = new Recorded(clock);
        await using (work)
        {
            await UnitOfWork.AfterCommitAsync(_ => ++tries < 3 ? throw new IOException("locked") : Task.CompletedTask, Token);
            await UnitOfWork.AfterCommitAsync(_ => throw new IOException("gone"), Token);
            UnitOfWork.AfterCommit(() => later.Add("still announced"));

            var committing = work.CommitAsync(Token);
            while (!committing.IsCompleted)
            {
                clock.Advance(TimeSpan.FromMilliseconds(100));
                await Task.Yield();
            }

            await committing;
        }

        Assert.Equal(3, tries);
        Assert.Equal(["still announced"], later);
        Assert.Equal((1, 0), (work.Commits, work.Rollbacks));
    }

    /// <summary>A signal is no write: it runs once, and one that throws neither undoes the commit nor
    /// keeps the next from running.</summary>
    [Fact]
    public async Task A_signal_that_throws_runs_once_and_the_next_still_runs()
    {
        var calls = 0;
        var later = new List<string>();
        var work = new Recorded();
        await using (work)
        {
            UnitOfWork.AfterCommit(() =>
            {
                calls++;
                throw new InvalidOperationException("listener failed");
            });
            UnitOfWork.AfterCommit(() => later.Add("next"));

            await work.CommitAsync(Token);
        }

        Assert.Equal(1, calls);
        Assert.Equal(["next"], later);
    }

    /// <summary>Once the commit starts the command's token no longer counts: the writes are made, and
    /// the signals that announce them still run.</summary>
    [Fact]
    public async Task A_token_cancelled_at_the_commit_neither_fails_it_nor_skips_its_signals()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var heard = new List<string>();
        var work = new Recorded();
        await using (work)
        {
            UnitOfWork.AfterCommit(() => heard.Add("signal"));

            await work.CommitAsync(cancelled.Token);
        }

        Assert.Equal(["signal"], heard);
        Assert.Equal((1, 0), (work.Commits, work.Rollbacks));
    }

    [Fact]
    public async Task The_unit_of_work_tracks_each_aggregate_once_in_the_order_first_written()
    {
        UnitOfWork.Track("task", "outside");

        var work = new Recorded();
        await using (work)
        {
            UnitOfWork.Track("task", "1");
            UnitOfWork.Track("notification", "7");
            UnitOfWork.Track("task", "1");
        }

        Assert.Equal([new TrackedAggregate("task", "1"), new TrackedAggregate("notification", "7")], work.Tracked);
    }
}
