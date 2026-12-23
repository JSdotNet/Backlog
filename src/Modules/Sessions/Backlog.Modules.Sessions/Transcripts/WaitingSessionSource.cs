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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// Reads the question relay into the session list: a live session that holds an open
/// waiting question reads Waiting. A Finished one keeps its questions until its end closes
/// them, where <see cref="SessionEndWatchingSource"/> notices it. The relay is resolved per
/// reading; with none, or one unreadable, the list stands as its sources answered it.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-an-open-waiting-question-makes-a-live-session-waiting</remarks>
internal sealed partial class WaitingSessionSource(
    IAgentSessionSource inner,
    Func<QuestionRelay?> relay,
    ILogger? logger = null) : IAgentSessionSource
{
    private readonly ILogger _logger = logger ?? NullLogger.Instance;

    public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
        GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);

    public async Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default)
    {
        var catalog = await inner.GetSessionsAsync(query, cancellationToken).ConfigureAwait(false);

        if (relay() is not { } questions) return catalog;

        IReadOnlySet<string> waiting;

        try
        {
            waiting = await questions.WaitingSessionsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            WaitingQuestionsUnreadable(_logger, exception);
            return catalog;
        }

        if (waiting.Count == 0) return catalog;

        var sessions = new List<AgentSession>(catalog.Sessions.Count);

        foreach (var session in catalog.Sessions)
        {
            var state = WaitingQuestions.StateWith(session.State, waiting.Contains(session.Id));
            sessions.Add(state == session.State ? session : session with { State = state });
        }

        return catalog with { Sessions = sessions };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The waiting questions could not be read; sessions read as their sources answered.")]
    private static partial void WaitingQuestionsUnreadable(ILogger logger, Exception exception);
}
