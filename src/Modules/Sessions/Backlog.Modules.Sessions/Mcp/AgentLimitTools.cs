using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.ComponentModel;
using System.Globalization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using JSdotNet.Results;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// Backlog's limits on the orchestrating agents (local ADR 0094 §18–§20) for the herdr mods'
/// grant (<c>herdr:mods</c>, local ADR 0093 §11): <c>get_agent_limits</c> reads the budget,
/// today's spend, the kill switch and the paused repositories; <c>set_kill_switch</c> and
/// <c>resume_repository</c> are the person's acts. No dispatcher tool sets either.
/// Its own group (<see cref="SessionsMcpTools.AgentLimits"/>) behind <c>session-requests</c>.
/// </summary>
/// <param name="store">What the person set.</param>
/// <param name="reader">The limits as they stand.</param>
[McpServerToolType]
public sealed class AgentLimitTools(IAgentLimitStore store, IAgentLimitsReader reader)
{
    internal const string GetAgentLimits = "get_agent_limits";
    internal const string SetKillSwitch = "set_kill_switch";
    internal const string ResumeRepository = "resume_repository";

    [McpServerTool(Name = GetAgentLimits, Title = "Read the agents' budget, pauses and kill switch", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "Backlog's limits on the orchestrating agents: the daily token budget beside the uncached tokens today's "
        + "runs spent (UTC day, the figure list_run_usage reports), the per-item cap, whether the kill switch is on, "
        + "and the repositories paused after three failed sessions in a row. Read-only.")]
    public async Task<AgentLimitsPayload> GetAgentLimitsAsync(CancellationToken cancellationToken = default) =>
        AgentLimitsPayload.From(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = SetKillSwitch, Title = "Stop or release every orchestrating agent", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Turns the kill switch on (on: true) or off (on: false). While it is on, the orchestrator and every project "
        + "manager stop at their next check-in and no session request can be claimed; running sessions finish their "
        + "turn. Answers the limits read back after the write. Idempotent.")]
    public async Task<AgentLimitsPayload> SetKillSwitchAsync(
        [Description("true to stop every orchestrating agent, false to release them.")]
        bool on,
        [Description("Your session id, so this write joins your change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        await store.SetKillSwitchAsync(on, cancellationToken).ConfigureAwait(false);

        return AgentLimitsPayload.From(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
    }

    [McpServerTool(Name = ResumeRepository, Title = "Resume a paused repository", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Resumes a repository paused after three failed sessions in a row: its requests can be claimed again, and "
        + "only sessions requested from now count towards its next pause. Answers the limits read back after the "
        + "write. Idempotent.")]
    public async Task<AgentLimitsPayload> ResumeRepositoryAsync(
        [Description("The repository, as owner/name.")]
        string repository,
        [Description("Your session id, so this write joins your change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(repository) || !repository.Contains('/', StringComparison.Ordinal))
        {
            throw McpFailure.From(Error.Validation("agent_limits.repository", $"repository must be owner/name, not '{repository}'."));
        }

        await store.ResumeRepositoryAsync(repository.Trim(), cancellationToken).ConfigureAwait(false);

        return AgentLimitsPayload.From(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
    }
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
