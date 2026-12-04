using Backlog.Modules.Factory.UI;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.UI;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// What the Factory map reads beside its own records (local ADR 0079 §2), answered here where
/// the Notifications, Sessions and Repositories vocabularies meet; the map sees only the answers.
/// <list type="bullet">
/// <item>Needs you: the open notifications about the repository, worked out by
/// <see cref="NotificationRepositories"/> as the centre's own scope is. Each opens the centre on
/// itself, where it is answered: the map keeps no inbox and no answer of its own.</item>
/// <item>The four figures: from the delivery runs placed in the repository — by the repository
/// they named, else the registered clone their worktree lies in — the tokens moved by those
/// updated today, those under way, and the blocked or failed ones in a row, newest first; and the open
/// pull requests Repositories lists for it. A port this head did not compose, or a read that
/// fails, leaves its figure unknown.</item>
/// </list>
/// </summary>
/// <param name="aliasOf">The configured alias for a repository named as <c>owner/name</c> or by
/// its alias; null for one this workspace does not know.</param>
/// <param name="fullNameOf">The <c>owner/name</c> of a repository named by its alias, or null.</param>
/// <param name="notificationRepositories">Which repository each notification is about.</param>
/// <param name="centre">The notification centre, or null on a head without one.</param>
/// <param name="requests">Where a request to open the centre goes, or null.</param>
/// <param name="runs">The delivery runs on this machine, or null.</param>
/// <param name="worktrees">Which registered clone a run's worktree lies in, or null.</param>
/// <param name="pullRequests">The open pull requests, or null.</param>
/// <param name="clock">Where today comes from.</param>
public sealed class ShellFactoryReads(
    Func<string?, string?> aliasOf,
    Func<string?, string?> fullNameOf,
    Func<IReadOnlyList<NotificationView>, CancellationToken, Task<IReadOnlyDictionary<Guid, string?>>>? notificationRepositories,
    INotificationCentre? centre,
    NotificationCentreRequests? requests,
    IDeliveryRunSource? runs,
    ISessionRepositoryResolver? worktrees,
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

        if (centre is not null && notificationRepositories is not null)
        {
            wiring.NeedsYou = NeedsYouAsync;
            wiring.WatchNeeds = WatchNeeds;
        }

        if (requests is not null) wiring.OpenNotification = id => requests.Open(id);
        wiring.Figures = FiguresAsync;
        return wiring;
    }

    /// <summary>The open notifications about <paramref name="alias"/>, newest first.</summary>
    public async Task<IReadOnlyList<FactoryNeed>> NeedsYouAsync(string alias, CancellationToken cancellationToken)
    {
        if (centre is null || notificationRepositories is null) return [];

        var open = (await centre.ListAsync(cancellationToken).ConfigureAwait(true))
            .Where(notification => notification.IsOpen)
            .ToList();
        if (open.Count == 0) return [];

        var repositories = await notificationRepositories(open, cancellationToken).ConfigureAwait(true);
        return
        [
            .. open
                .Where(notification => repositories.TryGetValue(notification.Id, out var repository)
                    && string.Equals(repository, alias, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(notification => notification.CreatedAt)
                .Select(notification => new FactoryNeed(
                    notification.Id,
                    notification.Title,
                    string.IsNullOrWhiteSpace(notification.Summary) ? null : notification.Summary,
                    notification.IsOpenQuestion)),
        ];
    }

    private IDisposable WatchNeeds(Action changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        if (centre is null) return Watch.None;

        void Handler(object? sender, NotificationChanged change) => changed();
        centre.Changed += Handler;
        return new Watch(() => centre.Changed -= Handler);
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
        var working = mine.Count(run => run.InProgress);
        var failures = mine
            .Where(run => !run.InProgress)
            .OrderByDescending(run => run.UpdatedAt)
            .TakeWhile(run => Failed.Contains(run.Status))
            .Count();

        return (spent, working, failures);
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

    private sealed class Watch(Action stop) : IDisposable
    {
        public static Watch None { get; } = new(() => { });

        private Action? _stop = stop;

        public void Dispose() => Interlocked.Exchange(ref _stop, null)?.Invoke();
    }
}
