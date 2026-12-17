using JSdotNet.Domain.Rules;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// The Repository Registry's rules the store enforces, one per invariant whose
/// <c>Enforced at:</c> names <see cref="GitHubSettingsStore"/>: the registry has no
/// aggregate class, so each rule sits on the store, its id the chapter's <c>rule:</c>.
/// A guard's refusal is the guard's own <see cref="Error"/>, its message the sentence
/// the settings screen shows; every other refusal of a mutator has a
/// <c>repositories.*</c> code of its own.
/// </summary>
/// <remarks>Rule: .devbook/domain/repositories/domain.invariants.md#repository-registry (local ADR 0079 §3)</remarks>
public sealed partial class GitHubSettingsStore
{
    /// <summary>
    /// Archiving or unarchiving changes only the archived flag of the row: everything else the
    /// repository is stays, so Unarchive restores it only because Archive never touched it.
    /// </summary>
    public static readonly Effect ArchivingKeepsIdentityAndSettings =
        Rule.Effect("repositories.repository-registry.archiving-keeps-identity-and-settings");

    /// <summary>
    /// A registry that holds repositories holds at least one active one: no edit may leave it
    /// with none, however the last active one would go. An empty registry is allowed.
    /// </summary>
    public static readonly Guard<IReadOnlyCollection<GitHubRepositoryRef>> LastActiveRepositoryStays =
        Rule.Guard<IReadOnlyCollection<GitHubRepositoryRef>>(
            "repositories.repository-registry.last-active-repository-stays",
            next => next.Count == 0 || next.Any(r => !r.Archived),
            LastActiveRepository);

    /// <summary>A rename leaves the row it renames archived or active as it was.</summary>
    public static readonly Effect RenameKeepsArchived =
        Rule.Effect("repositories.repository-registry.rename-keeps-archived");

    /// <summary>
    /// A rename relabels a repository only while its alias is still the one its old name
    /// normalizes to: an alias somebody chose stays (local ADR 0060 §1).
    /// </summary>
    public static readonly Guard<GitHubRepositoryRef> RenameRelabelsOnlyAnOldNameAlias =
        Rule.Guard<GitHubRepositoryRef>(
            "repositories.repository-registry.rename-relabels-only-an-old-name-alias",
            repository => string.Equals(repository.Alias, GitHubRepositoryRef.NormalizeAlias(repository.Name), StringComparison.Ordinal),
            repository => $"The alias '{repository.Alias}' was chosen, so a rename keeps it.");

    /// <summary>
    /// Only <see cref="SetEvidenceSource"/> changes a repository's evidence branch and folder:
    /// retyping the list, a colour, a clone, a devbook source, labels or a rename leave them as
    /// they were. The effect is the stored row's evidence source carried onto the row an edit
    /// rebuilds, in <see cref="PreserveExistingRepositorySettings"/>.
    /// </summary>
    public static readonly Effect OtherEditsKeepTheEvidenceSource =
        Rule.Effect("repositories.repository-registry.other-edits-keep-the-evidence-source");
}
