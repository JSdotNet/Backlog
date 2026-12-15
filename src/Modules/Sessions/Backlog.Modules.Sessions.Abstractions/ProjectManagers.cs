using System.Globalization;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// PORT — whether a project manager is checked in for a repository now, and its tick (local ADR
/// 0080 §2–§3): while one is, a session's waiting question and a gate it waits on go to it first
/// and are held from the person for that one tick.
/// </summary>
public interface IProjectManagerPresence
{
    /// <summary>The tick of the project manager checked in for <paramref name="repository"/>
    /// (<c>owner/name</c>) — how often it checks in — or null when none is: no project manager
    /// ever checked in for it, or the one that did reads Stalled or Not running, or was told to
    /// stop.</summary>
    Task<TimeSpan?> TickForAsync(string? repository, CancellationToken cancellationToken = default);
}

/// <summary>
/// The project manager's presence read from the Loop Register (local ADR 0080 §2): a
/// <see cref="LoopKind.ProjectManager"/> loop whose check-in names the repository, read
/// Listening or Holding by its check-ins alone and not told to stop. Its tick is its heartbeat.
/// A register that cannot be read answers none, so nothing is held on a guess.
/// </summary>
/// <param name="register">This machine's Loop Register.</param>
/// <param name="clock">What "now" is; the system clock when null.</param>
public sealed class LoopRegisterProjectManagerPresence(ILoopRegister register, TimeProvider? clock = null) : IProjectManagerPresence
{
    private readonly ILoopRegister _register = register ?? throw new ArgumentNullException(nameof(register));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <inheritdoc />
    public async Task<TimeSpan?> TickForAsync(string? repository, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(repository)) return null;

        IReadOnlyList<LoopSession> loops;

        try
        {
            loops = await _register.ListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }

        return ProjectManagers.TickFor(loops, repository, _clock.GetUtcNow());
    }
}

/// <summary>The project manager's first route and its digest (local ADR 0080 §2–§3), as pure functions.</summary>
public static class ProjectManagers
{
    /// <summary>
    /// The tick of the project manager checked in for <paramref name="repository"/> among
    /// <paramref name="loops"/> at <paramref name="now"/>, or null: a project-manager loop whose
    /// check-in names the repository, without regard to case, reading Listening or Holding and
    /// not told to stop. Of several, the most recent check-in's.
    /// </summary>
    public static TimeSpan? TickFor(IEnumerable<LoopSession> loops, string repository, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(loops);

        var named = repository.Trim();

        var present = loops
            .Where(loop => loop.CheckIn.Kind == LoopKind.ProjectManager
                && string.Equals(loop.CheckIn.Repository?.Trim(), named, StringComparison.OrdinalIgnoreCase)
                && loop.Command != LoopCommand.Stop
                && LoopSessions.StateAt(loop.CheckIn, LoopProcess.Unknown, now) is LoopState.Listening or LoopState.Holding)
            .OrderByDescending(loop => loop.CheckIn.At)
            .FirstOrDefault();

        return present is null ? null : TimeSpan.FromMinutes(present.CheckIn.HeartbeatMinutes);
    }

    /// <summary>
    /// The person's queue approval a run carries (local ADR 0080 §3): the entry or plan request —
    /// the person's click — the run was started from, and no other. That is a request whose
    /// started session is one of <paramref name="sessionIds"/>; or, for a run of one of a plan's
    /// entries in a child session of its own, a plan request <paramref name="entryPlanTags"/>
    /// names whose session <paramref name="isRunning"/> reads as still running the plan and that
    /// was queued no later than <paramref name="runStartedAt"/>. An entry id alone ties nothing:
    /// an old request for the same entry never approves a later run of it. A cancelled request
    /// approves nothing, and a ship request is the app's own, never the person's; a fixer starts
    /// from no request at all. Null when none matches.
    /// </summary>
    public static QueueApproval? QueueApprovalOf(
        IEnumerable<SessionRequest> requests,
        IEnumerable<string> sessionIds,
        IEnumerable<string>? entryPlanTags = null,
        DateTimeOffset? runStartedAt = null,
        Func<string, bool>? isRunning = null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(sessionIds);

        var sessions = sessionIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).ToHashSet(StringComparer.Ordinal);
        var plans = (entryPlanTags ?? []).Select(Bare).Where(tag => tag.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var queued = requests
            .Where(request => request.Kind is SessionRequestKind.Entry or SessionRequestKind.Plan
                && request.State != SessionRequestState.Cancelled
                && !string.IsNullOrWhiteSpace(request.SessionId))
            .ToList();

        // The request whose session runs the run itself.
        var match = queued
            .Where(request => sessions.Contains(request.SessionId!.Trim()))
            .OrderBy(request => request.CreatedAt)
            .FirstOrDefault()
            // A plan's entry runs in a child session the plan's session started: the plan request
            // covers it while that session still runs the plan, for a run started after the click.
            ?? queued
                .Where(request => request.Kind == SessionRequestKind.Plan
                    && request.PlanTag is { } tag && plans.Contains(Bare(tag))
                    && (runStartedAt is not { } started || request.CreatedAt <= started)
                    && isRunning is not null && isRunning(request.SessionId!.Trim()))
                .OrderByDescending(request => request.CreatedAt)
                .FirstOrDefault();

        return match is null
            ? null
            : new QueueApproval(match.Id, match.Kind, match.EntryId, match.PlanTag, match.CreatedAt);
    }

    /// <summary>The UTC day <paramref name="at"/> falls on: a digest reads per day, the same
    /// day the agents' budget counts (local ADR 0080 §4).</summary>
    public static DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(at.UtcDateTime);

    /// <summary>One digest entry as the person reads it: when, what, and what settled it.</summary>
    public static string Line(ProjectManagerDigestEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var what = entry.Kind == ProjectManagerDigestKind.GateDecision
            ? $"Decided {entry.Subject}: {entry.Decision}"
            : $"Answered {entry.Subject}: {entry.Decision}";
        var time = entry.At.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

        return string.IsNullOrWhiteSpace(entry.Note) ? $"{time} {what}" : $"{time} {what} — {entry.Note.Trim()}";
    }

    private static string Bare(string tag) => tag.Trim().TrimStart('+', '#');
}

/// <summary>The person's approval of queued work (local ADR 0080 §3): the click that queued an
/// entry or a plan, which a session started from that request carries.</summary>
/// <param name="RequestId">The session request the click made.</param>
/// <param name="Kind">An entry or a plan.</param>
/// <param name="EntryId">The entry it queued, for an entry request.</param>
/// <param name="PlanTag">The plan it queued, for a plan request.</param>
/// <param name="ApprovedAt">When the person queued it.</param>
public sealed record QueueApproval(Guid RequestId, SessionRequestKind Kind, Guid? EntryId, string? PlanTag, DateTimeOffset ApprovedAt);

/// <summary>What a project manager's digest entry records.</summary>
public enum ProjectManagerDigestKind
{
    /// <summary>It answered a session's question.</summary>
    Answer,

    /// <summary>It decided a step's gate, delegated, under the person's queue approval.</summary>
    GateDecision
}

/// <summary>
/// One line of a project manager's digest (local ADR 0080 §2 step 9): an answer it gave or a
/// gate it decided, in its repository, with the words that settled it.
/// </summary>
/// <param name="Id">The entry's own id.</param>
/// <param name="Repository">The project manager's repository, as <c>owner/name</c>.</param>
/// <param name="Kind">An answer or a gate decision.</param>
/// <param name="At">When it was given.</param>
/// <param name="Subject">What it was about: the question's title, or the gate and its run.</param>
/// <param name="Decision">The answer it gave, or the gate decision.</param>
/// <param name="Note">The line of the entry, plan or chapter that settled it, as it wrote it; or null.</param>
public sealed record ProjectManagerDigestEntry(
    Guid Id,
    string Repository,
    ProjectManagerDigestKind Kind,
    DateTimeOffset At,
    string Subject,
    string Decision,
    string? Note);

/// <summary>PORT — the project managers' digest (local ADR 0080 §2–§3): every answer and every
/// delegated gate decision a project manager gave, read by the person per repository and day.</summary>
public interface IProjectManagerDigest
{
    /// <summary>Records <paramref name="entry"/>.</summary>
    Task AppendAsync(ProjectManagerDigestEntry entry, CancellationToken cancellationToken = default);

    /// <summary>The entries of <paramref name="day"/> (UTC), oldest first — only
    /// <paramref name="repository"/>'s when it names one, else every repository's.</summary>
    Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(string? repository, DateOnly day, CancellationToken cancellationToken = default);
}
