using System.Globalization;

namespace Backlog.Modules.Sessions.Contracts;

/// <summary>The work Backlog holds from the person for a project manager.</summary>
/// <remarks>Rule: local ADR 0094 §17</remarks>
public enum ProjectManagerDuty
{
    /// <summary>The questions its repository's sessions ask.</summary>
    Questions,

    /// <summary>The Personal Validation gates of its repository's runs.</summary>
    Gates
}

/// <summary>
/// PORT — what one context holds from the person for a project manager. Declared here, where the
/// check-in is served, and answered by each context that holds something.
/// </summary>
/// <remarks>Rule: local ADR 0094 §17</remarks>
public interface IProjectManagerHolds
{
    /// <summary>What this holds.</summary>
    ProjectManagerDuty Duty { get; }

    /// <summary>Ends the hold on everything held for <paramref name="repository"/>
    /// (<c>owner/name</c>, matched without regard to case), so it goes to the person now, and
    /// answers how many it ended. Another repository's stay held.</summary>
    Task<int> ReleaseAsync(string repository, CancellationToken cancellationToken = default);
}

/// <summary>
/// PORT — whether a project manager is checked in for a repository now, and its tick (local ADR
/// 0094 §16 and §17): while one is, a session's waiting question and a gate it waits on go to it first
/// and are held from the person for that one tick, each only while its check-in takes that duty.
/// </summary>
public interface IProjectManagerPresence
{
    /// <summary>The tick of the project manager checked in for <paramref name="repository"/>
    /// (<c>owner/name</c>) — how often it checks in — or null when none is, or when its check-in
    /// says it does not take <paramref name="duty"/>. None is when no project manager ever checked
    /// in for it, or the one that did reads Stalled or Not running, or was told to stop.</summary>
    Task<TimeSpan?> TickForAsync(string? repository, ProjectManagerDuty duty, CancellationToken cancellationToken = default);

    /// <summary>The session id the project manager checked in for <paramref name="repository"/>
    /// checks in with, whichever work it takes, or null when none is checked in.</summary>
    Task<string?> SessionForAsync(string? repository, CancellationToken cancellationToken = default);
}

/// <summary>
/// The project manager's presence read from the Loop Register (local ADR 0094 §16): a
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
    public async Task<TimeSpan?> TickForAsync(string? repository, ProjectManagerDuty duty, CancellationToken cancellationToken = default) =>
        await PresentAsync(repository, cancellationToken).ConfigureAwait(false) is { } present && present.CheckIn.Takes(duty)
            ? TimeSpan.FromMinutes(present.CheckIn.HeartbeatMinutes)
            : null;

    /// <inheritdoc />
    public async Task<string?> SessionForAsync(string? repository, CancellationToken cancellationToken = default) =>
        (await PresentAsync(repository, cancellationToken).ConfigureAwait(false))?.SessionId;

    private async Task<LoopSession?> PresentAsync(string? repository, CancellationToken cancellationToken)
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

        return ProjectManagers.PresentFor(loops, repository, _clock.GetUtcNow());
    }
}

/// <summary>The project manager's first route and its digest (local ADR 0094 §16 and §17), as pure functions.</summary>
public static class ProjectManagers
{
    /// <summary>
    /// The project manager checked in for <paramref name="repository"/> among
    /// <paramref name="loops"/> at <paramref name="now"/>, or null: a project-manager loop whose
    /// check-in names the repository, without regard to case, reading Listening or Holding and
    /// not told to stop. Of several, the most recent check-in's.
    /// </summary>
    public static LoopSession? PresentFor(IEnumerable<LoopSession> loops, string repository, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(loops);

        var named = repository.Trim();

        return loops
            .Where(loop => loop.CheckIn.Kind == LoopKind.ProjectManager
                && string.Equals(loop.CheckIn.Repository?.Trim(), named, StringComparison.OrdinalIgnoreCase)
                && loop.Command != LoopCommand.Stop
                && LoopSessions.StateAt(loop.CheckIn, LoopProcess.Unknown, now) is LoopState.Listening or LoopState.Holding)
            .OrderByDescending(loop => loop.CheckIn.At)
            .FirstOrDefault();
    }

    /// <summary>
    /// The person's queue approval a run carries (local ADR 0094 §17), or null when none matches:
    /// the request whose started session is one of <paramref name="sessionIds"/>, or for a plan
    /// entry's child session, a plan request <paramref name="entryPlanTags"/> names whose session
    /// <paramref name="isRunning"/> and that was queued no later than <paramref name="runStartedAt"/>.
    /// An entry id alone ties nothing; a cancelled or ship request approves nothing. A request's
    /// session goes by every id <see cref="AgentLimits.SessionIdsOf"/> reads from
    /// <paramref name="known"/>, so one reported by its desktop id matches a run that names its
    /// transcript's; with no <paramref name="known"/>, by the id reported alone.
    /// </summary>
    public static QueueApproval? QueueApprovalOf(
        IEnumerable<SessionRequest> requests,
        IEnumerable<string> sessionIds,
        IEnumerable<string>? entryPlanTags = null,
        DateTimeOffset? runStartedAt = null,
        Func<string, bool>? isRunning = null,
        IReadOnlyList<AgentSession>? known = null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(sessionIds);

        var sessions = sessionIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var plans = (entryPlanTags ?? []).Select(Bare).Where(tag => tag.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var queued = requests
            .Where(request => request.Kind is SessionRequestKind.Entry or SessionRequestKind.Plan
                && request.State != SessionRequestState.Cancelled
                && !string.IsNullOrWhiteSpace(request.SessionId))
            .ToList();

        // The request whose session runs the run itself.
        var match = queued
            .Where(request => IdsOf(request).Any(sessions.Contains))
            .OrderBy(request => request.CreatedAt)
            .FirstOrDefault()
            // A plan's entry runs in a child session the plan's session started: the plan request
            // covers it while that session still runs the plan, for a run started after the click.
            ?? queued
                .Where(request => request.Kind == SessionRequestKind.Plan
                    && request.PlanTag is { } tag && plans.Contains(Bare(tag))
                    && (runStartedAt is not { } started || request.CreatedAt <= started)
                    && isRunning is not null && IdsOf(request).Any(isRunning))
                .OrderByDescending(request => request.CreatedAt)
                .FirstOrDefault();

        return match is null
            ? null
            : new QueueApproval(match.Id, match.Kind, match.EntryId, match.PlanTag, match.CreatedAt);

        IEnumerable<string> IdsOf(SessionRequest request) =>
            known is null ? [request.SessionId!.Trim()] : AgentLimits.SessionIdsOf(request, known);
    }

    /// <summary>The day <paramref name="at"/> falls on in <paramref name="zone"/> — the person's
    /// own day, as the dispatcher's count of today's runs reads it; the machine's zone when null.</summary>
    public static DateOnly DayOf(DateTimeOffset at, TimeZoneInfo? zone = null) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone ?? TimeZoneInfo.Local).DateTime);

    /// <summary>
    /// The instants <paramref name="day"/> runs between in <paramref name="zone"/>: from its first
    /// local moment up to, not including, the next day's. A midnight a clock change skips starts
    /// the day at the first moment that exists, so a day is never read short or twice.
    /// </summary>
    public static (DateTimeOffset From, DateTimeOffset Until) DayBounds(DateOnly day, TimeZoneInfo? zone = null)
    {
        var local = zone ?? TimeZoneInfo.Local;

        return (StartOf(day, local), StartOf(day.AddDays(1), local));

        static DateTimeOffset StartOf(DateOnly day, TimeZoneInfo zone)
        {
            var midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

            // A skipped hour is never longer than one: the first minute after it exists.
            while (zone.IsInvalidTime(midnight)) midnight = midnight.AddMinutes(1);

            return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(midnight, zone), TimeSpan.Zero);
        }
    }

    /// <summary>The wire name of <paramref name="kind"/>, as the digest stores it and
    /// <c>record_digest</c> and <c>list_digest</c> carry it.</summary>
    public static string WireName(ProjectManagerDigestKind kind) => kind switch
    {
        ProjectManagerDigestKind.Answer => "answer",
        ProjectManagerDigestKind.GateDecision => "gate-decision",
        ProjectManagerDigestKind.Steer => "steer",
        ProjectManagerDigestKind.Verdict => "verdict",
        ProjectManagerDigestKind.GatePassed => "gate-to-person",
        ProjectManagerDigestKind.FollowUp => "follow-up",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No such digest kind.")
    };

    /// <summary>The kind <paramref name="wire"/> names, without regard to case, or null for a
    /// name no kind has.</summary>
    public static ProjectManagerDigestKind? KindOf(string? wire) =>
        Enum.GetValues<ProjectManagerDigestKind>()
            .Select(kind => (ProjectManagerDigestKind?)kind)
            .FirstOrDefault(kind => string.Equals(WireName(kind!.Value), wire?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The kinds a project manager records itself, through <c>record_digest</c>: what it
    /// does with no Backlog call to read it from. An answer and a gate decision are read from the
    /// call that gave them, and only from it.</summary>
    public static IReadOnlySet<ProjectManagerDigestKind> RecordedKinds { get; } = new HashSet<ProjectManagerDigestKind>
    {
        ProjectManagerDigestKind.Steer,
        ProjectManagerDigestKind.Verdict,
        ProjectManagerDigestKind.GatePassed,
        ProjectManagerDigestKind.FollowUp,
    };

    /// <summary>The merge order the newest verdict in <paramref name="entries"/> carried, or null
    /// when none carried one — what the orchestrator's mend takes the pull requests a merge left
    /// behind in (local ADR 0094 §6).</summary>
    public static IReadOnlyList<int>? LastMergeOrder(IEnumerable<ProjectManagerDigestEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.Kind == ProjectManagerDigestKind.Verdict && entry.MergeOrder is { Count: > 0 })
            .OrderByDescending(entry => entry.At)
            .Select(entry => entry.MergeOrder)
            .FirstOrDefault();
    }

    /// <summary>One digest entry as the person reads it: when, in <paramref name="zone"/> (the
    /// machine's when null), what, and what settled it.</summary>
    public static string Line(ProjectManagerDigestEntry entry, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var what = entry.Kind switch
        {
            ProjectManagerDigestKind.GateDecision => $"Decided {entry.Subject}: {entry.Decision}",
            ProjectManagerDigestKind.Steer => $"Steered {entry.Subject}: {entry.Decision}",
            ProjectManagerDigestKind.Verdict => $"Verdict on {Verdicted(entry)}: {entry.Decision}{OrderOf(entry)}",
            ProjectManagerDigestKind.GatePassed => $"Passed {entry.Subject} to you: {entry.Decision}",
            ProjectManagerDigestKind.FollowUp => $"Followed up {entry.Subject}: {entry.Decision}",
            _ => $"Answered {entry.Subject}: {entry.Decision}",
        };
        var time = TimeZoneInfo.ConvertTime(entry.At, zone ?? TimeZoneInfo.Local).ToString("HH:mm", CultureInfo.InvariantCulture);

        return string.IsNullOrWhiteSpace(entry.Note) ? $"{time} {what}" : $"{time} {what} — {entry.Note.Trim()}";

        static string Verdicted(ProjectManagerDigestEntry entry) =>
            entry.PullRequest is { } number
                ? string.IsNullOrWhiteSpace(entry.Head) ? $"#{number}" : $"#{number} at {entry.Head.Trim()[..Math.Min(7, entry.Head.Trim().Length)]}"
                : entry.Subject;

        static string OrderOf(ProjectManagerDigestEntry entry) =>
            entry.MergeOrder is { Count: > 0 } order ? $"; merge order {string.Join(", ", order.Select(number => $"#{number}"))}" : string.Empty;
    }

    private static string Bare(string tag) => tag.Trim().TrimStart('+', '#');
}

/// <summary>The person's approval of queued work (local ADR 0094 §17): the click that queued an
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
    GateDecision,

    /// <summary>It steered one of its stuck sessions with a message.</summary>
    Steer,

    /// <summary>It gave a pull request's head commit a review verdict, and the merge order then.</summary>
    Verdict,

    /// <summary>It passed a step's gate to the person, with why.</summary>
    GatePassed,

    /// <summary>It followed up a run that ended blocked with a proposal to the person.</summary>
    FollowUp
}

/// <summary>
/// One line of a project manager's digest (local ADR 0094 §16 step 9): an answer it gave, a gate
/// it decided or passed to the person, a steer, a review verdict or a follow-up, in its
/// repository, with the words that settled it.
/// </summary>
/// <param name="Id">The entry's own id.</param>
/// <param name="Repository">The project manager's repository, as <c>owner/name</c>.</param>
/// <param name="Kind">What it did.</param>
/// <param name="At">When it did it.</param>
/// <param name="Subject">What it was about: the question's title, the gate and its run, the
/// session steered, the pull request and its head, or the run followed up.</param>
/// <param name="Decision">The answer, the gate decision, the message sent, the verdict, why the
/// gate went to the person, or the proposal.</param>
/// <param name="Note">The line of the entry, plan or chapter that settled it, as it wrote it; or null.</param>
/// <param name="PullRequest">A verdict's pull request number; null for every other kind.</param>
/// <param name="Head">A verdict's head commit; null for every other kind.</param>
/// <param name="MergeOrder">A verdict's merge order then, the pull request numbers in the order to
/// merge them; null for every other kind.</param>
public sealed record ProjectManagerDigestEntry(
    Guid Id,
    string Repository,
    ProjectManagerDigestKind Kind,
    DateTimeOffset At,
    string Subject,
    string Decision,
    string? Note,
    int? PullRequest = null,
    string? Head = null,
    IReadOnlyList<int>? MergeOrder = null);

/// <summary>PORT — the project managers' digest (local ADR 0094 §16 and §17): everything a project
/// manager's tick did for the person, read per repository and day.</summary>
public interface IProjectManagerDigest
{
    /// <summary>Records <paramref name="entry"/>.</summary>
    Task AppendAsync(ProjectManagerDigestEntry entry, CancellationToken cancellationToken = default);

    /// <summary>The entries given from <paramref name="from"/> up to, not including,
    /// <paramref name="until"/>, oldest first — only <paramref name="repository"/>'s when it names
    /// one, else every repository's. A day is <see cref="ProjectManagers.DayBounds"/>.</summary>
    Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(
        string? repository,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken = default);
}
