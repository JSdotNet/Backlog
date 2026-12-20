using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Factory.UnitTests.Sequencing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Shipping;

/// <summary>
/// The Factory map's pause and Resume (local ADR 0094 §27): a pause read by the repository's
/// alias, and a pause after failures in a row lifted by the person in one click, its time
/// recorded and the person told; a red target's pause is not the person's to lift there.
/// </summary>
public sealed class FactoryPausesTests
{
    private const string Alias = "example";
    private const string Repository = "JSdotNet/Example";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPauses _pauses = new();
    private readonly FakePauseNotices _notices = new();
    private readonly FactoryPauses _factory;

    public FactoryPausesTests()
    {
        _factory = new FactoryPauses(_pauses, _notices, alias => alias == Alias ? Repository : null, _time);
    }

    [Fact]
    public async Task A_failures_pause_is_shown_by_alias_and_resumed_by_the_person()
    {
        var pause = new RepositoryPause(Repository, "main", 0, "Its last 3 runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow);
        _pauses.Pause(pause);
        _time.Advance(TimeSpan.FromHours(1));

        var shown = _factory.Find(Alias)!;
        var resumed = await _factory.ResumeAsync(Alias, Cancellation);

        Assert.True(shown.ResumedByPerson);
        Assert.Equal("Its last 3 runs stopped blocked.", shown.Reason);
        Assert.True(resumed);
        Assert.Null(_pauses.Find(Repository));
        Assert.Null(_factory.Find(Alias));
        Assert.Equal(_time.GetUtcNow(), _pauses.LastResumedAt(Repository));
        Assert.Equal(pause, Assert.Single(_notices.Resumed));
    }

    [Fact]
    public async Task A_red_targets_pause_is_shown_but_not_resumed_by_the_person()
    {
        _pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));

        var resumed = await _factory.ResumeAsync(Alias, Cancellation);

        Assert.False(_factory.Find(Alias)!.ResumedByPerson);
        Assert.False(resumed);
        Assert.NotNull(_pauses.Find(Repository));
        Assert.Null(_pauses.LastResumedAt(Repository));
        Assert.Empty(_notices.Resumed);
    }

    /// <summary>The person's Resume lifts the failures pause only: a red target's pause kept
    /// beneath it stays in force, shown as one the person cannot resume.</summary>
    [Fact]
    public async Task Resume_leaves_a_red_targets_pause_kept_beneath_the_failures_pause()
    {
        _pauses.Pause(new RepositoryPause(Repository, "main", 0, "Its last 3 runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow));
        _pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));

        Assert.True(_factory.Find(Alias)!.ResumedByPerson);
        Assert.True(await _factory.ResumeAsync(Alias, Cancellation));

        var left = _factory.Find(Alias)!;
        Assert.False(left.ResumedByPerson);
        Assert.Equal("main turned red.", left.Reason);
        Assert.False(await _factory.ResumeAsync(Alias, Cancellation));
        Assert.Equal(PauseCause.FailuresInARow, Assert.Single(_notices.Resumed).Cause);
    }

    [Fact]
    public async Task A_repository_that_runs_or_is_unknown_has_no_pause_and_nothing_to_resume()
    {
        Assert.Null(_factory.Find(Alias));
        Assert.Null(_factory.Find("unknown"));
        Assert.False(await _factory.ResumeAsync(Alias, Cancellation));
        Assert.False(await _factory.ResumeAsync("unknown", Cancellation));
    }
}
