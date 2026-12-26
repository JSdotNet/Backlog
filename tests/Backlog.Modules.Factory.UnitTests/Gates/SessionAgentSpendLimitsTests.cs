using Backlog.Modules.Factory.Gates;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Factory.UnitTests.Gates;

/// <summary>
/// The spend a project manager's approval is checked against (local ADR 0094 §17 and §18), as
/// Sessions' limits read it: the day's budget and the run's entry's cap.
/// </summary>
public sealed class SessionAgentSpendLimitsTests
{
    private static readonly Guid Entry = Guid.Parse("5a1c2a4e-3f0b-4a59-9d3e-0c3f1b2a7e10");
    private static readonly DateOnly Today = new(2026, 12, 16);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Inside_budget_and_cap_nothing_is_reached()
    {
        var spend = new SessionAgentSpendLimits(() => new FixedLimits(Reading(budget: 1_000, cap: 500, today: 999, entry: 499)));

        Assert.Equal(new AgentSpendReading(BudgetReached: false, CapReached: false), await spend.ReadAsync(Entry, Cancellation));
    }

    [Fact]
    public async Task The_days_budget_spent_reads_as_reached()
    {
        var spend = new SessionAgentSpendLimits(() => new FixedLimits(Reading(budget: 1_000, cap: null, today: 1_000, entry: 0)));

        Assert.Equal(new AgentSpendReading(BudgetReached: true, CapReached: false), await spend.ReadAsync(Entry, Cancellation));
    }

    [Fact]
    public async Task The_entrys_cap_spent_reads_as_reached_and_a_run_with_no_entry_has_none()
    {
        var spend = new SessionAgentSpendLimits(() => new FixedLimits(Reading(budget: null, cap: 500, today: 0, entry: 500)));

        Assert.Equal(new AgentSpendReading(BudgetReached: false, CapReached: true), await spend.ReadAsync(Entry, Cancellation));
        Assert.Equal(new AgentSpendReading(BudgetReached: false, CapReached: false), await spend.ReadAsync(null, Cancellation));
    }

    [Fact]
    public async Task A_host_with_no_limits_reads_as_unknown()
    {
        var spend = new SessionAgentSpendLimits(() => null);

        Assert.Null(await spend.ReadAsync(Entry, Cancellation));
    }

    private static AgentLimitsReading Reading(long? budget, long? cap, long today, long entry) =>
        new(
            AgentLimitSettings.None with { DailyBudgetTokens = budget, ItemCapTokens = cap },
            today,
            new Dictionary<Guid, long> { [Entry] = entry },
            [],
            Today);

    private sealed class FixedLimits(AgentLimitsReading reading) : IAgentLimitsReader
    {
        public Task<AgentLimitsReading> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(reading);

        public Task<AgentLimitSettings> ReadSettingsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(reading.Settings);
    }
}
