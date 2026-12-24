namespace Backlog.Modules.Devbook.Contracts;

/// <summary>What the Devbook's use cases share.</summary>
public static class DevbookUseCases
{
    /// <summary>
    /// Why a Devbook command begins no unit of work (local ADR 0086 §5): what it writes — a remark, a
    /// subject's workflow state, a sync direction, a chapter file, the import ledger — is a file of the
    /// Devbook's own under the storage folder or in the clone, and <c>devbook.db</c> is an index rebuilt
    /// from those files. None of them is <c>backlog.db</c>, so no transaction holds them: the store writes
    /// at once and journals the revision itself.
    /// </summary>
    public const string AStoreOfItsOwn =
        "A Devbook write lands in a file of the Devbook's own (a remark, a subject's state, a sync direction, a chapter, the import ledger), never in backlog.db, so no transaction holds it: the store writes at once and journals the revision itself.";
}
