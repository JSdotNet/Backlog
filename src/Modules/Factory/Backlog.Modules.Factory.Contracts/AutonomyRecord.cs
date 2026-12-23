namespace Backlog.Modules.Factory.Contracts;

/// <summary>
/// How much of a delivery run a repository hands over (local ADR 0094 §24), lowest first, so a
/// comparison of two levels is a comparison of autonomy.
/// </summary>
public enum AutonomyLevel
{
    /// <summary>The person starts every session, validates and merges.</summary>
    Manual = 0,

    /// <summary>The dispatcher starts what the person queued; the person validates every draft
    /// and merges. The default, and the ceiling a repository that commits none has.</summary>
    Assisted = 1,

    /// <summary>A reviewer on another provider and every merge check answer Personal
    /// Validation, unless a switch sends the change to the person.</summary>
    Factory = 2,

    /// <summary>As Factory, and the ship flow carries a change to merged through Backlog's
    /// merge queue.</summary>
    Dark = 3,
}

/// <summary>The limits that stop a repository's factory (local ADR 0094 §22). The budgets are the
/// person's text, such as <c>2M tokens</c>; null is unset.</summary>
/// <param name="DailyBudget">What a day may spend, or null when no budget is set — which keeps
/// Factory and Dark from switching on.</param>
/// <param name="ItemCap">What one entry may spend before it stops and waits, or null.</param>
/// <param name="AgentsAtOnce">Sessions working at once.</param>
/// <param name="OpenPullRequests">Pull requests in flight at once.</param>
/// <param name="MergesPerDay">Merges the queue makes in a day.</param>
/// <param name="PauseAfterFailures">Failures in a row that pause the repository.</param>
public sealed record AutonomyLimits(
    string? DailyBudget = null,
    string? ItemCap = null,
    int AgentsAtOnce = AutonomyLimits.DefaultAgentsAtOnce,
    int OpenPullRequests = AutonomyLimits.DefaultOpenPullRequests,
    int MergesPerDay = AutonomyLimits.DefaultMergesPerDay,
    int PauseAfterFailures = AutonomyLimits.DefaultPauseAfterFailures)
{
    /// <summary>Agents at once, unless the person sets another.</summary>
    public const int DefaultAgentsAtOnce = 5;

    /// <summary>Pull requests in flight, unless the person sets another.</summary>
    public const int DefaultOpenPullRequests = 5;

    /// <summary>Merges per day, unless the person sets another.</summary>
    public const int DefaultMergesPerDay = 5;

    /// <summary>Failures in a row before the repository pauses, unless the person sets
    /// another.</summary>
    public const int DefaultPauseAfterFailures = 3;
}

/// <summary>
/// The switches that send a change to the person at Factory and Dark although the stand-in
/// could answer it (local ADR 0094 §22). All on by default.
/// </summary>
/// <param name="ProtectedAreas">A change under a protected path waits for the person.</param>
/// <param name="DevbookChanges">A devbook change other than a requirement or invariant waits for
/// the person, and so does every run on the spec lane.</param>
/// <param name="SpecApproval">A feature's spec waits for the person before it is built.</param>
/// <param name="SpotCheckShare">The percentage of automatic merges listed for the person
/// afterwards, 0 to 100.</param>
public sealed record AutonomySwitches(
    bool ProtectedAreas = true,
    bool DevbookChanges = true,
    bool SpecApproval = true,
    int SpotCheckShare = AutonomySwitches.DefaultSpotCheckShare)
{
    /// <summary>The spot-check share, unless the person sets another.</summary>
    public const int DefaultSpotCheckShare = 10;
}

/// <summary>
/// Who stands in for the person at Personal Validation at Factory and Dark: a reviewer on
/// another provider than the one that built the change, and what a run does when none is
/// available. The values are devbook's factory contract's own.
/// </summary>
/// <param name="Provider">Which provider reviews: <see cref="OtherThanBuilder"/>.</param>
/// <param name="IfUnavailable">What a run does without one: <see cref="Wait"/>.</param>
public sealed record AutonomyReviewer(
    string Provider = AutonomyReviewer.OtherThanBuilder,
    string IfUnavailable = AutonomyReviewer.Wait)
{
    /// <summary>A reviewer on any provider other than the builder's.</summary>
    public const string OtherThanBuilder = "other-than-builder";

    /// <summary>With no reviewer available, the run waits.</summary>
    public const string Wait = "wait";
}

/// <summary>
/// A repository's autonomy record: its level, the limits and switches around it, the stand-in
/// reviewer, whether the merge queue merges at Factory, and the protected paths. Only the person's
/// click raises <see cref="Level"/>, through <see cref="IAutonomyLevelChanges"/>.
/// </summary>
/// <remarks>Rule: local ADR 0094 §22 and §24</remarks>
/// <param name="Id"><see cref="FactoryConfigurationIds.For"/> of its alias and
/// <see cref="FactoryConfigurationIds.AutonomyKind"/>.</param>
/// <param name="RepositoryAlias">The repository, as its registry alias.</param>
/// <param name="Level">The level the person set.</param>
/// <param name="Limits">The limits.</param>
/// <param name="Switches">The switches.</param>
/// <param name="Reviewer">The stand-in reviewer.</param>
/// <param name="AutoMerge">Whether the merge queue merges at Factory; it always does at Dark.</param>
/// <param name="ProtectedPaths">The globs the protected-areas switch guards, such as <c>infra/**</c>.</param>
/// <param name="By">Who last changed the record, or null for the default no one saved.</param>
/// <param name="UpdatedAt">When it last changed; <see cref="DateTimeOffset.MinValue"/> for the default.</param>
/// <param name="LevelSetAt">When a person's click last set <see cref="Level"/>, here or on the device
/// whose lower this one took; <see cref="DateTimeOffset.MinValue"/> for a level nobody set.</param>
/// <param name="OtherDeviceLevel">The newest level another device set after this desktop's: shown
/// when higher, never applied or pushed; null when none.</param>
/// <param name="OtherDeviceLevelSetAt">When a person set <see cref="OtherDeviceLevel"/>; null with it.</param>
public sealed record AutonomyRecord(
    Guid Id,
    string RepositoryAlias,
    AutonomyLevel Level,
    AutonomyLimits Limits,
    AutonomySwitches Switches,
    AutonomyReviewer Reviewer,
    bool AutoMerge,
    IReadOnlyList<string> ProtectedPaths,
    string? By,
    DateTimeOffset UpdatedAt,
    DateTimeOffset LevelSetAt = default,
    AutonomyLevel? OtherDeviceLevel = null,
    DateTimeOffset? OtherDeviceLevelSetAt = null)
{
    /// <summary>The level another device holds above <paramref name="record"/>'s own, to show,
    /// or null. Static, so it is no member the record's JSON carries.</summary>
    public static AutonomyLevel? HigherElsewhere(AutonomyRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return record.OtherDeviceLevel is { } other && other > record.Level ? other : null;
    }

    /// <summary>The level a repository has before anyone changes it.</summary>
    public const AutonomyLevel DefaultLevel = AutonomyLevel.Assisted;

    /// <summary>The record a repository has before anyone saves one: Assisted, the default
    /// limits, every switch on, a reviewer on another provider, no auto-merge, no protected
    /// paths.</summary>
    public static AutonomyRecord Default(string repositoryAlias) =>
        new(
            FactoryConfigurationIds.For(repositoryAlias, FactoryConfigurationIds.AutonomyKind),
            repositoryAlias,
            DefaultLevel,
            new AutonomyLimits(),
            new AutonomySwitches(),
            new AutonomyReviewer(),
            AutoMerge: false,
            ProtectedPaths: [],
            By: null,
            UpdatedAt: DateTimeOffset.MinValue);
}

/// <summary>What a repository has to have before a level may be raised to a target (local ADR
/// 0094 §24).</summary>
public enum AutonomyPrecondition
{
    /// <summary>The committed <c>policy["autonomy.ceiling"]</c> allows the target.</summary>
    Ceiling,

    /// <summary>A daily budget is set. Needed for Factory and Dark.</summary>
    DailyBudget,

    /// <summary>The default branch requires pull request checks. Needed for Factory and
    /// Dark.</summary>
    RequiredPullRequestChecks,

    /// <summary>The default branch is protected. Needed for Factory and Dark.</summary>
    BranchProtection,

    /// <summary>At least one protected path is set. Needed for Factory and Dark.</summary>
    ProtectedPaths,
}

/// <summary>One precondition and whether the repository meets it.</summary>
public sealed record AutonomyPreconditionCheck(AutonomyPrecondition Precondition, bool Met);

/// <summary>
/// What raising a repository to <see cref="Target"/> needs, and which of it is missing. A fact
/// that could not be read counts as missing: a raise is never let through on an unknown.
/// </summary>
/// <param name="Target">The level the checks are for.</param>
/// <param name="Ceiling">The committed ceiling as read from the default branch, or null when it
/// could not be read.</param>
/// <param name="Checks">Every precondition the target needs, met or not, in
/// <see cref="AutonomyPrecondition"/> order.</param>
public sealed record AutonomyPreconditions(
    AutonomyLevel Target,
    AutonomyLevel? Ceiling,
    IReadOnlyList<AutonomyPreconditionCheck> Checks)
{
    /// <summary>The preconditions not met; empty when the target may be raised to.</summary>
    public IReadOnlyList<AutonomyPrecondition> Missing =>
        [.. Checks.Where(check => !check.Met).Select(check => check.Precondition)];
}

/// <summary>The facts a raise depends on that the record does not hold, read from the default
/// branch on GitHub (local ADR 0094 §24); null is a fact that could not be read.</summary>
/// <param name="Ceiling">The committed <c>policy["autonomy.ceiling"]</c> in
/// <c>.devbook/config.json</c> — <see cref="AutonomyLevel.Assisted"/> when absent — or null when
/// the branch could not be read.</param>
/// <param name="RequiredPullRequestChecks">Whether the default branch requires status checks
/// before a pull request merges, by a protection rule or a ruleset.</param>
/// <param name="BranchProtection">Whether the default branch is protected, by a protection rule
/// or a ruleset.</param>
public sealed record AutonomyRepositoryFacts(
    AutonomyLevel? Ceiling,
    bool? RequiredPullRequestChecks,
    bool? BranchProtection)
{
    /// <summary>Nothing could be read.</summary>
    public static AutonomyRepositoryFacts Unknown { get; } = new(null, null, null);
}

/// <summary>What a level change did.</summary>
public enum AutonomyChangeOutcome
{
    /// <summary>The level went up one step.</summary>
    Raised,

    /// <summary>The level went down.</summary>
    Lowered,

    /// <summary>The repository is at Dark already: there is no level above.</summary>
    AtTop,

    /// <summary>A lower was asked for a level that is not below the current one.</summary>
    NotLower,

    /// <summary>A precondition for the next level is missing; nothing was asked or
    /// written.</summary>
    PreconditionMissing,

    /// <summary>The person cancelled Windows Hello, or it failed; nothing was written.</summary>
    ConsentDeclined,

    /// <summary>Nothing on this host can ask Windows Hello; nothing was written.</summary>
    ConsentUnavailable,

    /// <summary>The level changed, or a precondition the record holds was cleared, while Windows
    /// Hello was asking; nothing was written, and the person raises again from where it now
    /// stands.</summary>
    ChangedMeanwhile,
}

/// <summary>A level change's answer: what it did, the record as it now stands, and — for a
/// raise — the preconditions it checked.</summary>
public sealed record AutonomyChangeResult(
    AutonomyChangeOutcome Outcome,
    AutonomyRecord Record,
    AutonomyPreconditions? Preconditions = null);

/// <summary>What a settings save did: the record as it now stands, every problem that kept it
/// from saving, and what proposing the policy in <c>.devbook/factory.json</c> did.</summary>
/// <param name="Saved">The values were taken: written to the record, or handed to the
/// configuration's pull request path, whose answer is <paramref name="Proposal"/>.</param>
/// <param name="Record">The record as the panel shows it, with the policy as edited here.</param>
/// <param name="Problems">Every value outside what the contract allows; nothing was saved when
/// there is one.</param>
/// <param name="Proposal">What the configuration's save did with the policy, or null when the
/// save did not reach it.</param>
public sealed record AutonomySettingsResult(
    bool Saved,
    AutonomyRecord Record,
    IReadOnlyList<string> Problems,
    FactorySaveResult? Proposal = null);
