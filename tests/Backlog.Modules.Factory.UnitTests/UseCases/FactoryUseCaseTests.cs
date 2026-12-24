using System.Reflection;

using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory.UnitTests.UseCases;

/// <summary>
/// The Factory's writes - the sequencer tools' and the Factory tab's - change this device's own JSON
/// files beside a repository, or open a pull request, never <c>backlog.db</c>, so each begins no unit
/// of work and says why (local ADR 0086 §5).
/// </summary>
public sealed class FactoryUseCaseTests
{
    /// <summary>Every command the Factory declares: a nested <c>Command</c> of a public static class,
    /// in its Contracts or the module.</summary>
    public static TheoryData<Type> Commands() =>
    [
        .. new[] { typeof(ReadFactoryConfiguration).Assembly, typeof(GetConfiguration).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsNested: true, Name: "Command" } && type.DeclaringType is { IsAbstract: true, IsSealed: true })
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
    ];

    [Fact]
    public void The_factory_has_commands_to_hold_to_the_rule() =>
        Assert.True(Commands().Count >= 11, $"Only {Commands().Count} Factory commands found.");

    [Theory]
    [MemberData(nameof(Commands))]
    public void Every_factory_command_begins_no_unit_of_work_and_says_why(Type command)
    {
        var outside = command.GetCustomAttribute<OutsideUnitOfWorkAttribute>();

        Assert.NotNull(outside);
        Assert.Equal(FactoryUseCases.AFileOfItsOwn, outside.Reason);
    }
}
