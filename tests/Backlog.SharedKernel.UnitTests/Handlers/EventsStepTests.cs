using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.SharedKernel.UnitTests.Handlers;

/// <summary>
/// The pipeline's events step (local ADR 0085 §12, local ADR 0086 §6): after an <c>Ok</c> it drains
/// the events of every aggregate the command tracked and hands each to its in-process handlers inside
/// the unit of work, queues a durable handler's in the outbox instead, and turns a handler's refusal
/// into the command's failure, so the unit of work rolls back and the events go with it.
/// </summary>
public sealed class EventsStepTests
{
    private static readonly Error Refused = Error.Validation("test.refused", "Refused.");

    public sealed record Touch(bool Fail = false, bool Throw = false, bool Twice = false);

    public sealed record Touched(Guid Id) : IDomainEvent;

    /// <summary>An aggregate whose one behaviour raises <see cref="Touched"/>.</summary>
    public sealed class Thing() : AggregateRoot<Guid>(Guid.NewGuid())
    {
        public int Touches { get; private set; }

        public Result Touch()
        {
            Touches++;
            Raise(new Touched(Id));
            return Result.Success();
        }
    }

    /// <summary>Touches a thing, tracks it as a store would, and answers, or refuses.</summary>
    private sealed class TouchHandler : ICommandHandler<Touch, Result<string>>
    {
        public Thing Thing { get; } = new();

        public Thing Other { get; } = new();

        public Task<Result<string>> Handle(Touch command, CancellationToken cancellationToken = default)
        {
            _ = Thing.Touch();
            UnitOfWork.Track(Thing, "thing", Thing.Id.ToString());
            if (command.Twice)
            {
                _ = Other.Touch();
                UnitOfWork.Track(Other, "thing", Other.Id.ToString());
            }

            if (command.Throw) throw new InvalidOperationException("Thrown after the write.");
            return Task.FromResult<Result<string>>(command.Fail ? Refused : "touched");
        }
    }

    /// <summary>What the in-process handler saw: the unit of work open around it, and its commits so far.</summary>
    private sealed class Seen
    {
        public List<(Touched Event, bool InUnitOfWork, int CommitsBefore)> Calls { get; } = [];

        public int AfterCommit { get; set; }

        public int? HeardBeforeOuterAnswered { get; set; }
    }

    private sealed class Reacts(Seen seen, Factory factory) : IDomainEventHandler<Touched>
    {
        public Task<Result> Handle(Touched domainEvent, CancellationToken cancellationToken)
        {
            seen.Calls.Add((domainEvent, UnitOfWork.Current is not null, factory.Commits));
            UnitOfWork.AfterCommit(() => seen.AfterCommit++);
            return Task.FromResult(Result.Success());
        }
    }

    /// <summary>Announces once per command, after its writes, how many events it had heard by then.</summary>
    private sealed class AnnouncesOnce(Seen seen) : IDomainEventHandler<Touched>
    {
        public Task<Result> Handle(Touched domainEvent, CancellationToken cancellationToken)
        {
            seen.Calls.Add((domainEvent, UnitOfWork.Current is not null, 0));
            if (TrackedAggregates.Current!.FirstFor(seen)) UnitOfWork.AfterCommit(() => seen.HeardBeforeOuterAnswered = seen.Calls.Count);
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class RefusesEvent : IDomainEventHandler<Touched>
    {
        public Task<Result> Handle(Touched domainEvent, CancellationToken cancellationToken) =>
            Task.FromResult<Result>(Result.Failure(Refused));
    }

    [Durable]
    private sealed class Pushes : IDomainEventHandler<Touched>
    {
        public static int Runs { get; private set; }

        public Task<Result> Handle(Touched domainEvent, CancellationToken cancellationToken)
        {
            Runs++;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class Outbox : IOutboxWriter
    {
        public List<(IDomainEvent Event, Type Handler)> Rows { get; } = [];

        public Task AddAsync(IDomainEvent domainEvent, Type handler, CancellationToken cancellationToken)
        {
            Rows.Add((domainEvent, handler));
            return Task.CompletedTask;
        }
    }

    private sealed class Factory : IUnitOfWorkFactory
    {
        public int Commits { get; private set; }

        public int Rollbacks { get; private set; }

        public UnitOfWork Begin() => new Recorded(this);

        private sealed class Recorded(Factory factory) : UnitOfWork
        {
            protected override Task CommitCoreAsync(CancellationToken cancellationToken)
            {
                factory.Commits++;
                return Task.CompletedTask;
            }

            protected override ValueTask RollbackCoreAsync()
            {
                factory.Rollbacks++;
                return ValueTask.CompletedTask;
            }
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static (ServiceProvider Provider, TouchHandler Handler, Seen Seen, Factory Factory) Compose(
        bool withUnitOfWork,
        Action<IServiceCollection> events)
    {
        var services = new ServiceCollection();
        var factory = new Factory();
        var seen = new Seen();
        var handler = new TouchHandler();
        if (withUnitOfWork) services.AddSingleton<IUnitOfWorkFactory>(factory);
        services.AddSingleton(factory).AddSingleton(seen);
        services.AddEventHandlers(events);
        services.AddHandlers(handlers => handlers.AddScoped<ICommandHandler<Touch, Result<string>>>(_ => handler));
        return (services.BuildServiceProvider(), handler, seen, factory);
    }

    [Fact]
    public async Task An_event_reaches_its_in_process_handler_inside_the_unit_of_work_before_the_commit()
    {
        var (provider, handler, seen, factory) = Compose(withUnitOfWork: true, events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>());
        await using var _ = provider;

        var answer = await provider.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(), Token);

        Assert.Equal("touched", Assert.IsType<Ok<string>>(answer.Value).Value);
        Assert.Equal([(new Touched(handler.Thing.Id), true, 0)], seen.Calls);
        Assert.Equal((1, 1), (factory.Commits, seen.AfterCommit));
        Assert.Empty(handler.Thing.DomainEvents);
    }

    [Fact]
    public async Task A_command_in_no_unit_of_work_still_has_its_events_handled()
    {
        var (provider, handler, seen, _) = Compose(withUnitOfWork: false, events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>());
        await using var _ = provider;

        await provider.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(), Token);

        Assert.Equal([(new Touched(handler.Thing.Id), false, 0)], seen.Calls);
        Assert.Equal(1, seen.AfterCommit);
    }

    /// <summary>A window has a scope of its own (local ADR 0098 §7), and its state writes the last edit while that
    /// scope is being disposed, so the scope the command came from may already be gone.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_command_sent_while_its_scope_is_disposed_still_has_its_events_handled(bool withUnitOfWork)
    {
        var (provider, handler, seen, factory) = Compose(withUnitOfWork, events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>());
        await using var _ = provider;
        var scope = provider.CreateAsyncScope();
        var touch = scope.ServiceProvider.GetRequiredService<ICommandHandler<Touch, Result<string>>>();
        await scope.DisposeAsync();

        var answer = await touch.Handle(new Touch(), Token);

        Assert.Equal("touched", Assert.IsType<Ok<string>>(answer.Value).Value);
        Assert.Equal([(new Touched(handler.Thing.Id), withUnitOfWork, 0)], seen.Calls);
        Assert.Equal((withUnitOfWork ? 1 : 0, 1), (factory.Commits, seen.AfterCommit));
    }

    [Fact]
    public async Task A_failed_command_hands_no_event_on_and_rolls_back()
    {
        var (provider, _, seen, factory) = Compose(withUnitOfWork: true, events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>());
        await using var _ = provider;

        var answer = await provider.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(Fail: true), Token);

        Assert.Equal("test.refused", Assert.IsType<Failure>(answer.Value).Error.Code);
        Assert.Empty(seen.Calls);
        Assert.Equal((0, 1), (factory.Commits, factory.Rollbacks));
    }

    /// <summary>A command in no unit of work has stored its writes as it made them, so a failure or an
    /// exception after a write still hands that write's events on, and the command ends as it ended: its
    /// refusal, or the errors step's <c>app.unexpected</c> for the exception.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_command_in_no_unit_of_work_that_fails_or_throws_still_hands_on_what_it_wrote(bool fail, bool thrown)
    {
        var (provider, handler, seen, _) = Compose(withUnitOfWork: false, events => events
            .AddScoped<IDomainEventHandler<Touched>, Reacts>()
            .AddScoped<IDomainEventHandler<Touched>, RefusesEvent>());
        await using var _ = provider;
        var touch = provider.GetRequiredService<ICommandHandler<Touch, Result<string>>>();

        var answer = await touch.Handle(new Touch(Fail: fail, Throw: thrown), Token);

        Assert.Equal(thrown ? "app.unexpected" : "test.refused", Assert.IsType<Failure>(answer.Value).Error.Code);

        Assert.Equal([(new Touched(handler.Thing.Id), false, 0)], seen.Calls);
        Assert.Equal(1, seen.AfterCommit);
    }

    /// <summary>With no unit of work, what an event handler queues for after the commit runs once every
    /// event of the command has been handed on, so a once-per-command announcement reads the last.</summary>
    [Fact]
    public async Task A_command_in_no_unit_of_work_announces_after_all_its_events_are_handed_on()
    {
        var (provider, _, seen, _) = Compose(withUnitOfWork: false, events => events.AddScoped<IDomainEventHandler<Touched>, AnnouncesOnce>());
        await using var _ = provider;

        await provider.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(Twice: true), Token);

        Assert.Equal(2, seen.Calls.Count);
        Assert.Equal(2, seen.HeardBeforeOuterAnswered);
    }

    /// <summary>In a unit of work an exception rolls the writes back, and their events go with them.</summary>
    [Fact]
    public async Task A_command_that_throws_in_a_unit_of_work_hands_no_event_on()
    {
        var (provider, _, seen, factory) = Compose(withUnitOfWork: true, events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>());
        await using var _ = provider;

        var answer = await provider.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(Throw: true), Token);

        Assert.Equal("app.unexpected", Assert.IsType<Failure>(answer.Value).Error.Code);
        Assert.Empty(seen.Calls);
        Assert.Equal((0, 1), (factory.Commits, factory.Rollbacks));
    }

    /// <summary>A rollback drops the events: a handler's refusal fails the command, the unit of work
    /// rolls back, and what an earlier handler queued for after the commit never runs.</summary>
    [Fact]
    public async Task A_refused_event_fails_the_command_and_its_rollback_drops_what_the_events_queued()
    {
        var (provider, _, seen, factory) = Compose(withUnitOfWork: true, events => events
            .AddScoped<IDomainEventHandler<Touched>, Reacts>()
            .AddScoped<IDomainEventHandler<Touched>, RefusesEvent>());
        await using var _ = provider;

        var answer = await provider.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(), Token);

        Assert.Equal("test.refused", Assert.IsType<Failure>(answer.Value).Error.Code);
        Assert.Single(seen.Calls);
        Assert.Equal((0, 1, 0), (factory.Commits, factory.Rollbacks, seen.AfterCommit));
    }

    [Fact]
    public async Task A_durable_handler_gets_an_outbox_row_instead_of_a_run()
    {
        var outbox = new Outbox();
        var (provider, handler, _, factory) = Compose(withUnitOfWork: true, events => events.AddScoped<IDomainEventHandler<Touched>, Pushes>());
        await using var _ = provider;
        var runs = Pushes.Runs;

        await using var withOutbox = new ServiceCollection()
            .AddSingleton<IOutboxWriter>(outbox)
            .AddEventHandlers(events => events.AddScoped<IDomainEventHandler<Touched>, Pushes>())
            .AddHandlers(handlers => handlers.AddSingleton<ICommandHandler<Touch, Result<string>>>(handler))
            .BuildServiceProvider();
        await withOutbox.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(), Token);

        Assert.Equal([(new Touched(handler.Thing.Id), typeof(Pushes))], outbox.Rows.Select(row => ((Touched)row.Event, row.Handler)));
        Assert.Equal(runs, Pushes.Runs);
        Assert.Equal(new DurableHandler(typeof(IDomainEventHandler<Touched>), typeof(Pushes)), Assert.Single(withOutbox.GetServices<DurableHandler>()));

        // A host with a durable handler and no outbox: the command fails rather than lose the row.
        var withoutOutbox = await provider.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(), Token);
        Assert.Equal(HandlerTelemetry.Unexpected.Code, Assert.IsType<Failure>(withoutOutbox.Value).Error.Code);
        Assert.Equal((0, 1), (factory.Commits, factory.Rollbacks));
    }

    public sealed record Outer;

    /// <summary>Sends <see cref="Touch"/> from inside its own handling, then answers.</summary>
    private sealed class SendsTouch(IServiceProvider services, Seen seen) : ICommandHandler<Outer, Result<string>>
    {
        public async Task<Result<string>> Handle(Outer command, CancellationToken cancellationToken = default)
        {
            await services.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(), cancellationToken);
            seen.HeardBeforeOuterAnswered = seen.Calls.Count;
            return "sent";
        }
    }

    /// <summary>A command sent inside another has its events handed on by the outer command's step,
    /// once, after the outer handler answered.</summary>
    [Fact]
    public async Task A_nested_command_leaves_its_events_to_the_outer_command()
    {
        var services = new ServiceCollection();
        var factory = new Factory();
        var seen = new Seen();
        services.AddSingleton<IUnitOfWorkFactory>(factory).AddSingleton(factory).AddSingleton(seen);
        services.AddEventHandlers(events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>());
        services.AddHandlers(handlers => handlers
            .AddSingleton<ICommandHandler<Touch, Result<string>>>(new TouchHandler())
            .AddScoped<ICommandHandler<Outer, Result<string>>, SendsTouch>());
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<ICommandHandler<Outer, Result<string>>>().Handle(new Outer(), Token);

        Assert.Equal(0, seen.HeardBeforeOuterAnswered);
        Assert.Single(seen.Calls);
        Assert.Equal((1, 1), (factory.Commits, seen.AfterCommit));
    }

    [OutsideUnitOfWork("Sends Touch, whose command runs in its own unit of work.")]
    public sealed record OuterOutside;

    /// <summary>Sends <see cref="Touch"/> from inside its own handling, outside any unit of work.</summary>
    private sealed class SendsTouchOutside(IServiceProvider services, Seen seen) : ICommandHandler<OuterOutside, Result<string>>
    {
        public async Task<Result<string>> Handle(OuterOutside command, CancellationToken cancellationToken = default)
        {
            await services.GetRequiredService<ICommandHandler<Touch, Result<string>>>().Handle(new Touch(), cancellationToken);
            seen.HeardBeforeOuterAnswered = seen.Calls.Count;
            return "sent";
        }
    }

    /// <summary>A command sent inside one that runs outside any unit of work begins its own, and has its
    /// events handed on inside it, before it commits: the outer step drains only its own set, which the
    /// inner command never tracked into.</summary>
    [Fact]
    public async Task A_nested_command_in_a_unit_of_work_of_its_own_hands_its_events_on_itself()
    {
        var services = new ServiceCollection();
        var factory = new Factory();
        var seen = new Seen();
        services.AddSingleton<IUnitOfWorkFactory>(factory).AddSingleton(factory).AddSingleton(seen);
        services.AddEventHandlers(events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>());
        services.AddHandlers(handlers => handlers
            .AddSingleton<ICommandHandler<Touch, Result<string>>>(new TouchHandler())
            .AddScoped<ICommandHandler<OuterOutside, Result<string>>, SendsTouchOutside>());
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<ICommandHandler<OuterOutside, Result<string>>>().Handle(new OuterOutside(), Token);

        Assert.Equal(1, seen.HeardBeforeOuterAnswered);
        var call = Assert.Single(seen.Calls);
        Assert.True(call.InUnitOfWork);
        Assert.Equal((1, 1), (factory.Commits, seen.AfterCommit));
    }

    /// <summary>Answers once the test lets it, after the write: a command still running when its window closes.</summary>
    private sealed class TouchesWhenLet(TouchHandler inner, Task let) : ICommandHandler<Touch, Result<string>>
    {
        public async Task<Result<string>> Handle(Touch command, CancellationToken cancellationToken = default)
        {
            var answer = await inner.Handle(command, cancellationToken);
            await let;
            return answer;
        }
    }

    /// <summary>A window's scope can end before a command resolved from it is sent, as the state's last save
    /// is, or while one is running. Either way the command commits and its events are handled.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_command_outlives_the_scope_it_was_resolved_from(bool sentBeforeTheScopeEnds)
    {
        var services = new ServiceCollection();
        var factory = new Factory();
        var seen = new Seen();
        var let = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        services.AddSingleton<IUnitOfWorkFactory>(factory).AddSingleton(factory).AddSingleton(seen);
        services.AddEventHandlers(events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>());
        services.AddHandlers(handlers => handlers
            .AddScoped<ICommandHandler<Touch, Result<string>>>(_ => new TouchesWhenLet(new TouchHandler(), let.Task)));
        await using var provider = services.BuildServiceProvider();

        var window = provider.CreateAsyncScope();
        var touch = window.ServiceProvider.GetRequiredService<ICommandHandler<Touch, Result<string>>>();
        var running = sentBeforeTheScopeEnds ? touch.Handle(new Touch(), Token) : null;
        await window.DisposeAsync();
        running ??= touch.Handle(new Touch(), Token);
        let.SetResult();

        Assert.Equal("touched", Assert.IsType<Ok<string>>((await running).Value).Value);
        Assert.Single(seen.Calls);
        Assert.Equal((1, 0, 1), (factory.Commits, factory.Rollbacks, seen.AfterCommit));
    }

    [Fact]
    public void Only_a_durable_handler_is_registered_for_the_outbox()
    {
        using var provider = new ServiceCollection()
            .AddSingleton(new Factory()).AddSingleton(new Seen())
            .AddEventHandlers(events => events.AddScoped<IDomainEventHandler<Touched>, Reacts>())
            .BuildServiceProvider();

        Assert.Empty(provider.GetServices<DurableHandler>());
        Assert.IsType<Reacts>(Assert.Single(provider.GetServices<IDomainEventHandler<Touched>>()));
    }
}
