using System.Reflection;

using Backlog.Modules.Devbook.Extensions;
using Backlog.Modules.Devbook.UnitTests.Mcp;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Devbook.UnitTests.UseCases;

/// <summary>
/// A Devbook write enlists in no unit of work (local ADR 0086 §5): what it writes is a file of the
/// Devbook's own — a remark, a subject's state, a sync direction — and <c>devbook.db</c> is an index
/// rebuilt from those files, so neither is <c>backlog.db</c> and no transaction holds them. Every
/// Devbook command says so, and the pipeline sends it without beginning one.
/// </summary>
public sealed class DevbookUnitOfWorkTests
{
    private static readonly Assembly[] DevbookAssemblies =
    [
        typeof(ReadChapter).Assembly,
        typeof(AddRemark).Assembly,
    ];

    /// <summary>Every command the Devbook's use cases take: a nested <c>Command</c> of a public
    /// static class in the module or its Contracts.</summary>
    public static TheoryData<Type> Commands() =>
    [
        .. DevbookAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsNested: true, Name: "Command" } && type.DeclaringType is { IsAbstract: true, IsSealed: true })
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
    ];

    [Fact]
    public void The_devbook_has_commands_to_hold_to_the_rule() =>
        Assert.True(Commands().Count >= 15, $"Only {Commands().Count} Devbook commands found.");

    [Theory]
    [MemberData(nameof(Commands))]
    public void Every_devbook_command_begins_no_unit_of_work_and_says_why(Type command)
    {
        var outside = command.GetCustomAttribute<OutsideUnitOfWorkAttribute>();

        Assert.NotNull(outside);
        Assert.Equal(DevbookUseCases.AStoreOfItsOwn, outside.Reason);
    }

    /// <summary>
    /// Sent through the pipeline of a host whose unit of work would refuse to begin, a remark, a
    /// subject's state and a sync direction still land in their stores: the step lets each pass.
    /// </summary>
    [Fact]
    public async Task A_devbook_write_lands_in_its_store_without_beginning_a_unit_of_work()
    {
        var annotations = new FakeDevbookAnnotationStore { WritesAt = DateTimeOffset.UnixEpoch };
        var subjects = new FakeDevbookSubjectStateStore(TimeProvider.System);
        var directions = new FakeDevbookSyncDirectionStore();
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IUnitOfWorkFactory, RefusingUnitOfWorkFactory>()
            .AddSingleton<IDevbookAnnotationStore>(annotations)
            .AddSingleton<IDevbookSubjectStateStore>(subjects)
            .AddSingleton<IDevbookSyncDirectionStore>(directions)
            .AddSingleton<IDevbookFolderSource>(new FakeDevbookFolderSource(Path.GetTempPath()))
            .AddSingleton<IRepositoryDirectory>(new FakeRepositoryDirectory())
            .AddDevbookUseCases()
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var cancellationToken = TestContext.Current.CancellationToken;

        var added = await services.GetRequiredService<ICommandHandler<AddRemark.Command, DevbookAnnotation>>()
            .Handle(new AddRemark.Command("backlog", ".devbook/arc42/01-introduction.md", 2, "person"), cancellationToken);
        await services.GetRequiredService<ICommandHandler<EditRemark.Command>>()
            .Handle(new EditRemark.Command(added.Id, "Is this the word?"), cancellationToken);
        await services.GetRequiredService<ICommandHandler<SetRemarkResolved.Command>>()
            .Handle(new SetRemarkResolved.Command(added.Id, Resolved: true), cancellationToken);

        var debt = DevbookSubject.Debt(".arc42/tdr/0001-sync-lag.md");
        var outcome = await services.GetRequiredService<ICommandHandler<SetSubjectState.Command, DevbookSubjectOutcome>>()
            .Handle(new SetSubjectState.Command("backlog", debt, "planned", "person"), cancellationToken);
        var stated = await services.GetRequiredService<ICommandHandler<SetSyncDirection.Command, DevbookSyncStatement?>>()
            .Handle(new SetSyncDirection.Command("backlog", "domain/inbox/domain.md#inbox-item", "pull", "person"), cancellationToken);

        Assert.Equal(("Is this the word?", true), (annotations.Find(added.Id)!.Body, annotations.Find(added.Id)!.Resolved));
        Assert.False(outcome.IsRefused);
        Assert.Equal("planned", subjects.Get("backlog", debt)!.State);
        Assert.Equal("pull", stated!.Direction);
        Assert.Equal("pull", directions.Get("backlog", "domain/inbox/domain.md#inbox-item"));
    }

    /// <summary>A host's unit of work that refuses to begin, so a command that asked for one fails
    /// the test rather than passing it.</summary>
    private sealed class RefusingUnitOfWorkFactory : IUnitOfWorkFactory
    {
        public UnitOfWork Begin() =>
            throw new InvalidOperationException("A Devbook command began a unit of work; its stores are not backlog.db.");
    }
}
