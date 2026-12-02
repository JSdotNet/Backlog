using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Devbook.Adapters.FileSystem;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem;

/// <summary>
/// The workspace store and the checkpoints name the Devbook stores' folders under the root
/// as literals, so FileSystem sees no context (local ADR 0074 §1). They are stored names
/// (§6): a move carries them and a checkpoint copies them, so each literal must stay the
/// name its store writes under.
/// </summary>
public sealed class DevbookStoredFolderNamesTests
{
    [Theory]
    [InlineData(DevbookAnnotationStore.FolderName)]
    [InlineData(DevbookSubjectStateStore.FolderName)]
    [InlineData(DevbookImportLedger.FolderName)]
    public void A_root_move_carries_each_devbook_store_folder(string folder) =>
        Assert.Contains(folder, WorkspaceSettingsStore.OwnedRootFolders);

    [Theory]
    [InlineData(DevbookAnnotationStore.FolderName)]
    [InlineData(DevbookSubjectStateStore.FolderName)]
    public void A_checkpoint_copies_the_remarks_and_the_subject_states(string folder) =>
        Assert.Contains(folder, AgentCheckpoints.CopiedFolders);
}
