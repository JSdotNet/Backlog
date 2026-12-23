using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.SharedKernel.UnitTests.Handlers;

/// <summary>
/// A write no command makes (local ADR 0086 §6): the events of what it stored reach their handlers
/// once it ends, and inside a unit of work it leaves them to the command.
/// </summary>
public sealed class WriteOutsideCommandTests
{
    private sealed record Written(Guid Id) : IDomainEvent;

    private sealed class Document() : AggregateRoot<Guid>(Guid.NewGuid())
    {
        public Result Write()
        {
            Raise(new Written(Id));
            UnitOfWork.Track(this, "document", Id.ToString());
            return Result.Success();
        }
    }

    private sealed record Nested;

    private sealed class NestedHandler : ICommandHandler<Nested, Result>
    {
        public Task<Result> Handle(Nested command, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());
    }

    private sealed class Heard
    {
        public List<Guid> Ids { get; } = [];
    }

    private sealed class Hears(Heard heard) : IDomainEventHandler<Written>
    {
        public Task<Result> Handle(Written domainEvent, CancellationToken cancellationToken)
        {
            heard.Ids.Add(domainEvent.Id);
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class Throws : IDomainEventHandler<Written>
    {
        public Task<Result> Handle(Written domainEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The handler broke.");
    }

    private sealed class Work : UnitOfWork
    {
        protected override Task CommitCoreAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override ValueTask RollbackCoreAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task The_events_of_a_write_reach_their_handlers_once_it_ends()
    {
        await using var provider = Provider(out var heard);
        var document = new Document();

        var answer = await WriteOutsideCommand.RunAsync(Scopes(provider), () =>
        {
            _ = document.Write();
            Assert.Empty(heard.Ids);
            return Task.FromResult("written");
        });

        Assert.Equal("written", answer);
        Assert.Equal([document.Id], heard.Ids);
    }

    [Fact]
    public async Task A_write_that_throws_still_hands_on_what_it_stored()
    {
        await using var provider = Provider(out var heard);
        var document = new Document();

        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteOutsideCommand.RunAsync<string>(Scopes(provider), () =>
        {
            _ = document.Write();
            throw new InvalidOperationException("After the write.");
        }));

        Assert.Equal([document.Id], heard.Ids);
    }

    [Fact]
    public async Task A_handler_that_throws_does_not_fail_the_write()
    {
        await using var provider = Provider(out _, services =>
            services.AddEventHandlers(handlers => handlers.AddScoped<IDomainEventHandler<Written>, Throws>()));

        Assert.Equal("written", await WriteOutsideCommand.RunAsync(Scopes(provider), () =>
        {
            _ = new Document().Write();
            return Task.FromResult("written");
        }));
    }

    /// <summary>A store may send a command of its own inside the write, as the task store closes the
    /// notifications of a task that ended.</summary>
    [Fact]
    public async Task A_command_sent_inside_the_write_leaves_the_events_until_the_write_ends()
    {
        await using var provider = Provider(out var heard, services => services.AddHandlers(handlers =>
            handlers.AddTransient<ICommandHandler<Nested, Result>, NestedHandler>()));
        var document = new Document();

        await WriteOutsideCommand.RunAsync(Scopes(provider), async () =>
        {
            _ = document.Write();
            await provider.GetRequiredService<ICommandHandler<Nested, Result>>().Handle(new Nested(), TestContext.Current.CancellationToken);
            Assert.Empty(heard.Ids);
            return true;
        });

        Assert.Equal([document.Id], heard.Ids);
    }

    [Fact]
    public async Task Inside_a_unit_of_work_the_events_are_left_to_the_command()
    {
        await using var provider = Provider(out var heard);
        await using var work = new Work();

        await WriteOutsideCommand.RunAsync(Scopes(provider), () =>
        {
            _ = new Document().Write();
            return Task.FromResult(true);
        });

        Assert.Empty(heard.Ids);
    }

    private static IServiceScopeFactory Scopes(IServiceProvider provider) => provider.GetRequiredService<IServiceScopeFactory>();

    private static ServiceProvider Provider(out Heard heard, Action<IServiceCollection>? more = null)
    {
        var said = heard = new Heard();
        var services = new ServiceCollection().AddSingleton(said);
        more?.Invoke(services);
        return services
            .AddEventHandlers(handlers => handlers.AddScoped<IDomainEventHandler<Written>, Hears>())
            .BuildServiceProvider();
    }
}
