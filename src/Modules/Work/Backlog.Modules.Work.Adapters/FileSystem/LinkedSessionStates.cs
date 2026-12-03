using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// The state of the sessions a task links to, answered out of the Sessions context's
/// own port.
/// <para>
/// A cross-context join, and it lives in an adapter project for the reason the joins in
/// <c>Insights.Adapters</c> and the roadmap's next door do: the backlog's pane may not reference Sessions' published
/// surface, so an adapter that may see both answers Work's port. It is a mapping and
/// nothing else — whether a session is stalled is the Sessions context's call, made
/// against its own threshold, and is passed on unchanged, as is whether the desktop
/// app archived it (<see cref="AgentSession.Archived"/>), which the timestamps depth
/// stamps as every depth does.
/// </para>
/// <para>
/// It reads the newest-per-agent inventory, the reading the Sessions pane itself
/// shows. A live session is always in it; a finished one old enough to have dropped
/// out of it is absent, and its badge draws without a state, as every badge did
/// before this existed.
/// </para>
/// <para>
/// At the timestamps depth, because a badge needs a state and nothing else, and this
/// runs after every task-list load: the full reading would parse every transcript in
/// the inventory to answer a field the badge never shows. The set of sessions, and the
/// state of each, are the same at either depth.
/// </para>
/// </summary>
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
