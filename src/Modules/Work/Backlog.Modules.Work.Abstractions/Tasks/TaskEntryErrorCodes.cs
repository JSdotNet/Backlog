namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// The error codes a host has to recognize by name, rather than merely show.
/// <para>
/// Guideline 0004 gives an <c>Error</c> a stable machine-readable code precisely
/// so a host can branch on it, and this is the published half of that contract:
/// the handlers that raise these live in the implementation project, which the
/// desktop side may not see (<c>ModuleSurfaceTests</c>). Without a shared
/// constant the branch would be a literal typed twice, in two projects, with
/// nothing to fail when one of them was edited.
/// </para>
/// <para>
/// Only codes a host must act on differently belong here. A code it merely
/// displays needs no constant — the message is already in the error.
/// </para>
/// </summary>
public static class TaskEntryErrorCodes
{
    /// <summary>
    /// Entry text whose type word is <c>plan</c> reached a path that saves a
    /// task. Import is the only way a roadmap item may come in (ADR 0013 ruling
    /// 2), so this is a refusal rather than the half-typed state most failed
    /// saves are — and the editor, which holds those quietly, has to tell the
    /// person about this one.
    /// </summary>
    public const string PlanBelongsToImport = "entry.plan_belongs_to_import";

    /// <summary>
    /// The entry changed in the store between the save's read of it and its write —
    /// another session, an agent, or this pane in another window saved it first —
    /// so the save was refused and nothing was written. The writer reads the entry
    /// again and, if its change still applies, makes it on the version it now
    /// reads. The editor reloads the entry, keeping the reader's unsaved edit
    /// merged onto it, and says so; an MCP tool answers with a refusal that says to
    /// read and retry.
    /// </summary>
    public const string StaleWrite = "tasks.stale_write";

    /// <summary>
    /// Entry text whose first line after the title is a metadata line written without
    /// backticks. The grammar reads it as body prose, so the entry would lose its type,
    /// status, plan tag and id without a word; a caller that files text on someone's
    /// behalf (<c>create_item</c>) refuses it instead, naming the line rewritten with
    /// backticks (<see cref="EntryTextParser.BareMetadataLine"/>). The pane does not:
    /// a person's typing stays tolerant.
    /// </summary>
    public const string MetadataLineNotBackticked = "entry.metadata_line_not_backticked";
}
