extern alias DesktopHarness;

using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The checkpoint before an agent's write, over the harness's real <c>/mcp</c> endpoint:
/// a checkpoint that cannot be taken is logged, and the write it was due before still
/// lands. The copy, its interval and its failures on their own are
/// <c>AgentCheckpointsTests</c>'; which calls are writes is <c>AgentCheckpointFilterTests</c>'.
/// </summary>
public sealed class AgentCheckpointWriteTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Requirement "A failed checkpoint lets the write go on",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task The_disk_is_full()
    {
        // Given an agent's write due a checkpoint — none taken yet — and no room to take it
        var log = new WarningLog();
        await using var harness = new FullDiskHarness(log);
        using var client = harness.CreateClient();
        using var scope = harness.Services.CreateScope();
        var tasks = new ModuleTasks(scope.ServiceProvider);
        var created = Assert.IsType<Ok<SaveTaskFromText.Response>>((await tasks.SaveFromTextAsync(null, "# Shared\n`task`\n", 0, cancellationToken: Ct)).Value).Value;
        Assert.Empty(harness.Services.GetRequiredService<AgentCheckpoints>().List());

        // When the write runs
        var answered = await McpToolCalls.CallToolAsync(
            client, "comment", new { id = created.Entry.Id, text = "A note from the session.", sessionId = "sess-full-disk" }, Ct);

        // Then the write lands and the failure is logged
        Assert.DoesNotContain("\"isError\":true", answered, StringComparison.Ordinal);
        var entry = await tasks.GetAsync(created.Entry.Id, Ct);
        Assert.NotNull(entry);
        Assert.Contains("A note from the session.", entry.Body, StringComparison.Ordinal);
        var warning = Assert.Single(log.Warnings);
        Assert.IsType<IOException>(warning);
    }

    /// <summary>The MCP harness, with a checkpoint whose database copy finds the disk full.</summary>
    private sealed class FullDiskHarness(WarningLog log) : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        protected override void ConfigureHarness(IWebHostBuilder builder) =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IAppFeatureSettings>(new AllFeaturesOn());
                // In memory, rather than this worktree's mcp-audit.db.
                services.AddSingleton<IMcpAuditLog>(new NoAudit());
                services.RemoveAll<AgentCheckpoints>();
                services.AddSingleton(sp => new AgentCheckpoints(
                    () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory,
                    log: log,
                    copyDatabase: (_, _) => throw new IOException("There is not enough space on the disk.")));
            });
    }

    private sealed class NoAudit : IMcpAuditLog
    {
        public event Action? Changed;

        public Task AppendAsync(McpAuditRecord record, CancellationToken cancellationToken = default)
        {
            Changed?.Invoke();
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<McpAuditRecord>> LatestAsync(int count, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<McpAuditRecord>>([]);
    }

    /// <summary>The exceptions <see cref="AgentCheckpoints"/> logged at warning.</summary>
    // Differs from RecordingLogger: it locks its list, because the host logs from its own threads while the test reads it.
    private sealed class WarningLog : ILogger<AgentCheckpoints>
    {
        public List<Exception?> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning) lock (Warnings) Warnings.Add(exception);
        }
    }
}
