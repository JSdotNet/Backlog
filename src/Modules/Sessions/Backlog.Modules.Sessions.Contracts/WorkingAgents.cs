namespace Backlog.Modules.Sessions.Contracts;

/// <summary>Which agents are working on the delivery runs under way, as a pure function over
/// the runs and the sessions.</summary>
public static class WorkingAgents
{
    /// <summary>
    /// The working sessions (<see cref="AgentSessionViews.IsWorking"/>) that drive one of
    /// <paramref name="runs"/> still in progress, each once however many it drives. A run file
    /// stays in progress until something closes it, so its status alone says nothing of now.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/factory/requirements.md#requirement-the-figures-read-against-their-limits;
    /// .devbook/domain/sessions/domain.md#run-attachment</remarks>
    /// <param name="runs">The runs asked about, ended ones included: they decide which run a
    /// session in the same folder belongs to.</param>
    /// <param name="sessions">Every session the list holds, finished ones included: a run that
    /// names no session belongs to the nearest one, working or not.</param>
    public static IReadOnlyList<AgentSession> On(IReadOnlyList<DeliveryRun> runs, IReadOnlyList<AgentSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(sessions);

        // Every session a run names, not only the first the list holds: one that picked the
        // run up drives it after the one that started it ended.
        var driving = runs.Where(run => run.InProgress).SelectMany(run => run.SessionIds).ToHashSet(StringComparer.Ordinal);

        // Placed among all the runs: a session's own ended run keeps it off an open one filed
        // under a folder above.
        driving.UnionWith(SessionRows.Of(sessions, runs)
            .Where(row => row.Runs.Any(run => run.InProgress && run.SessionIds.Count == 0))
            .Select(row => row.Session?.Id)
            .OfType<string>());

        return
        [
            .. sessions
                .Where(session => driving.Contains(session.Id) && AgentSessionViews.IsWorking(session))
                .DistinctBy(session => session.Id, StringComparer.Ordinal)
        ];
    }
}
