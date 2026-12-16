namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// The Factory's configuration use case (local ADR 0081 as amended): a repository's
/// configuration is its committed <c>.devbook/factory.json</c>, read from the clone on this
/// machine or else from the default branch on GitHub. Backlog changes the file only through a
/// pull request; an edit that trips a refusal, or that no pull request could carry, stays a
/// draft on this device. The Factory page and the sequencer tools read and write a repository's
/// configuration through this port alone.
/// <para>
/// Every write stamps when from the Factory's clock and who from the caller's
/// <c>by</c> label; a caller never passes a time.
/// </para>
/// </summary>
public interface IFactoryConfigurations
{
    /// <summary>
    /// Reads the repository's file: from its clone first, then from its default branch on
    /// GitHub, else none. A source that cannot be read is said in
    /// <see cref="FactoryConfigurationRead.Source"/>, never thrown.
    /// </summary>
    Task<FactoryConfigurationRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves an edit. Every refusal of the factory contract is checked: one that trips a refusal
    /// becomes the draft on this device and is never proposed; one that passes is proposed, or
    /// kept as a draft when no pull request can carry it; one the file already holds clears the
    /// draft.
    /// </summary>
    Task<FactorySaveResult> SaveAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken = default);
}
