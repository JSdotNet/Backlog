using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Infrastructure.Copilot.SessionState;
using Backlog.Modules.Sessions.Contracts;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// The Copilot CLI sessions in the user profile: one folder per session under
/// <c>session-state/&lt;id&gt;/</c>, its <c>workspace.yaml</c> read by
/// <see cref="CopilotWorkspaces"/>. <see cref="AgentSession.TurnCount"/> is null on every
/// row, as the descriptor records no turns. Copilot has no liveness marker, so a recently
/// updated session is Running and everything else Finished, never Stalled.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-live-states-need-evidence-of-life</remarks>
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
