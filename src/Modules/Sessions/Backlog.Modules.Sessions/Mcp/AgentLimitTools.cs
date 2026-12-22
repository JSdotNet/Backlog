using System.Globalization;

using Backlog.Modules.Sessions.Contracts;
using JSdotNet.Results;


namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The names <see cref="GetAgentLimits"/>, <see cref="SetKillSwitch"/> and
/// <see cref="ResumeRepository"/> publish, for the tool set's scopes and notices. Their groups
/// (<see cref="SessionsMcpTools.AgentLimits"/>) sit behind <c>session-requests</c>.
/// </summary>
public static class AgentLimitTools
{
    internal const string GetAgentLimits = global::Backlog.Modules.Sessions.GetAgentLimits.Tool.Name;
    internal const string SetKillSwitch = global::Backlog.Modules.Sessions.SetKillSwitch.Tool.Name;
    internal const string ResumeRepository = global::Backlog.Modules.Sessions.ResumeRepository.Tool.Name;
}

/// <summary>Backlog's limits on the orchestrating agents, as the wire carries them (local ADR
/// 0094 §18–§20).</summary>
/// <param name="KillSwitch">Whether the kill switch is on: start, queue, steer, deliver and
/// answer nothing.</param>
/// <param name="KillSwitchSetAt">When it was turned on, or null.</param>
/// <param name="Budget">The daily budget and the per-item cap beside the spend.</param>
/// <param name="PausedRepositories">The repositories paused after three failed sessions in a
/// row; empty when none is.</param>
/// <param name="EntriesAtCap">Among the entries asked about, those whose runs spent the
/// per-item cap; empty when none, or none was asked about.</param>
public sealed record AgentLimitsPayload(
    bool KillSwitch,
    DateTimeOffset? KillSwitchSetAt,
    AgentBudgetPayload Budget,
    IReadOnlyList<PausedRepositoryPayload> PausedRepositories,
    IReadOnlyList<Guid> EntriesAtCap)
{
    /// <summary>The payload for <paramref name="reading"/>, with the entries among
    /// <paramref name="entries"/> whose cap is spent.</summary>
    public static AgentLimitsPayload From(AgentLimitsReading reading, IEnumerable<Guid>? entries = null)
    {
        ArgumentNullException.ThrowIfNull(reading);

        var settings = reading.Settings;

        return new AgentLimitsPayload(
            settings.KillSwitch,
            settings.KillSwitch ? settings.KillSwitchSetAt : null,
            new AgentBudgetPayload(
                reading.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                settings.DailyBudgetTokens,
                reading.SpentTodayTokens,
                reading.LeftTodayTokens,
                reading.BudgetReached,
                settings.ItemCapTokens),
            [.. reading.Paused.Select(pause => new PausedRepositoryPayload(pause.Repository, pause.FailuresInRow, pause.Since))],
            [.. (entries ?? []).Distinct().Where(reading.CapReached)]);
    }

    /// <summary>The payload a project manager of <paramref name="repository"/> checks in to
    /// (local ADR 0094 §16): the kill switch and the budget as a dispatcher reads them, its own
    /// repository's pause alone among the paused ones, and no entries at cap — it queues and
    /// starts nothing.</summary>
    public static AgentLimitsPayload ForRepository(AgentLimitsReading reading, string repository)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        var all = From(reading);

        return all with
        {
            PausedRepositories = [.. all.PausedRepositories.Where(pause =>
                string.Equals(pause.Repository, repository.Trim(), StringComparison.OrdinalIgnoreCase))]
        };
    }
}

/// <summary>The daily budget and the per-item cap beside the spend (local ADR 0094 §18).</summary>
/// <param name="Day">The UTC day the spend is counted for, <c>yyyy-MM-dd</c>.</param>
/// <param name="DailyTokens">The daily budget in tokens; null for none.</param>
/// <param name="SpentTodayTokens">The uncached tokens today's runs recorded — the figure
/// <c>list_run_usage</c> reports as a run's <c>total.uncachedTokens</c>; null where none did.</param>
/// <param name="LeftTodayTokens">What is left of the budget; null with no budget.</param>
/// <param name="Reached">Whether the spend reached the budget: no session starts.</param>
/// <param name="ItemCapTokens">The per-item cap in tokens; null for none.</param>
public sealed record AgentBudgetPayload(
    string Day,
    long? DailyTokens,
    long? SpentTodayTokens,
    long? LeftTodayTokens,
    bool Reached,
    long? ItemCapTokens);

/// <summary>A repository paused after three failed sessions in a row (local ADR 0094 §19).</summary>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="FailuresInRow">The failed sessions in a row.</param>
/// <param name="Since">When the last of them was requested.</param>
public sealed record PausedRepositoryPayload(string Repository, int FailuresInRow, DateTimeOffset Since);
