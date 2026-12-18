namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>Classification of a backlog entry.</summary>
public enum EntryType
{
    Prompt,
    Task,
    Idea,

    /// <summary>A check a person runs by hand against work already done.</summary>
    Test
}

/// <summary>
/// Which half of the entry-text grammar a parsed segment belongs to: a task, whatever its
/// <see cref="EntryType"/>, or a <c>plan</c>, which describes a roadmap item and carries no
/// <see cref="EntryType"/>. Only Import acts on a <c>plan</c> segment.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#entry-kind (local ADR 0013 §2)</remarks>
public enum EntryKind
{
    Task,
    Plan
}

/// <summary>Lifecycle state of a backlog entry.</summary>
public enum EntryStatus
{
    Draft,
    Ready,
    InProgress,
    Done,
    Archived
}

/// <summary>Ranking of a backlog entry.</summary>
public enum Priority
{
    Low,
    Medium,
    High,
    Critical
}

/// <summary>
/// Which of the two readings of an entry's body a reader last asked for: the
/// steps, or the markdown block they are written in. A display preference, not a fact about
/// the work, carried in the entry's own text so it survives the file being shared.
/// </summary>
/// <remarks>Token: .devbook/design/content-editing.md#scheduling-and-dependency-tokens</remarks>
public enum EntryView
{
    /// <summary>The steps, as a list of rows.</summary>
    Steps,

    /// <summary>The body, as one markdown block.</summary>
    Notes
}

/// <summary>Completion state of a sub-item.</summary>
public enum SubItemStatus
{
    Pending,
    Done
}
