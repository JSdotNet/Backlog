using Backlog.Infrastructure.Copilot.SessionState;
using Backlog.Modules.Sessions.Abstractions;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// The Copilot CLI sessions a machine can account for, read from what Copilot
/// leaves in the user profile.
/// <para>
/// One folder per session under <c>session-state/&lt;id&gt;/</c>, and one file in
/// it worth reading: <c>workspace.yaml</c>, which states the id, the folder, the
/// git root, the repository in <c>owner/name</c> form, the branch, and when the
/// session was created and last updated. Copilot records more about where a
/// session was than Claude does, which is why this reader fills the repository
/// column and the Claude one leaves it empty rather than guessing.
/// </para>
/// <para>
/// The descriptor format itself is Copilot's and is read by
/// <see cref="CopilotWorkspaces"/>; this reader maps what it states onto a session row.
/// </para>
/// <para>
/// <b>Copilot records no turn count either, and this was checked rather than
/// assumed.</b> <c>workspace.yaml</c> holds an id, the two folders, the repository,
/// the branch, a client name, an optional session name, the two timestamps and two
/// counters that count neither turns nor messages — <c>summary_count</c> and
/// <c>fork_count</c> — so <see cref="AgentSession.TurnCount"/> is null on every row
/// this reader produces. Copilot's silence, not this reader's laziness: the same
/// shape as the liveness marker below, and the same answer.
/// </para>
/// <para>
/// Nothing else in the folder is read for it, and the temptation is real enough to
/// name so a later reader does not take the null for an oversight. A sibling
/// <c>events.jsonl</c> exists in some session folders — 223 of the 691 on the
/// profile this was checked against, and 40 of the hundred most recent — and it does
/// log <c>user.message</c> events that could be counted. Counting them was declined
/// here, not overlooked: it would make the column mean "turns" for the third of
/// sessions that have the file and "nothing recorded" for the rest, at the price of a
/// second whole-file pass per row, and a column meaning two things is worse than one
/// that is honestly empty. Filling it from that file is a decision worth taking on
/// its own evidence rather than as a side effect of the field arriving.
/// </para>
/// <para>
/// Nothing weaker than a recorded event is a turn count at all. A folder's size, its
/// timestamps, how many checkpoints it holds — each of those correlates with how much
/// happened and none of them is how many times a person spoke, and reading one out of
/// them would be inventing the number rather than finding it.
/// </para>
/// <para>
/// <b>Copilot has no liveness marker.</b> The folder stays exactly as it is after a
/// session ends, so there is nothing on disk that distinguishes "running and quiet"
/// from "over". This reader therefore calls a recently-updated session Running and
/// everything else Finished, and never Stalled — a state that means "still
/// registered as live" and cannot be evidenced here. Claude's live-session file is
/// what makes the difference, not a difference in care.
/// </para>
/// </summary>
internal sealed class CopilotSessionReader
{
    private readonly string _home;
    private readonly string _environmentId;
    private readonly string _environment;
    private readonly TimeProvider _clock;

    /// <summary>
    /// A session reads Running only on evidence that it is live, and reads Finished without
    /// it (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079).
    /// Copilot leaves no live marker, so its evidence is recent activity: silence past
    /// <see cref="AgentSessionStates.StaleAfter"/> reads Finished, never Stalled.
    /// </summary>
    internal static readonly Guard<(DateTimeOffset LastActivity, DateTimeOffset Now)> LiveStatesNeedEvidenceOfLife =
        Rule.Guard<(DateTimeOffset LastActivity, DateTimeOffset Now)>(
            "sessions.session-log.live-states-need-evidence-of-life",
            seen => seen.Now - seen.LastActivity <= AgentSessionStates.StaleAfter,
            seen => $"Nothing has been written since {seen.LastActivity:O}, so the session is not live.");

    /// <summary>The environment arrives as an id and a name, not as a name alone: a
    /// session found here ran here, and "here" is a device with an identity that
    /// outlives whatever the machine is currently called.</summary>
    internal CopilotSessionReader(string home, string environmentId, string environment, TimeProvider clock)
    {
        _home = home;
        _environmentId = environmentId;
        _environment = environment;
        _clock = clock;
    }

    /// <summary>What this reader is called when it cannot be read.</summary>
    internal static string Name => "Copilot";

    internal async Task<SessionReading> ReadAsync(AgentSessionQuery query, CancellationToken cancellationToken)
    {
        // Every descriptor is found and counted, and only the most recent are read;
        // a horizon reading takes every descriptor written at or after it. The
        // surface that asked scopes on the row's own instant, so the superset the
        // file timestamp yields costs it nothing (CopilotWorkspaces.ReadAsync).
        var reading = await CopilotWorkspaces.ReadAsync(
            _home,
            query.Horizon,
            query.CapOf(AgentSessionLimits.PerAgent),
            cancellationToken).ConfigureAwait(false);

        if (reading.Found == 0) return SessionReading.None;

        var now = _clock.GetUtcNow();
        var sessions = reading.Workspaces.Select(workspace => FromWorkspace(workspace, now)).ToList();

        return new SessionReading(sessions, reading.Found);
    }

    private AgentSession FromWorkspace(CopilotWorkspace workspace, DateTimeOffset now)
    {
        var folder = workspace.Cwd ?? workspace.GitRoot ?? string.Empty;

        // The descriptor's own timestamp is the fallback, not the first choice:
        // updated_at is what Copilot means by last activity, and a file copied or
        // restored would carry a timestamp that means nothing about the session.
        var lastActivity = workspace.UpdatedAt ?? workspace.WrittenAt;

        return new AgentSession(
            Id: workspace.Id,
            Kind: AgentSessionKind.Copilot,
            EnvironmentId: _environmentId,
            Environment: _environment,
            Title: TitleOf(workspace.Repository, folder, workspace.Id),
            WorkingFolder: folder,
            Repository: workspace.Repository,
            Branch: workspace.Branch,
            StartedAt: workspace.CreatedAt,
            LastActivityAt: lastActivity,
            State: LiveStatesNeedEvidenceOfLife.Check((lastActivity, now))
                ? AgentSessionState.Running
                : AgentSessionState.Finished,

            // Absent, for the reason this class's summary argues at length: Copilot
            // writes no count, and 0 would be a claim about a session this reader
            // knows nothing about.
            TurnCount: null,

            // Read off this machine's own disk, which is the only kind of record this
            // reader can produce.
            Origin: AgentSessionOrigin.Local);
    }

    /// <summary>
    /// The repository if Copilot recorded one, because that is what a person calls a
    /// session; the folder's leaf otherwise, and the short id when there is neither.
    /// </summary>
    private static string TitleOf(string? repository, string folder, string id)
    {
        if (!string.IsNullOrWhiteSpace(repository)) return repository;

        var leaf = string.IsNullOrWhiteSpace(folder)
            ? null
            : Path.GetFileName(folder.TrimEnd('\\', '/'));

        if (!string.IsNullOrWhiteSpace(leaf)) return leaf;

        return id.Length > 8 ? id[..8] : id;
    }
}
