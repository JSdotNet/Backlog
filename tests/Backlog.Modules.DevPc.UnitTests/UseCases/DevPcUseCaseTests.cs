using System.Reflection;

using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.UnitTests.UseCases;

/// <summary>
/// The tools pane's reads and writes are Dev PC Management's use cases (local ADR 0085 §6): each is
/// published in its Contracts and handled over <see cref="IDevToolService"/>. A write changes this PC
/// - a CLI, the catalog JSON, the cache folder, the last-run record - never <c>backlog.db</c>, so it
/// begins no unit of work (local ADR 0086 §5), and the pipeline sends it without one.
/// </summary>
public sealed class DevPcUseCaseTests
{
    /// <summary>Every command Dev PC Management publishes: a nested <c>Command</c> of a public static
    /// class in its Contracts.</summary>
    public static TheoryData<Type> Commands() =>
    [
        .. typeof(ListDevTools).Assembly.GetTypes()
            .Where(type => type is { IsNested: true, Name: "Command" } && type.DeclaringType is { IsAbstract: true, IsSealed: true })
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
    ];

    [Fact]
    public void Dev_pc_has_commands_to_hold_to_the_rule() =>
        Assert.True(Commands().Count >= 13, $"Only {Commands().Count} Dev PC commands found.");

    [Theory]
    [MemberData(nameof(Commands))]
    public void Every_dev_pc_command_begins_no_unit_of_work_and_says_why(Type command)
    {
        var outside = command.GetCustomAttribute<OutsideUnitOfWorkAttribute>();

        Assert.NotNull(outside);
        Assert.Equal(DevPcUseCases.AFileOfItsOwn, outside.Reason);
    }

    /// <summary>
    /// Sent through the pipeline of a host whose unit of work would refuse to begin, the pane's
    /// writes still reach the port with the arguments the pane gave, and its reads answer what the
    /// port answers.
    /// </summary>
    [Fact]
    public async Task A_use_case_reaches_the_port_without_beginning_a_unit_of_work()
    {
        var tool = ToolsPaneTests.Tool("plugin:one", "One");
        var port = ToolsPaneTests.FakeDevToolService.With(tool);
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IUnitOfWorkFactory, RefusingUnitOfWorkFactory>()
            .AddSingleton<IDevToolService>(port)
            .AddDevPcUseCases()
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var cancellationToken = TestContext.Current.CancellationToken;

        var catalog = await services.GetRequiredService<IQueryHandler<ListDevTools.Query, DevToolCatalog>>()
            .Handle(new ListDevTools.Query(), cancellationToken);
        var updated = await services.GetRequiredService<ICommandHandler<UpdateDevTool.Command, DevToolActionResult>>()
            .Handle(new UpdateDevTool.Command("plugin:one"), cancellationToken);
        await services.GetRequiredService<ICommandHandler<AcknowledgeDevTool.Command, DevToolActionResult>>()
            .Handle(new AcknowledgeDevTool.Command("plugin:one", Acknowledged: false), cancellationToken);
        await services.GetRequiredService<ICommandHandler<FollowDevToolList.Command, DevToolActionResult>>()
            .Handle(new FollowDevToolList.Command("plugin:one"), cancellationToken);
        await services.GetRequiredService<ICommandHandler<RemoveDevTool.Command, DevToolActionResult>>()
            .Handle(new RemoveDevTool.Command("plugin:one"), cancellationToken);
        await services.GetRequiredService<ICommandHandler<ImportDevTools.Command, DevToolActionResult>>()
            .Handle(new ImportDevTools.Command("{}"), cancellationToken);

        Assert.Equal(["plugin:one"], catalog.Tools.Select(row => row.Key));
        Assert.True(updated.Succeeded);
        Assert.Equal(["plugin:one"], port.Updated);
        Assert.Equal([("plugin:one", false)], port.Acknowledgements);
        Assert.Equal(["plugin:one"], port.Followed);
        Assert.Equal(["plugin:one"], port.Removed);
        Assert.Equal(["{}"], port.Imported);
    }

    /// <summary>A host's unit of work that refuses to begin, so a command that asked for one fails
    /// the test rather than passing it.</summary>
    private sealed class RefusingUnitOfWorkFactory : IUnitOfWorkFactory
    {
        public UnitOfWork Begin() =>
            throw new InvalidOperationException("A Dev PC command began a unit of work; what it changes is not backlog.db.");
    }
}
