using System.Reflection;
using System.Text.RegularExpressions;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Mcp;

namespace Backlog.HostComposition.UnitTests.PortGuard;

/// <summary>
/// Which port members only read. It lists reads and never writes, so a member nobody thought about
/// counts as a write and fails the guard until someone looks at it.
/// </summary>
internal static partial class ReadShape
{
    /// <summary>First words that mean a read on every port. A word that is a read on one port only,
    /// such as <c>Open</c> or <c>Count</c>, belongs in <see cref="Members"/>.</summary>
    private static readonly HashSet<string> Verbs = new(StringComparer.Ordinal)
    {
        "Describe", "Enumerate", "Find", "Gather", "Get", "Has", "Inspect", "Is", "List", "Load", "Lookup", "Read", "Resolve", "Search", "Was",
    };

    /// <summary>Members named for what they answer rather than with a verb. Add one here only after
    /// reading that it saves nothing.</summary>
    private static readonly IReadOnlyDictionary<Type, string[]> Members = new Dictionary<Type, string[]>
    {
        [typeof(IAgentSessionRecordStore)] = [nameof(IAgentSessionRecordStore.All), nameof(IAgentSessionRecordStore.AmendedSince)],
        [typeof(IBacklogTagSource)] = [nameof(IBacklogTagSource.TagsInUseAsync)],
        [typeof(IBrainBacklinks)] = [nameof(IBrainBacklinks.ChapterLinksAsync), nameof(IBrainBacklinks.LinksToAsync)],
        [typeof(IBrainFolderSource)] = [nameof(IBrainFolderSource.Areas), nameof(IBrainFolderSource.BrainFolderPresent)],
        [typeof(IBrainJournal)] = [nameof(IBrainJournal.Days)],
        [typeof(IBrainLives)] = [nameof(IBrainLives.LifeOf)],
        [typeof(IBrainReviewDates)] = [nameof(IBrainReviewDates.DueAsync)],
        [typeof(IBrainTaskLinks)] = [nameof(IBrainTaskLinks.NotesByTaskAsync), nameof(IBrainTaskLinks.TasksOfAsync)],
        [typeof(IBranchPullRequests)] = [nameof(IBranchPullRequests.OfHeadBranchAsync)],
        [typeof(ICalendarCapacity)] = [nameof(ICalendarCapacity.HoursOn)],
        [typeof(ICalendarWindowScope)] = [nameof(ICalendarWindowScope.BandFor), nameof(ICalendarWindowScope.InScope)],
        [typeof(ICaptureRunLog)] = [nameof(ICaptureRunLog.EntriesFor), nameof(ICaptureRunLog.LastRunFor)],
        [typeof(IChangeRestore)] = [nameof(IChangeRestore.PlanAsync)],
        [typeof(IDeliveryRunEvidence)] = [nameof(IDeliveryRunEvidence.BranchEvidenceAsync), nameof(IDeliveryRunEvidence.BranchFramesAsync), nameof(IDeliveryRunEvidence.FramesAsync)],
        // Rebuilds the index the panels read, derived from files that stay as they are (local ADR 0089 §1).
        [typeof(IDevbookDatabaseRefresher)] = [nameof(IDevbookDatabaseRefresher.RefreshAsync)],
        [typeof(IDevbookFileTree)] = [nameof(IDevbookFileTree.DirectoryExists), nameof(IDevbookFileTree.FileExists)],
        [typeof(IDevbookFolderSource)] =
        [
            nameof(IDevbookFolderSource.EvidenceRef), nameof(IDevbookFolderSource.FileTree), nameof(IDevbookFolderSource.Folders), nameof(IDevbookFolderSource.RemarkBranch), nameof(IDevbookFolderSource.ReviewFolders),
            // These fetch what is about to be read; the repository's own files stay as they are.
            nameof(IDevbookFolderSource.PrepareContentAsync), nameof(IDevbookFolderSource.PrepareEvidenceAsync),
            nameof(IDevbookFolderSource.PrepareEvidenceFilesAsync), nameof(IDevbookFolderSource.PrepareListingAsync),
        ],
        [typeof(IDevbookPersonalSource)] =
        [
            nameof(IDevbookPersonalSource.ConflictPairs), nameof(IDevbookPersonalSource.HiddenTabs), nameof(IDevbookPersonalSource.RootPresent), nameof(IDevbookPersonalSource.Tabs),
        ],
        [typeof(IDevbookSyncVerdicts)] = [nameof(IDevbookSyncVerdicts.For)],
        [typeof(IDevbookTaskTitles)] = [nameof(IDevbookTaskTitles.TitleFor)],
        [typeof(IDiskSpace)] = [nameof(IDiskSpace.CheckAsync)],
        [typeof(IEntrySessionRequests)] = [nameof(IEntrySessionRequests.OpenAsync)],
        [typeof(IEnvironments)] = [nameof(IEnvironments.For), nameof(IEnvironments.HiddenCount)],
        [typeof(IInboxBrainTarget)] = [nameof(IInboxBrainTarget.UnfiledNotesAsync)],
        [typeof(ILinkedPullRequestStates)] = [nameof(ILinkedPullRequestStates.Kept), nameof(ILinkedPullRequestStates.StatesOfAsync)],
        [typeof(ILinkedSessionStates)] = [nameof(ILinkedSessionStates.StatesOfAsync)],
        [typeof(IMcpAccessDesk)] = [nameof(IMcpAccessDesk.Waiting)],
        [typeof(IMcpAuditLog)] = [nameof(IMcpAuditLog.LatestAsync)],
        [typeof(IPlanSessionRequests)] = [nameof(IPlanSessionRequests.OpenAsync)],
        [typeof(IPlanTagSessionRequests)] = [nameof(IPlanTagSessionRequests.OpenAsync), nameof(IPlanTagSessionRequests.RepositoriesAsync)],
        [typeof(IQuestionRelay)] = [nameof(IQuestionRelay.WaitAsync)],
        [typeof(IRoadmapProjectNoteArchive)] = [nameof(IRoadmapProjectNoteArchive.FinishedAsync), nameof(IRoadmapProjectNoteArchive.FinishedPlansAsync)],
        [typeof(IRoadmapTagSource)] = [nameof(IRoadmapTagSource.PlansOnMyDayAsync), nameof(IRoadmapTagSource.TagsInUseAsync)],
        [typeof(ISessionRepositoryResolver)] = [nameof(ISessionRepositoryResolver.RepositoryOf)],
        [typeof(IShownRepositories)] = [nameof(IShownRepositories.AliasOf)],
        [typeof(ISpendBudgetSettings)] = [nameof(ISpendBudgetSettings.BudgetFor)],
        [typeof(ISurfaceCatalog)] = [nameof(ISurfaceCatalog.TryGet)],
        [typeof(ITaskLookup)] = [nameof(ITaskLookup.LinkedPullRequests), nameof(ITaskLookup.TaskForPullRequest), nameof(ITaskLookup.TaskForSession)],
        [typeof(IUsageReadStatus)] = [nameof(IUsageReadStatus.For)],
    };

    /// <summary>Whether <paramref name="member"/> may save something. A property's getter and an event's
    /// subscription never do; a property's setter does.</summary>
    public static bool IsWrite(MethodBase member)
    {
        if (member.IsConstructor) return false;
        if (member.IsSpecialName) return member.Name.StartsWith("set_", StringComparison.Ordinal);

        return !Verbs.Contains(FirstWord().Match(member.Name).Value)
            && !(Members.TryGetValue(member.DeclaringType!, out var reads) && reads.Contains(member.Name));
    }

    [GeneratedRegex("^[A-Z][a-z]*")]
    private static partial Regex FirstWord();
}
