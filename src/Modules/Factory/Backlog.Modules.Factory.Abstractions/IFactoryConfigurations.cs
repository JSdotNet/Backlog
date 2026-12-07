namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// The Factory's configuration use case (local ADR 0081 §1): one versioned configuration per
/// repository, auto-saved, versioned only when valid. The Factory page and the sequencer tools
/// read and write a repository's configuration through this port alone.
/// <para>
/// Every write stamps when from the Factory's clock and who from the caller's
/// <paramref name="by"/> label; a caller never passes a time.
/// </para>
/// </summary>
public interface IFactoryConfigurations
{
    /// <summary>The repository's record, or null when nothing was saved for it yet — the
    /// sequencer's <c>none</c>, on which a run follows the built-in order.</summary>
    FactoryConfigurationRecord? Get(string repositoryAlias);

    /// <summary>The repository's record, seeding it from devbook's default lanes as version 1
    /// when it holds none — what the Factory page does the first time it opens a
    /// repository.</summary>
    FactoryConfigurationRecord Open(string repositoryAlias, string by);

    /// <summary>
    /// Saves an edit. Every refusal of the factory contract is checked: a configuration that
    /// passes becomes the next version and clears the draft; one that trips a refusal replaces
    /// the draft and leaves the live version as it was.
    /// </summary>
    FactorySaveResult Save(string repositoryAlias, string configuration, string by);

    /// <summary>
    /// Restores an earlier version as the next version, recording which one it restored, and
    /// clears the draft. History is never rewritten: the versions between stay.
    /// </summary>
    FactorySaveResult Revert(string repositoryAlias, int version, string by);
}
