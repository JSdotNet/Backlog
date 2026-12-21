using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Events.Adapters.Sqlite;
using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Work.Tasks;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>Every journalled kind the hosts register, as each context's adapter registers
/// it, so the journal and the restore are tested over the real owners.</summary>
internal static class JournalledKinds
{
    public static IReadOnlyList<SqliteJournalledKind> All(ITaskRepository tasks) =>
    [
        new TaskJournalledKind(tasks),
        WorkSqliteRegistration.PlanJournalledKind,
        GoalsSqliteRegistration.GoalJournalledKind,
        GoalsSqliteRegistration.ImpedimentJournalledKind,
        new InboxItemJournalledKind(),
        new KnowledgeEventJournalledKind(),
    ];
}
