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
    /// becomes the draft on this device and is never proposed. One that passes is proposed as a
    /// pull request from a new <c>factory/&lt;alias-slug&gt;-…</c> branch — or, while one is pending for the
    /// repository, committed onto its branch — or kept as a draft when no pull request can carry
    /// it. One the file, or the pending pull request, already holds clears the draft.
    /// </summary>
    Task<FactorySaveResult> SaveAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exports, once per repository, the configuration the store Backlog kept before the file
    /// moved into the repository: a pull request from a new <c>factory/export-&lt;alias-slug&gt;-…</c>
    /// branch adds <c>.devbook/factory.json</c> with the retired <c>withReview</c> rewritten and
    /// <c>autonomy</c> set to the record's limits, switches, reviewer and auto-merge — never the
    /// level or the protected paths. That pull request is also the repository's pending one, so
    /// later edits are committed onto it. Where the repository already commits the file, another
    /// pull request is pending, or this device keeps a draft, nothing is opened; a rewritten configuration the checker refuses
    /// becomes the draft instead. The person merges the pull request.
    /// </summary>
    Task<FactoryExportResult> ExportAsync(string repositoryAlias, string by, CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards the draft this device keeps for the repository, on the person's word, and reads
    /// again: the map then draws the pending pull request's configuration, or the committed one.
    /// The pending pull request and the export record are left as they are; a repository with no
    /// draft changes nothing.
    /// </summary>
    Task<FactoryConfigurationRead> DiscardDraftAsync(string repositoryAlias, CancellationToken cancellationToken = default);
}
