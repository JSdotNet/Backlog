using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// The state of the sessions a task links to, answered out of the Sessions context's
/// own port. A mapping and nothing else: stalled and <see cref="AgentSession.Archived"/>
/// pass on unchanged; a session absent from the newest-per-agent inventory has no state.
/// </summary>
/// <remarks>Read at the timestamps depth: this runs after every task-list load, and the
/// full reading would parse every transcript for a field the badge never shows.</remarks>
public sealed class LinkedSessionStates(IAgentSessionSource sessions) : ILinkedSessionStates
{
    public async Task<IReadOnlyDictionary<string, LinkedSession>> StatesOfAsync(
        IReadOnlyCollection<string> sessionIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionIds);

        var answer = new Dictionary<string, LinkedSession>(StringComparer.OrdinalIgnoreCase);
        if (sessionIds.Count == 0) return answer;

        AgentSessionCatalog catalog;
        try
        {
            catalog = await sessions.GetSessionsAsync(AgentSessionQuery.Newest.TimestampsOnly(), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Unreadable is not a state: the badges stay as they were drawn.
            return answer;
        }

        var held = new Dictionary<string, AgentSession>(StringComparer.OrdinalIgnoreCase);
        foreach (var session in catalog.Sessions)
        {
            held.TryAdd(session.Id, session);
        }

        // A link names a Claude session by its transcript id; one stored before that id was
        // the key names the Claude desktop app's alias, local_<guid>, and reads the same session.
        foreach (var session in catalog.Sessions)
        {
            if (session.DesktopSessionId is { Length: > 0 } desktopId) held.TryAdd(desktopId, session);
        }

        // Archived passes through as the record has it, null included: no desktop
        // record is not "open", and guessing it would draw a CLI or Copilot session as
        // one the desktop app holds.
        foreach (var id in sessionIds)
        {
            if (held.TryGetValue(id, out var session)) answer[id] = new LinkedSession(Map(session.State), session.Archived);
        }

        return answer;
    }

    private static LinkedSessionState Map(AgentSessionState state) => state switch
    {
        AgentSessionState.Stalled => LinkedSessionState.Stalled,
        AgentSessionState.Finished => LinkedSessionState.Finished,
        AgentSessionState.Waiting => LinkedSessionState.Waiting,
        _ => LinkedSessionState.Running
    };
}
