namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// One valid version of a repository's factory configuration (local ADR 0079 §1): the
/// configuration as the JSON text devbook's factory contract shapes, who saved it, when, and —
/// for a revert — the earlier version it restored. A version is never changed once written.
/// </summary>
/// <param name="Number">The version's number, from 1, rising by one per version.</param>
/// <param name="Configuration">The configuration as JSON text.</param>
/// <param name="By">Who saved it, as a display name.</param>
/// <param name="At">When it was saved.</param>
/// <param name="RevertedFrom">The version a revert restored, or null.</param>
public sealed record FactoryConfigurationVersion(
    int Number,
    string Configuration,
    string By,
    DateTimeOffset At,
    int? RevertedFrom = null);

/// <summary>
/// An edit that tripped a refusal: kept beside the last valid version, never run, and never
/// replicated (local ADR 0079 §1). Each refusal says where it applies.
/// </summary>
/// <param name="Configuration">The configuration as typed, as JSON text.</param>
/// <param name="Refusals">Every refusal the checker gave it, each by code.</param>
/// <param name="By">Who saved it.</param>
/// <param name="At">When it was saved.</param>
public sealed record FactoryConfigurationDraft(
    string Configuration,
    IReadOnlyList<FactoryRefusal> Refusals,
    string By,
    DateTimeOffset At);

/// <summary>
/// A repository's factory configuration record: its valid versions, oldest first, and the draft
/// a refused edit left. <see cref="Live"/> — the newest version — is the one every run starts
/// on, whatever the draft holds.
/// <para>
/// <see cref="UpdatedAt"/> moves only when <see cref="Versions"/> do: it is what replication
/// orders by, and a draft does not replicate, so saving one leaves it where it was.
/// </para>
/// </summary>
/// <param name="Id">The record's id, <see cref="FactoryConfigurationIds.For"/> of its alias and
/// kind, the same on every device.</param>
/// <param name="RepositoryAlias">The repository, as its registry alias.</param>
/// <param name="Versions">Every valid version kept, oldest first; never empty.</param>
/// <param name="Draft">The refused edit waiting beside the live version, or null.</param>
/// <param name="UpdatedAt">When the versions last changed.</param>
public sealed record FactoryConfigurationRecord(
    Guid Id,
    string RepositoryAlias,
    IReadOnlyList<FactoryConfigurationVersion> Versions,
    FactoryConfigurationDraft? Draft,
    DateTimeOffset UpdatedAt)
{
    /// <summary>The newest valid version: what a run starts on. Derived, so never stored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public FactoryConfigurationVersion Live => Versions[^1];
}

/// <summary>What a save or a revert did.</summary>
public enum FactorySaveOutcome
{
    /// <summary>The configuration passed every rule and is the next version.</summary>
    Versioned,

    /// <summary>The configuration is the live version already; nothing was written but a draft
    /// it replaces was cleared.</summary>
    Unchanged,

    /// <summary>The configuration tripped a refusal and stays a draft; the live version is
    /// unchanged.</summary>
    Draft,

    /// <summary>The configuration is longer than a record may carry; nothing was written.</summary>
    TooLarge,

    /// <summary>A revert named a version the record does not keep; nothing was written.</summary>
    UnknownVersion,
}

/// <summary>A save's or a revert's answer: what it did, the record as it now stands, and the
/// refusals that kept a draft.</summary>
public sealed record FactorySaveResult(
    FactorySaveOutcome Outcome,
    FactoryConfigurationRecord? Record,
    IReadOnlyList<FactoryRefusal> Refusals);
