namespace Backlog.Modules.Factory.Sequencing;

/// <summary>
/// The repositories the sequencer tools resolve a caller's <c>owner/name</c> against: the
/// registry's alias — the key of a factory configuration — and its <c>owner/name</c>, or null
/// for a repository the registry does not know.
/// </summary>
/// <param name="resolve">Resolves an <c>owner/name</c> or an alias.</param>
public sealed class SequencerRepositories(Func<string, (string Alias, string FullName)?> resolve)
{
    /// <summary>The registry's alias and <c>owner/name</c> for <paramref name="repository"/>.</summary>
    public (string Alias, string FullName)? Resolve(string repository) =>
        string.IsNullOrWhiteSpace(repository) ? null : resolve(repository.Trim());
}
