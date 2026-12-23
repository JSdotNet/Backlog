using System.Reflection;

using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Insights.Extensions;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.UnitTests.UseCases;

/// <summary>
/// The surface's reads and refreshes are the Insights use cases (local ADR 0085 §6): each is
/// published in its Contracts and handled over the derivation that computes it. A refresh drops the
/// derivation's own cache and writes nothing to <c>backlog.db</c>, so it begins no unit of work
/// (local ADR 0086 §5), and the pipeline sends it without one.
/// </summary>
public sealed class InsightsUseCaseTests
{
    /// <summary>Every command Insights publishes: a nested <c>Command</c> of a public static class in
    /// its Contracts.</summary>
    public static TheoryData<Type> Commands() =>
    [
        .. typeof(GetNeedsYou).Assembly.GetTypes()
            .Where(type => type is { IsNested: true, Name: "Command" } && type.DeclaringType is { IsAbstract: true, IsSealed: true })
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
    ];

    [Fact]
    public void Insights_has_commands_to_hold_to_the_rule() =>
        Assert.True(Commands().Count >= 4, $"Only {Commands().Count} Insights commands found.");

    [Theory]
    [MemberData(nameof(Commands))]
    public void Every_insights_command_begins_no_unit_of_work_and_says_why(Type command)
    {
        var outside = command.GetCustomAttribute<OutsideUnitOfWorkAttribute>();

        Assert.NotNull(outside);
        Assert.Equal(InsightsUseCases.ACacheOfItsOwn, outside.Reason);
    }

    /// <summary>
    /// Sent through the pipeline of a host whose unit of work would refuse to begin, a read answers
    /// what the derivation answers for the scope it was sent, and a refresh drops that scope's cache.
    /// </summary>
    [Fact]
    public async Task A_use_case_reaches_the_derivation_without_beginning_a_unit_of_work()
    {
        var derivation = new RecordingProductivity();
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IUnitOfWorkFactory, RefusingUnitOfWorkFactory>()
            .AddSingleton<IProductivityInsights>(derivation)
            .AddInsightsUseCases()
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var cancellationToken = TestContext.Current.CancellationToken;
        var asked = new InsightsScope(Period: InsightsPeriod.FourWeeks, MachineId: "pc-1");

        var headline = await services.GetRequiredService<IQueryHandler<GetProductivityHeadline.Query, InsightResult<ProductivityHeadline>>>()
            .Handle(new GetProductivityHeadline.Query(asked), cancellationToken);
        await services.GetRequiredService<ICommandHandler<RefreshProductivity.Command>>()
            .Handle(new RefreshProductivity.Command(asked), cancellationToken);

        Assert.Same(RecordingProductivity.Headline, headline);
        Assert.Equal([asked], derivation.Asked);
        Assert.Equal([asked], derivation.Invalidated);
    }

    private sealed class RecordingProductivity : IProductivityInsights
    {
        public static readonly InsightResult<ProductivityHeadline> Headline =
            InsightResult<ProductivityHeadline>.Ready(new ProductivityHeadline(3, 1, 0.1m, null, [], [], []));

        public List<InsightsScope> Asked { get; } = [];

        public List<InsightsScope> Invalidated { get; } = [];

        public Task<InsightResult<ProductivityHeadline>> GetHeadlineAsync(InsightsScope scope, CancellationToken cancellationToken = default)
        {
            Asked.Add(scope);
            return Task.FromResult(Headline);
        }

        public Task<InsightResult<ProductivityScoreInsight>> GetScoreAsync(InsightsScope scope, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<InsightResult<ReworkInsight>> GetReworkAsync(InsightsScope scope, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Invalidate(InsightsScope scope) => Invalidated.Add(scope);
    }

    /// <summary>A host's unit of work that refuses to begin, so a command that asked for one fails
    /// the test rather than passing it.</summary>
    private sealed class RefusingUnitOfWorkFactory : IUnitOfWorkFactory
    {
        public UnitOfWork Begin() =>
            throw new InvalidOperationException("An Insights command began a unit of work; what it changes is not backlog.db.");
    }
}
