using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Tests;

/// <summary>What the person set for the orchestrating agents, held in memory, with the store's
/// own checks on a budget or cap.</summary>
internal sealed class InMemoryAgentLimitStore(TimeProvider? clock = null) : IAgentLimitStore
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _resumed = new(StringComparer.OrdinalIgnoreCase);
    private long? _budget;
    private long? _cap;
    private bool _killSwitch;
    private DateTimeOffset? _killSwitchAt;

    public Task<AgentLimitSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(new AgentLimitSettings(
                _budget,
                _cap,
                _killSwitch,
                _killSwitchAt,
                new Dictionary<string, DateTimeOffset>(_resumed, StringComparer.OrdinalIgnoreCase)));
        }
    }

    public Task SetBudgetAsync(long? dailyBudgetTokens, long? itemCapTokens, CancellationToken cancellationToken = default)
    {
        if (AgentLimits.Refusal(dailyBudgetTokens, "The daily budget") is { } budget) throw new ArgumentOutOfRangeException(nameof(dailyBudgetTokens), budget);
        if (AgentLimits.Refusal(itemCapTokens, "The per-item cap") is { } cap) throw new ArgumentOutOfRangeException(nameof(itemCapTokens), cap);

        lock (_gate)
        {
            _budget = dailyBudgetTokens;
            _cap = itemCapTokens;
        }

        return Task.CompletedTask;
    }

    public Task SetKillSwitchAsync(bool on, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _killSwitch = on;
            _killSwitchAt = on ? _clock.GetUtcNow() : null;
        }

        return Task.CompletedTask;
    }

    public Task ResumeRepositoryAsync(string repository, CancellationToken cancellationToken = default)
    {
        lock (_gate) _resumed[repository.Trim()] = _clock.GetUtcNow();

        return Task.CompletedTask;
    }
}
