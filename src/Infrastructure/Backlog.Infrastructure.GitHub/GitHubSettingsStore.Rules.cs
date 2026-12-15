using JSdotNet.Domain.Rules;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// The Repository Registry's rules the store enforces, one per invariant of
/// <c>.devbook/domain/repositories/domain.invariants.md</c> whose <c>Enforced at:</c> names
/// <see cref="GitHubSettingsStore"/> (local ADR 0079). The registry has no aggregate class — it
/// is the store's two documents — so each rule sits on the store, and the one
/// <see cref="GitHubSettings"/> answers sits there. Each id is the chapter's <c>rule:</c> and the
/// <c>[ProofFact]</c> that proves it.
/// <para>
/// The store's mutators return a <see cref="Result"/> (local ADR 0079 §3): a guard's refusal is
/// the guard's own <see cref="Error"/>, its code the rule id and its <see cref="Error.Message"/>
/// the sentence the settings screen shows — <see cref="LastActiveRepository"/> for
/// <see cref="LastActiveRepositoryStays"/>. Every other refusal is an <see cref="Error"/> with a
/// <c>repositories.*</c> code of its own and the sentence the store always gave.
/// </para>
/// </summary>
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
