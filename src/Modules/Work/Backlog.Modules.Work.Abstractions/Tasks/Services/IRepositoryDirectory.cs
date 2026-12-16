
namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>One repository the registry knows about, in the terms Backlog
/// Management needs it in.</summary>
/// <param name="Alias">The short name a person types in a <c>`repo:`</c> token,
/// and the label every chip, picker and colour mark reads. A mutable display and typing
/// label, never what an entry's <c>repo_ids</c> holds; <see cref="TasksRepositoryRef.Id"/>
/// is.</param>
/// <param name="Owner">The GitHub account or organisation the repository sits
/// under.</param>
/// <param name="Name">The repository's own name under that owner.</param>
public sealed record TasksRepositoryRef(string Alias, string Owner, string Name)
{
    /// <summary>
    /// The <c>owner/name</c> identity an entry's <c>repo_ids</c> holds, so renaming an alias
    /// leaves every entry its target. Computed, not a positional parameter, so it cannot drift
    /// from owner and name.
    /// </summary>
    /// <remarks>Term: .devbook/domain/repositories/domain.md#repository</remarks>
    public string Id => $"{Owner}/{Name}";

    /// <summary>
    /// Whether the repository is archived (local ADR 0029). An init property rather
    /// than a positional one, so every existing construction still reads as active.
    /// <para>
    /// The directory still lists and resolves an archived repository: finished work
    /// filed against it keeps counting, and the reconcile pass must not re-register
    /// or orphan its id. Each picker hides it on its own.
    /// </para>
    /// </summary>
    public bool IsArchived { get; init; }
}

/// <summary>
/// PORT — which repositories exist, and how a name a plan wrote becomes one of
/// them. Tasks does not own the repository list, so it asks; the adapter over Settings answers.
/// <para>
/// <see cref="Register"/> returns the registered reference because Import asks for a
/// repository to exist and never learns enough to construct one itself.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/repositories/domain.md#repository-registry. Rule: .devbook/domain/work/features.task.md#repository-resolution-on-import</remarks>
public interface IRepositoryDirectory
{
    /// <summary>Every repository the registry currently knows, in the order it
    /// holds them. Empty when none is configured.</summary>
    IReadOnlyList<TasksRepositoryRef> Repositories { get; }

    /// <summary>The repository a name refers to, or null when the registry has
    /// never seen it; null is an ordinary answer, not a failure.
    /// <para>
    /// A name containing a <c>/</c> is an <see cref="TasksRepositoryRef.Id"/>, matched without
    /// regard to case because GitHub is case-preserving but not case-sensitive. Anything else
    /// is an alias, matched exactly, since both sides went through the same normalization.
    /// </para></summary>
    TasksRepositoryRef? Resolve(string name);

    /// <summary>Registers a repository under the name a plan gave it and returns
    /// it. Idempotent: a name the registry already knows is answered with what it
    /// already has, because a plan naming one repository twice is one repository.
    /// <para>
    /// A failure, carrying the registry's own sentence, when the registry could not keep the
    /// repository: an expected outcome Import must stop on before it files an entry against it.
    /// </para></summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#repository-resolution-on-import</remarks>
    Result<TasksRepositoryRef> Register(string name);

    /// <summary>Whether an <see cref="TasksRepositoryRef.Id"/> is one somebody
    /// removed and has not configured again. The start-up reconcile pass asks
    /// before registering an id nothing answers to, so a removal is not undone
    /// by the entries that still name it. False by default, for a directory
    /// with no memory of removals.</summary>
    bool WasRemoved(string id) => false;
}
