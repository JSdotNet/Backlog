using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory;

/// <summary>
/// What this device keeps beside a repository's committed <c>.devbook/factory.json</c> (local
/// ADR 0081 as amended): the draft, the pending pull request, the export, and the last file it
/// read. Never replicated: each is this device's own.
/// </summary>
/// <param name="RepositoryAlias">The repository, as its registry alias.</param>
/// <param name="Draft">The edit kept beside the file, or null.</param>
/// <param name="Pending">The pull request edits wait in, or null.</param>
/// <param name="Export">The one-time export's pull request, or null.</param>
/// <param name="LastRead">The last file read from a source that answered, or null — what the
/// autonomy policy is read from between reads.</param>
public sealed record FactoryLocalState(
    string RepositoryAlias,
    FactoryConfigurationDraft? Draft,
    FactoryPendingPullRequest? Pending,
    FactoryExport? Export,
    FactoryFileRead? LastRead);

/// <summary>
/// Where the Factory keeps <see cref="FactoryLocalState"/>, and the read-only door onto the
/// versioned store it kept before the configuration moved into the repository. The rules are
/// <see cref="Services.FactoryConfigurations"/>'; the store keeps their answer.
/// </summary>
public interface IFactoryLocalStore
{
    /// <summary>The repository's state, or null when it holds none.</summary>
    FactoryLocalState? Read(string repositoryAlias);

    /// <summary>
    /// Reads the repository's state and writes what <paramref name="change"/> makes of it, in
    /// one step under the store's lock, so two saves never interleave. A null answer writes
    /// nothing. Answers the state as it then stands.
    /// </summary>
    FactoryLocalState? Update(string repositoryAlias, Func<FactoryLocalState?, FactoryLocalState?> change);

    /// <summary>The live version the earlier versioned store keeps for the repository, or null
    /// when it keeps none — read for the one-time export alone, never as a source.</summary>
    FactoryConfigurationVersion? ReadStoredLive(string repositoryAlias);
}
