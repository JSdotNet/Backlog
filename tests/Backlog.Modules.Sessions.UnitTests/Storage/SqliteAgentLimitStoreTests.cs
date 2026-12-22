using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Storage;

/// <summary>
/// The agent limits in <c>backlog.db</c> (local ADR 0094 §18–§20): nothing set until the person
/// sets it, the budget and cap kept as set and cleared to none, the kill switch on with when and
/// off again, a resume per repository whatever its case — all surviving a fresh store over the
/// same file.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteAgentLimitStoreTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("backlog-sqlite-agent-limits");
    private readonly FakeTimeProvider _clock = new(Noon);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SqliteAgentLimitStore Store() => new(_temp.Path, _clock);

    [Fact]
    public async Task Nothing_is_set_until_the_person_sets_it()
    {
        var settings = await Store().GetAsync(Ct);

        Assert.Null(settings.DailyBudgetTokens);
        Assert.Null(settings.ItemCapTokens);
        Assert.False(settings.KillSwitch);
        Assert.Null(settings.KillSwitchSetAt);
        Assert.Empty(settings.ResumedAt);
    }

    [Fact]
    public async Task The_budget_and_cap_are_kept_and_cleared_to_none()
    {
        await Store().SetBudgetAsync(5_000_000, 800_000, Ct);

        var set = await Store().GetAsync(Ct);
        Assert.Equal(5_000_000, set.DailyBudgetTokens);
        Assert.Equal(800_000, set.ItemCapTokens);

        await Store().SetBudgetAsync(null, 800_000, Ct);

        var cleared = await Store().GetAsync(Ct);
        Assert.Null(cleared.DailyBudgetTokens);
        Assert.Equal(800_000, cleared.ItemCapTokens);
    }

    [Fact]
    public async Task A_budget_of_zero_is_refused_and_nothing_is_written()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Store().SetBudgetAsync(0, null, Ct));

        Assert.Null((await Store().GetAsync(Ct)).DailyBudgetTokens);
    }

    [Fact]
    public async Task The_kill_switch_turns_on_with_when_and_off_again_and_keeps_the_budget()
    {
        await Store().SetBudgetAsync(1_000, null, Ct);
        await Store().SetKillSwitchAsync(true, Ct);

        var on = await Store().GetAsync(Ct);
        Assert.True(on.KillSwitch);
        Assert.Equal(Noon, on.KillSwitchSetAt);
        Assert.Equal(1_000, on.DailyBudgetTokens);

        await Store().SetKillSwitchAsync(false, Ct);

        var off = await Store().GetAsync(Ct);
        Assert.False(off.KillSwitch);
        Assert.Null(off.KillSwitchSetAt);
        Assert.Equal(1_000, off.DailyBudgetTokens);
    }

    [Fact]
    public async Task A_resume_is_kept_per_repository_and_a_later_one_replaces_it()
    {
        await Store().ResumeRepositoryAsync(" JSdotNet/Backlog ", Ct);
        _clock.Advance(TimeSpan.FromHours(1));
        await Store().ResumeRepositoryAsync("jsdotnet/backlog", Ct);
        await Store().ResumeRepositoryAsync("JSdotNet/Other", Ct);

        var resumed = (await Store().GetAsync(Ct)).ResumedAt;

        Assert.Equal(2, resumed.Count);
        Assert.Equal(Noon.AddHours(1), resumed["JSdotNet/Backlog"]);
        Assert.Equal(Noon.AddHours(1), resumed["JSdotNet/Other"]);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }
}
