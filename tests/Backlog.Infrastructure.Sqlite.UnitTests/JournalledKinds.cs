using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Events.Adapters.Sqlite;
using Backlog.Modules.Work.Adapters.Goals.Sqlite;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Work.Adapters.Sqlite;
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
