using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.FileSystem;

/// <summary>
/// The workspace store names the tools catalog folder a root move carries as a literal,
/// so FileSystem sees no context (local ADR 0074 §1). It is a stored name (§6) and must
/// stay the one the catalog is written under.
/// </summary>
public sealed class ToolsCatalogFolderNameTests
{
    [Fact]
    public void A_root_move_carries_the_tools_catalog_folder() =>
        Assert.Contains(DevToolConfigurationPaths.ToolFolderName, WorkspaceSettingsStore.OwnedRootFolders);
}
