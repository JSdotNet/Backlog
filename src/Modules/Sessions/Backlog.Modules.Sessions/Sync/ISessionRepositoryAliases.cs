using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Sessions.Sync;

/// <summary>
/// PORT — what a repository this machine recorded is called, in the word session
/// records put on the wire (local ADR 0087 §6).
/// <para>
/// One lookup, not an injected <see cref="IRepositoryDirectory"/>: that also carries
/// <see cref="IRepositoryDirectory.Register"/>, which a background push must not reach
/// (local ADR 0096).
/// </para>
/// </summary>
public interface ISessionRepositoryAliases
{
    /// <summary>
    /// The alias configured for <paramref name="repository"/>, or null when this
    /// machine has none; the caller then sends what the agent recorded, never anything
    /// derived from a working folder.
    /// </summary>
    /// <param name="repository">The <c>owner/name</c> the agent recorded.</param>
    string? AliasFor(string repository);
}

/// <summary>
/// The alias directory this product already has, behind
/// <see cref="ISessionRepositoryAliases"/>: the Work module's
/// <see cref="IRepositoryDirectory"/>, the one place an alias is configured.
/// <para>
/// The directory is optional: a head may compose session sync without Work's adapters,
/// and then every answer is null, so the recorded <c>owner/name</c> goes.
/// </para>
/// </summary>
public sealed class RepositoryDirectorySessionAliases : ISessionRepositoryAliases
{
    private readonly IRepositoryDirectory? _repositories;

    public RepositoryDirectorySessionAliases(IRepositoryDirectory? repositories) =>
        _repositories = repositories;

    /// <summary>
    /// Asked of the directory on every call rather than cached, for the reason
    /// <c>SettingsRepositoryDirectory</c> reads its store on every access:
    /// somebody can add a repository in Settings while a cycle is running, and
    /// the next batch should carry the alias they just chose.
    /// </summary>
    public string? AliasFor(string repository)
    {
        if (_repositories is null || string.IsNullOrWhiteSpace(repository)) return null;

        // Resolve dispatches on shape — a name containing a slash is matched
        // against owner/name without regard to case — so the recorded coordinate
        // is exactly what it expects, and nothing here has to parse it first.
        return _repositories.Resolve(repository)?.Alias;
    }
}
