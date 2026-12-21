using System.Collections.Concurrent;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Repositories.Contracts;
using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Sessions.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Desktop.UI.PullRequests;

/// <summary>
/// Tells Notifications when a session's pull request, read through Repositories' contract
/// (<see cref="IPullRequests"/>, local ADR 0102), ends
/// (<c>.devbook/domain/notifications/domain.md#subject</c>, <c>sessions / pull-request</c>):
/// a read finding it merged or closed closes every notification about it, once per process, with
/// <see cref="SessionNotificationSubjects.PullRequestMergedReason"/> or
/// <see cref="SessionNotificationSubjects.PullRequestClosedReason"/>. It also answers
/// <see cref="ISessionPullRequestStates"/> with the same read by number, through the one cache.
/// </summary>
/// <param name="pullRequests">The contract, resolved per call; null reads nothing.</param>
public sealed partial class PullRequestSubjects(
    Func<IPullRequests?> pullRequests,
    Func<NotificationPublishing?> notifications,
    ILogger<PullRequestSubjects>? logger = null) : ISessionPullRequestStates
{
    private readonly Func<IPullRequests?> _pullRequests = pullRequests ?? throw new ArgumentNullException(nameof(pullRequests));
    private readonly Func<NotificationPublishing?> _notifications = notifications ?? throw new ArgumentNullException(nameof(notifications));
    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;
    private readonly ConcurrentDictionary<string, bool> _ended = new(StringComparer.Ordinal);

    /// <summary>Closes the notifications about <paramref name="pull"/> when the reading
    /// found it merged or closed and this process has not closed them already.</summary>
    public async Task ObserveAsync(PullRequestStatus pull, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pull);

        if (pull.IsOpen || pull.Number <= 0 || string.IsNullOrWhiteSpace(pull.RepositoryFullName)) return;

        var id = SessionNotificationSubjects.PullRequestId(pull.RepositoryFullName, pull.Number);
        if (!_ended.TryAdd(id, true)) return;

        var subject = new NotificationSubject(SessionNotificationSubjects.Context, SessionNotificationSubjects.PullRequest, id);

        try
        {
            if (_notifications() is not { } port) return;

            var reason = pull.State == PullRequestState.Merged
                ? SessionNotificationSubjects.PullRequestMergedReason
                : SessionNotificationSubjects.PullRequestClosedReason;

            var closed = await port.CloseForSubject.Handle(new CloseNotificationsForSubject.Command(subject, reason), cancellationToken).ToCountAsync().ConfigureAwait(false);
            if (closed is Failure { Error: var firstError }) LogNotificationsNotClosed(_logger, id, firstError.Message);
        }
        catch (Exception exception)
        {
            // Let the next reading try again rather than remember an end it never reported.
            _ended.TryRemove(id, out _);
            LogClosingNotificationsFailed(_logger, exception, id);
        }
    }

    /// <summary>Read by number, whatever state it is in. Null without the contract, for
    /// an archived repository nothing was kept for, or when GitHub did not answer for it.</summary>
    public async Task<SessionPullRequestState?> StateAsync(string repository, int number, CancellationToken cancellationToken = default)
    {
        if (_pullRequests() is not { } contract || string.IsNullOrWhiteSpace(repository) || number <= 0) return null;

        var listing = await contract.ReadAsync([new PullRequestReference(repository.Trim(), number)], cancellationToken: cancellationToken).ConfigureAwait(false);
        var found = listing.PullRequests.FirstOrDefault(candidate => candidate.Reference.Names(repository, number));

        return found?.State switch
        {
            PullRequestState.Open => SessionPullRequestState.Open,
            PullRequestState.Draft => SessionPullRequestState.Draft,
            PullRequestState.Merged => SessionPullRequestState.Merged,
            PullRequestState.Closed => SessionPullRequestState.Closed,
            _ => null
        };
    }

    /// <inheritdoc />
    public async Task<SessionPullRequestSize?> SizeAsync(string repository, int number, CancellationToken cancellationToken = default)
    {
        if (_pullRequests() is not { } contract || string.IsNullOrWhiteSpace(repository) || number <= 0) return null;

        var listing = await contract.ReadAsync([new PullRequestReference(repository.Trim(), number)], cancellationToken: cancellationToken).ConfigureAwait(false);
        var found = listing.PullRequests.FirstOrDefault(candidate => candidate.Reference.Names(repository, number));

        return found is { Additions: { } added, Deletions: { } removed } ? new SessionPullRequestSize(added, removed) : null;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Notifications about pull request {Id} were not closed: {Error}")]
    private static partial void LogNotificationsNotClosed(ILogger logger, string id, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closing the notifications about pull request {Id} failed.")]
    private static partial void LogClosingNotificationsFailed(ILogger logger, Exception exception, string id);
}
