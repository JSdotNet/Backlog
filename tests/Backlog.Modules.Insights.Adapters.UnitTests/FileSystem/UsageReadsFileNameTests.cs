using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Insights.Adapters.FileSystem;

namespace Backlog.Modules.Insights.Adapters.UnitTests.FileSystem;

/// <summary>
/// The workspace store names the usage read log's file as a literal, so FileSystem sees
/// no context (local ADR 0074 §1). It is a stored name (§6) and must stay the one the
/// log was always written under.
/// </summary>
public sealed class UsageReadsFileNameTests
{
    [Fact]
    public void The_workspace_store_points_at_the_usage_read_log_file()
    {
        using var temp = new TemporaryDirectory("backlog-usage-reads-name");
        var store = new WorkspaceSettingsStore(temp.Path, Path.Combine(temp.Path, "settings.json"), _ => null);

        Assert.Equal(UsageReadLogStore.FileName, Path.GetFileName(store.UsageReadsPath));
    }
}
