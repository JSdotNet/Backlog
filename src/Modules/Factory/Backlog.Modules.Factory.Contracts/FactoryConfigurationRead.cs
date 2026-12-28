namespace Backlog.Modules.Factory.Contracts;

/// <summary>Where a repository commits its factory configuration.</summary>
public static class FactoryConfigurationFile
{
    /// <summary>The file's path from the repository's root.</summary>
    public const string Path = ".devbook/factory.json";

    /// <summary>The delivery configuration's path from the repository's root, whose
    /// <c>phases</c> hold the phase map.</summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#phase-map</remarks>
    public const string StackConfigPath = ".devbook/config.json";
}

/// <summary>How far a clone's <c>HEAD</c> is behind its repository's default branch, as last
/// fetched: nothing is fetched to count it.</summary>
/// <param name="Commits">The commits the default branch has and <c>HEAD</c> does not; zero when
/// it has none.</param>
/// <param name="Branch">The default branch's name, without its remote.</param>
public sealed record FactoryCloneDistance(int Commits, string Branch);

/// <summary>Where a repository's factory configuration was read from (local ADR 0094 §22): the committed <c>.devbook/factory.json</c>, never a store of Backlog's own.</summary>
public enum FactoryConfigurationSource
{
    /// <summary>The repository commits no <c>.devbook/factory.json</c>: a run follows the
    /// built-in order, which the map draws from devbook's default lanes.</summary>
    None,

    /// <summary>Read from the <c>HEAD</c> commit of the repository's clone on this
    /// machine.</summary>
    Clone,

    /// <summary>Read from the tip of the repository's default branch on GitHub, for a
    /// repository with no clone here.</summary>
    DefaultBranch,

    /// <summary>Neither the clone nor GitHub answered, so whether the file exists is not
    /// known.</summary>
    Unreadable,
}

/// <summary>
/// One version of a repository's factory configuration as the store Backlog kept before the
/// configuration moved into the repository: read-only now, and read only to export it.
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
/// An edit kept on this device and not in the repository: one that tripped a refusal, which is
/// never proposed, or one no pull request could carry. Each refusal says where it applies.
/// </summary>
/// <param name="Configuration">The configuration as typed, as JSON text.</param>
/// <param name="Refusals">Every refusal the checker gave it, each by code; empty for an edit
/// that passes and only waits to be proposed.</param>
/// <param name="By">Who saved it.</param>
/// <param name="At">When it was saved.</param>
public sealed record FactoryConfigurationDraft(
    string Configuration,
    IReadOnlyList<FactoryRefusal> Refusals,
    string By,
    DateTimeOffset At);

/// <summary>The state of the pull request a repository's configuration edits wait in, as
/// Repository Management last read it.</summary>
public enum FactoryPendingState
{
    /// <summary>Open, or a draft: later edits are committed onto its branch.</summary>
    Open,

    /// <summary>Merged: the repository now commits what it proposed.</summary>
    Merged,

    /// <summary>Closed without merging: what it proposed is not in the repository.</summary>
    Closed,

    /// <summary>GitHub did not answer, so the state is not known; edits still go onto its
    /// branch.</summary>
    Unknown,
}

/// <summary>The pull request a repository's configuration edits wait in, one per repository at
/// a time (local ADR 0094 §22).</summary>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="Number">The pull request's number.</param>
/// <param name="Url">Where it is on GitHub.</param>
/// <param name="Branch">The branch it proposes from, <c>factory/&lt;alias-slug&gt;-…</c>.</param>
/// <param name="OpenedAt">When Backlog opened it.</param>
/// <param name="Configuration">The configuration last written on its branch, as JSON text, or
/// null when not known.</param>
/// <param name="State">Its state as last read.</param>
public sealed record FactoryPendingPullRequest(
    string Repository,
    int Number,
    string Url,
    string Branch,
    DateTimeOffset OpenedAt,
    string? Configuration = null,
    FactoryPendingState State = FactoryPendingState.Open);

/// <summary>The pull request the one-time export of the stored configuration opened.</summary>
/// <param name="Number">The pull request's number.</param>
/// <param name="Url">Where it is on GitHub.</param>
/// <param name="At">When it was opened.</param>
public sealed record FactoryExport(int Number, string Url, DateTimeOffset At);

/// <summary>A repository's factory configuration as the map shows it, with what this device
/// keeps beside it.</summary>
/// <param name="RepositoryAlias">The repository, as its registry alias.</param>
/// <param name="Source">Where the file was read from.</param>
/// <param name="Configuration">The text the map draws: the file's, devbook's default lanes for
/// <see cref="FactoryConfigurationSource.None"/>, or null for
/// <see cref="FactoryConfigurationSource.Unreadable"/>.</param>
/// <param name="Commit">The commit the file was read at, or null when nothing was read.</param>
/// <param name="Branch">The clone's checked-out branch or the default branch; null when not known.</param>
/// <param name="Refusals">Every refusal the checker gives <paramref name="Configuration"/>.</param>
/// <param name="Draft">The edit this device keeps beside the file, or null.</param>
/// <param name="Pending">The pull request edits wait in, or null.</param>
/// <param name="Export">The one-time export's pull request, or null when none was opened.</param>
/// <param name="CanExport">Whether the one-time export is on offer: an earlier stored configuration,
/// no export, no pending pull request, no draft, and no committed file.</param>
/// <param name="StackConfig">The text of <c>.devbook/config.json</c> at the same commit, or null
/// when it is absent or was not read.</param>
/// <param name="StackConfigUnreadable">Whether <c>.devbook/config.json</c> could not be read, so
/// whether it sets anything is not known; an absent one is no error.</param>
/// <param name="Behind">How far the clone is behind its default branch, or null when not known
/// or when no clone was read.</param>
public sealed record FactoryConfigurationRead(
    string RepositoryAlias,
    FactoryConfigurationSource Source,
    string? Configuration,
    string? Commit,
    string? Branch,
    IReadOnlyList<FactoryRefusal> Refusals,
    FactoryConfigurationDraft? Draft,
    FactoryPendingPullRequest? Pending,
    FactoryExport? Export,
    bool CanExport = false,
    string? StackConfig = null,
    bool StackConfigUnreadable = false,
    FactoryCloneDistance? Behind = null);

/// <summary>What a save did.</summary>
public enum FactorySaveOutcome
{
    /// <summary>The configuration passed and a pull request was opened for it on its own
    /// branch.</summary>
    Proposed,

    /// <summary>The configuration passed and was committed onto the pending pull request's
    /// branch.</summary>
    Committed,

    /// <summary>The configuration is what the repository already commits; nothing was
    /// proposed, and a draft it replaces was cleared.</summary>
    Unchanged,

    /// <summary>The configuration tripped a refusal and stays a draft on this device; nothing
    /// was proposed.</summary>
    Draft,

    /// <summary>The configuration is longer than a draft may hold; nothing was written.</summary>
    TooLarge,

    /// <summary>The configuration passed, but no pull request could carry it — no GitHub here, or
    /// GitHub refused; it is kept as a draft on this device and
    /// <see cref="FactorySaveResult.Problem"/> says why.</summary>
    Unavailable,
}

/// <summary>A save's answer: what it did, the configuration as it now reads, the refusals that
/// kept a draft, and — when it could not propose — why.</summary>
public sealed record FactorySaveResult(
    FactorySaveOutcome Outcome,
    FactoryConfigurationRead Read,
    IReadOnlyList<FactoryRefusal> Refusals,
    string? Problem = null);

/// <summary>What the one-time export of a stored configuration did.</summary>
public enum FactoryExportOutcome
{
    /// <summary>A pull request adding the file was opened on its own branch, and recorded as the
    /// export and as the repository's pending pull request.</summary>
    Opened,

    /// <summary>The export was done before; nothing was opened again.</summary>
    AlreadyExported,

    /// <summary>The store Backlog kept before holds no configuration for the repository; there is
    /// nothing to export.</summary>
    NothingStored,

    /// <summary>The repository already commits the file; nothing was opened, and nothing
    /// recorded.</summary>
    FileExists,

    /// <summary>A pull request of the repository's configuration edits is pending, and it adds
    /// the file too; nothing was opened until it is merged or closed.</summary>
    PendingProposal,

    /// <summary>This device keeps a draft of the configuration, which would be drawn over the
    /// export and replace it on its next save; nothing was opened until it is fixed or
    /// discarded.</summary>
    DraftHeld,

    /// <summary>The stored configuration, rewritten, trips a refusal: it is the draft on this
    /// device for the person to fix, and nothing was opened.</summary>
    Draft,

    /// <summary>No pull request could be opened, or whether the file exists could not be read;
    /// nothing was recorded and <see cref="FactoryExportResult.Problem"/> says why.</summary>
    Unavailable,
}

/// <summary>An export's answer: what it did, the configuration as it now reads, the refusals
/// that kept it a draft, and — when it could not open a pull request — why.</summary>
public sealed record FactoryExportResult(
    FactoryExportOutcome Outcome,
    FactoryConfigurationRead Read,
    IReadOnlyList<FactoryRefusal> Refusals,
    string? Problem = null);
