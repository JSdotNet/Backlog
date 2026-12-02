using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Devbook.Adapters.FileSystem.Chapters;
using Backlog.Modules.Devbook.Adapters.FileSystem.Documents;
using Backlog.Modules.Devbook.Adapters.FileSystem.Instructions;
using Backlog.Modules.Devbook.Adapters.Roslyn;
using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// Every service type the two desktop heads registered in their inline Devbook blocks
/// before issue #738 moved them behind <c>AddDevbookModule</c>, and the open-chapter
/// mirror <c>AddDevbookAiContentSource</c> adds beside them. Diffed from both blocks:
/// the heads registered the same set, and differed only in how two of them were built
/// and how long one of them lived.
/// </summary>
internal static class DevbookModuleServices
{
    public static IReadOnlyList<Type> All { get; } =
    [
        typeof(IDevbookSnapshotCache),
        typeof(DevbookDatabaseRefresher),
        typeof(IDevbookFolderSource),
        typeof(DesignDevbookProvider),
        typeof(AiDevbookProvider),
        typeof(TechnologyDevbookService),
        typeof(DevbookAtlasService),
        typeof(IDevbookSearch),
        typeof(IDevbookVectorSearch),
        typeof(IDevbookReferenceResolver),
        typeof(InstructionSourceDiscovery),
        typeof(DevbookMenu),
        typeof(DevbookCopilotCli),
        typeof(DevbookScope),
        typeof(DevbookUpdateService),
        typeof(DevbookSourceSelection),
        typeof(DevbookBranchReview),
        typeof(DevbookBranchComparisons),
        typeof(DevbookBranchOverview),
        typeof(DevbookFolderOpenService),
        typeof(Arc42DevbookStore),
        typeof(C4DevbookStore),
        typeof(CSharpCodeReader),
        typeof(C4DevbookCode),
        typeof(DevbookChapterWriter),
        typeof(DomainDevbookStore),
        typeof(IDevbookAnnotationStore),
        typeof(IDevbookSubjectStateStore),
        typeof(IDevbookSyncDirectionStore),
        typeof(IDevbookImportLedger),
        typeof(DevbookImportWorker),
        typeof(DevbookOpenChapter)
    ];
}
