using Backlog.Desktop.UI.Shell;
using Backlog.Modules.Sessions.Abstractions;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Factory map's figures as the desktop host reads them (local ADR 0079 §2): the delivery
/// runs placed in the repository — by the repository they named, else their worktree's clone —
/// counted for today's tokens, the runs under way and the failures in a row.
/// </summary>
public sealed class ShellFactoryReadsTests
{
    private const string Alias = "lets-bbq";
    private const string FullName = "JSdotnet/lets-bbq";

    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private static DeliveryRun Run(string id, string status, DateTimeOffset updatedAt, string? repository = FullName, string worktree = "D:/w/other", long tokens = 0) =>
        new(
            id, "backlog", worktree, "w", "env", "Environment", "flow-code", id, status, null, [],
            updatedAt.AddHours(-1), updatedAt, [],
            new DeliveryRunTokenUsage(new DeliveryRunTokens(1, tokens, 0, 0, 0, 0), new DeliveryRunTokens(0, 0, 0, 0, 0, 0), [], []),
            null, [], [])
        {
            Repository = repository,
        };

    private static ShellFactoryReads Reads(params DeliveryRun[] runs) =>
        new(
            repository => repository is FullName or Alias ? Alias : null,
            alias => alias == Alias ? FullName : null,
            notificationRepositories: null,
            centre: null,
            requests: null,
            new Runs(runs),
            new Worktrees(),
            pullRequests: null,
            new FakeTimeProvider(Now));

    [Fact]
    public async Task The_figures_count_today_the_runs_under_way_and_the_failures_in_a_row()
    {
        var reads = Reads(
            Run("a", "in_progress", Now.AddMinutes(-5), tokens: 100_000),
            Run("b", "blocked", Now.AddHours(-2), tokens: 50_000),
            Run("c", "failed", Now.AddHours(-3)),
            Run("d", "done", Now.AddHours(-4)),
            Run("e", "blocked", Now.AddHours(-5)),
            Run("old", "done", Now.AddDays(-2), tokens: 900_000),
            Run("elsewhere", "in_progress", Now, repository: "JSdotNet/Backlog", tokens: 1_000),
            Run("by-worktree", "in_progress", Now, repository: null, worktree: "D:/clones/lets-bbq", tokens: 10_000));

        var figures = await reads.FiguresAsync(Alias, TestContext.Current.CancellationToken);

        Assert.Equal(160_000, figures.SpentToday);
        Assert.Equal(2, figures.AgentsWorking);
        Assert.Equal(2, figures.FailuresInARow);
        Assert.Null(figures.OpenPullRequests);
    }

    [Fact]
    public async Task Without_a_run_source_every_run_figure_is_unknown()
    {
        var reads = new ShellFactoryReads(_ => Alias, _ => FullName, null, null, null, null, null, null);

        var figures = await reads.FiguresAsync(Alias, TestContext.Current.CancellationToken);

        Assert.Null(figures.SpentToday);
        Assert.Null(figures.AgentsWorking);
        Assert.Null(figures.FailuresInARow);
    }

    private sealed class Runs(IReadOnlyList<DeliveryRun> runs) : IDeliveryRunSource
    {
        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DeliveryRunCatalog(runs, []));
    }

    private sealed class Worktrees : ISessionRepositoryResolver
    {
        public string? RepositoryOf(string workingFolder) =>
            workingFolder.StartsWith("D:/clones/lets-bbq", StringComparison.Ordinal) ? FullName : null;
    }
}
