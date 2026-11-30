extern alias DesktopHarness;

using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>The desktop harness with every feature on and its MCP audit log in memory, for a
/// test that calls the real <c>/mcp</c> endpoint through <see cref="McpToolCalls"/>.</summary>
internal sealed class McpHarness : IsolatedHarnessFactory<DesktopHarness::Program>
{
    protected override void ConfigureHarness(IWebHostBuilder builder) =>
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IAppFeatureSettings>(new AllFeaturesOn());
            // In memory, rather than this worktree's mcp-audit.db.
            services.AddSingleton<IMcpAuditLog>(new NoAudit());
        });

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
}
