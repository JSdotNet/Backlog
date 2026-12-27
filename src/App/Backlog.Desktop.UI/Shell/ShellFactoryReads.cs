using Backlog.Modules.Factory.UI;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// What the Factory map reads beside its own records, answered here where the Sessions and
/// Repositories vocabularies meet: the four run figures for the repository (a run placed by
/// the repository it named, else the clone its worktree lies in) and its open pull requests.
/// A port this head did not compose, or a read that fails, leaves its figure unknown.
/// </summary>
/// <remarks>Decision: local ADR 0094 §23</remarks>
/// <param name="aliasOf">The configured alias for <c>owner/name</c> or an alias; null if unknown.</param>
/// <param name="fullNameOf">The <c>owner/name</c> of a repository named by its alias, or null.</param>
/// <param name="runs">The delivery runs on this machine, or null.</param>
/// <param name="worktrees">Which registered clone a run's worktree lies in, or null.</param>
/// <param name="sessions">The agent sessions, or null.</param>
/// <param name="pullRequests">The open pull requests, or null.</param>
/// <param name="clock">Where today comes from.</param>
public sealed class ShellFactoryReads(
    Func<string?, string?> aliasOf,
    Func<string?, string?> fullNameOf,
    IDeliveryRunSource? runs,
    ISessionRepositoryResolver? worktrees,
    IAgentSessionSource? sessions,
    IPullRequests? pullRequests,
    TimeProvider? clock = null)
{
    private readonly Func<string?, string?> _aliasOf = aliasOf ?? throw new ArgumentNullException(nameof(aliasOf));
    private readonly Func<string?, string?> _fullNameOf = fullNameOf ?? throw new ArgumentNullException(nameof(fullNameOf));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>The run statuses a dashboard writes for a run that stopped short: what the
    /// failures in a row count.</summary>
    internal static readonly IReadOnlySet<string> Failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "blocked", "failed", "error" };

    /// <summary>The wiring the Factory tab reads, with every read this head can answer.</summary>
    public FactorySurfaceWiring Fill(FactorySurfaceWiring wiring)
    {
        ArgumentNullException.ThrowIfNull(wiring);

        wiring.Figures = FiguresAsync;
        return wiring;
    }

    /// <summary>The four figures of <paramref name="alias"/>.</summary>
    public async Task<FactoryFigures> FiguresAsync(string alias, CancellationToken cancellationToken)
    {
        var (spent, working, failures) = await RunFiguresAsync(alias, cancellationToken).ConfigureAwait(true);
        var open = await OpenPullRequestsAsync(alias, cancellationToken).ConfigureAwait(true);
        return new FactoryFigures(spent, working, open, failures);
    }

    private async Task<(long? Spent, int? Working, int? Failures)> RunFiguresAsync(string alias, CancellationToken cancellationToken)
    {
        if (runs is null) return (null, null, null);

        DeliveryRunCatalog catalog;
        try
        {
            catalog = await runs.GetRunsAsync(cancellationToken).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A catalog that cannot be read leaves its figures unknown.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return (null, null, null);
        }

        var mine = catalog.Runs
            .Where(run => string.Equals(_aliasOf(RepositoryOf(run)), alias, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var today = _clock.GetLocalNow().Date;
        var spent = mine
            .Where(run => TimeZoneInfo.ConvertTime(run.UpdatedAt, _clock.LocalTimeZone).Date == today && run.TokenUsage is not null)
            .Sum(run => run.TokenUsage!.Total.InputTokens + run.TokenUsage.Total.OutputTokens + run.TokenUsage.Total.ReasoningTokens);
        var working = await WorkingAsync(mine, cancellationToken).ConfigureAwait(true);
        var failures = mine
            .Where(run => !run.InProgress)
            .OrderByDescending(run => run.UpdatedAt)
            .TakeWhile(run => Failed.Contains(run.Status))
            .Count();

        return (spent, working, failures);
    }

    /// <summary>How many agents work on <paramref name="mine"/>; null when any session source
    /// cannot be read.</summary>
    private async Task<int?> WorkingAsync(IReadOnlyList<DeliveryRun> mine, CancellationToken cancellationToken)
    {
        if (sessions is null) return null;

        try
        {
            // On the pool: a warm cache answers synchronously off the disk, and the page asks
            // on every tick.
            var catalog = await Task.Run(() => sessions.GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken), cancellationToken).ConfigureAwait(true);
            return catalog.Unreadable.Count > 0 ? null : WorkingAgents.On(mine, catalog.Sessions).Count;
        }
#pragma warning disable CA1031 // Sessions that cannot be read leave their figure unknown.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private string? RepositoryOf(DeliveryRun run) =>
        !string.IsNullOrWhiteSpace(run.Repository) ? run.Repository
        : string.IsNullOrWhiteSpace(run.Worktree) ? null
        : worktrees?.RepositoryOf(run.Worktree);

    private async Task<int?> OpenPullRequestsAsync(string alias, CancellationToken cancellationToken)
    {
        if (pullRequests is null || _fullNameOf(alias) is not { } fullName) return null;

        try
        {
            var listing = await pullRequests.ListOpenAsync([fullName], cancellationToken: cancellationToken).ConfigureAwait(true);
            if (listing.Failures.Any(failure => string.Equals(failure.RepositoryFullName, fullName, StringComparison.OrdinalIgnoreCase))) return null;

            return listing.PullRequests.Count(pull => string.Equals(pull.RepositoryFullName, fullName, StringComparison.OrdinalIgnoreCase));
        }
#pragma warning disable CA1031 // A listing that cannot be read leaves its figure unknown.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return null;
        }
    }
}
