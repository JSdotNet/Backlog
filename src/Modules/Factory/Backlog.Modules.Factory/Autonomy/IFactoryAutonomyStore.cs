using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.Autonomy;

/// <summary>
/// Where the Factory keeps each repository's autonomy record (local ADR 0094 §22): beside the
/// configurations, in a store of the Factory's own. The rules are
/// <see cref="FactoryAutonomy"/>'s; the store keeps their answer.
/// </summary>
public interface IFactoryAutonomyStore
{
    /// <summary>The repository's record, or null when none was saved.</summary>
    AutonomyRecord? Read(string repositoryAlias);

    /// <summary>
    /// Reads the repository's record and writes what <paramref name="change"/> makes of it, in
    /// one step under the store's lock. A null answer writes nothing. Answers the record as it
    /// then stands.
    /// </summary>
    AutonomyRecord? Update(string repositoryAlias, Func<AutonomyRecord?, AutonomyRecord?> change);

    /// <summary>Every record that changed after <paramref name="watermark"/>, oldest first — what
    /// the factory exchange's push sends (local ADR 0094 §22).</summary>
    IReadOnlyList<AutonomyRecord> ListChangedSince(DateTimeOffset watermark);
}

/// <summary>
/// Reads the facts a raise depends on from the repository's default branch (local ADR 0094 §24):
/// the committed ceiling, required pull request checks and branch protection. Never throws for
/// a fact it cannot read: that fact comes back null, and a raise that needs it is refused.
/// </summary>
public interface IAutonomyRepositoryFactsSource
{
    /// <summary>The repository's facts, each null when it could not be read.</summary>
    Task<AutonomyRepositoryFacts> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default);
}

/// <summary>The facts source of a host with no GitHub to ask: every fact unknown, so nothing is
/// raised above Assisted.</summary>
public sealed class UnknownAutonomyRepositoryFacts : IAutonomyRepositoryFactsSource
{
    /// <inheritdoc />
    public Task<AutonomyRepositoryFacts> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
        Task.FromResult(AutonomyRepositoryFacts.Unknown);
}
