namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>RenameRepository</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>RenameRepositoryHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RenameRepository
{
    /// <summary>
    /// Re-points every entry that names <see cref="OldId"/> at <see cref="NewId"/>,
    /// once the registry has followed a repository rename.
    /// <para>
    /// Without it the next <c>ReconcileRepositoryIds</c> pass would register <see cref="OldId"/>
    /// as a directory-less repository. Idempotent; tombstoned entries are left alone.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/repositories/requirements.md#requirement-a-rename-re-points-what-was-filed-against-the-old-name (local ADR 0102)</remarks>
    public sealed record Command(string OldId, string NewId)
    {
        public static readonly Error BlankId = Error.Validation(
            "repository.rename_blank_id",
            "Both the old and the new repository id are needed.");
    }

    /// <summary>How many tasks the rename re-pointed: the count a settings screen's status line or a startup log
    /// says, and how a test tells "nothing to do" from "did not run".</summary>
    public sealed record Response(int Changed);
}
