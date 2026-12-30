using Backlog.Modules.Devbook.UI;
using Backlog.Modules.Devbook.FileSystem.Chapters;
using Backlog.Modules.Devbook.FileSystem.Documents;
using Backlog.Modules.Devbook.FileSystem.Instructions;
using Backlog.Modules.Devbook.Roslyn;
using Backlog.Modules.Devbook.Storage;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// Every Devbook service type the two desktop heads need from <c>AddDevbookModule</c>.
/// The heads need the same set, and differ only in how two of them are built
/// and how long one of them lives.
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
        typeof(TechnologyDocumentProvider),
        typeof(TechnologyDevbookService),
        typeof(DevbookAtlasService),
        typeof(IDevbookSearch),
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
        typeof(IDevbookFolderFinder),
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
        typeof(DevbookImportWorker)
    ];
}
