using Backlog.SharedKernel.Mcp;

namespace Backlog.Tests;

/// <summary>The audit log as the page reads it: records held oldest first and
/// answered newest first, the count asked for remembered.</summary>
internal sealed class FakeAuditLog(params McpAuditRecord[] records) : IMcpAuditLog
{
    private readonly List<McpAuditRecord> _records = [.. records];
    private Action? _changed;

    public int AskedFor { get; private set; }

    public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

    public event Action? Changed
    {
        add => _changed += value;
        remove => _changed -= value;
    }

    public void Add(McpAuditRecord record)
    {
        lock (_records) _records.Add(record);
        _changed?.Invoke();
    }

    public Task AppendAsync(McpAuditRecord record, CancellationToken cancellationToken = default)
    {
        Add(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<McpAuditRecord>> LatestAsync(int count, CancellationToken cancellationToken = default)
    {
        AskedFor = count;
        lock (_records) return Task.FromResult<IReadOnlyList<McpAuditRecord>>([.. _records.AsEnumerable().Reverse().Take(count)]);
    }
}
