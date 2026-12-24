
using Backlog.Modules.Sessions.Contracts;


namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The name <see cref="ReportScheduleRun"/> publishes, for the tool set's scopes and notices. Its
/// own group (<see cref="SessionsMcpTools.Schedules"/>) behind <c>sessions</c> (local ADR 0094 §14).
/// </summary>
public static class ScheduleTools
{
    internal const string ReportScheduleRun = global::Backlog.Modules.Sessions.ReportScheduleRun.Tool.Name;
}

/// <summary>
/// What a schedule run report answers: the schedule as it now reads, and the run reported.
/// </summary>
/// <param name="State">The schedule's state; the wire spells it kebab-case.</param>
/// <param name="RunState">The reported run's own state.</param>
/// <param name="DueAt">The due time a start is now awaited for, where the cron is understood.</param>
/// <param name="NextRunAt">The schedule's next due time after now.</param>
public sealed record ScheduleRunReportPayload(
    string ScheduleId,
    string? Title,
    string? Repository,
    string? Cron,
    string? State,
    string SessionId,
    string RunState,
    DateTimeOffset? DueAt,
    DateTimeOffset? NextRunAt,
    int Runs);

/// <summary>
/// The one path a report takes, from the tool and the route alike: normalise it, record
/// it, and read the schedule back with its states.
/// </summary>
public static class ScheduleRunReporting
{
    /// <summary>What recording answered: the payload, or why the report was refused.</summary>
    public sealed record Outcome(ScheduleRunReportPayload? Payload, string? Refusal);

    /// <summary>The event <paramref name="text"/> names, matched by name without regard to case.</summary>
    public static bool TryEvent(string? text, out ScheduledRunEvent value)
    {
        var name = Enum.GetNames<ScheduledRunEvent>()
            .FirstOrDefault(candidate => string.Equals(candidate, text?.Trim(), StringComparison.OrdinalIgnoreCase));

        value = name is null ? default : Enum.Parse<ScheduledRunEvent>(name);

        return name is not null;
    }

    /// <summary>A state as the wire spells it: <c>needs-you</c>, <c>review-ready</c>, <c>no-summary-yet</c>, …</summary>
    public static string WireName(ScheduledRunState state) => state switch
    {
        ScheduledRunState.NeedsYou => "needs-you",
        ScheduledRunState.Held => "held",
        ScheduledRunState.Failed => "failed",
        ScheduledRunState.Missed => "missed",
        ScheduledRunState.ReviewReady => "review-ready",
        ScheduledRunState.Handled => "handled",
        ScheduledRunState.NoSummaryYet => "no-summary-yet",
        _ => state.ToString().ToLowerInvariant(),
    };

    /// <summary>Records <paramref name="report"/> at the clock's now and reads its schedule back.</summary>
    public static async Task<Outcome> RecordAsync(
        ScheduledRunReport report,
        IScheduleRegister register,
        IAgentSessionSource? sessions,
        TimeProvider clock,
        TimeZoneInfo zone,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(register);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(zone);

        var (normalised, refusal) = ScheduleReports.Normalise(report);

        if (normalised is null) return new Outcome(null, refusal);

        var catalog = await CatalogAsync(sessions, cancellationToken).ConfigureAwait(false);
        normalised = normalised with { HeldBy = RunSessionId(normalised.HeldBy, catalog) };

        var now = clock.GetUtcNow();
        var record = await register.RecordAsync(normalised, now, cancellationToken).ConfigureAwait(false);
        var reading = ScheduleReading.Read(record, ScheduleReading.ArchivedIn(catalog), now, zone);
        var run = reading.Runs.First(candidate => candidate.Run.SessionId == normalised.SessionId);

        return new Outcome(
            new ScheduleRunReportPayload(
                reading.Schedule.Id,
                reading.Schedule.Title,
                reading.Schedule.Repository,
                reading.Schedule.Cron,
                reading.State is { } state ? WireName(state) : null,
                run.Run.SessionId,
                WireName(run.State),
                reading.DueAt,
                reading.NextRunAt,
                reading.Runs.Count),
            null);
    }

    /// <summary>
    /// The id a run is keyed by for <paramref name="heldBy"/>: where a skip named the holding
    /// run by the Claude desktop app's <c>local_</c> id — the id the scheduler's run list gives
    /// it — the id of the session that record belongs to, which is the one that run reported
    /// under; otherwise <paramref name="heldBy"/> as sent.
    /// </summary>
    private static string? RunSessionId(string? heldBy, AgentSessionCatalog? catalog)
    {
        if (heldBy is null || catalog is null) return heldBy;

        var session = catalog.Sessions.FirstOrDefault(candidate =>
            string.Equals(candidate.DesktopSessionId, heldBy, StringComparison.Ordinal));

        return session?.Id ?? heldBy;
    }

    /// <summary>
    /// The session list, or null where it cannot be read. It is read before the report is
    /// recorded, and a list that fails to read records the report all the same and answers
    /// with no run Handled, rather than failing a report the hook would only send again.
    /// </summary>
    private static async Task<AgentSessionCatalog?> CatalogAsync(IAgentSessionSource? sessions, CancellationToken cancellationToken)
    {
        if (sessions is null) return null;

        try
        {
            return await sessions.GetSessionsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
