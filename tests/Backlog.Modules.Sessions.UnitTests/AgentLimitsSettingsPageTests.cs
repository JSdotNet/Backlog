using Backlog.Modules.Sessions.UI;
using Backlog.Tests;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The Agent limits settings page (local ADR 0094 §18–§20): the budget and cap saved as typed and
/// a figure that is not a whole number refused with nothing saved; Stop all agents sets the kill
/// switch and Release clears it; a paused repository listed with its Resume.
/// </summary>
public sealed class AgentLimitsSettingsPageTests
{
    private static (BunitContext Context, InMemoryAgentLimitStore Store) Context()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var store = new InMemoryAgentLimitStore();
        context.Services.AddSingleton<IAgentLimitStore>(store);

        return (context, store);
    }

    [Fact]
    public async Task The_budget_and_cap_are_saved_as_typed_and_empty_is_none()
    {
        var (context, store) = Context();
        using var _context = context;

        var page = context.Render<AgentLimitsSettingsPage>();

        page.Find("input[data-testid='agent-budget-daily']").Change("5,000,000");
        page.Find("input[data-testid='agent-budget-cap']").Change("800000");

        var saved = await store.GetAsync(TestContext.Current.CancellationToken);
        Assert.Equal(5_000_000, saved.DailyBudgetTokens);
        Assert.Equal(800_000, saved.ItemCapTokens);
        page.WaitForAssertion(() => Assert.Contains("Saved", page.Find("[data-testid='agent-budget-status']").TextContent));

        page.Find("input[data-testid='agent-budget-daily']").Change("");

        Assert.Null((await store.GetAsync(TestContext.Current.CancellationToken)).DailyBudgetTokens);
    }

    [Fact]
    public async Task A_figure_that_is_not_a_whole_number_is_refused_and_nothing_is_saved()
    {
        var (context, store) = Context();
        using var _context = context;
        await store.SetBudgetAsync(1_000, null, TestContext.Current.CancellationToken);

        var page = context.Render<AgentLimitsSettingsPage>();

        Assert.Equal("1000", page.Find("input[data-testid='agent-budget-daily']").GetAttribute("value"));

        page.Find("input[data-testid='agent-budget-daily']").Change("lots");

        Assert.Contains("is not a number of tokens", page.Find("[data-testid='agent-budget-status']").TextContent);
        Assert.Equal(1_000, (await store.GetAsync(TestContext.Current.CancellationToken)).DailyBudgetTokens);
    }

    [Fact]
    public async Task Stop_all_agents_sets_the_kill_switch_and_release_clears_it()
    {
        var (context, store) = Context();
        using var _context = context;

        var page = context.Render<AgentLimitsSettingsPage>();

        page.Find("[data-testid='agent-kill-switch-stop']").Click();

        page.WaitForAssertion(() => Assert.StartsWith("On", page.Find("[data-testid='agent-kill-switch-state']").TextContent, StringComparison.Ordinal));
        Assert.True((await store.GetAsync(TestContext.Current.CancellationToken)).KillSwitch);

        page.Find("[data-testid='agent-kill-switch-release']").Click();

        page.WaitForAssertion(() => Assert.StartsWith("Off", page.Find("[data-testid='agent-kill-switch-state']").TextContent, StringComparison.Ordinal));
        Assert.False((await store.GetAsync(TestContext.Current.CancellationToken)).KillSwitch);
    }

    [Fact]
    public async Task A_paused_repository_is_listed_and_resumed()
    {
        var (context, store) = Context();
        using var _context = context;
        var reader = new PausedReader(store, "JSdotNet/Backlog");
        context.Services.AddSingleton<IAgentLimitsReader>(reader);

        var page = context.Render<AgentLimitsSettingsPage>();

        Assert.Contains("JSdotNet/Backlog", page.Find("[data-testid='agent-paused-row']").TextContent);

        page.Find("[data-testid='agent-paused-resume']").Click();

        page.WaitForAssertion(() => Assert.NotNull(page.Find("[data-testid='agent-paused-empty']")));
        Assert.Contains("JSdotNet/Backlog", (await store.GetAsync(TestContext.Current.CancellationToken)).ResumedAt.Keys);
    }

    [Theory]
    [InlineData("", null, true)]
    [InlineData("5000000", 5_000_000L, true)]
    [InlineData(" 5.000.000 ", 5_000_000L, true)]
    [InlineData("5 000 000", 5_000_000L, true)]
    [InlineData("5_000_000", 5_000_000L, true)]
    [InlineData("1.5", null, false)]
    [InlineData("5 000_000", null, false)]
    [InlineData("50,00", null, false)]
    [InlineData("0", null, false)]
    [InlineData("-5", null, false)]
    [InlineData("1.5e6", null, false)]
    public void A_figure_reads_as_a_whole_number_of_tokens_above_zero(string typed, long? expected, bool reads)
    {
        var error = AgentLimitsSettingsPage.Parse(typed, "The daily budget", out var tokens);

        Assert.Equal(reads, error is null);
        Assert.Equal(expected, tokens);
    }

    /// <summary>Pauses one repository until the store records its resume.</summary>
    private sealed class PausedReader(IAgentLimitStore store, string repository) : IAgentLimitsReader
    {
        public async Task<AgentLimitsReading> ReadAsync(CancellationToken cancellationToken = default)
        {
            var settings = await store.GetAsync(cancellationToken);
            IReadOnlyList<PausedRepository> paused = settings.ResumedAt.ContainsKey(repository)
                ? []
                : [new PausedRepository(repository, 3, DateTimeOffset.UtcNow)];

            return new AgentLimitsReading(settings, null, new Dictionary<Guid, long>(), paused, DateOnly.FromDateTime(DateTime.UtcNow));
        }

        public Task<AgentLimitSettings> ReadSettingsAsync(CancellationToken cancellationToken = default) =>
            store.GetAsync(cancellationToken);
    }
}
