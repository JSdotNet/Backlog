using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Collections.Concurrent;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// The session list as every consumer reads it, closing a session's notifications when it
/// ends: the last reading had it open in the Claude desktop app and this one finds it
/// archived, or it has no desktop record in two full readings in a row, since a record
/// being rewritten reads as none for a moment. Missing from a reading is no end: capped
/// readings leave sessions out. The startup probe catches one archived before this process
/// saw it open.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/domain.md#subject</remarks>
internal sealed partial class SessionEndWatchingSource(
    IAgentSessionSource inner,
    Func<NotificationPublishing?> notifications,
    ILogger? logger = null,
    Func<QuestionRelay?>? relay = null) : IAgentSessionSource
{
    private readonly ILogger _logger = logger ?? NullLogger.Instance;

    /// <summary>The sessions the last reading found open, by agent and id; true once a
    /// reading has found one of them without its desktop record.</summary>
    private readonly ConcurrentDictionary<(AgentSessionKind Kind, string Id), bool> _open = new();

    public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
        GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);

    public async Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default)
    {
        var catalog = await inner.GetSessionsAsync(query, cancellationToken).ConfigureAwait(false);
        var complete = catalog.Unreadable.Count == 0;

        foreach (var session in catalog.Sessions)
        {
            var key = (session.Kind, session.Id);

            switch (session.Archived)
            {
                case false:
                    _open[key] = false;
                    continue;

                case true when _open.TryRemove(key, out _):
                    await CloseAsync(session.Id, cancellationToken).ConfigureAwait(false);
                    continue;

                case null when complete && session.Origin is AgentSessionOrigin.Local && _open.TryGetValue(key, out var missedOnce):
                    if (!missedOnce)
                    {
                        _open[key] = true;
                    }
                    else if (_open.TryRemove(key, out _))
                    {
                        await CloseAsync(session.Id, cancellationToken).ConfigureAwait(false);
                    }

                    continue;
            }
        }

        return catalog;
    }

    private async Task CloseAsync(string id, CancellationToken cancellationToken)
    {
        // The session's end closes its waiting questions too (local ADR 0094 §8), before the
        // subject's notifications, so each closes as session ended rather than unexplained.
        if (relay?.Invoke() is { } questions)
        {
            try
            {
                await questions.CloseForSessionAsync(id, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                ClosingWaitingQuestionsFailed(_logger, exception, id);
            }
        }

        await SessionSubjectEnds.CloseAsync(
            notifications,
            SessionSubjectEnds.Session(id),
            SessionNotificationSubjects.SessionEndedReason,
            _logger,
            cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closing the waiting questions of session {Session} failed.")]
    private static partial void ClosingWaitingQuestionsFailed(ILogger logger, Exception exception, string session);
}
