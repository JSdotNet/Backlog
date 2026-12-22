using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.Modules.Calendar.Extensions;
using Backlog.Modules.Calendar.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Calendar.UnitTests;

/// <summary>
/// The Plans layer's read policy (local ADR 0099 §4): a read of the roadmap's plans
/// gathers the backlog per plan, so the Calendar reads only when one is owed — on
/// arriving, after the plans or a feature changed, and on a new day — and a read that
/// fails leaves the tasks on the Calendar with no bars.
/// </summary>
public sealed class CalendarPlansLayerTests
{
    private static readonly DateOnly Today = new(2026, 11, 11);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_a_port_nothing_is_offered_read_or_started()
    {
        using var layer = new CalendarPlansLayer(null, null, null);

        Assert.False(layer.Offered);
        Assert.False(layer.Available);
        await layer.ReadIfOwedAsync(Today, Ct);
        Assert.Same(CalendarPlansDto.Empty, layer.Plans);
        Assert.Null(await layer.StartAsync("alpha", Today, Ct));
    }

    [Fact]
    public async Task The_first_read_is_owed_and_the_same_day_reads_once()
    {
        var port = new FakePlans();
        using var layer = Layer(port);

        await layer.ReadIfOwedAsync(Today, Ct);
        await layer.ReadIfOwedAsync(Today, Ct);

        Assert.Equal(1, port.Reads);
        Assert.Equal("Alpha", Assert.Single(layer.Plans.Windows).Title);
        Assert.True(layer.Available);
    }

    [Fact]
    public async Task A_new_day_reads_again()
    {
        var port = new FakePlans();
        using var layer = Layer(port);
        await layer.ReadIfOwedAsync(Today, Ct);

        await layer.ReadIfOwedAsync(Today.AddDays(1), Ct);

        Assert.Equal(2, port.Reads);
    }

    [Fact]
    public async Task Arriving_reads_again_whatever_was_read_before()
    {
        var port = new FakePlans();
        using var layer = Layer(port);
        await layer.ReadIfOwedAsync(Today, Ct);

        layer.Arrive();

        await layer.ReadIfOwedAsync(Today, Ct);
        Assert.Equal(2, port.Reads);
    }

    [Fact]
    public async Task A_change_from_the_port_owes_a_read_and_says_so()
    {
        var port = new FakePlans();
        using var layer = Layer(port);
        await layer.ReadIfOwedAsync(Today, Ct);
        var said = 0;
        layer.Changed += () => said++;

        port.RaiseChanged();

        Assert.Equal(1, said);
        await layer.ReadIfOwedAsync(Today, Ct);
        Assert.Equal(2, port.Reads);
    }

    /// <summary>Today's behaviour, kept: a failed read is <see cref="CalendarPlansDto.Empty"/>,
    /// which still says there is a roadmap, so the box stays and only the bars go.</summary>
    [Fact]
    public async Task A_read_that_fails_leaves_the_plans_empty_and_still_available()
    {
        var port = new FakePlans();
        using var layer = Layer(port);
        await layer.ReadIfOwedAsync(Today, Ct);

        port.Failure = new IOException("The roadmap could not be read.");
        await layer.ReadAsync(Today, Ct);

        Assert.Same(CalendarPlansDto.Empty, layer.Plans);
        Assert.True(layer.Available);
    }

    [Fact]
    public async Task A_cancelled_read_is_not_swallowed()
    {
        var port = new FakePlans { Failure = new OperationCanceledException() };
        using var layer = Layer(port);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => layer.ReadAsync(Today, Ct));
    }

    [Fact]
    public async Task A_start_passes_the_tag_and_day_and_answers_the_refusal()
    {
        var start = new FakeStart { Refusal = "+alpha is no longer waiting on the shelf." };
        using var layer = Layer(new FakePlans(), start);

        var refusal = await layer.StartAsync("alpha", Today.AddDays(3), Ct);

        Assert.Equal(new StartShelfPlan.Command("alpha", Today.AddDays(3)), start.Sent);
        Assert.Equal("+alpha is no longer waiting on the shelf.", refusal);
    }

    [Fact]
    public async Task A_start_that_lands_answers_no_refusal()
    {
        var start = new FakeStart();
        using var layer = Layer(new FakePlans(), start);

        Assert.Null(await layer.StartAsync("alpha", Today, Ct));
        Assert.NotNull(start.Sent);
    }

    [Fact]
    public void Disposing_stops_listening()
    {
        var port = new FakePlans();
        var layer = Layer(port);

        layer.Dispose();

        Assert.Equal(0, port.Listeners);
    }

    /// <summary>One layer per window, as the port it reads is: Scoped, resolved through a
    /// validating container with and without a port composed.</summary>
    [Fact]
    public void AddCalendarModule_resolves_one_layer_per_scope_and_is_safe_to_call_twice()
    {
        var services = new ServiceCollection().AddCalendarModule();
        var once = services.Count;
        services.AddCalendarModule();
        Assert.Equal(once, services.Count);

        services.AddScoped<ICalendarPlanReads, FakePlans>();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var layer = first.ServiceProvider.GetRequiredService<ICalendarPlansLayer>();

        Assert.True(layer.Offered);
        Assert.Same(layer, first.ServiceProvider.GetRequiredService<ICalendarPlansLayer>());
        Assert.NotSame(layer, second.ServiceProvider.GetRequiredService<ICalendarPlansLayer>());
    }

    [Fact]
    public void AddCalendarModule_without_a_port_resolves_a_layer_that_offers_no_plans()
    {
        using var provider = new ServiceCollection().AddCalendarModule()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        Assert.False(scope.ServiceProvider.GetRequiredService<ICalendarPlansLayer>().Offered);
    }

    /// <summary>The layer over <paramref name="port"/>, reading through the module's own query
    /// handler and starting through <paramref name="start"/>.</summary>
    private static CalendarPlansLayer Layer(FakePlans port, FakeStart? start = null) =>
        new(port, new GetCalendarPlans.Handler(port), start ?? new FakeStart());

    private sealed class FakeStart : ICommandHandler<StartShelfPlan.Command, Result>
    {
        public string? Refusal { get; init; }

        public StartShelfPlan.Command? Sent { get; private set; }

        public Task<Result> Handle(StartShelfPlan.Command command, CancellationToken cancellationToken = default)
        {
            Sent = command;
            return Task.FromResult(Refusal is { } refusal
                ? Result.Failure(Error.Conflict("calendar.plan.not_on_shelf", refusal))
                : Result.Success());
        }
    }

    private sealed class FakePlans : ICalendarPlanReads, ICalendarPlanChanges
    {
        public event Action? Changed;

        public int Reads { get; private set; }

        public CalendarPlansDto Answer { get; set; } = new(
            [new CalendarPlanWindowDto(Guid.NewGuid(), "Alpha", "alpha", Today, Today.AddDays(4), ["repo"], 1, 3)],
            [],
            []);

        public Exception? Failure { get; set; }

        public int Listeners => Changed?.GetInvocationList().Length ?? 0;

        public Task<CalendarPlansDto> ReadAsync(DateOnly today, CancellationToken cancellationToken = default)
        {
            Reads++;
            return Failure is { } failure ? Task.FromException<CalendarPlansDto>(failure) : Task.FromResult(Answer);
        }

        public void RaiseChanged() => Changed?.Invoke();
    }
}
