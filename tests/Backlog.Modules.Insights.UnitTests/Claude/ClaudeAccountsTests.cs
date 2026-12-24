using Backlog.Infrastructure.Claude;
using Backlog.Modules.Insights.Claude;
using Backlog.Modules.Insights.Contracts.Services;

using TechnologyCheck = Backlog.Infrastructure.Claude.ClaudeAccountCheck;
using TechnologyStep = Backlog.Infrastructure.Claude.ClaudeAccountCheckStep;

namespace Backlog.Modules.Insights.UnitTests.Claude;

/// <summary>
/// Insights' <see cref="IClaudeAccounts"/> over the Claude settings file (local ADR 0085 §5): what the
/// AI providers page edits is the file the spend source reads, and a host without the account
/// probe says so rather than passing a check it never ran.
/// </summary>
public sealed class ClaudeAccountsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-claude-accounts-tests");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void An_account_edited_through_the_port_is_kept_in_the_settings_file()
    {
        var path = _temp.Combine("claude.json");
        IClaudeAccounts accounts = new ClaudeAccounts(new ClaudeSettingsStore(path));
        var changes = 0;
        accounts.Changed += () => changes++;

        var id = accounts.Accounts[0].Id;
        Assert.Null(accounts.SetDisplayName(id, "Work"));

        Assert.True(changes > 0);
        var kept = new ClaudeAccounts(new ClaudeSettingsStore(path)).Account(id);
        Assert.Equal("Work", kept?.DisplayName);
        Assert.Equal(path, accounts.SettingsPath);
    }

    [Fact]
    public async Task A_host_without_the_probe_cannot_check_and_says_so()
    {
        IClaudeAccounts accounts = new ClaudeAccounts(new ClaudeSettingsStore(_temp.Combine("claude.json")));

        var check = await accounts.CheckAsync(accounts.Accounts[0].Id, Cancellation);

        Assert.False(accounts.CanCheck);
        Assert.False(check.Passed);
        Assert.Equal("This host cannot test a Claude account.", Assert.Single(check.Steps).Detail);
    }

    [Fact]
    public async Task The_probes_steps_reach_the_page_in_its_own_outcomes()
    {
        var probe = new AnsweringProbe(new TechnologyCheck(
        [
            new TechnologyStep("Admin API key", ClaudeCheckOutcome.Passed, "Accepted."),
            new TechnologyStep("Workspace", ClaudeCheckOutcome.Skipped, "None set."),
            new TechnologyStep("Usage report", ClaudeCheckOutcome.Failed, "Refused."),
        ]));
        IClaudeAccounts accounts = new ClaudeAccounts(new ClaudeSettingsStore(_temp.Combine("claude.json")), probe);

        var check = await accounts.CheckAsync(accounts.Accounts[0].Id, Cancellation);

        Assert.True(accounts.CanCheck);
        Assert.Equal(
            [ClaudeAccountCheckOutcome.Passed, ClaudeAccountCheckOutcome.Skipped, ClaudeAccountCheckOutcome.Failed],
            check.Steps.Select(step => step.Outcome));
        Assert.False(check.Passed);
    }

    public void Dispose() => _temp.Dispose();

    private sealed class AnsweringProbe(TechnologyCheck answer) : IClaudeAccountProbe
    {
        public Task<TechnologyCheck> CheckAsync(ClaudeAccount account, CancellationToken cancellationToken = default) =>
            Task.FromResult(answer);
    }
}
